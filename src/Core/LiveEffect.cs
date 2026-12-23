using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace OpenFun60 {
  /// <summary>
  /// What the keyboard can show live without saving anything, taken from firmware v306 (drawing routine 0x0800A0C4, light table 0x0801A29F).
  /// Its lights form a grid of 16 columns and 5 rows, and every light is fully on or off:
  ///  * Columns (mode 22, style 0): 16 heights from 0 to 5, filled from the bottom row.
  ///  * Rows from the middle (style 1) or from the left (style 2): a length per row, sent as two values of 0 to 5 that are added.
  ///  * Whole keyboard (mode 21): one colour, any brightness.
  /// Columns and rows have one fixed colour (low nibble 4 in the mode setting) or the keyboard's own cycling rainbow (0). Other values,
  /// such as the 7 and 8 used by the ordinary effects, also give the rainbow. Values above 5 are ignored by radio and unsafe by cable.
  /// </summary>
  public static class LightGrid {
    public const int Columns = 16, Rows = 5, Top = 5;
    static readonly string[] Names = {
      "Esc _ 1 2 3 4 5 6 7 8 9 0 - = Backspace _", "Tab _ Q W E R T Y U I O P [ ] \\ _", "Caps _ A S D F G H J K L ; ' _ Enter _", "Shift _ Z X C V B N M , . / _ _ R_Shift _", "Ctrl Win Alt _ _ _ Space _ _ _ R_Alt Fn _ Menu R_Ctrl _" };
    static readonly Dictionary<string, int> At = new Dictionary<string, int>();
    static LightGrid() { for (int r = 0; r < Rows; r++) { var n = Names[r].Split(' '); for (int c = 0; c < n.Length; c++) if (n[c] != "_") At[n[c].Replace("R_", "R ")] = r * Columns + c; } }
    public static int Column(int key) { KeyInfo k; int p; return KeyValue.ByIndex.TryGetValue(key, out k) && At.TryGetValue(k.Name, out p) ? p % Columns : 7; }
    static int[] order;
    static int[] Order { get { return order ?? (order = At.Values.OrderBy(v => v).ToArray()); } }
    /// <summary>How many lights there are, and the number of the one at this place in reading order (-1 = none).</summary>
    public static int Lights { get { return Order.Length; } }
    public static int Light(int column, int row) { return Math.Max(-1, Array.BinarySearch(Order, row * Columns + column)); }
    public static int Row(int key) { KeyInfo k; return KeyValue.ByIndex.TryGetValue(key, out k) ? k.Row : 2; }
    /// <summary>The firmware's tables for rows growing from the middle: how far from the middle each column counts (1-8).</summary>
    static int FromMiddle(int c) { return c >= 8 ? c - 7 : 8 - c; }

    /// <summary>Exactly what the firmware lights for these 16 values.</summary>
    public static bool Lit(byte[] v, int style, int column, int row) {
      if (style == 0) return Rows - row <= v[column]; int length = v[2 * (row + 1)] + v[2 * (row + 1) + 1];
      return style == 2 ? column < Math.Min(16, length) : FromMiddle(column) <= Math.Min(8, length);
    }
    /// <summary>Where each position stands on the colour circle of 765 steps (red, green, blue, back to red). The small jumps are in the firmware too.</summary>
    static readonly int[] Hues = { 673, 610, 607, 544, 481, 418, 355, 352, 289, 226, 163, 100, 97, 34, 736, 673 };
    /// <summary>The rainbow of a column (style 0) or position (1, 2). It moves on all the time, one round in about 1.5 seconds.</summary>
    public static byte[] Rainbow(int position, double seconds) {
      double h = (Hues[position] + seconds * 496) % 765; int k = (int)(h / 255); double f = h - 255 * k; return new[] { (byte)(k == 0 ? 255 - f : k == 1 ? 0 : f), (byte)(k == 0 ? f : k == 1 ? 255 - f : 0), (byte)(k == 0 ? 0 : k == 1 ? f : 255 - f) };
    }
  }

  /// <summary>Something that can be shown on the drawn keyboard. Colours are screen colours; null = dark.</summary>
  public interface IPainter { bool Step(double dt, IEnumerable<int> pressed); byte[] Pixel(int column, int row); }

  /// <summary>An effect that reacts to key presses, drawn by the app and sent live.</summary>
  public sealed class LiveEffect {
    public static readonly string[] Kinds = { "off", "splash", "bars", "bounce", "creature", "burst", "sweep", "heat", "glow", "flash", "frames" };
    public string Kind = "off", Name, About; public double Speed = 1, Fade = 1; public bool Own;
    /// <summary>null = rainbow, or the effect's own colours. Column and row effects have one colour, whole-keyboard effects up to five.</summary>
    public byte[][] Colors; public byte[] Color { get { return Colors == null ? null : Colors[0]; } }
    public static readonly string[] Directions = { "both", "left", "right" }; public string Direction = "both";
    /// <summary>creature: height of each of its columns in rows (0-5), left to right.</summary>
    public int[] Shape = { 2, 5, 3, 3, 5, 2 };

    // frames: an animation drawn by the user
    public static readonly string[] Canvases = { "columns", "mirror", "left", "free" }, Plays = { "loop", "typing", "press", "here", "step", "walk" };
    /// <summary>columns: 16 heights of 0-5, standing on the bottom row. mirror: 5 widths of 0-8, one per row, growing from the middle. left: 5 lengths of 0-10, from the left. free: every key its own colour, see FreeLight.</summary>
    public string Canvas = "columns";
    /// <summary>
    /// When an animation plays. loop: all the time. typing: over and over while keys are pressed, dark a moment after the last one.
    /// press: once per key press. here (free only): once, around the key that was pressed. step: one frame further with every key.
    /// walk (columns and free): moves to the key; the first frame is standing still.
    /// </summary>
    public string Play = "loop";
    public static readonly string[] PlayNames = { "All the time", "While I'm typing", "Once with every key press", "Once, around the key I press", "One frame further with every key", "Walks to the key I press" };
    static readonly string[] PlayShort = { "Always on", "While typing", "On key press", "Around the key", "Step by step", "Walks to the key" };
    public static string[] PlaysFor(string canvas) { return Plays.Where(p => p == "here" ? canvas == "free" : p != "walk" || canvas == "free" || canvas == "columns").ToArray(); }
    /// <summary>In a few words, when this effect is visible.</summary>
    public string When { get { return !On ? "" : Kind == "frames" ? PlayShort[Array.IndexOf(Plays, Play)] : Kind == "heat" || Kind == "glow" ? "While typing" : Kind == "creature" ? "Walks to the key" : "On key press"; } }
    /// <summary>V: values for the canvases with shapes. Rgb: screen colours of all lights in reading order, for the free one.</summary>
    public sealed class Frame { public int Ms = 200; public int[] V; public byte[] Rgb; public Frame Copy() { return new Frame { Ms = Ms, V = V == null ? null : (int[])V.Clone(), Rgb = Rgb == null ? null : (byte[])Rgb.Clone() }; } }
    public bool Free { get { return Kind == "frames" && Canvas == "free"; } }
    /// <summary>free: fade from one frame to the next; keep pressed keys as drawn instead of lighting them up in white.</summary>
    public bool Smooth, Quiet;
    public List<Frame> Frames = new List<Frame>(); public const int MaxFrames = 60, MinMs = 80, MaxMs = 3000;
    public static int Values(string canvas) { return canvas == "columns" ? LightGrid.Columns : LightGrid.Rows; }
    public static int Most(string canvas) { return canvas == "columns" ? 5 : canvas == "mirror" ? 8 : 10; }
    public string FrameText { get { return Canvas + (Smooth ? "~" : "") + (Quiet ? "-" : "") + ";" + Play + ";" + string.Join(";", Frames.Select(f => f.Ms + ":" + (f.Rgb != null ? BitConverter.ToString(f.Rgb).Replace("-", "") : string.Join(",", f.V)))); } }
    /// <summary>"200:0,1,2,1,0" - milliseconds and the values of one frame. Null if it doesn't fit the canvas.</summary>
    public static Frame ParseFrame(string v, string canvas) {
      var p = (v ?? "").Split(':'); int ms; if (p.Length != 2 || !int.TryParse(p[0].Trim(), out ms)) return null; ms = Math.Max(MinMs, Math.Min(MaxMs, ms)); if (canvas == "free") return Regex.IsMatch(p[1], "^[0-9a-fA-F]{" + 6 * LightGrid.Lights + "}$") ? new Frame { Ms = ms, Rgb = Snap.Unhex(p[1]) } : null;
      var r = new List<int>(); foreach (var x in p[1].Split(',')) { int i; if (!int.TryParse(x.Trim(), out i) || i < 0 || i > Most(canvas)) return null; r.Add(i); }
      return r.Count != Values(canvas) ? null : new Frame { Ms = ms, V = r.ToArray() };
    }
    bool ReadFrames(string text) {
      var p = text.Split(';'); bool smooth = p[0].Contains("~"), quiet = p[0].Contains("-"); p[0] = p[0].TrimEnd('~', '-'); if (p.Length < 3 || !Canvases.Contains(p[0]) || !Plays.Contains(p[1]) || p.Length - 2 > MaxFrames) return false; var f = p.Skip(2).Select(x => ParseFrame(x, p[0])).ToList(); if (f.Contains(null)) return false; Canvas = p[0]; Smooth = smooth; Quiet = quiet; Play = PlaysFor(Canvas).Contains(p[1]) ? p[1] : p[1] == "here" ? "press" : "loop"; Frames = f; return true;
    }
    /// <summary>More than three times a second a quarter of the lights or more would go on and off (WCAG 2.3.1), at the fastest it can play.</summary>
    bool TooFast { get {
      var times = Frames.Select(f => Play == "step" ? .1 : f.Ms / 1000.0 / Speed).ToList(); if (Play == "press") times.Add(.1); if (Play == "here") times.Add(Math.Max(.1, Again - times.Sum())); if (times.Count < 2 || Play == "walk") return false;
      var each = Frames.Select(f => {
        var b = Free ? null : Send(f.V, Canvas); var v = new double[LightGrid.Lights];
        for (int r = 0; r < LightGrid.Rows; r++) for (int c = 0; c < LightGrid.Columns; c++) { int l = LightGrid.Light(c, r); if (l >= 0) v[l] = Free ? (.2126 * LedColor.ToLed(f.Rgb[3 * l]) + .7152 * LedColor.ToLed(f.Rgb[3 * l + 1]) + .0722 * LedColor.ToLed(f.Rgb[3 * l + 2])) / 255 : LightGrid.Lit(b, Style, c, r) ? 1 : 0; } return v;
      }).ToList(); if (Play == "press" || Play == "here") each.Add(new double[LightGrid.Lights]);
      return Enumerable.Range(0, LightGrid.Lights).Count(l => Flickers(each.Select(v => v[l]).ToList(), times)) > LightGrid.Lights / 4;
    } }
    /// <summary>here: a new key can start it again after this many seconds at the earliest.</summary>
    public const double Again = .35;
    static bool Flickers(List<double> lit, List<double> times) {
      double t = 0, lo = lit[0], hi = lit[0]; int way = 0; var turns = new List<double>();
      for (int i = 0; t < 4 && i < 200; i++) { double v = lit[i % lit.Count]; if (way >= 0) { hi = Math.Max(hi, v); if (hi - v >= .1) { turns.Add(t); way = -1; lo = v; } } if (way <= 0) { lo = Math.Min(lo, v); if (v - lo >= .1) { turns.Add(t); way = 1; hi = v; } } t += times[i % times.Count]; }
      return turns.Any(a => turns.Count(b => b >= a && b < a + 1) > 6);
    }
    /// <summary>The 16 values the keyboard needs for one frame. Rows use two values each, which it adds up.</summary>
    public static byte[] Send(int[] v, string canvas) { var b = new byte[16]; if (canvas == "columns") for (int i = 0; i < 16; i++) b[i] = (byte)v[i]; else for (int r = 0; r < 5; r++) { b[2 * r + 2] = (byte)((v[r] + 1) / 2); b[2 * r + 3] = (byte)(v[r] / 2); } return b; }
    /// <summary>The same animation with every key drawn by itself, so it can be changed key by key.</summary>
    public LiveEffect ToFree() {
      var e = Copy(); if (Free) return e; e.Canvas = "free"; e.Colors = null; e.Frames = Frames.Select(f => { var b = Send(f.V, Canvas); var rgb = new byte[3 * LightGrid.Lights]; for (int r = 0; r < LightGrid.Rows; r++) for (int c = 0; c < LightGrid.Columns; c++) { int l = LightGrid.Light(c, r); if (l >= 0 && LightGrid.Lit(b, Style, c, r)) (Color ?? LedColor.ToScreen(LightGrid.Rainbow(c, 0))).CopyTo(rgb, 3 * l); } return new Frame { Ms = f.Ms, Rgb = rgb }; }).ToList(); return e;
    }
    /// <summary>A free animation from a formula: frame number, column and row to a colour (null = dark).</summary>
    static LiveEffect C(string name, string about, string play, int frames, int ms, bool smooth, Func<int, int, int, double[]> color) {
      var e = new LiveEffect { Name = name, About = about, Kind = "frames", Canvas = "free", Play = play, Smooth = smooth };
      for (int n = 0; n < frames; n++) { var f = new Frame { Ms = ms, Rgb = new byte[3 * LightGrid.Lights] }; for (int r = 0; r < LightGrid.Rows; r++) for (int c = 0; c < LightGrid.Columns; c++) { int l = LightGrid.Light(c, r); var x = l < 0 ? null : color(n, c, r); if (x != null) for (int i = 0; i < 3; i++) f.Rgb[3 * l + i] = (byte)Math.Max(0, Math.Min(255, x[i])); } e.Frames.Add(f); } return e;
    }
    static double[] Scale(double k, double r, double g, double b) { return k <= 0 ? null : new[] { r * k, g * k, b * k }; }
    static double Wave(double x) { return .5 + .5 * Math.Sin(2 * Math.PI * x); }
    static readonly string[] Invader = { "..X..X..", ".XXXXXX.", "XX.XX.XX", "XXXXXXXX", ".X....X." };
    static LiveEffect A(string name, string about, string color, string frames) { var e = new LiveEffect { Name = name, About = about, Kind = "frames", Colors = ParseColors(color) }; if (!e.ReadFrames(frames)) throw new InvalidOperationException(name); return e; }

    public bool On { get { return Kind != "off"; } }
    public bool WholeKeyboard { get { return Kind == "heat" || Kind == "glow" || Kind == "flash"; } }
    public bool HasDirection { get { return Kind == "splash" || Kind == "creature"; } }
    public bool HasSpeed { get { return !WholeKeyboard && Kind != "bars"; } }
    /// <summary>Flashes the whole keyboard with every key press. Only with the user's OK, because it can trigger seizures.</summary>
    public bool Flashing { get { return Kind == "flash" || Kind == "frames" && TooFast; } }
    /// <summary>Runs all the time instead of answering key presses.</summary>
    public bool Loops { get { return Kind == "frames" && Play == "loop"; } }
    /// <summary>The firmware's drawing style, see LightGrid.</summary>
    public int Style { get { return Kind == "burst" || Kind == "frames" && Canvas == "mirror" ? 1 : Kind == "sweep" || Kind == "frames" && Canvas == "left" ? 2 : 0; } }
    public const string Words = "waves columns rows creatures whole keyboard reacts typing";

    static LiveEffect P(string name, string about, string kind, string color, double speed, double fade, params int[] shape) { var e = new LiveEffect { Name = name, About = about, Kind = kind, Colors = ParseColors(color), Speed = speed, Fade = fade }; if (shape.Length > 0) e.Shape = shape; return e; }
    /// <summary>Ready-made effects for the FX library. To add one, add a line.</summary>
    public static readonly LiveEffect[] Library = {
      P("Rainbow splash", "A wave spreads from every key", "splash", null, 1, 1),
      P("Ocean", "Slow blue waves", "splash", "0078FF", .75, .75),
      P("Ember wave", "Warm orange waves", "splash", "FF5000", 1, 1),
      P("Shockwave", "A fast red wave", "splash", "FF0000", 2, 1.25),
      P("Equalizer", "Rainbow columns rise and sink", "bars", null, 1, 1),
      P("Purple rain", "Purple columns rise and slowly sink", "bars", "A000FF", 1, .5),
      P("Trampoline", "Columns bounce", "bounce", null, .75, .75),
      P("Slime", "Slow green wobble", "bounce", "30FF20", .5, .75),
      P("Zipper", "The key's row opens from the middle", "burst", "00FFC0", 1, 1),
      P("Rainbow zipper", "The same, in rainbow colours", "burst", null, 1, .75),
      P("Laser sweep", "A line shoots along the key's row", "sweep", "FF0030", 1.5, 1),
      P("Space invader", "Walks to the key you press, and stretches or ducks", "creature", "20FF40", 1, 1, 2, 5, 3, 3, 5, 2),
      P("Ghost", "A slow, round ghost that follows you", "creature", "90B0FF", .5, 1, 3, 4, 5, 5, 4, 3),
      P("Cat", "Pointy ears and a long tail", "creature", "FF8000", 1.25, 1, 1, 1, 2, 3, 5, 4, 5),
      P("Heat wave", "Glows warmer the faster you type", "heat", null, 1, 1),
      P("Campfire", "Fast typing feeds the fire", "heat", "FF4800", 1, .75),
      P("Rainbow glow", "The colour drifts to where you type", "glow", null, 1, .75),
      P("Pink glow", "A soft pink light", "glow", "FF4090", 1, .75),
      P("Moonlight", "A soft white light", "glow", "C0D0FF", 1, .5),
      C("Heartbeat", "A heart that beats", "loop", 6, 170, true, (n, c, r) => Drawing.HeartAt(c, r) ? Scale(new[] { .35, 1, .5, .9, .45, .35 }[n], 255, 16, 64) : null),
      C("Fire", "Flames flicker over the keys", "loop", 12, 170, true, (n, c, r) => { double h = 1.2 + 2.6 * Wave(c * .37 + n / 12.0) * Wave(c * .19 - 2 * n / 12.0) + 1.1 * Wave(c * .61 + 3 * n / 12.0), k = h - (4 - r); return k <= 0 ? null : k > 2 ? new[] { 255, 190.0, 60 } : k > 1 ? new[] { 255, 110.0, 10 } : new[] { 210 * k + 20, 30 * k, 0 }; }),
      C("Northern lights", "Green and violet curtains drift by", "loop", 16, 260, true, (n, c, r) => { double a = Wave(c / 16.0 + n / 16.0), b = Wave(c / 8.0 - n / 16.0 + r * .12); return new[] { 130 * b * (1 - a), 30 + 200 * a * (.4 + .6 * b), 60 + 170 * b }; }),
      C("Rainfall", "Drops fall in every column", "loop", 10, 130, true, (n, c, r) => { int head = (n + c * 7 % 10) % 10, d = head - r; return d < 0 || d > 2 ? null : Scale(new[] { 1, .4, .15 }[d], 60, 170, 255); }),
      C("Invader in colour", "Walks to the key you press", "walk", 2, 260, false, (n, c, r) => { int k = c - 4; if (k < 0 || k > 7) return null; char x = Invader[r][k]; if (r == 4 && n == 1) x = "X......X"[k]; return x == 'X' ? new[] { 40, 255.0, 70 } : r == 2 ? new[] { 255, 40.0, 40 } : null; }),
      C("Sparks", "Every key sends a coloured spark further", "step", 8, 200, false, (n, c, r) => (c + 2 * r + n) % 8 == 0 ? LedColor.ToScreen(LightGrid.Rainbow(c, 0)).Select(v => (double)v).ToArray() : null),
      A("Walking invader", "Walks to the key you press", "20FF40", "columns;walk;220:0,0,0,0,0,2,5,3,3,5,2,0,0,0,0,0;220:0,0,0,0,0,3,4,2,2,4,3,0,0,0,0,0"),
      A("Diamond", "Grows and shrinks in the middle", "00C8FF", "mirror;loop;220:0,0,1,0,0;220:0,1,2,1,0;220:1,2,3,2,1;220:2,3,4,3,2;320:3,4,5,4,3;220:2,3,4,3,2;220:1,2,3,2,1;220:0,1,2,1,0"),
      A("Growing tree", "A Christmas tree grows, row by row", "10FF30", "mirror;loop;300:0,0,0,0,2;300:0,0,0,4,2;300:0,0,3,4,2;300:0,2,3,4,2;2500:1,2,3,4,2;400:0,0,0,0,0"),
      A("Rocket", "Takes off with every key", "FF7000", "mirror;press;160:0,0,0,1,2;160:0,0,1,1,2;160:0,1,1,2,1;160:1,1,2,2,1;160:1,2,2,1,1;160:2,2,1,1,0;160:2,1,1,0,0;160:1,1,0,0,0;160:1,0,0,0,0"),
      A("Skyline", "A city that scrolls past", "FFB040", "columns;loop;350:3,2,4,4,1,3,5,5,2,1,3,3,4,2,1,2;350:2,4,4,1,3,5,5,2,1,3,3,4,2,1,2,3;350:4,4,1,3,5,5,2,1,3,3,4,2,1,2,3,2;350:4,1,3,5,5,2,1,3,3,4,2,1,2,3,2,4;350:1,3,5,5,2,1,3,3,4,2,1,2,3,2,4,4;350:3,5,5,2,1,3,3,4,2,1,2,3,2,4,4,1;350:5,5,2,1,3,3,4,2,1,2,3,2,4,4,1,3;350:5,2,1,3,3,4,2,1,2,3,2,4,4,1,3,5;350:2,1,3,3,4,2,1,2,3,2,4,4,1,3,5,5;350:1,3,3,4,2,1,2,3,2,4,4,1,3,5,5,2;350:3,3,4,2,1,2,3,2,4,4,1,3,5,5,2,1;350:3,4,2,1,2,3,2,4,4,1,3,5,5,2,1,3;350:4,2,1,2,3,2,4,4,1,3,5,5,2,1,3,3;350:2,1,2,3,2,4,4,1,3,5,5,2,1,3,3,4;350:1,2,3,2,4,4,1,3,5,5,2,1,3,3,4,2;350:2,3,2,4,4,1,3,5,5,2,1,3,3,4,2,1"),
      A("Loading bar", "Every key fills it a little more", "00FFA0", "left;step;200:0,0,1,0,0;200:0,1,2,1,0;200:0,3,4,3,0;200:0,5,6,5,0;200:0,7,8,7,0;200:0,9,10,9,0;200:10,10,10,10,10"),
      P("Disco", "Every key flashes its own colour", "flash", null, 1, 1),
      P("Pink pop", "Short pink flashes, for osu!", "flash", "FF4090", 1, 1.75),
      P("Lightning", "Quick white flashes", "flash", "FFFFFF", 1, 3),
    };
    public LiveEffect Copy() { return new LiveEffect { Kind = Kind, Colors = Colors == null ? null : Colors.Select(c => (byte[])c.Clone()).ToArray(), Direction = Direction, Speed = Speed, Fade = Fade, Shape = (int[])Shape.Clone(), Canvas = Canvas, Play = Play, Smooth = Smooth, Quiet = Quiet, Frames = Frames.Select(f => f.Copy()).ToList(), Name = Name, About = About, Own = Own }; }
    /// <summary>Same look and behaviour, whatever it is called.</summary>
    public bool Looks(LiveEffect o) { return o != null && Kind == o.Kind && (Kind != "frames" || FrameText == o.FrameText) && (!On || (!HasSpeed || Speed == o.Speed) && Fade == o.Fade && ColorText == o.ColorText && (!HasDirection || Direction == o.Direction) && (Kind != "creature" || Shape.SequenceEqual(o.Shape))); }
    public override string ToString() { return !On ? "off" : (Name ?? "own mix") + " (" + Kind + ")"; }

    // ---------------------------------------------------------------- text form: name | effect | colours | speed | fade | direction | shape
    public string ColorText { get { return Colors == null ? "" : string.Join(",", Colors.Select(c => BitConverter.ToString(c).Replace("-", ""))); } }
    /// <summary>"FF0000,00FF00", with or without #. Null for no or invalid colours.</summary>
    public static byte[][] ParseColors(string v) { var p = (v ?? "").Split(',').Select(x => x.Trim().TrimStart('#')).Where(x => x != "").ToArray(); return p.Length == 0 || p.Length > 5 || p.Any(x => !Regex.IsMatch(x, "^[0-9a-fA-F]{6}$")) ? null : p.Select(Snap.Unhex).ToArray(); }
    /// <summary>"2,5,3,5,2": 1 to 9 heights from 0 to 5, not all zero. Null if it is something else.</summary>
    public static int[] ParseShape(string v) { var r = new List<int>(); foreach (var x in (v ?? "").Split(',')) { int i; if (!int.TryParse(x.Trim(), out i) || i < 0 || i > 5) return null; r.Add(i); } return r.Count > 9 || r.All(i => i == 0) ? null : r.ToArray(); }
    public const double Max = 3; static double Clamp(double d) { return double.IsNaN(d) ? 1 : Math.Max(.25, Math.Min(Max, d)); }
    static string Num(double d) { return d.ToString(CultureInfo.InvariantCulture); }
    string Line { get { return string.Join("|", Name ?? "", Kind, ColorText, Num(Speed), Num(Fade), Direction, string.Join(",", Shape)) + (Kind == "frames" ? "|" + FrameText : ""); } }
    public string Text { get { return Line; } } public static LiveEffect FromText(string l) { return Parse(l) ?? new LiveEffect(); }
    static LiveEffect Parse(string l) {
      var p = l.Split('|'); double sp, fa; if (p.Length != (p.Length > 1 && p[1] == "frames" ? 8 : 7) || !Kinds.Contains(p[1]) || !double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out sp) || !double.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out fa)) return null;
      var e = new LiveEffect { Name = p[0] == "" ? null : p[0], Kind = p[1], Colors = ParseColors(p[2]), Speed = Clamp(sp), Fade = Clamp(fa), Direction = Directions.Contains(p[5]) ? p[5] : "both", Shape = ParseShape(p[6]) ?? new LiveEffect().Shape }; return p.Length == 8 && !e.ReadFrames(p[7]) ? null : e;
    }
    static string InData(string name) { return Path.Combine(Store.Data, name); }
    static string[] Lines(string file) { if (Store.Data == null || !File.Exists(InData(file))) return new string[0]; for (int n = 0; ; n++) try { return File.ReadAllLines(InData(file)); } catch (IOException) when (n < 5) { System.Threading.Thread.Sleep(30); } }

    // ---------------------------------------------------------------- one effect per profile
    public const string ActiveFile = "live-effects.txt";
    public static LiveEffect[] LoadAll() {
      var r = Enumerable.Range(0, 4).Select(_ => new LiveEffect()).ToArray();
      foreach (var l in Lines(ActiveFile)) { var e = l.Length > 2 && l[0] >= '1' && l[0] <= '4' && l[1] == '=' ? Parse(l.Substring(2)) : null; if (e != null) r[l[0] - '1'] = e; } return r;
    }
    public static void SaveAll(LiveEffect[] all) { File.WriteAllLines(InData(ActiveFile), all.Select((e, i) => (i + 1) + "=" + e.Line)); }

    // ---------------------------------------------------------------- the user's own presets
    const string MineFile = "my-effects.txt"; public const int NameLength = 24;
    public static List<LiveEffect> Mine() { var r = Lines(MineFile).Select(Parse).Where(e => e != null && e.On && e.Name != null).ToList(); foreach (var e in r) { e.Own = true; e.About = e.Kind == "frames" ? "Your own animation" : "Your own preset"; } return r; }
    static void WriteMine(IEnumerable<LiveEffect> all) { File.WriteAllLines(InData(MineFile), all.Select(e => e.Line)); }
    /// <summary>A name for something of the user's own. The built-in presets can't be overwritten.</summary>
    public static string CleanName(string name) {
      name = new string((name ?? "").Where(c => !char.IsControl(c) && c != '|').ToArray()).Trim(); if (name == "") throw new ArgumentException("Give the preset a name."); if (name.Length > NameLength) throw new ArgumentException("A preset name can have at most " + NameLength + " characters.");
      if (Library.Any(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("\"" + name + "\" is a built-in preset. Choose another name."); return name;
    }
    public LiveEffect SaveAs(string name) {
      name = CleanName(name); if (!On) throw new ArgumentException("Choose an effect first.");
      var all = Mine().Where(e => !e.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList(); if (all.Count >= 50) throw new ArgumentException("There is room for 50 presets of your own. Delete one first."); var mine = Copy(); mine.Name = name; mine.About = "Your own preset"; mine.Own = true; all.Add(mine); WriteMine(all); return mine;
    }
    public static void Delete(string name) { WriteMine(Mine().Where(e => !e.Name.Equals(name, StringComparison.OrdinalIgnoreCase))); }
    public static LiveEffect Find(string name) { return Library.Concat(Mine()).FirstOrDefault(l => l.Name.Equals((name ?? "").Trim(), StringComparison.OrdinalIgnoreCase)); }

    /// <summary>The user has read the warning about flashing effects, in the app. An AI agent can't confirm it.</summary>
    public static bool FlashingAllowed { get { return Lines("flashing-allowed.txt").Length > 0; } }
    public static void AllowFlashing() { File.WriteAllText(InData("flashing-allowed.txt"), "The user confirmed the warning about flashing effects."); }

    // ---------------------------------------------------------------- the normal lighting
    // While an effect runs the keyboard is in a "follow" mode. What it showed before is kept in a file, so it comes back even after a crash.
    static string BaseFile { get { return InData("lights-before-effect.json"); } }
    public static void KeepBase(Snap lights) { if (!File.Exists(BaseFile)) lights.Save(BaseFile); }
    public static Snap Base() { try { return Store.Data != null && File.Exists(BaseFile) ? Snap.Load(BaseFile) : null; } catch (Exception) { return null; } }
    public static void DropBase() { try { File.Delete(BaseFile); } catch (IOException) { } }
    /// <summary>A reading taken while an effect runs should contain the user's own lighting, not the follow mode.</summary>
    public static void Hide(Snap s) { var b = Base(); if (b != null) foreach (var k in new[] { "led", "ledon" }) if (s.Has(k) && b.Has(k)) s[k] = (byte[])b[k].Clone(); }
    /// <summary>The mode setting this effect needs: 21 one colour, 22 columns or rows with style and colour choice.</summary>
    public byte[] Led() { var c = LedColor.ToLed(Color ?? new byte[] { 200, 200, 200 }); return Free ? new byte[] { 8, 1, 4, 8, (byte)(Quiet ? 0 : 255), (byte)(Quiet ? 0 : 255), (byte)(Quiet ? 0 : 255) } : WholeKeyboard ? new byte[] { 21, 1, 4, 0, c[0], c[1], c[2] } : new byte[] { 22, 1, 4, (byte)(Style << 4 | (Color == null ? 0 : 4)), c[0], c[1], c[2] }; }
  }

  /// <summary>
  /// Turns key presses into the values the keyboard draws. No keyboard access, so it can be tested on its own; the previews use it too.
  /// Except for the flashing effects, light may not turn around quickly: that limits it to three flashes a second (WCAG 2.3.1).
  /// </summary>
  public sealed class EffectPainter : IPainter {
    const int N = LightGrid.Columns; const double Top = LightGrid.Top, HoldUp = .55, HoldDown = .45;
    sealed class Press { public double Col, Age; public int Row; }
    /// <summary>One value that ramps up and down and has to hold before it turns around.</summary>
    sealed class Slow { public double V, Since = 9; public int Way; }
    readonly LiveEffect fx; readonly List<Press> live = new List<Press>(); readonly double[] bar = new double[N], reach = new double[5]; readonly Slow[] level = Enumerable.Range(0, N).Select(_ => new Slow()).ToArray(); double[] rgb = new double[3];
    double heat, glow, hue = .6, hueGoal = .6, x = 7, goal = 7, stretch, awake, step, turned = 9, clock; bool facing; int lightWay;
    /// <summary>16 values from 0 to 5 as the keyboard expects them, or one colour.</summary>
    public readonly byte[] Bands = new byte[N], Rgb = new byte[3];
    public EffectPainter(LiveEffect e) { fx = e; }
    static double Toward(double v, double to, double up, double down) { return to > v ? Math.Min(to, v + up) : Math.Max(to, v - down); }

    /// <summary>Advances by dt seconds. Returns false when everything has faded out.</summary>
    public bool Step(double dt, IEnumerable<int> pressed) {
      clock += dt;
      foreach (int k in pressed) {
        int c = LightGrid.Column(k), r = LightGrid.Row(k); if (fx.Flashing || !live.Any(p => p.Age < .15 && Math.Abs(p.Col - c) < 2)) live.Add(new Press { Col = c, Row = r }); if (live.Count > 10) live.RemoveAt(0);
        bar[c] = Top; reach[r] = 8; heat = Math.Min(1, heat + .045); glow = 1; goal = c; facing = c > x; stretch = r == 0 ? 1.4 : r == 1 ? .7 : r == 3 ? -.7 : r == 4 ? -1.4 : 0; awake = 5;
        hueGoal = hue + ((c / 15.0 - hue) % 1 + 1.5) % 1 - .5;
      }
      foreach (var p in live) p.Age += dt; live.RemoveAll(p => p.Age * fx.Fade > 2.2);
      for (int c = 0; c < N; c++) bar[c] = Math.Max(0, bar[c] - 4 * fx.Fade * dt); for (int r = 0; r < 5; r++) reach[r] = Math.Max(0, reach[r] - 6 * fx.Fade * dt);
      heat = Math.Max(0, heat - .11 * fx.Fade * dt * (.4 + heat)); glow = Math.Max(0, glow - .45 * Math.Min(1.5, fx.Fade) * dt); hue += Math.Max(-.15 * dt, Math.Min(.15 * dt, hueGoal - hue));
      if (fx.Kind == "frames") return Frames(dt, pressed); if (fx.Kind == "flash") return Flash(); if (fx.WholeKeyboard) return Colour(dt); if (fx.Style > 0) return Lines(dt); return fx.Kind == "creature" ? Creature(dt) : Waves(dt);
    }

    /// <summary>Moves the shown values towards the wanted ones; near = how many neighbours have to turn around together.</summary>
    void Follow(double[] want, double dt, double up, double down, int near) {
      for (int c = 0; c < want.Length; c++) {
        var l = level[c]; int dir = want[c] > l.V + .01 ? 1 : want[c] < l.V - .01 ? -1 : 0; l.Since += dt;
        if (dir != 0 && dir != l.Way) { bool wait = false; for (int n = Math.Max(0, c - near); n <= Math.Min(want.Length - 1, c + near); n++) if (level[n].Way == -dir && level[n].V > .5 && level[n].Since < (level[n].Way > 0 ? HoldUp : HoldDown)) wait = true; if (wait && l.Way != 0) dir = 0; else { l.Way = dir; l.Since = 0; } }
        if (dir != 0) l.V = Toward(l.V, want[c], up * dt, down * dt); if (l.V < .02 && dir <= 0) l.Way = 0;
      }
    }
    bool Heights(double[] want, double dt) { Follow(want, dt, Top / .22, Top / .5, 3); bool any = false; for (int c = 0; c < N; c++) { Bands[c] = (byte)Math.Max(0, Math.Min(Top, Math.Round(level[c].V))); any |= Bands[c] > 0; } return any; }
    bool Waves(double dt) {
      var want = new double[N];
      for (int c = 0; c < N; c++) {
        if (fx.Kind == "bars") { want[c] = Math.Max(bar[c], .55 * Math.Max(c > 0 ? bar[c - 1] : 0, c < N - 1 ? bar[c + 1] : 0)); continue; }
        foreach (var p in live) {
          double d = Math.Abs(c - p.Col), t = p.Age, a;
          if (fx.Kind == "splash") { if (fx.Direction == "left" && c > p.Col + .5 || fx.Direction == "right" && c < p.Col - .5) continue; a = Top * 1.1 * Math.Exp(-1.1 * fx.Fade * t) * Math.Max(0, 1 - Math.Abs(d - t * 8 * fx.Speed) / 2.6); }
          else a = Top * Math.Exp(-1.1 * fx.Fade * t) * (.4 + .6 * Math.Abs(Math.Cos(Math.PI * fx.Speed * t))) * (d < .5 ? 1 : d < 1.5 ? .6 : 0);
          want[c] = Math.Max(want[c], a);
        }
      }
      return Heights(want, dt) || live.Count > 0 && fx.Kind != "bars";
    }
    /// <summary>Rows that grow from the middle or the left. Row r uses values 2r+2 and 2r+3, which the keyboard adds up.</summary>
    bool Lines(double dt) {
      double full = fx.Style == 1 ? 8 : 10; var want = reach.Select(v => v / 8 * full).ToArray(); Follow(want, dt, full / .3 * Math.Max(.5, fx.Speed), full / .6, 4); bool any = false; Array.Clear(Bands, 0, N);
      for (int r = 0; r < 5; r++) { int v = (int)Math.Round(Math.Max(0, Math.Min(full, level[r].V))); Bands[2 * r + 2] = (byte)((v + 1) / 2); Bands[2 * r + 3] = (byte)(v / 2); any |= v > 0; } return any;
    }
    /// <summary>
    /// A silhouette, because columns only fill from the bottom: it walks to the column of the last key, stretches for keys in the upper rows
    /// and ducks for the lower ones. After five quiet seconds it goes to sleep.
    /// </summary>
    bool Creature(double dt) {
      int n = fx.Shape.Length; const int W = 15; awake = Math.Max(0, awake - dt); double go = 6 * fx.Speed * dt, gap = goal - x;
      // With a fixed direction it marches on, leaves at the edge and comes back in on the other side.
      if (fx.Direction == "right" && gap < -.05) gap = W + n - x + goal; else if (fx.Direction == "left" && gap > .05) gap = goal - x - W - n;
      bool moving = Math.Abs(gap) > .05; x += Math.Max(-go, Math.Min(go, gap)); if (x > W + n / 2.0) x -= W + n; else if (x < -n / 2.0 - 1) x += W + n; step = moving ? (step + dt * .8) % 1 : 0; if (!moving) stretch = Toward(stretch, 0, dt * .8, dt * .8);
      var want = new double[N];
      if (awake > 0) for (int c = 0; c < N; c++) {
        double at = c - x + (n - 1) / 2.0; int i = (int)Math.Round(at); if (i < 0 || i >= n) continue; int k = facing ? i : n - 1 - i; if (fx.Shape[k] == 0) continue;
        want[c] = Math.Max(1, Math.Min(Top, fx.Shape[k] + stretch + (moving && k % 2 == (step < .5 ? 0 : 1) ? -.6 : 0)));
      }
      return Heights(want, dt) || awake > 0;
    }
    int frame = -1; double left = -1; bool again; readonly bool drawnRight = true;
    /// <summary>Shows one frame, without moving.</summary>
    public void Show(int i) { frame = i; left = fx.Frames[i].Ms / 1000.0; if (fx.Free) fx.Frames[i].Rgb.CopyTo(Free, 0); else LiveEffect.Send(fx.Frames[i].V, fx.Canvas).CopyTo(Bands, 0); }
    /// <summary>free canvas: the screen colours shown now, in reading order.</summary>
    public readonly byte[] Free = new byte[3 * LightGrid.Lights];
    void Dark() { Array.Clear(Bands, 0, N); Array.Clear(Free, 0, Free.Length); }
    /// <summary>Fades towards the next frame, in light and not in screen values, so it looks even.</summary>
    void Blend(byte[] next) { double part = 1 - Math.Max(0, left) / (fx.Frames[frame].Ms / 1000.0); var now = fx.Frames[frame].Rgb; for (int i = 0; i < Free.Length; i++) Free[i] = (byte)Math.Round(now[i] + (next[i] - now[i]) * part); }
    double typed, since = 9; int hereCol, hereRow, nextCol, nextRow; int[] box;
    /// <summary>Columns and rows the drawing uses in any frame: left, right, top, bottom.</summary>
    int[] Box() { if (box != null) return box; box = new[] { 15, 0, 4, 0 }; foreach (var q in fx.Frames) for (int r = 0; r < LightGrid.Rows; r++) for (int c = 0; c < N; c++) { int l = LightGrid.Light(c, r); if (l < 0 || q.Rgb[3 * l] + q.Rgb[3 * l + 1] + q.Rgb[3 * l + 2] == 0) continue; box[0] = Math.Min(box[0], c); box[1] = Math.Max(box[1], c); box[2] = Math.Min(box[2], r); box[3] = Math.Max(box[3], r); } return box; }
    /// <summary>Moves what is shown so that its middle lies on this key.</summary>
    void Place(int column, int row) {
      var b = Box(); int dx = column - (b[0] + b[1]) / 2, dy = row - (b[2] + b[3]) / 2; var o = (byte[])Free.Clone(); Array.Clear(Free, 0, Free.Length);
      for (int r = 0; r < LightGrid.Rows; r++) for (int c = 0; c < N; c++) { int l = LightGrid.Light(c, r), fc = c - dx, fr = r - dy; if (l < 0 || fc < 0 || fc >= N || fr < 0 || fr >= LightGrid.Rows) continue; int k = LightGrid.Light(fc, fr); if (k < 0) k = Near(fc, fr); if (k >= 0) Array.Copy(o, 3 * k, Free, 3 * l, 3); }
    }
    bool Frames(double dt, IEnumerable<int> pressed) {
      var f = fx.Frames; int n = f.Count; if (n == 0) return false; bool hit = pressed.Any(); typed = hit ? 1.5 : typed - dt; since += dt; left -= dt * (fx.Play == "step" ? 1 : fx.Speed); awake = Math.Max(0, awake - dt);
      if (fx.Play == "typing" && typed <= 0) { frame = -1; left = 0; Dark(); return false; }
      if (fx.Play == "here") {
        if (hit) { int k = pressed.Last(); nextCol = LightGrid.Column(k); nextRow = LightGrid.Row(k); again = true; }
        if (again && since >= LiveEffect.Again) { again = false; since = 0; hereCol = nextCol; hereRow = nextRow; Show(0); } else if (frame < 0) return again; else if (left <= 0) { if (frame + 1 < n) Show(frame + 1); else { frame = -1; Dark(); return again; } }
        f[frame].Rgb.CopyTo(Free, 0); if (fx.Smooth) Blend(frame + 1 < n ? f[frame + 1].Rgb : new byte[Free.Length]); Place(hereCol, hereRow); return true;
      }
      if (fx.Play == "loop" || fx.Play == "typing") { if (frame < 0) Show(0); while (left <= 0) { double over = left; Show((frame + 1) % n); left += over; } if (fx.Free && fx.Smooth) Blend(f[(frame + 1) % n].Rgb); return true; }
      if (fx.Play == "step") { if (hit) again = true; if (again && left <= 0) { again = false; awake = 5; Show((frame + 1) % n); left = .1; } if (awake <= 0) { frame = -1; left = 0; Dark(); return false; } return true; }
      if (fx.Play == "press") {
        if (hit) again = true; if (frame < 0) { if (!again || left > -.1) return again; again = false; Show(0); return true; }
        if (left <= 0) { if (frame + 1 < n) Show(frame + 1); else if (again) { again = false; Show(0); } else { frame = -1; left = 0; Dark(); return false; } } if (fx.Free && fx.Smooth) Blend(frame + 1 < n ? f[frame + 1].Rgb : new byte[Free.Length]); return true;
      }
      // walk: the drawing moves to the key; its frames play while it moves
      int a = 15, b = 0; foreach (var q in f) for (int c = 0; c < N; c++) if (fx.Free ? Any(q, c) : q.V[c] > 0) { a = Math.Min(a, c); b = Math.Max(b, c); } if (a > b) return false; int w = b - a + 1; double go = 6 * fx.Speed * dt, gap = goal - x; bool moving = Math.Abs(gap) > .05; if (hit && Math.Abs(gap) > .5) right = gap > 0; x += Math.Max(-go, Math.Min(go, gap));
      if (!moving) { frame = 0; left = f[0].Ms / 1000.0; } else if (left <= 0) { frame = (frame + 1) % n; left = f[frame].Ms / 1000.0; } int first = (int)Math.Round(x - (w - 1) / 2.0); Dark();
      if (awake <= 0) return false; for (int c = 0; c < N; c++) { int k = c - first; if (k < 0 || k >= w) continue; if (fx.Free) { int from = a + (right == drawnRight ? k : w - 1 - k); for (int r = 0; r < LightGrid.Rows; r++) { int l = LightGrid.Light(c, r), o = LightGrid.Light(from, r); if (l < 0) continue; if (o < 0) o = Near(from, r); if (o >= 0) Array.Copy(f[Math.Max(0, frame)].Rgb, 3 * o, Free, 3 * l, 3); } } else Bands[c] = (byte)f[Math.Max(0, frame)].V[a + (right == drawnRight ? k : w - 1 - k)]; } return true;
    }
    bool right = true;
    static bool Any(LiveEffect.Frame q, int c) { for (int r = 0; r < LightGrid.Rows; r++) { int l = LightGrid.Light(c, r); if (l >= 0 && q.Rgb[3 * l] + q.Rgb[3 * l + 1] + q.Rgb[3 * l + 2] > 0) return true; } return false; }
    /// <summary>Not every column has a key in every row, for example around the space bar. Then the neighbour decides.</summary>
    static int Near(int c, int r) { int l = LightGrid.Light(Math.Max(0, c - 1), r); return l >= 0 ? l : LightGrid.Light(Math.Min(N - 1, c + 1), r); }
    bool Flash() {
      var p = live.LastOrDefault(); double a = p == null ? 0 : Math.Exp(-3.2 * fx.Fade * p.Age); if (a < .03) a = 0; double at = p == null ? 0 : p.Col / 15; var c = fx.Colors != null ? Between(fx.Colors, at) : Hue(at); for (int i = 0; i < 3; i++) Rgb[i] = (byte)(255 * a * c[i]); return a > 0;
    }
    static double Light(double[] c) { return .2126 * Math.Pow(c[0] / 255, 2.2) + .7152 * Math.Pow(c[1] / 255, 2.2) + .0722 * Math.Pow(c[2] / 255, 2.2); }
    bool Colour(double dt) {
      double[] want;
      if (fx.Kind == "glow") { double a = Math.Min(1, glow * 1.4) * .8, at = ((hue % 1) + 1) % 1; want = (fx.Colors != null ? Between(fx.Colors, at < .5 ? at * 2 : 2 - at * 2) : Hue(at)).Select(v => 255 * a * v).ToArray(); }
      else {
        // heat: dark - blue - purple - red - orange - warm white
        double[][] g = { new[] { 0, 0, 0.0 }, new[] { 0, .05, .45 }, new[] { .45, 0, .6 }, new[] { .9, 0, .08 }, new[] { 1, .35, 0 }, new[] { 1, .75, .35 } }; double h = heat * (g.Length - 1); int j = Math.Min(g.Length - 2, (int)h); double f = h - j;
        want = fx.Colors != null ? Between(fx.Colors, heat).Select(v => 255 * v * Math.Min(1, heat * 1.6)).ToArray() : Enumerable.Range(0, 3).Select(i => 255 * (g[j][i] * (1 - f) + g[j + 1][i] * f)).ToArray();
      }
      var next = Enumerable.Range(0, 3).Select(i => Toward(rgb[i], want[i], 255 / .9 * dt, 255 / 1.4 * dt)).ToArray(); double change = Light(next) - Light(rgb); int dir = change > .0005 ? 1 : change < -.0005 ? -1 : 0; turned += dt;
      if (dir != 0 && dir != lightWay) { if (lightWay != 0 && turned < (lightWay > 0 ? HoldUp : HoldDown)) next = rgb; else { lightWay = dir; turned = 0; } }
      rgb = next; for (int i = 0; i < 3; i++) Rgb[i] = (byte)Math.Round(rgb[i]); return Rgb.Any(v => v > 1);
    }
    /// <summary>Colour of the light at this place of the grid, by the keyboard's own rules. Null = dark.</summary>
    public byte[] Pixel(int column, int row) {
      if (fx.Free) { int l = LightGrid.Light(column, row); return l < 0 || Free[3 * l] + Free[3 * l + 1] + Free[3 * l + 2] < 12 ? null : new[] { Free[3 * l], Free[3 * l + 1], Free[3 * l + 2] }; }
      if (fx.WholeKeyboard) return Rgb[0] + Rgb[1] + Rgb[2] < 6 ? null : Rgb; if (!LightGrid.Lit(Bands, fx.Style, column, row)) return null; return fx.Color ?? LedColor.ToScreen(LightGrid.Rainbow(fx.Style == 1 ? (column >= 8 ? column - 8 : 7 - column) : column, clock));
    }
    /// <summary>Mixes a list of colours: 0 is the first, 1 the last.</summary>
    static double[] Between(byte[][] c, double at) { if (c.Length == 1) return c[0].Select(v => v / 255.0).ToArray(); double p = Math.Max(0, Math.Min(1, at)) * (c.Length - 1); int i = Math.Min(c.Length - 2, (int)p); double f = p - i; return Enumerable.Range(0, 3).Select(k => (c[i][k] * (1 - f) + c[i + 1][k] * f) / 255).ToArray(); }
    static double[] Hue(double h) { h = h * 6 % 6; double q = 1 - Math.Abs(h % 2 - 1); return h < 1 ? new[] { 1, q, 0 } : h < 2 ? new[] { q, 1, 0 } : h < 3 ? new[] { 0, 1, q } : h < 4 ? new[] { 0, q, 1.0 } : h < 5 ? new[] { q, 0, 1.0 } : new[] { 1, 0, q }; }
  }
}
