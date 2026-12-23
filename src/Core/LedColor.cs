using System;
using System.Linq;

namespace OpenFun60 {
  /// <summary>
  /// The keyboard's lights are linear: half the value is half the light. A screen isn't, there #80 is only about a fifth of the light.
  /// Without this conversion mixed colours look paler on the keys than on the screen, for example purple turns pink.
  /// Settings and backups always hold the keyboard's own values; colours are converted where a person sees or picks them.
  /// </summary>
  public static class LedColor {
    const double Gamma = 2.2;
    public static byte ToLed(double screen) { return (byte)Math.Round(255 * Math.Pow(Math.Max(0, Math.Min(255, screen)) / 255, Gamma)); }
    public static byte ToScreen(double led) { return (byte)Math.Round(255 * Math.Pow(Math.Max(0, Math.Min(255, led)) / 255, 1 / Gamma)); }
    public static byte[] ToLed(byte[] c) { return c.Select(v => ToLed(v)).ToArray(); }
    public static byte[] ToScreen(byte[] c) { return c.Select(v => ToScreen(v)).ToArray(); }
    /// <summary>#RRGGBB as seen on a screen, for three values of the keyboard.</summary>
    public static string Text(byte[] data, int at) { return "#" + string.Concat(Enumerable.Range(at, 3).Select(i => ToScreen(data[i]).ToString("X2"))); }
  }
}
