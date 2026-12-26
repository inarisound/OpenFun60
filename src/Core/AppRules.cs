using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenFun60 {
  /// <summary>
  /// Which profile belongs to which game or program, and optionally one for everything that fills the screen. The user makes this list; it
  /// starts empty and nothing is ever added by itself. A program without a profile is left alone, also when it fills the screen.
  /// Only the file name of a program is kept, not where it is installed. Private, like the other files in the data folder.
  /// </summary>
  public static class AppRules {
    public sealed class Rule { public string Exe, Profile; public string Name { get { return Short(Exe); } } public bool Ignored { get { return Profile == ""; } } }
    /// <summary>Stands for any program that fills the screen. No file can be called that.</summary>
    public const string Fullscreen = "*";
    /// <summary>Stands for the profile to go to when the program closes. Not in the list: the one from before.</summary>
    public const string After = "<";
    public const string FileName = "apps.txt"; static string F { get { return Path.Combine(Store.Data, FileName); } }
    // Always open, so "switch when it opens" would make no sense.
    static readonly string[] Never = { "explorer.exe", "applicationframehost.exe", "openfun60.exe", "openfun60.mcp.exe" };

    public static string Short(string exe) { return exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe.Substring(0, exe.Length - 4) : exe; }
    public static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    public static bool Usable(string exe) { return !Never.Any(n => Same(n, exe)); }
    /// <summary>The bare file name of a program, from a name with or without ".exe" or a whole path.</summary>
    public static string Clean(string app) {
      string t = (app ?? "").Trim().Trim('"').Trim(); int cut = t.LastIndexOfAny(new[] { '\\', '/' }); t = t.Substring(cut + 1).Trim();
      if (t == "" || t.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new ArgumentException("Give the file name of the program, like game.exe."); if (!t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) t += ".exe";
      if (!Usable(t)) throw new ArgumentException(t + " is always open, so it can't switch the profile."); return t;
    }

    public static List<Rule> Load() {
      var r = new List<Rule>(); if (Store.Data == null) return r;
      for (int n = 0; ; n++) try { if (File.Exists(F)) foreach (var l in File.ReadAllLines(F)) { int i = l.IndexOf('|'); if (i > 0 && !r.Any(x => Same(x.Exe, l.Substring(0, i)))) r.Add(new Rule { Exe = l.Substring(0, i), Profile = l.Substring(i + 1) }); } return r; } catch (IOException) when (n < 5) { r.Clear(); System.Threading.Thread.Sleep(30); }
    }
    static void Save(IEnumerable<Rule> r) { var lines = r.Select(x => x.Exe + "|" + x.Profile).ToArray(); for (int n = 0; ; n++) try { File.WriteAllLines(F, lines); return; } catch (IOException) when (n < 5) { System.Threading.Thread.Sleep(30); } }
    /// <summary>Adds a program (or Fullscreen, or After) or gives it another profile; "" = leave it alone, null = take it off the list.</summary>
    public static void Set(string app, string profile) { string exe = app == Fullscreen || app == After ? app : Clean(app); var r = Load(); var old = r.FirstOrDefault(x => Same(x.Exe, exe)); if (profile == null) { if (old == null) return; r.Remove(old); } else if (old != null) old.Profile = profile; else r.Add(new Rule { Exe = exe, Profile = profile }); Save(r); }
    public static event Action<string, string> NameChanged = (a, b) => { };
    /// <summary>A profile got another name: its programs stay with it.</summary>
    public static void Renamed(string old, string name) { if (old == name || old == "") return; NameChanged(old, name); var r = Load(); var hit = r.Where(x => Same(x.Profile, old)).ToList(); if (hit.Count == 0) return; foreach (var x in hit) x.Profile = name; Save(r); }

    /// <summary>How the list calls a profile on the keyboard: by its name, or its number if it has none.</summary>
    public static string NameOf(int slot) { return ProfileNames.Plain(slot) ?? "Profile " + (slot + 1); }
    /// <summary>0-3, or -1 when it isn't on the keyboard (then Shelf.Find may know it).</summary>
    public static int SlotOf(string profile) { return Array.FindIndex(new[] { 0, 1, 2, 3 }, p => Same(NameOf(p), profile)); }
    public static bool Exists(string profile) { return SlotOf(profile) >= 0 || Shelf.Find(profile) != null; }
  }
}
