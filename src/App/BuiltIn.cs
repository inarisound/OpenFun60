using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace OpenFun60 {
  /// <summary>
  /// The effects MonsGeek built into the keyboard. They run in the keyboard itself: smooth, without lag, without this app.
  /// The previews are recordings of what the v306 firmware draws in a simulator (effects.gz: 20 pictures a second at speed 3 of 4).
  /// </summary>
  public sealed class BuiltIn {
    public int Mode; public string About; string color; public bool Reacts, Flashing; public double[] Speeds; public string Name { get { return Edit.Effects[Mode]; } }
    public bool HasColor { get { return Mode != 3; } } public bool HasSpeed { get { return Mode != 1; } }
    static readonly double[] Even = { 1.96, 1, .67, .5, .4 }, Ring = { 1.5, 1, .75, .6, .5 }, Fade = { 1.25, 1, .75, .5, .25 };
    static BuiltIn B(int mode, string color, string about, double[] speeds, bool reacts = false, bool flashing = false) { return new BuiltIn { Mode = mode, color = color, About = about, Speeds = speeds, Reacts = reacts, Flashing = flashing }; }
    // Speeds: how fast it runs at speed 4, 3, 2, 1 and 0, compared with 3. Measured in the simulator.
    public static readonly BuiltIn[] All = {
      B(8, "A000FF", "Keys light up and fade out", Fade, true), B(5, "00B4FF", "Rings spread from every key", Ring, true), B(14, "FF2040", "A beam shoots along the row", Ring, true), B(19, "00FFB0", "Keys go dark and come back", Fade, true),
      B(4, null, "Light rolls across", Even), B(12, null, "Slanted waves", Even), B(15, null, "Light circles around the middle", Even), B(11, "FF00B0", "Light flows out or in", Even),
      B(2, "4060FF", "Slowly gets brighter and darker", Even), B(3, null, "All keys drift through the colours", new[] { 1.84, 1, .71, .44, .29 }), B(16, null, "Every key changes on its own", Even), B(1, "FFB060", "Steady light", Even),
      B(6, "40C8FF", "Single keys glow like drops", new[] { 1.41, 1, .79, .64, .49 }), B(17, "3080FF", "Drops fall down", new[] { 1.72, 1, .83, .67, .56 }), B(18, "FFC060", "Meteors with a fading tail", new[] { 1.43, 1, .81, .62, .52 }), B(24, null, "Bursts of light", new[] { 1.44, 1, .78, .55, .51 }),
      B(7, "30FF00", "A light winds through the rows", new[] { 1.47, 1, .77, .61, .51 }), B(9, "FF6A00", "Lights run towards each other", new[] { 1.1, 1, .78, .71, .58 }), B(23, null, "A train of lights passes", new[] { 1.14, 1, .79, .62, .5 }), B(10, "00FFFF", "A wave line runs through", new[] { 1.43, 1, .86, .71, .6 }, false, true),
    };
    // ---------------------------------------------------------------- every effect keeps its own colour, speed and direction
    static Dictionary<int, byte[]> saved; static string F { get { return Path.Combine(Store.Data, "effect-settings.txt"); } }
    static Dictionary<int, byte[]> Saved { get {
      if (saved != null) return saved; saved = new Dictionary<int, byte[]>(); if (Store.Data != null && File.Exists(F)) foreach (var l in File.ReadAllLines(F)) try { var b = Snap.Unhex(l.Trim()); if (b.Length == 7) saved[b[0]] = b; } catch (FormatException) { } return saved;
    } }
    /// <summary>Remembers the settings of the effect these bytes are for.</summary>
    public static void Remember(byte[] led) { if (All.Any(b => b.Mode == led[0])) Saved[led[0]] = (byte[])led.Clone(); }
    public static void Keep() { File.WriteAllLines(F, Saved.Values.Select(b => BitConverter.ToString(b).Replace("-", ""))); }
    public byte[] Default(int brightness) { var c = LedColor.ToLed(Snap.Unhex(color ?? "FFFFFF")); return new byte[] { (byte)Mode, 1, (byte)(brightness >= 1 && brightness <= 4 ? brightness : 4), (byte)(color == null ? 7 : 8), c[0], c[1], c[2] }; }
    /// <summary>What the keyboard has if this effect is running, else what was last chosen for it, else its default.</summary>
    public byte[] With(byte[] now) {
      byte[] l; if (now[0] == Mode) l = (byte[])now.Clone(); else if (Saved.TryGetValue(Mode, out l)) l = (byte[])l.Clone(); else l = Default(now[2]);
      if (l[2] == 0 || l[2] > 4) l[2] = 4; if (l[1] > 4) l[1] = 1; if (l[3] >> 4 >= (Edit.Directions(Mode) ?? new string[1]).Length) l[3] &= 15; return l;
    }
    // ---------------------------------------------------------------- the user's own versions, for example a green Ripple
    public sealed class Mine { public string Name; public byte[] Led; public BuiltIn Of { get { return All.First(b => b.Mode == Led[0]); } } }
    static string M { get { return Path.Combine(Store.Data, "my-lights.txt"); } }
    public static List<Mine> Own() { var r = new List<Mine>(); if (Store.Data != null && File.Exists(M)) foreach (var l in File.ReadAllLines(M)) { var p = l.Split('|'); if (p.Length == 2 && p[1].Length == 14) try { var b = Snap.Unhex(p[1]); if (All.Any(x => x.Mode == b[0])) r.Add(new Mine { Name = p[0], Led = b }); } catch (FormatException) { } } return r; }
    static void Write(IEnumerable<Mine> all) { File.WriteAllLines(M, all.Select(m => m.Name + "|" + BitConverter.ToString(m.Led).Replace("-", ""))); }
    public static Mine SaveAs(string name, byte[] led) { name = LiveEffect.CleanName(name); if (Edit.Effects.Any(e => e.Equals(name, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("\"" + name + "\" is a built-in effect. Choose another name."); var all = Own().Where(m => !m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList(); var n = new Mine { Name = name, Led = (byte[])led.Clone() }; all.Add(n); Write(all); return n; }
    public static void Delete(string name) { Write(Own().Where(m => !m.Name.Equals(name, StringComparison.OrdinalIgnoreCase))); }

    /// <summary>
    /// The same light as an animation. The keyboard can only run its own effects all the time; as an animation the app plays it, and
    /// then it can also wait for a key press.
    /// </summary>
    public LiveEffect ToAnimation(byte[] led, string play) {
      var p = new BuiltInPainter(this, led); int n = Math.Max(1, Math.Min(LiveEffect.MaxFrames, (int)Math.Ceiling(p.Length / .12))), ms = Mode == 1 ? 600 : (int)Math.Max(LiveEffect.MinMs, Math.Min(LiveEffect.MaxMs, Math.Round(1000 * p.Length / n)));
      var e = new LiveEffect { Kind = "frames", Canvas = "free", Play = play, Smooth = true, Quiet = true };
      for (int i = 0; i < n; i++) { p.At(i * p.Length / n); var f = new LiveEffect.Frame { Ms = ms, Rgb = new byte[3 * LightGrid.Lights] }; for (int r = 0; r < LightGrid.Rows; r++) for (int c = 0; c < LightGrid.Columns; c++) { int l = LightGrid.Light(c, r); var x = l < 0 ? null : p.Pixel(c, r); if (x != null) x.CopyTo(f.Rgb, 3 * l); } e.Frames.Add(f); } return e;
    }

    // ---------------------------------------------------------------- recordings
    internal sealed class Recording { public int Width, Count; public byte[] Data; public int Brightest; }
    static Dictionary<int, Recording> all;
    /// <summary>Data: [picture][light, in reading order][1 brightness, or 3 colours], 0-63.</summary>
    internal static Recording Find(int mode, int option, bool rainbow) {
      if (all == null) {
        var r = new Dictionary<int, Recording>(); byte[] b; using (var z = new GZipStream(typeof(BuiltIn).Assembly.GetManifestResourceStream("effects.gz"), CompressionMode.Decompress)) using (var m = new MemoryStream()) { z.CopyTo(m); b = m.ToArray(); }
        int at = 4; for (int n = 0; n < b[3]; n++) {
          int key = b[at] << 8 | b[at + 1] << 4 | b[at + 2]; var x = new Recording { Width = b[at + 2], Count = b[at + 3] | b[at + 4] << 8 }; at += 5; int size = LightGrid.Lights * x.Width; x.Data = new byte[size * x.Count]; int most = -1;
          for (int f = 0; f < x.Count; f++) { int sum = 0; for (int i = 0; i < size; i++) { byte v = (byte)(b[at++] + (f > 0 ? x.Data[(f - 1) * size + i] : 0)); x.Data[f * size + i] = v; sum += v; } if (sum > most) { most = sum; x.Brightest = f; } } r[key] = x;
        }
        all = r;
      }
      Recording q; int w = rainbow || mode == 3 ? 3 : 1; return all.TryGetValue(mode << 8 | option << 4 | w, out q) ? q : all[mode << 8 | w];
    }
  }

  /// <summary>Plays the recording of a built-in effect in the chosen colour, brightness, speed and direction.</summary>
  public sealed class BuiltInPainter : IPainter {
    readonly BuiltIn.Recording rec; readonly double speed, bright; readonly byte[] color; double at;
    public BuiltInPainter(BuiltIn b, byte[] led) { rec = BuiltIn.Find(b.Mode, led[3] >> 4, Edit.IsRainbow(led)); speed = b.Speeds[Math.Min(4, (int)led[1])]; bright = new[] { 0, 20, 40, 60, 75 }[Math.Min(4, (int)led[2])] / 75.0; color = led.Skip(4).Take(3).ToArray(); }
    /// <summary>Seconds until it repeats, and jumping to a moment in it.</summary>
    public double Length { get { return rec.Count / 20.0 / speed; } } public void At(double seconds) { at = seconds * 20 * speed % rec.Count; }
    public void ToBrightest() { at = rec.Brightest; }
    public bool Step(double dt, IEnumerable<int> pressed) { at = (at + dt * 20 * speed) % rec.Count; return true; }
    public byte[] Pixel(int column, int row) {
      int light = LightGrid.Light(column, row); if (light < 0) return null; int f = (int)at, next = (f + 1) % rec.Count, w = rec.Width, size = LightGrid.Lights * w; double part = at - f; var c = new byte[3]; bool lit = false;
      for (int i = 0; i < 3; i++) { int k = light * w + (w == 3 ? i : 0); double v = (rec.Data[f * size + k] * (1 - part) + rec.Data[next * size + k] * part) / 63 * bright * (w == 3 ? 255 : color[i]); c[i] = LedColor.ToScreen(v); lit |= c[i] > 12; }
      return lit ? c : null;
    }
  }
}

