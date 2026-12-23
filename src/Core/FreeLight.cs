using System;
using System.IO;
using System.Linq;

namespace OpenFun60 {
  /// <summary>
  /// Any key in any colour, live and without saving. The firmware has no command for that. But command 0C (key colours) doesn't check its
  /// page number, and pages 33 to 40 happen to be the tables from which the effect "Light on press" draws: brightness, state and colour of
  /// every light. Filling them shows a picture. It is only RAM: nothing is saved, and selecting any effect clears it.
  ///
  /// The place of these tables is known for one firmware only, so this must never be used on another. There it would overwrite something else.
  /// Checked by running the real command handler of v306 in a simulator: nothing outside the tables changes and nothing is written to flash.
  /// </summary>
  public static class FreeLight {
    const int ModelId = 2307, Firmware = 0x306, FirstPage = 33, Page = 56, Levels = 41, States = 102, Colors = 163; public const int Size = 407;
    public static bool Fits(int model, int firmware) { return model == ModelId && firmware == Firmware; }
    /// <summary>The user has read what this does and agreed, in the app. An AI agent can't agree for them.</summary>
    public static bool Allowed { get { return Store.Data != null && File.Exists(F); } } static string F { get { return Path.Combine(Store.Data, "free-drawing-allowed.txt"); } }
    public static void Allow() { File.WriteAllText(F, "The user allowed free drawing (unofficial, see FreeLight.cs) on this keyboard."); }
    /// <summary>The lights are wired in a snake: every other row runs from right to left.</summary>
    static int Wire(int light) { return light >= 14 && light < 28 ? 41 - light : light >= 41 && light < 53 ? 93 - light : light; }
    /// <summary>The tables for these colours (light values, in reading order).</summary>
    public static byte[] Tables(byte[] rgb) { var t = new byte[Size]; for (int l = 0; l < 61; l++) { int w = Wire(l); t[Levels + w] = 100; t[States + w] = 1; Array.Copy(rgb, 3 * l, t, Colors + 4 * w, 3); } return t; }
    /// <summary>Colours in reading order, back from the tables. For the simulated keyboard.</summary>
    public static byte[] Read(byte[] t) { var c = new byte[183]; for (int l = 0; l < 61; l++) if (t[States + Wire(l)] == 1) Array.Copy(t, Colors + 4 * Wire(l), c, 3 * l, 3); return c; }
    /// <summary>The commands that turn the old tables into the new ones; old = null sends everything.</summary>
    public static byte[][] Commands(byte[] old, byte[] now) {
      if (now.Length != Size) throw new ArgumentException("Wrong size."); return Enumerable.Range(0, (Size + Page - 1) / Page).Where(g => old == null || !now.Skip(g * Page).Take(Page).SequenceEqual(old.Skip(g * Page).Take(Page))).Select(g => { int n = Math.Min(Page, Size - g * Page); var m = new byte[8 + n]; m[0] = 0x0C; m[2] = 0xFF; m[3] = (byte)(FirstPage + g); m[4] = (byte)n; Array.Copy(now, g * Page, m, 8, n); return m; }).ToArray();
    }
    /// <summary>For the simulated keyboard: takes such a command. False if it is an ordinary one.</summary>
    public static bool Take(byte[] m, byte[] tables) { int g = m[3] - FirstPage; if (m[0] != 0x0C || g < 0) return false; Array.Copy(m, 8, tables, g * Page, m[4]); return true; }
  }
}
