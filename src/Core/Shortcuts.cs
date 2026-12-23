using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenFun60 {
  /// <summary>
  /// The Fn shortcut of a profile. The user chooses it, and it belongs to the profile, not to a place. For a profile on the keyboard the key
  /// switches by itself. For one on the PC the key sends a combination nothing else uses (such as Ctrl+Alt+F13), and the app loads it.
  /// Only the Fn layer in use is written, for Windows and Mac; see Keyboard.InFnLayer for why the other one is left alone.
  /// </summary>
  public static class Shortcuts {
    public sealed class Change { public string Map; public int Key; public uint Value; }
    static uint Code(int slot) { return (uint)(8 | 4 << 16 | slot << 24); }
    static int SlotOf(uint v) { for (int p = 0; p < 4; p++) if (Code(p) == v) return p; return -1; }
    static string InUse(Snap s) { return Snap.Fn(s["kbopt"][0] & 1, s["kbopt"][1] & 1); }
    static string[] Maps(Snap s) { int i = s["kbopt"][1] & 1; return new[] { Snap.Fn(0, i), Snap.Fn(1, i) }.Where(s.Has).ToArray(); }
    public static string Text(int key) { return "Fn+" + Labels.Printed(key); }

    // ---------------------------------------------------------------- what a key sends for a profile on the PC
    static readonly int[][] Mods = { new[] { 0, 2 }, new[] { 0, 1 }, new[] { 1, 2 }, new[] { 0, 3 }, new[] { 2, 3 }, new[] { 1, 3 } }; // pairs of Ctrl 0, Shift 1, Alt 2, Win 3
    static int Number(int key) { return KeyValue.Layout.FindIndex(k => k.Index == key); }
    public static uint Signal(int key) { int n = Number(key); var m = Mods[n / 12]; return KeyValue.Combo(1 << m[0] | 1 << m[1], 104 + n % 12, 0); }
    /// <summary>The same as Windows wants it for a global hotkey: modifiers (Alt 1, Ctrl 2, Shift 4, Win 8) and key (F13-F24).</summary>
    public static void Hotkey(int key, out uint mods, out uint vk) { int n = Number(key); var bits = new uint[] { 2, 4, 1, 8 }; mods = bits[Mods[n / 12][0]] | bits[Mods[n / 12][1]]; vk = (uint)(0x7C + n % 12); }

    // ---------------------------------------------------------------- reading
    public static List<int> Of(Snap s, int slot) { return s == null || !s.Has("kbopt") || !s.Has(InUse(s)) ? new List<int>() : KeyValue.Layout.Where(k => s.GetKey(InUse(s), k.Index) == Code(slot)).Select(k => k.Index).ToList(); }
    /// <summary>Of a profile on the PC. Its file says which key; it only counts while the key really sends the signal.</summary>
    public static List<int> Of(Snap s, string name) { return s == null || !s.Has("kbopt") || !s.Has(InUse(s)) ? new List<int>() : Shelf.KeysOf(name).Where(k => s.GetKey(InUse(s), k) == Signal(k)).ToList(); }
    public static string Say(IEnumerable<int> keys) { return string.Join(", ", keys.Select(Text)); }
    /// <summary>The profile this Fn key opens, or null.</summary>
    public static string Opens(Snap s, int key) { if (s == null || !s.Has("kbopt") || !s.Has(InUse(s))) return null; uint v = s.GetKey(InUse(s), key); int p = SlotOf(v); if (p >= 0) return ProfileNames.Say(p); return Number(key) >= 0 && v == Signal(key) ? Shelf.Names().FirstOrDefault(n => Shelf.KeysOf(n).Contains(key)) : null; }
    /// <summary>What the key does with Fn now, in words. Null when it is free.</summary>
    public static string Does(Snap s, int key) { string p = Opens(s, key); if (p != null) return "opens \"" + p + "\""; uint v = s.GetKey(InUse(s), key); return v == 0 || Number(key) >= 0 && v == Signal(key) ? null : KeyValue.Name(v); }
    /// <summary>Why this key can't be used at all, or null.</summary>
    public static string Impossible(Snap s, int key) { if (Number(key) < 0) return "There is no such key."; for (int p = 0; p < 4; p++) { uint v = s.GetKey(Snap.Keys(p, 0), key); if ((v & 0xFFFF) == 0x010A) return "That is the Fn key" + (p == (s["profile"][0] & 3) ? "." : " on " + ProfileNames.Say(p) + "."); } return null; }

    // ---------------------------------------------------------------- what the key did before, so removing a shortcut brings it back
    static string F { get { return Path.Combine(Store.Data, "fn-before.txt"); } }
    static Dictionary<string, uint> Before() { var r = new Dictionary<string, uint>(); if (File.Exists(F)) foreach (var l in File.ReadAllLines(F)) { var p = l.Split('='); uint v; if (p.Length == 2 && uint.TryParse(p[1], System.Globalization.NumberStyles.HexNumber, null, out v)) r[p[0]] = v; } return r; }
    static bool Ours(uint v, int key) { return SlotOf(v) >= 0 || v == Signal(key); }

    /// <summary>
    /// The Fn keys to change so that this profile (a slot, or a name on the PC) has exactly this shortcut; key -1 = none. Another profile
    /// that had the key loses it, and a function on it is remembered.
    /// </summary>
    public static List<Change> Plan(Snap s, int slot, string name, int key) {
      var r = new List<Change>(); var old = slot >= 0 ? Of(s, slot) : Of(s, name); var before = Before();
      foreach (var m in Maps(s)) {
        foreach (int k in old.Where(k => k != key)) { uint v; r.Add(new Change { Map = m, Key = k, Value = before.TryGetValue(m + "/" + k, out v) ? v : 0 }); }
        if (key < 0) continue; uint now = s.GetKey(m, key), want = slot >= 0 ? Code(slot) : Signal(key); if (!Ours(now, key)) before[m + "/" + key] = now; if (now != want) r.Add(new Change { Map = m, Key = key, Value = want });
      }
      File.WriteAllLines(F, before.Select(b => b.Key + "=" + b.Value.ToString("X8"))); return r;
    }
    /// <summary>Sets the shortcut and checks it on the keyboard. s is the state of the keyboard and is updated.</summary>
    public static List<Change> Set(Keyboard k, Snap s, int slot, string name, int key) {
      if (key >= 0) { string no = Impossible(s, key); if (no != null) throw new ArgumentException(no); }
      string loses = key >= 0 ? Shelf.Names().FirstOrDefault(n => n != name && Of(s, n).Contains(key)) : null; var c = Plan(s, slot, name, key); Write(k, s, c); if (loses != null) Shelf.SetKeys(loses, Shelf.KeysOf(loses).Where(x => x != key)); if (slot < 0) Shelf.SetKeys(name, key < 0 ? new int[0] : new[] { key }); return c;
    }
    static void Write(Keyboard k, Snap s, List<Change> c) { c = c.Where(x => s.GetKey(x.Map, x.Key) != x.Value).ToList(); if (c.Count == 0) return; k.WriteFnKeys(c.Select(x => Tuple.Create(x.Map, x.Key, x.Value))); foreach (var x in c) s.SetKey(x.Map, x.Key, x.Value); }

    /// <summary>A profile comes from the PC into this slot and the one there leaves: both keep their own shortcuts.</summary>
    internal static void Follow(Keyboard k, Snap s, int slot, List<int> leaving, List<int> coming) {
      var c = new List<Change>(); foreach (var m in Maps(s)) { foreach (int x in leaving) c.Add(new Change { Map = m, Key = x, Value = Signal(x) }); foreach (int x in coming) c.Add(new Change { Map = m, Key = x, Value = Code(slot) }); } Write(k, s, c);
    }
  }
}
