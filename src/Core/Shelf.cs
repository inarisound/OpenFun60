using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace OpenFun60 {
  /// <summary>
  /// Any number of profiles. The keyboard has room for four; the others wait here, one file each, with keys, travel settings, light, effect
  /// and sleep timers. Choosing one swaps it with a profile on the keyboard, which then waits here in turn, so nothing is lost.
  /// </summary>
  public static class Shelf {
    /// <summary>Where chosen profiles go unless somebody says otherwise: the lowest of the four in the user's list. The other three stay.</summary>
    public static int Slot() { return Places.Load()[3]; } const int Most = 200;
    /// <summary>The Fn keys that open a profile here, see Shortcuts.</summary>
    public static int[] KeysOf(string name) { try { var s = Snap.Load(FileOf(name)); return s.Has("#fn") ? s["#fn"].Select(b => (int)b).ToArray() : new int[0]; } catch (Exception) { return new int[0]; } }
    public static void SetKeys(string name, IEnumerable<int> keys) { var s = Read(name); s["#fn"] = keys.Select(k => (byte)k).ToArray(); s.Save(FileOf(name)); }
    static string Dir { get { return Path.Combine(Store.Data, "profiles"); } }
    static string FileOf(string name) { return Path.Combine(Dir, string.Concat(name.Select(c => char.IsLetterOrDigit(c) || " -_!".IndexOf(c) >= 0 ? c.ToString() : "%" + ((int)c).ToString("X4"))) + ".json"); }
    static string NameOf(string file) { var s = Path.GetFileNameWithoutExtension(file); var b = new StringBuilder(); for (int i = 0; i < s.Length; i++) if (s[i] == '%' && i + 4 < s.Length + 0 && s.Length >= i + 5) { b.Append((char)Convert.ToInt32(s.Substring(i + 1, 4), 16)); i += 4; } else b.Append(s[i]); return b.ToString(); }
    public static List<string> Names() { return Store.Data != null && Directory.Exists(Dir) ? Directory.GetFiles(Dir, "*.json").Select(NameOf).Where(n => !Enumerable.Range(0, 4).Any(p => ProfileNames.Is(p, n))).OrderBy(Rank).ThenBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList() : new List<string>(); }
    // The order the user gave them. Names that aren't in the file come last, by alphabet.
    static string OrderFile { get { return Path.Combine(Store.Data, "profile-order.txt"); } }
    static List<string> Order() { try { return File.Exists(OrderFile) ? File.ReadAllLines(OrderFile).Where(l => l != "").ToList() : new List<string>(); } catch (IOException) { return new List<string>(); } }
    static int Rank(string name) { int i = Order().FindIndex(n => n.Equals(name, StringComparison.OrdinalIgnoreCase)); return i < 0 ? int.MaxValue : i; }
    static void Took(string gone, string came) { var o = Names(); int i = o.FindIndex(n => n.Equals(gone, StringComparison.OrdinalIgnoreCase)); if (i < 0) return; o.RemoveAll(n => n.Equals(came, StringComparison.OrdinalIgnoreCase)); i = o.FindIndex(n => n.Equals(gone, StringComparison.OrdinalIgnoreCase)); o[i] = came; File.WriteAllLines(OrderFile, o); }
    /// <summary>Puts one of the profiles here where another one is; that one and the ones between move by a place.</summary>
    public static void Reorder(string name, string to) { var o = Names(); int a = o.IndexOf(name), b = o.IndexOf(to); if (a < 0 || b < 0 || a == b) return; o.RemoveAt(a); o.Insert(b, name); File.WriteAllLines(OrderFile, o); }
    public static string Find(string name) { return Names().FirstOrDefault(n => n.Equals((name ?? "").Trim(), StringComparison.OrdinalIgnoreCase)); }
    /// <summary>A name that no other profile has, on the keyboard or here.</summary>
    public static string Clean(string name, string except = null) {
      string t = ProfileNames.Checked(name); if (t == "") throw new ArgumentException("Give the profile a name."); if (except != null && t.Equals(except, StringComparison.OrdinalIgnoreCase)) return t;
      if (Find(t) != null || Enumerable.Range(0, 4).Any(p => ProfileNames.Is(p, t))) throw new ArgumentException("There is already a profile called \"" + t + "\"."); return t;
    }

    static IEnumerable<string> Parts(int p) { return Enumerable.Range(0, 4).Select(l => Snap.Keys(p, l)).Concat(Keyboard.MagSubs.Select(m => Snap.Mag(p, m))).Concat(new[] { Snap.Dks(p) }); }
    static Snap Pack(Snap all, int p, Snap light) {
      var r = new Snap(); r["#model"] = BitConverter.GetBytes((ushort)all.ModelId); var from = Parts(p).ToList(); var to = Parts(0).ToList(); for (int i = 0; i < from.Count; i++) { if (!all.Has(from[i])) throw new DeviceException("Not everything about " + ProfileNames.Say(p) + " is known yet. Click \"Back up now\" on the Backups page first."); r[to[i]] = (byte[])all[from[i]].Clone(); }
      if (all.Has("sleep")) r["sleep"] = (byte[])all["sleep"].Clone(); foreach (var k in (light ?? ProfileLights.Of(all)).D) r[k.Key] = (byte[])k.Value.Clone(); return r;
    }
    static void Extras(Snap r, LiveEffect fx) { r["#effect"] = Encoding.UTF8.GetBytes(fx.Text); }
    static Snap Read(string name) { try { return Snap.Load(FileOf(name)); } catch (Exception ex) when (!(ex is DeviceException)) { throw new DeviceException("The profile \"" + name + "\" can't be read: " + ex.Message); } }

    /// <summary>What a new profile starts from: a copy of one on the keyboard, factory keys with its light, or a copy made for a long battery life.</summary>
    public enum Start { Copy, Factory, BatterySaver }
    /// <summary>
    /// The longest battery life the keyboard allows. The light switch (as with Fn+L) also puts the wireless link into its power saving, which
    /// makes it answer a little slower. Deep sleep comes after two minutes without a key; any key wakes the keyboard. No effect of the app.
    /// </summary>
    static void SaveBattery(Snap r) { r["ledon"] = new byte[] { 1, 0 }; var led = (byte[])r["led"].Clone(); if (led[0] == 13) { r.D.Remove("pic"); led = new byte[] { 8, 1, 1, 8, 0x5C, 0, 0xFF }; } led[2] = 1; r["led"] = led; r["sleep"] = new[] { 60, 60, 120, 120 }.SelectMany(v => BitConverter.GetBytes((ushort)v)).ToArray(); }
    public static string Create(string name, Snap all, int copyOf, Start from) {
      name = Clean(name); if (Names().Count >= Most) throw new ArgumentException("There is room for " + Most + " profiles. Delete one first."); var src = all; if (from == Start.Factory) { src = all.Clone(); Edit.FactoryProfile(src, copyOf); }
      ProfileLights.Begin(all); var r = Pack(src, copyOf, ProfileLights.Load()[copyOf]); if (from == Start.BatterySaver) SaveBattery(r); Extras(r, from == Start.Copy ? LiveEffect.LoadAll()[copyOf] : new LiveEffect()); r.Save(FileOf(name)); return name;
    }
    public static void Rename(string old, string name) { name = Clean(name, old); if (name == old) return; string a = FileOf(old), b = FileOf(name), t = a + ".rename"; File.Move(a, t); File.Move(t, b); AppRules.Renamed(old, name); }
    /// <summary>Deletes a profile that isn't on the keyboard. A copy goes to the backups folder, in case it was a mistake.</summary>
    public static void Delete(string name) { string f = FileOf(name), d = Path.Combine(Store.Data, "backups", "deleted profiles"); Directory.CreateDirectory(d); string to = Path.Combine(d, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + " " + Path.GetFileName(f)); if (File.Exists(to)) File.Delete(to); File.Move(f, to); }

    /// <summary>
    /// Puts a profile from here on the keyboard and makes it active. The one it replaces is saved here first. known is the complete state
    /// of the keyboard and is updated.
    /// </summary>
    public static void Swap(Keyboard k, Snap known, string name, int place, Action<string, double> progress, bool select = true) {
      name = Find(name); if (name == null) throw new ArgumentException("There is no such profile on this PC."); var item = Read(name); if (item.ModelId != k.Id) throw new DeviceException("This profile is from a different keyboard model."); ProfileLights.Begin(known);
      var fx = LiveEffect.LoadAll(); var lights = ProfileLights.Load(); bool hadNone = !ProfileNames.Has(place); string oldName = !hadNone ? ProfileNames.Plain(place) : Free("My profile");
      var leaving = Shortcuts.Of(known, place); var coming = Shortcuts.Of(known, name); var old = Pack(known, place, lights[place]); old["#fn"] = leaving.Select(x => (byte)x).ToArray(); Extras(old, fx[place]); old.Save(FileOf(oldName));
      var want = known.Clone(); var from = Parts(0).ToList(); var to = Parts(place).ToList(); for (int i = 0; i < from.Count; i++) if (item.Has(from[i])) want[to[i]] = (byte[])item[from[i]].Clone(); var keys = want.Diff(known).Where(to.Contains).ToList();
      try { if (keys.Count > 0) k.Apply(want, keys, progress); if (select) k.SwitchProfile(place); }
      catch (Exception) { try { k.Apply(known, keys, null); File.Delete(FileOf(oldName)); } catch (Exception) { /* the copy here stays, so nothing is lost */ } throw; }
      foreach (var x in keys) known[x] = (byte[])want[x].Clone(); known["profile"] = new[] { (byte)(select ? place : k.ActiveProfile()) }; Took(name, oldName);
      ProfileNames.Set(place, name); fx[place] = item.Has("#effect") ? LiveEffect.FromText(Encoding.UTF8.GetString(item["#effect"])) : new LiveEffect(); LiveEffect.SaveAll(fx); if (item.Has("led") && item.Has("ledon")) { if (!item.Has("sleep") && known.Has("sleep")) item["sleep"] = (byte[])known["sleep"].Clone(); ProfileLights.Set(place, item); }
      File.Delete(FileOf(name)); if (hadNone) AppRules.Renamed("Profile " + (place + 1), oldName); try { Shortcuts.Follow(k, known, place, leaving, coming); } catch (DeviceException) { /* the profiles are in place; the list shows which shortcuts really work */ }
    }
    static string Free(string name) { for (int n = 1; ; n++) { string t = n == 1 ? name : name + " " + n; if (Find(t) == null && !Enumerable.Range(0, 4).Any(p => ProfileNames.Is(p, t))) return t; } }
  }
}
