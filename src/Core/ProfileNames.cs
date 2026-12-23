using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace OpenFun60 {
  /// <summary>The user's names for the four profiles. The keyboard only knows numbers, so these live in a file on the PC.</summary>
  public static class ProfileNames {
    static string[] own = new string[4]; public const int MaxLength = 24;
    static string F { get { return Path.Combine(Store.Data, "profiles.txt"); } }
    public static void Load() {
      var n = new string[4]; int i;
      if (Store.Data != null && File.Exists(F)) foreach (var l in File.ReadAllLines(F)) { int c = l.IndexOf('='); if (c > 0 && int.TryParse(l.Substring(0, c), out i) && i >= 1 && i <= 4) { var t = Clean(l.Substring(c + 1)); n[i - 1] = t == "" ? null : t; } }
      own = n;
    }
    static string Clean(string s) { s = new string((s ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim(); return s.Length > MaxLength ? s.Substring(0, MaxLength).Trim() : s; }
    /// <summary>Tidied up, or an exception when the name would be confusing.</summary>
    public static string Checked(string name) { string t = Clean(name); if (Regex.IsMatch(t, @"^(profile\s*)?\d+$", RegexOptions.IgnoreCase)) throw new ArgumentException("A name that looks like a profile number would be confusing. Choose something else."); return t; }
    public static bool Is(int p, string name) { return own[p] != null && own[p].Equals(name, StringComparison.OrdinalIgnoreCase); }
    public static string Plain(int p) { return own[p]; }
    static void Write() { File.WriteAllLines(F, Enumerable.Range(0, 4).Where(i => own[i] != null).Select(i => (i + 1) + "=" + own[i])); }
    /// <summary>An empty name brings the number back.</summary>
    public static void Set(int p, string name) {
      string t = Clean(name);
      if (t != "" && t != "Profile " + (p + 1)) {
        if (Regex.IsMatch(t, @"^(profile\s*)?\d+$", RegexOptions.IgnoreCase)) throw new ArgumentException("A name that looks like a profile number would be confusing. Choose something else.");
        for (int i = 0; i < 4; i++) if (i != p && string.Equals(own[i], t, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Profile " + (i + 1) + " is already called \"" + own[i] + "\".");
        own[p] = t;
      } else own[p] = null;
      Write();
    }
    public static bool Has(int p) { return own[p] != null; }
    /// <summary>The app shows just the name; the MCP server also needs the number.</summary>
    public static string Say(int p) { return own[p] == null ? "Profile " + (p + 1) : Labels.ShowBoth ? "Profile " + (p + 1) + " \"" + own[p] + "\"" : own[p]; }
    /// <summary>0-3, or -1. Accepts "3", "Profile 3" and the name.</summary>
    public static int Find(string s) { s = (s ?? "").Trim(); var m = Regex.Match(s, @"^(?:profile\s*)?([1-4])$", RegexOptions.IgnoreCase); return m.Success ? m.Groups[1].Value[0] - '1' : Array.FindIndex(own, n => n != null && string.Equals(n, s, StringComparison.OrdinalIgnoreCase)); }
  }
}
