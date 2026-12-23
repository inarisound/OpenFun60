using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenFun60 {
  /// <summary>One picture that doesn't move: a frame, or a full-colour drawing.</summary>
  sealed class StillPainter : IPainter {
    readonly Func<int, int, byte[]> pixel; public StillPainter(Func<int, int, byte[]> p) { pixel = p; } public bool Step(double dt, IEnumerable<int> pressed) { return true; } public byte[] Pixel(int column, int row) { return pixel(column, row); }
    public static StillPainter Of(Drawing d) { return new StillPainter((c, r) => { int l = LightGrid.Light(c, r); if (l < 0) return null; var x = new[] { d.Rgb[3 * l], d.Rgb[3 * l + 1], d.Rgb[3 * l + 2] }; return x[0] + x[1] + x[2] < 24 ? null : x; }); }
    public static StillPainter Of(LiveEffect e, int frame) { var p = new EffectPainter(e); p.Show(frame); return new StillPainter(p.Pixel); }
  }

  /// <summary>
  /// The studio: drawing animations and pictures directly on the big keyboard, key by key and in any colour (see FreeLight). On keyboards
  /// where that isn't possible, animations are limited to the shapes in LightGrid, so what is drawn is always what the keys show.
  /// </summary>
  public sealed partial class MainWindow {
    // what is open: list, new, built (a built-in effect), live (an effect of the app), anim or draw
    string fxView = "list", studioOwn = ""; bool Studio { get { return Page == "FX" && (fxView == "anim" || fxView == "draw"); } }
    LiveEffect an; int anAt; bool anPlaying, anOnion = true, picking, dirty; bool? rubbing; LiveEffect.Frame anCopied; Drawing dr; Color drColor = Color.FromRgb(0xFF, 0x20, 0x60);
    readonly List<object> undo = new List<object>(), redo = new List<object>();
    object State { get { return fxView == "anim" ? (object)Tuple.Create(an.Copy(), anAt) : dr.Copy(); } set { var a = value as Tuple<LiveEffect, int>; if (a != null) { an = a.Item1; anAt = a.Item2; } else dr = (Drawing)value; } }
    /// <summary>Call before a change, so it can be undone.</summary>
    void Mark() { undo.Add(State); if (undo.Count > 200) undo.RemoveAt(0); redo.Clear(); Dirty(); }
    void Travel(List<object> from, List<object> to) { if (from.Count == 0) return; to.Add(State); State = from[from.Count - 1]; from.RemoveAt(from.Count - 1); if (anPlaying) Play(true); Build(); }
    void Do(Action change) { Mark(); change(); if (anPlaying) Play(true); Build(); }

    bool FreeFits { get { return s.Kb != null && FreeLight.Fits(s.Kb.Id, s.Kb.Firmware); } }
    /// <summary>Asks once before the unofficial way of lighting single keys is used on the keyboard.</summary>
    bool FreeOk(LiveEffect e) {
      if (!e.Free || FreeLight.Allowed) return true;
      if (!FreeFits) { MessageBox.Show(this, "This animation needs firmware v306 of the FUN60 Ultra. On other versions it could change something else in the keyboard, so it stays off.", "Not possible on this keyboard", MessageBoxButton.OK, MessageBoxImage.Information); return false; }
      if (MessageBox.Show(this, "MonsGeek offers no official way to animate single keys. OpenFun60 uses an unofficial one: it writes the colours straight into the working memory that the effect \"Light on press\" draws from.\n\nIt was tested in a simulator running your keyboard's firmware (v306). Only the light's own memory changed and nothing was saved. Choosing another light, or turning the keyboard off, clears it.\n\nStill, MonsGeek didn't plan for this, so it's at your own risk. Allow it?", "Animations with single keys", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return false;
      FreeLight.Allow(); return true;
    }
    void OpenAnimation(LiveEffect e, string own, string from = null) { an = FreeFits ? e.ToFree() : e.Copy(); an.Name = null; if (an.Free) { var c = an.Frames.Select(f => MostUsed(f.Rgb)).FirstOrDefault(x => x != null); if (c != null) drColor = c.Value; } anAt = 0; anPlaying = false; Open("anim", own, from); }
    void OpenDrawing(Drawing d, string own, string from = null) { dr = d.Copy(); Open("draw", own, from); }
    void Open(string view, string own, string from = null) { fxView = view; studioOwn = own ?? ""; studioFrom = from ?? ""; fxNote = null; undo.Clear(); redo.Clear(); dirty = picking = false; Build(); }
    void Back() { BuiltIn.Keep(); fxView = "list"; studioOwn = studioFrom = ""; fxNote = null; dirty = anPlaying = false; fxPaint = null; Build(); }
    void Play(bool on) { anPlaying = on; if (on) { if (!FlashingOk(an)) { anPlaying = false; return; } Preview(an); FxWatch(); } }

    // ---------------------------------------------------------------- painting on the keyboard
    /// <summary>The colours being painted: the picture, or the current frame. Null while drawing limited shapes.</summary>
    byte[] Canvas { get { return fxView == "draw" ? dr.Rgb : an.Free ? an.Frames[anAt].Rgb : null; } }
    static IEnumerable<Color> Used(byte[] rgb) { return Enumerable.Range(0, LightGrid.Lights).Select(i => Color.FromRgb(rgb[3 * i], rgb[3 * i + 1], rgb[3 * i + 2])).Where(c => c.R + c.G + c.B > 0).GroupBy(c => c).OrderByDescending(g => g.Count()).Select(g => g.Key); }
    static Color? MostUsed(byte[] rgb) { foreach (var c in Used(rgb)) return c; return null; }
    /// <summary>Which value of a frame a key belongs to, and how high it must be to light the key. Null = can't be lit here.</summary>
    int[] Spot(int column, int row) { if (LightGrid.Light(column, row) < 0) return null; int need = an.Canvas == "columns" ? 5 - row : an.Canvas == "mirror" ? (column >= 8 ? column - 7 : 8 - column) : column + 1; return need > LiveEffect.Most(an.Canvas) ? null : new[] { an.Canvas == "columns" ? column : row, need }; }
    /// <summary>
    /// One key, and only that key: a click lights it, another click turns it off. Clicking a key that has another colour gives it the chosen one.
    /// Dragging does to the other keys what the first one got. The right button always turns off.
    /// </summary>
    void StudioPaint(int key, bool erase) {
      int c = LightGrid.Column(key), r = LightGrid.Row(key), l = LightGrid.Light(c, r); if (l < 0) return; if (fxView == "anim" && anPlaying) { anPlaying = false; rubbing = null; Build(); } var rgb = Canvas;
      if (rgb == null) { var p = Spot(c, r); if (p == null) return; var v = an.Frames[anAt].V; if (rubbing == null) rubbing = erase || v[p[0]] >= p[1]; v[p[0]] = rubbing.Value ? Math.Min(v[p[0]], p[1] - 1) : Math.Max(v[p[0]], p[1]); return; }
      var now = Color.FromRgb(rgb[3 * l], rgb[3 * l + 1], rgb[3 * l + 2]);
      if (picking) { if (now.R + now.G + now.B > 0) drColor = now; picking = false; if (undo.Count > 0) undo.RemoveAt(undo.Count - 1); Build(); return; }
      if (rubbing == null) rubbing = erase || now == drColor; (rubbing.Value ? new byte[3] : new[] { drColor.R, drColor.G, drColor.B }).CopyTo(rgb, 3 * l);
    }
    void StrokeBegins() { rubbing = null; Mark(); }
    void StudioLook(int key, int row, KeyVis v) {
      int c = LightGrid.Column(key); var off = Color.FromRgb(0x24, 0x28, 0x30); byte[] p;
      if (fxView == "draw") p = StillPainter.Of(dr).Pixel(c, row);
      else if (anPlaying) p = fxPaint == null ? null : fxPaint.Pixel(c, row);
      else {
        p = StillPainter.Of(an, anAt).Pixel(c, row);
        if (!an.Free && Spot(c, row) == null) off = Color.FromRgb(0x18, 0x1A, 0x1F); else if (p == null && anOnion && an.Frames.Count > 1 && StillPainter.Of(an, (anAt + an.Frames.Count - 1) % an.Frames.Count).Pixel(c, row) != null) off = Color.FromRgb(0x3C, 0x46, 0x66);
      }
      v.Fill = FxThumb.Glow(off, p);
    }
    void StudioKeys(object o, KeyEventArgs e) {
      if (!Studio || System.Windows.Input.Keyboard.FocusedElement is TextBox) return; bool ctrl = System.Windows.Input.Keyboard.Modifiers == ModifierKeys.Control;
      if (ctrl && e.Key == Key.Z) { e.Handled = true; Travel(undo, redo); } else if (ctrl && e.Key == Key.Y) { e.Handled = true; Travel(redo, undo); }
      else if (fxView == "anim" && System.Windows.Input.Keyboard.Modifiers == ModifierKeys.None && (e.Key == Key.OemComma || e.Key == Key.OemPeriod)) { e.Handled = true; anPlaying = false; anAt = (anAt + (e.Key == Key.OemComma ? an.Frames.Count - 1 : 1)) % an.Frames.Count; Build(); }
    }

    // ---------------------------------------------------------------- toolbar and timeline, above the scrolling part
    static Button Tool(string t, string tip, Action a, bool enabled = true) { var b = Btn(t, a); b.Padding = new Thickness(11, 5, 11, 6); b.Margin = new Thickness(0, 0, 5, 5); b.ToolTip = tip; b.IsEnabled = enabled; b.Focusable = false; return b; }
    FrameworkElement StudioBar() {
      var bar = new WrapPanel(); Action<string, bool, string, Action> mode = (t, on, tip, a) => { var r = Radio(t, "tool", on, a); r.ToolTip = tip; r.Padding = new Thickness(11, 5, 11, 6); r.Margin = new Thickness(0, 0, 5, 5); r.Focusable = false; bar.Children.Add(r); };
      mode("Draw", !picking, "Click a key to light it, click it again to turn it off. Drag to do several.", () => { picking = false; }); if (Canvas != null) mode("Pick colour", picking, "Click a key to take its colour", () => { picking = true; });
      bar.Children.Add(M(Tool("Undo", "Ctrl+Z", () => Travel(undo, redo), undo.Count > 0), 12, 0, 5, 5)); bar.Children.Add(Tool("Redo", "Ctrl+Y", () => Travel(redo, undo), redo.Count > 0));
      if (Canvas != null) {
        string what = fxView == "draw" ? "the picture" : "this frame"; bar.Children.Add(M(Tool("Clear", "Turn off every key in " + what, () => Do(() => Array.Clear(Canvas, 0, Canvas.Length))), 12, 0, 5, 5)); bar.Children.Add(Tool("Fill", "Give every key the colour", () => Do(() => { for (int i = 0; i < Canvas.Length; i += 3) { Canvas[i] = drColor.R; Canvas[i + 1] = drColor.G; Canvas[i + 2] = drColor.B; } })));
        foreach (var m in new[] { Tuple.Create("←", -1, 0, "Move left"), Tuple.Create("→", 1, 0, "Move right"), Tuple.Create("↑", 0, -1, "Move up"), Tuple.Create("↓", 0, 1, "Move down") }) { var q = m; bar.Children.Add(Tool(q.Item1, q.Item4, () => Do(() => Shift(Canvas, (c, r) => new[] { c - q.Item2, r - q.Item3 })))); } bar.Children.Add(Tool("Flip", "Mirror left and right", () => Do(() => Shift(Canvas, (c, r) => new[] { 15 - c, r })))); if (fxView == "draw") return V(EditorHead(), Trigger(), bar);
      }
      var f = an.Frames[anAt]; bool col = an.Canvas == "columns"; int most = LiveEffect.Most(an.Canvas); Action<Func<int[], int[]>> all = g => Do(() => f.V = g(f.V)); Func<int[], int, int[]> slide = (v, n) => v.Select((x, i) => i - n >= 0 && i - n < v.Length ? v[i - n] : 0).ToArray(), grow = (v, n) => v.Select(x => x == 0 && n > 0 && !col ? 0 : Math.Max(0, Math.Min(most, x + n))).ToArray();
      if (!an.Free) bar.Children.Add(M(Tool("Clear", "Turn off this frame", () => all(v => new int[v.Length])), 12, 0, 5, 5));
      if (an.Free) { } else if (col) { bar.Children.Add(Tool("←", "Move left", () => all(v => slide(v, -1)))); bar.Children.Add(Tool("→", "Move right", () => all(v => slide(v, 1)))); bar.Children.Add(Tool("↑", "One key higher", () => all(v => v.Select(x => x == 0 ? 0 : Math.Min(5, x + 1)).ToArray()))); bar.Children.Add(Tool("↓", "One key lower", () => all(v => grow(v, -1)))); bar.Children.Add(Tool("Flip", "Mirror left and right", () => all(v => v.Reverse().ToArray()))); }
      else { bar.Children.Add(Tool("↑", "Move up", () => all(v => slide(v, -1)))); bar.Children.Add(Tool("↓", "Move down", () => all(v => slide(v, 1)))); bar.Children.Add(Tool("Wider", "One key longer in every row", () => all(v => grow(v, 1)))); bar.Children.Add(Tool("Narrower", "One key shorter in every row", () => all(v => grow(v, -1)))); bar.Children.Add(Tool("Flip", "Turn upside down", () => all(v => v.Reverse().ToArray()))); }
      var onion = new CheckBox { Content = T("Show previous frame"), IsChecked = anOnion, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 5), Focusable = false, ToolTip = "The frame before this one shows through in blue" }; onion.Click += (o, a) => { anOnion = onion.IsChecked == true; kv.InvalidateVisual(); }; bar.Children.Add(onion);

      var strip = H(); for (int i = 0; i < an.Frames.Count; i++) {
        int k = i; var x = an.Frames[i]; var label = T((i + 1) + "  ·  " + x.Ms + " ms", 11, i != anAt); label.HorizontalAlignment = HorizontalAlignment.Center;
        var b = new Border { Width = 118, Padding = new Thickness(5, 5, 5, 3), Margin = new Thickness(0, 0, 6, 0), CornerRadius = new CornerRadius(6), Background = R("Panel"), BorderThickness = new Thickness(2), BorderBrush = i == anAt ? R("Accent") : Brushes.Transparent, Cursor = Cursors.Hand, Child = V(new FxThumb(StillPainter.Of(an, i)) { Height = 36 }, label) };
        System.Windows.Automation.AutomationProperties.SetName(b, "Frame " + (i + 1)); b.MouseLeftButtonDown += (o, a) => { anPlaying = false; anAt = k; Build(); }; strip.Children.Add(b); if (i == anAt) b.Loaded += (o, a) => b.BringIntoView();
      }
      var scroll = new ScrollViewer { Content = strip, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
      bool room = an.Frames.Count < LiveEffect.MaxFrames; var tools = new WrapPanel { Margin = new Thickness(0, 0, 0, 1) }; var play = Tool(anPlaying ? "Stop" : "Play", an.Play == "loop" ? "Play the animation" : "Play it with somebody typing", () => { Play(!anPlaying); Build(); }); if (!anPlaying) { play.Background = R("Accent"); play.Foreground = R("Bg"); } tools.Children.Add(play); tools.Children.Add(M(Trigger(), 5, 0, 7, 5));
      tools.Children.Add(M(Tool("New frame", "Add an empty frame after this one", () => Do(() => { an.Frames.Insert(anAt + 1, new LiveEffect.Frame { Ms = f.Ms, V = f.V == null ? null : new int[f.V.Length], Rgb = f.Rgb == null ? null : new byte[f.Rgb.Length] }); anAt++; }), room), 0, 0, 5, 5)); tools.Children.Add(Tool("Duplicate", "Copy this frame and change the copy", () => Do(() => { an.Frames.Insert(anAt + 1, f.Copy()); anAt++; }), room));
      tools.Children.Add(Tool("Delete", "Remove this frame", () => Do(() => { an.Frames.RemoveAt(anAt); anAt = Math.Min(anAt, an.Frames.Count - 1); }), an.Frames.Count > 1)); tools.Children.Add(Tool("Earlier", "Move this frame one place forward", () => Do(() => { an.Frames.RemoveAt(anAt); an.Frames.Insert(--anAt, f); }), anAt > 0)); tools.Children.Add(Tool("Later", "Move this frame one place back", () => Do(() => { an.Frames.RemoveAt(anAt); an.Frames.Insert(++anAt, f); }), anAt < an.Frames.Count - 1));
      tools.Children.Add(Tool("Copy", "Copy what is drawn", () => { anCopied = f.Copy(); Build(); })); tools.Children.Add(Tool("Paste", "Replace this frame with the copied one", () => Do(() => { f.V = anCopied.V; f.Rgb = anCopied.Rgb; anCopied = f.Copy(); }), anCopied != null && (an.Free ? anCopied.Rgb != null : anCopied.V != null && anCopied.V.Length == f.V.Length)));
      tools.Children.Add(Tool("Blend", "Add a frame halfway between this one and the next", () => Do(() => { var n = an.Frames[(anAt + 1) % an.Frames.Count]; an.Frames.Insert(anAt + 1, new LiveEffect.Frame { Ms = f.Ms, V = f.V == null ? null : f.V.Select((x, i) => (int)Math.Round((x + n.V[i]) / 2.0)).ToArray(), Rgb = f.Rgb == null ? null : f.Rgb.Select((x, i) => (byte)((x + n.Rgb[i]) / 2)).ToArray() }); anAt++; }), room && an.Frames.Count > 1)); tools.Children.Add(Tool("Play back too", "Add all frames again in reverse, so it runs back and forth", () => Do(() => { for (int i = an.Frames.Count - 2; i > 0; i--) an.Frames.Add(an.Frames[i].Copy()); }), an.Frames.Count > 2 && an.Frames.Count * 2 - 2 <= LiveEffect.MaxFrames));
      return V(EditorHead(), tools, bar, scroll);
    }
    /// <summary>Moves a drawing on the grid. Wide keys cover several places of it, so a place without a key takes the nearest one in its row.</summary>
    static void Shift(byte[] rgb, Func<int, int, int[]> from) { var o = (byte[])rgb.Clone(); for (int r = 0; r < 5; r++) for (int c = 0; c < 16; c++) { int l = LightGrid.Light(c, r); if (l < 0) continue; var p = from(c, r); int k = -1; if (p[0] >= 0 && p[0] <= 15 && p[1] >= 0 && p[1] <= 4) for (int d = 0; d < 4 && k < 0; d++) { if (p[0] - d >= 0) k = LightGrid.Light(p[0] - d, p[1]); if (k < 0 && p[0] + d <= 15) k = LightGrid.Light(p[0] + d, p[1]); } for (int i = 0; i < 3; i++) rgb[3 * l + i] = k < 0 ? (byte)0 : o[3 * k + i]; } }

    // ---------------------------------------------------------------- settings below
    static readonly Dictionary<string, string> Limits = new Dictionary<string, string> { { "columns", "Every column stands on the bottom row." }, { "mirror", "Every row grows from the middle to both sides." }, { "left", "Every row starts on the left, up to ten keys long." } };
    FrameworkElement AnimationPage() {
      var f = an.Frames[anAt]; Action again = () => { if (anPlaying) Play(true); }; bool started = false; Action once = () => { if (!started) { Mark(); started = true; } };
      double total = an.Frames.Sum(x => x.Ms) / 1000.0 / an.Speed; var time = V(Head("Timing"), Slide("This frame", LiveEffect.MinMs, 1500, 20, Math.Min(1500, f.Ms), v => v.ToString("0") + " ms", v => { once(); f.Ms = (int)v; again(); fxHost.Child = StudioBar(); }), M(Btn("Same time for all frames", () => Do(() => { foreach (var x in an.Frames) x.Ms = f.Ms; })), 0, 0, 0, 12));
      if (an.Play != "step") time.Children.Add(Slide("Speed of everything", .25, LiveEffect.Max, .25, an.Speed, v => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "x", v => { once(); an.Speed = v; again(); }));
      time.Children.Add(T(an.Frames.Count + (an.Frames.Count == 1 ? " frame, " : " frames, ") + total.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " seconds." + (an.Play == "walk" ? " The first frame is standing still. Draw it looking to the right." : ""), 12, true));
      if (an.Flashing) { var warn = M(T("⚠ This flashes more than three times a second, which can trigger seizures. Use longer frames or smaller changes to avoid that.", 12), 0, 8, 0, 0); warn.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x5C)); time.Children.Add(warn); }
      StackPanel colours;
      if (an.Free) { colours = PaintBox(); colours.Children.Add(M(Check("Fade from one frame to the next", an.Smooth, b => Do(() => an.Smooth = b)), 0, 10, 0, 6)); colours.Children.Add(Check("Pressed keys light up in white", !an.Quiet, b => Do(() => an.Quiet = !b))); }
      else { colours = V(Head("Colour"), Check("Rainbow (keeps moving by itself)", an.Colors == null, b => Do(() => an.Colors = b ? null : LiveEffect.ParseColors("20FF40")))); if (an.Colors != null) colours.Children.Add(ColorPicker(Color.FromRgb(an.Color[0], an.Color[1], an.Color[2]), c => { once(); an.Colors = new[] { new[] { c.R, c.G, c.B } }; again(); kv.InvalidateVisual(); })); colours.Children.Add(T("On this keyboard, animations have one colour or rainbow.", 12, true)); }
      time.Children.Add(M(T((an.Free ? "" : Limits[an.Canvas] + " Keys that can't light up in this kind of animation are darker. ") + "OpenFun60 plays it, so it has to keep running (the tray is enough).", 12, true), 0, 10, 0, 0)); return Cols(new[] { 1, 1.25 }, time, colours);
    }
    FrameworkElement DrawingPage() {
      var help = V(Head("Your picture"), T("Click a key to light it, click it again to turn it off. Drag to do several keys.", 13, true)); help.Children.Add(new Border { Height = 10 });
      help.Children.Add(M(Btn("Start from what's on the keyboard", () => Do(() => dr.Rgb = Drawing.FromKeyboard(s.Dev["pic"]).Rgb)), 0, 0, 0, 8)); help.Children.Add(T("A picture doesn't move. For that, make an animation.", 12, true));
      help.Children.Add(M(T("The keyboard stores the picture, so it shows without this app.", 12, true), 0, 8, 0, 0)); return Cols(new[] { 1.25, 1 }, PaintBox(), help);
    }
    /// <summary>Colour to paint with, and the colours already used.</summary>
    StackPanel PaintBox() {
      var p = V(Head("Colour"), ColorPicker(drColor, c => { drColor = c; picking = false; })); var seen = (fxView == "draw" ? Used(dr.Rgb) : Used(an.Frames[anAt].Rgb)).Take(14).ToList(); if (seen.Count == 0) return p;
      var used = new WrapPanel { Margin = new Thickness(0, 3, 0, 0) }; foreach (var q in seen) { var c = q; var b = new Button { Width = 25, Height = 25, Padding = new Thickness(0), Margin = new Thickness(0, 0, 6, 4), Background = new SolidColorBrush(c), ToolTip = "Paint with this colour. Right-click: change it everywhere to the chosen colour" }; System.Windows.Automation.AutomationProperties.SetName(b, "Colour " + c.ToString().Substring(3)); b.Click += (o, a) => { drColor = c; Build(); };
        b.MouseRightButtonUp += (o, a) => { a.Handled = true; Do(() => { foreach (var x in fxView == "draw" ? new[] { dr.Rgb } : an.Frames.Select(f => f.Rgb)) for (int i = 0; i < x.Length; i += 3) if (x[i] == c.R && x[i + 1] == c.G && x[i + 2] == c.B) { x[i] = drColor.R; x[i + 1] = drColor.G; x[i + 2] = drColor.B; } }); }; used.Children.Add(b); }
      p.Children.Add(M(T("Colours in use", 12, true), 0, 8, 0, 0)); p.Children.Add(used); return p;
    }
    async void UseDrawing(Drawing d) {
      fxNote = null; var e = new Snap(); e["led"] = (byte[])s.Dev["led"].Clone(); BuiltIn.Remember(e["led"]); if (e["led"][0] != 13) Edit.SetEffect(e, 13); if (e["led"][2] == 0) e["led"][2] = 4;
      if (!await s.SetLights(e["led"], d.ToKeyboard(s.Dev["pic"].Length))) fxNote = "That didn't work: " + (s.Error ?? "the keyboard is busy. Try again."); BuiltIn.Keep(); Build();
    }

    // ---------------------------------------------------------------- the first step
    FrameworkElement NewPage() {
      var w = new WrapPanel(); Action<string, string, IPainter, string, Action> add = (t, about, sample, text, a) => { var d = T(about, 12, true); d.Height = 66; var go = Btn(text, a, true); go.HorizontalAlignment = HorizontalAlignment.Left; w.Children.Add(new Border { Width = 252, Margin = new Thickness(0, 0, 10, 10), Padding = new Thickness(12, 10, 12, 12), CornerRadius = new CornerRadius(8), Background = R("Panel"), Child = V(M(Head(t), 0, 0, 0, 4), d, new FxThumb(sample), M(go, 0, 10, 0, 0)) }); };
      Func<string, LiveEffect> empty = c => new LiveEffect { Kind = "frames", Canvas = c, Play = c == "columns" ? "walk" : "loop", Colors = LiveEffect.ParseColors("20FF40"), Frames = new List<LiveEffect.Frame> { new LiveEffect.Frame { V = new int[LiveEffect.Values(c)] } } }; Func<string, int, IPainter> show = (n, i) => StillPainter.Of(LiveEffect.Find(n), i);
      if (FreeFits) {
        add("Animation", "Draw frame by frame: any key, any colour. It can play all the time, when you type, or walk to the key you press.", show("Invader in colour", 0), "Start drawing", () => { drColor = Color.FromRgb(0x20, 0xFF, 0x40); OpenAnimation(new LiveEffect { Kind = "frames", Canvas = "free", Play = "loop", Quiet = true, Frames = new List<LiveEffect.Frame> { new LiveEffect.Frame { Rgb = new byte[3 * LightGrid.Lights] } } }, null); });
        add("Picture", "One drawing that doesn't move. The keyboard stores it, so it shows even without this app.", StillPainter.Of(Drawing.Library[0]), "Start drawing", () => OpenDrawing(new Drawing(), null));
        return V(M(T("What do you want to make?", 13, true), 2, 0, 0, 10), w, M(T("You can also start from a finished effect: click Customize on it, change it, and save it under your own name.", 12, true), 2, 0, 0, 0));
      }
      add("Standing animation", "Creatures, flames, a city: shapes that stand on the bottom row. They can walk to the key you press.", show("Walking invader", 0), "Start drawing", () => OpenAnimation(empty("columns"), null)); add("Mirrored animation", "Trees, rockets, diamonds: shapes that are the same on both sides. They can float.", show("Growing tree", 4), "Start drawing", () => OpenAnimation(empty("mirror"), null));
      add("Bar animation", "Rows that grow from the left, like loading bars.", show("Loading bar", 3), "Start drawing", () => OpenAnimation(empty("left"), null)); add("Full-colour picture", "Any key in any colour. It doesn't move, and stays in the keyboard without this app.", StillPainter.Of(Drawing.Library[0]), "Start drawing", () => OpenDrawing(new Drawing(), null));
      return V(M(T("What do you want to make? Animations play in one colour or rainbow, because that's what the keyboard can play. Pictures can use every colour.", 13, true), 2, 0, 0, 10), w, M(T("You can also start from a finished effect: click Customize on it, change it, and save it under your own name.", 12, true), 2, 0, 0, 0));
    }
  }
}
