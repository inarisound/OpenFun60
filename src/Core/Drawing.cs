using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenFun60 {
  /// <summary>A still picture: every key its own colour. The keyboard stores one and shows it with effect 13, without the app.</summary>
  public sealed class Drawing {
    public string Name; public bool Own; /// <summary>Screen colours of the lights in reading order.</summary>
    public byte[] Rgb = new byte[3 * LightGrid.Lights]; const string File1 = "my-drawings.txt";
    public Drawing Copy() { return new Drawing { Name = Name, Own = Own, Rgb = (byte[])Rgb.Clone() }; }
    static Drawing D(string name, Func<int, int, string> color) { var d = new Drawing { Name = name }; for (int r = 0; r < LightGrid.Rows; r++) for (int c = 0; c < LightGrid.Columns; c++) { int l = LightGrid.Light(c, r); var h = l < 0 ? null : color(c, r); if (h != null) Snap.Unhex(h).CopyTo(d.Rgb, 3 * l); } return d; }
    static string Mix(int[] a, int[] b, double f) { return string.Concat(Enumerable.Range(0, 3).Select(i => ((int)(a[i] + (b[i] - a[i]) * f)).ToString("X2"))); }
    public static readonly Drawing[] Library = {
      D("Heart", (c, r) => HeartAt(c, r) ? "FF1040" : "200010"),
      D("Sunset", (c, r) => new[] { "4010A0", "A01090", "FF2060", "FF7020", "FFC040" }[r]),
      D("Aurora", (c, r) => Mix(new[] { 0, 255, 140 }, new[] { 120, 0, 255 }, Math.Min(1, (c + r) / 18.0))),
      D("Rainbow", (c, r) => { double h = c / 16.0 * 6, q = 1 - Math.Abs(h % 2 - 1); var v = h < 1 ? new[] { 1, q, 0 } : h < 2 ? new[] { q, 1, 0 } : h < 3 ? new[] { 0, 1, q } : h < 4 ? new[] { 0, q, 1.0 } : h < 5 ? new[] { q, 0, 1.0 } : new[] { 1, 0, q }; return string.Concat(v.Select(x => ((int)(255 * x)).ToString("X2"))); }),
      D("WASD", (c, r) => r == 1 && c == 3 || r == 2 && c >= 2 && c <= 4 ? "FF3020" : "101830"),
    };
    // Columns per row, chosen by where the keys really are.
    internal static bool HeartAt(int c, int r) { switch (r) { case 0: return c == 5 || c == 6 || c == 8 || c == 9; case 1: return c >= 4 && c <= 9; case 2: return c >= 4 && c <= 8; case 3: return c >= 5 && c <= 7; default: return false; } }

    // ---------------------------------------------------------------- to and from the keyboard
    public byte[] ToKeyboard(int size) { var p = new byte[size]; foreach (var k in KeyValue.Layout) { int l = LightGrid.Light(LightGrid.Column(k.Index), k.Row); if (l >= 0) for (int i = 0; i < 3; i++) p[3 * k.Index + i] = LedColor.ToLed(Rgb[3 * l + i]); } return p; }
    public static Drawing FromKeyboard(byte[] p) { var d = new Drawing(); foreach (var k in KeyValue.Layout) { int l = LightGrid.Light(LightGrid.Column(k.Index), k.Row); if (l >= 0) for (int i = 0; i < 3; i++) d.Rgb[3 * l + i] = LedColor.ToScreen(p[3 * k.Index + i]); } return d; }
    public bool Shown(byte[] pic) { var mine = ToKeyboard(pic.Length); return KeyValue.Layout.All(k => Enumerable.Range(3 * k.Index, 3).All(i => mine[i] == pic[i])); }

    // ---------------------------------------------------------------- the user's own
    static string F { get { return Path.Combine(Store.Data, File1); } }
    public static List<Drawing> Mine() { var r = new List<Drawing>(); if (Store.Data != null && File.Exists(F)) foreach (var l in File.ReadAllLines(F)) { var p = l.Split('|'); if (p.Length == 2 && p[1].Length == 6 * LightGrid.Lights) try { r.Add(new Drawing { Name = p[0], Own = true, Rgb = Snap.Unhex(p[1]) }); } catch (FormatException) { } } return r; }
    static void Write(IEnumerable<Drawing> all) { File.WriteAllLines(F, all.Select(d => d.Name + "|" + BitConverter.ToString(d.Rgb).Replace("-", ""))); }
    public Drawing SaveAs(string name) { name = LiveEffect.CleanName(name); var all = Mine().Where(d => !d.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList(); if (Library.Any(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("\"" + name + "\" is a built-in picture. Choose another name."); if (all.Count >= 100) throw new ArgumentException("There is room for 100 pictures. Delete one first."); var d2 = Copy(); d2.Name = name; d2.Own = true; all.Add(d2); Write(all); return d2; }
    public static void Delete(string name) { Write(Mine().Where(d => !d.Name.Equals(name, StringComparison.OrdinalIgnoreCase))); }
  }
}
