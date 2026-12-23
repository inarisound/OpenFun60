using System;
using System.IO;
using System.Linq;

namespace OpenFun60 {
  /// <summary>The order in which the four profiles on the keyboard are listed. Only that: shortcuts belong to the profile, see Shortcuts.</summary>
  public static class Places {
    static string F { get { return Path.Combine(Store.Data, "profile-places.txt"); } }
    public static int[] Load() { try { if (Store.Data != null && File.Exists(F)) { var o = File.ReadAllText(F).Split(',').Select(x => { int i; return int.TryParse(x.Trim(), out i) ? i - 1 : -1; }).ToArray(); if (o.Length == 4 && o.OrderBy(x => x).SequenceEqual(new[] { 0, 1, 2, 3 })) return o; } } catch (IOException) { } return new[] { 0, 1, 2, 3 }; }
    public static void Swap(int a, int b) { var o = Load(); int t = o[a]; o[a] = o[b]; o[b] = t; File.WriteAllText(F, string.Join(",", o.Select(x => x + 1))); }
  }
}
