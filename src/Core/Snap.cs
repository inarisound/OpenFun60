using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenFun60 {
  /// <summary>Complete keyboard configuration: name -> bytes. Stored on disk as flat JSON with hex values.</summary>
  public class Snap {
    public readonly SortedDictionary<string, byte[]> D = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
    public byte[] this[string k] { get { byte[] v; return D.TryGetValue(k, out v) ? v : null; } set { D[k] = value; } }
    public bool Has(string k) { return D.ContainsKey(k); }
    public Snap Clone() { var s = new Snap(); foreach (var e in D) s.D[e.Key] = (byte[])e.Value.Clone(); return s; }

    /// <summary>Backups made before other models were supported carry no ID; they are from the tested one.</summary>
    public int ModelId { get { return Has("#model") && this["#model"].Length == 2 ? BitConverter.ToUInt16(this["#model"], 0) : Model.Default.Id; } }
    public static string Keys(int p, int l) { return "keys_p" + p + "_l" + l; }
    public static string Fn(int sys, int i) { return "fn_s" + sys + "_" + i; }
    public static string Mag(int p, int sub) { return "mag_p" + p + "_" + sub; }
    public static string Dks(int p) { return "dks_p" + p; }
    public static string Macro(int i) { return "macro_" + i; }

    public uint GetKey(string map, int idx) { return BitConverter.ToUInt32(this[map], idx * 4); }
    public void SetKey(string map, int idx, uint v) { Array.Copy(BitConverter.GetBytes(v), 0, this[map], idx * 4, 4); }
    public int U16(string map, int idx) { return BitConverter.ToUInt16(this[map], idx * 2); }
    public void SetU16(string map, int idx, int v) { Array.Copy(BitConverter.GetBytes((ushort)v), 0, this[map], idx * 2, 2); }

    /// <summary>Bytes that carry settings; the firmware uses the tail of some tables for its own markers.</summary>
    public static int Useful(string k, int len) {
      if (k == "switch") return 126;
      if (k.StartsWith("mag_p")) return len >= 256 ? 252 : 126;
      if (k.StartsWith("keys_p") || k.StartsWith("fn_s") || k.StartsWith("dks_p")) return 504;
      if (k == "pic") return 378;
      return len;
    }
    public static bool Same(string k, byte[] a, byte[] b) {
      if (a == null || b == null) return a == b;
      if (a.Length != b.Length) return false;
      int n = Math.Min(a.Length, Useful(k, a.Length));
      for (int i = 0; i < n; i++) if (a[i] != b[i]) return false;
      return true;
    }
    /// <summary>Names present in both snapshots whose settings differ.</summary>
    public List<string> Diff(Snap o) {
      return D.Where(e => e.Key != "profile" && !e.Key.StartsWith("#") && o.Has(e.Key) && !Same(e.Key, e.Value, o[e.Key])).Select(e => e.Key).ToList();
    }

    public static string Friendly(string k) {
      var m = Regex.Match(k, @"^(keys|mag|dks)_p(\d)(?:_l?(\d+))?$");
      if (m.Success) {
        string p = ProfileNames.Say(int.Parse(m.Groups[2].Value));
        if (m.Groups[1].Value == "keys") return p + (m.Groups[3].Value == "0" ? ": key assignments" : ": extra key actions");
        return p + ": switch and travel settings";
      }
      if (k.StartsWith("fn_s")) return "Fn layer (" + (k[4] == '0' ? "Windows" : "Mac") + ")";
      if (k.StartsWith("macro_")) return "Macros";
      switch (k) { case "led": return "Lighting effect"; case "pic": return "Per-key colours"; case "ledon": return "Lighting on/off"; case "sleep": return "Sleep timers";
        case "kbopt": return "Keyboard options"; case "debounce": return "Debounce"; case "switch": return "Switch types"; case "lowbatt": return "Low-battery warning"; }
      return k;
    }

    static string Hex(byte[] b) { var s = new StringBuilder(b.Length * 2); foreach (var x in b) s.Append(x.ToString("x2")); return s.ToString(); }
    public static byte[] Unhex(string s) { var b = new byte[s.Length / 2]; for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(s.Substring(2 * i, 2), 16); return b; }

    public string ToJson() { return "{\n" + string.Join(",\n", D.Select(e => "  \"" + e.Key + "\": \"" + Hex(e.Value) + "\"")) + "\n}\n"; }
    /// <summary>Writes to a temporary file first, so a crash can't leave a half-written backup.</summary>
    public void Save(string path) {
      Directory.CreateDirectory(Path.GetDirectoryName(path));
      string tmp = path + "." + System.Diagnostics.Process.GetCurrentProcess().Id + ".tmp"; File.WriteAllText(tmp, ToJson());
      for (int i = 0; ; i++) try { if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path); return; } catch (IOException) when (i < 8) { System.Threading.Thread.Sleep(40); }
    }

    static readonly Dictionary<string, int> Sizes = new Dictionary<string, int> { { "led", 7 }, { "sleep", 8 }, { "kbopt", 6 }, { "debounce", 1 }, { "lowbatt", 1 }, { "ledon", 2 }, { "pic", 384 }, { "profile", 1 }, { "switch", 128 } };
    static int ExpectedSize(string k) {
      int n; if (Sizes.TryGetValue(k, out n)) return n;
      if (Regex.IsMatch(k, @"^keys_p[0-3]_l[0-3]$") || Regex.IsMatch(k, @"^fn_s[01]_[01]$") || Regex.IsMatch(k, @"^dks_p[0-3]$")) return 512;
      if (Regex.IsMatch(k, @"^macro_([0-9]|[12][0-9]|3[01])$")) return 256;
      var m = Regex.Match(k, @"^mag_p[0-3]_(\d+)$");
      if (m.Success) { int s = int.Parse(m.Groups[1].Value); if (Keyboard.MagSubs.Contains(s)) return Keyboard.IsU16(s) ? 256 : 128; }
      return -1;
    }

    public static Snap Load(string path) { return Parse(File.ReadAllText(path)); }
    /// <summary>Reads our own format and the raw dump made before any changes. Unknown or wrongly sized entries are rejected.</summary>
    public static Snap Parse(string json) {
      var raw = new Dictionary<string, byte[]>();
      foreach (Match m in Regex.Matches(json, "\"([^\"]+)\"\\s*:\\s*\"([0-9a-fA-F]*)\"")) if (m.Groups[2].Length % 2 == 0) raw[m.Groups[1].Value] = Unhex(m.Groups[2].Value);
      var s = new Snap();
      Func<string, int, int, byte[]> cut = (k, o, n) => raw.ContainsKey(k) && raw[k].Length >= o + n ? raw[k].Skip(o).Take(n).ToArray() : null;
      if (raw.ContainsKey("info")) {
        int p = raw["profile"][1] & 3;
        foreach (var e in raw) {
          if (e.Key == "mag_252") s["switch"] = e.Value.Take(128).ToArray();
          else if (e.Key.StartsWith("mag_")) s[Mag(p, int.Parse(e.Key.Substring(4)))] = Keyboard.IsU16(int.Parse(e.Key.Substring(4))) ? e.Value : e.Value.Take(128).ToArray();
          else if (e.Key.StartsWith("keys_p") || e.Key.StartsWith("fn_s") || e.Key.StartsWith("macro_")) s[e.Key] = e.Value;
        }
        s["led"] = cut("led", 1, 7); s["sleep"] = cut("sleep", 8, 8); s["kbopt"] = cut("kboption", 1, 6); s["debounce"] = cut("debounce", 1, 1);
        s["lowbatt"] = cut("battery", 3, 1); s["ledon"] = cut("ledonoff", 1, 2); s["pic"] = cut("userpic_0", 0, 384); s["profile"] = cut("profile", 1, 1);
      } else foreach (var e in raw) s[e.Key] = e.Value;
      foreach (var k in s.D.Keys.ToList()) if (s[k] == null || (!k.StartsWith("#") && s[k].Length != ExpectedSize(k))) s.D.Remove(k);
      if (!s.D.Keys.Any(k => !k.StartsWith("#"))) throw new InvalidDataException("This file isn't a FUN60 backup.");
      return s;
    }
  }
}
