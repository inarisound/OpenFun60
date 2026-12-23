using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenFun60 {
  /// <summary>Somebody typing, for the previews: short bursts, then a pause so the effect can fade out.</summary>
  sealed class DemoTyping {
    // key number, seconds after the start; repeats every 6 seconds. Slow on purpose.
    static readonly double[][] Script = { new double[] { 39, .2 }, new double[] { 20, 1.0 }, new double[] { 57, 1.8 }, new double[] { 56, 2.6 }, new double[] { 41, 3.5 } };
    double at; public DemoTyping(double offset) { at = offset; }
    public List<int> Step(double dt) { double from = at; at += dt; var r = Script.Where(k => k[1] > from && k[1] <= at).Select(k => (int)k[0]).ToList(); if (at > 6) at -= 6; return r; }
  }

  /// <summary>Small keyboard showing an effect by the same rules as the real one. A still image; it only moves while the mouse is on its card.</summary>
  sealed class FxThumb : FrameworkElement {
    readonly LiveEffect fx; readonly BuiltIn built; readonly byte[] led; IPainter paint; DemoTyping demo; bool moving; static readonly Brush Dark = Solid(0x2B, 0x30, 0x3A);
    static Brush Solid(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
    public FxThumb(LiveEffect e) { fx = e; Height = 74; Still(); }
    public FxThumb(BuiltIn b, byte[] light) { built = b; led = light; Height = 74; Still(); }
    readonly IPainter still; public FxThumb(IPainter p) { still = p; Height = 74; Still(); }
    /// <summary>A typical moment, a little after a key was pressed.</summary>
    void Still() {
      if (still != null) { paint = still; return; }
      if (built != null) { var b = new BuiltInPainter(built, led); b.ToBrightest(); paint = b; return; }
      if (fx.Kind == "frames") { var a = new EffectPainter(fx); a.Show(fx.Play == "walk" || fx.Play == "press" ? 0 : fx.Frames.Count / 2); paint = a; return; }
      paint = new EffectPainter(fx); int n = fx.Kind == "heat" ? 90 : fx.Flashing ? 3 : fx.Kind == "splash" ? 8 : fx.Kind == "creature" ? 24 : 7; for (int i = 0; i < n; i++) paint.Step(.05, i == 0 || fx.Kind == "heat" && i % 4 == 0 ? new[] { Model.Current.Move(39) } : new int[0]);
    }
    /// <summary>A key in this light. A faint light must not look darker than an unlit key.</summary>
    public static Color Glow(Color off, byte[] p) { if (p == null) return off; double t = Math.Min(1, p.Max() / 90.0); Func<byte, byte, byte> mix = (a, b) => (byte)(a + (b - a) * t); return Color.FromRgb(mix(off.R, p[0]), mix(off.G, p[1]), mix(off.B, p[2])); }
    public bool Moving { set { if (moving == value) return; moving = value; demo = new DemoTyping(0); if (!value) Still(); else if (built == null && still == null) paint = new EffectPainter(fx); InvalidateVisual(); } }
    public void Step(double dt) { if (!moving) return; paint.Step(dt, demo.Step(dt).Select(Model.Current.Move)); InvalidateVisual(); }
    protected override void OnRender(DrawingContext d) {
      double k = Math.Min(ActualWidth / 687, ActualHeight / 230), ox = (ActualWidth - 687 * k) / 2; if (k <= 0) return;
      foreach (var key in KeyValue.Layout) { var p = paint.Pixel(LightGrid.Column(key.Index), key.Row); d.DrawRoundedRectangle(p == null ? Dark : new SolidColorBrush(Glow(Color.FromRgb(0x2B, 0x30, 0x3A), p)), null, new Rect(ox + (key.X - 93) * k, key.Row * 46 * k, (key.W + 12) * k, 42 * k), 1.5, 1.5); }
    }
  }

  /// <summary>Click a square to set how high the creature is there; click the top square again to lower it.</summary>
  sealed class ShapeEditor : FrameworkElement {
    readonly int[] h = new int[9]; readonly Action<int[]> changed; const double S = 19;
    public ShapeEditor(int[] shape, Action<int[]> changed) { this.changed = changed; int off = (9 - shape.Length) / 2; for (int i = 0; i < shape.Length; i++) h[off + i] = shape[i]; Width = 9 * S; Height = 5 * S; Cursor = Cursors.Hand; HorizontalAlignment = HorizontalAlignment.Left; }
    protected override void OnRender(DrawingContext d) { for (int c = 0; c < 9; c++) for (int r = 0; r < 5; r++) d.DrawRoundedRectangle(new SolidColorBrush(5 - r <= h[c] ? Color.FromRgb(0x86, 0xA3, 0xFF) : Color.FromRgb(0x30, 0x35, 0x40)), null, new Rect(c * S + 1, r * S + 1, S - 2, S - 2), 3, 3); }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) {
      var p = e.GetPosition(this); int c = Math.Max(0, Math.Min(8, (int)(p.X / S))), v = 5 - Math.Max(0, Math.Min(4, (int)(p.Y / S))), old = h[c]; h[c] = old == v ? v - 1 : v; if (h.All(x => x == 0)) { h[c] = old; return; } InvalidateVisual();
      int a = Array.FindIndex(h, x => x > 0), b = Array.FindLastIndex(h, x => x > 0); changed(h.Skip(a).Take(b - a + 1).ToArray());
    }
  }

  public sealed partial class MainWindow {
    LiveEffect fxShown; BuiltIn fxBuilt; byte[] fxLed; IPainter fxPaint; DemoTyping fxDemo = new DemoTyping(0); readonly Queue<int> fxPressed = new Queue<int>(); readonly List<FxThumb> thumbs = new List<FxThumb>(); readonly List<FxEntry> fxCards = new List<FxEntry>(); sealed class FxEntry { public FrameworkElement Card; public string Text, Group; public bool Reacts, Built, Mine, Flashing; public FrameworkElement Head; }
    int fxAt, fxPlay, fxColor; bool fxHover; string fxNote, fxFind = "", fxGroup = "All"; Border fxHost; TextBlock fxTitle, fxNone;

    void Preview(LiveEffect e, bool play = false) { fxShown = e; fxBuilt = null; fxPaint = new EffectPainter(e); fxDemo = new DemoTyping(0); fxPlay = play ? Environment.TickCount + 12000 : 0; FxWatch(); kv.InvalidateVisual(); }
    void Preview(BuiltIn b, byte[] led, bool play = false) { fxBuilt = b; fxLed = led; var p = new BuiltInPainter(b, led); p.ToBrightest(); fxPaint = p; fxPlay = play ? Environment.TickCount + 12000 : 0; FxWatch(); kv.InvalidateVisual(); }
    /// <summary>Nothing moves by itself: previews follow the mouse, the Play button or real key presses, and only while this page is in front.</summary>
    void FxWatch() { if (Page == "FX" && !fxTimer.IsEnabled) { fxAt = Environment.TickCount; fxTimer.Start(); } }
    void FxTick() {
      if (Page != "FX" || !InFront || !s.Connected) { fxTimer.Stop(); return; }
      int now = Environment.TickCount; double dt = Math.Min(.15, (now - fxAt) / 1000.0); fxAt = now; if (fxPaint == null) return;
      if (Studio && !anPlaying) { fxPressed.Clear(); return; } bool demo = fxHover || Studio && !an.Loops || fxPlay != 0 && now - fxPlay < 0; var keys = new List<int>(); while (fxPressed.Count > 0) keys.Add(fxPressed.Dequeue()); if (demo) keys.AddRange(fxDemo.Step(dt).Select(Model.Current.Move));
      bool blocked = (fxBuilt != null ? fxBuilt.Flashing : fxShown.Flashing) && !LiveEffect.FlashingAllowed; if (blocked) keys.Clear(); if (fxBuilt == null && !fxShown.Loops || (demo || Studio) && !blocked) fxPaint.Step(dt, keys); kv.InvalidateVisual(); foreach (var t in thumbs) t.Step(dt);
    }

    static IEnumerable<LiveEffect> Presets { get { return LiveEffect.Mine().Concat(LiveEffect.Library); } }
    LiveEffect Mine4 { get { return fx.All[s.Active]; } }
    /// <summary>Asks once before anything may flash.</summary>
    bool FlashingOk(LiveEffect e) { return FlashingOk(e.Flashing, e.Name, e.Kind == "frames" ? "changes so fast that it" : "flashes the whole keyboard with every key you press. When you type fast, that"); }
    bool FlashingOk(BuiltIn b) { return FlashingOk(b.Flashing, b.Name, "makes much of the keyboard flicker. In one colour that"); }
    bool FlashingOk(bool flashing, string name, string how) {
      if (!flashing || LiveEffect.FlashingAllowed) return true;
      if (MessageBox.Show(this, "\"" + (name ?? "This effect") + "\" " + how + " can be more than three flashes a second.\n\nFlashing lights can trigger seizures in people with photosensitive epilepsy, including people who don't know they have it. Don't use it if that could affect you or anyone who can see the keyboard.\n\nAllow flashing effects and their previews?", "Warning: flashing lights", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return false;
      LiveEffect.AllowFlashing(); return true;
    }
    void UseFx(LiveEffect e) { if (!FlashingOk(e) || !FreeOk(e)) return; fxNote = null; Preview(e); fx.Choose(s.Active, e); }

    /// <summary>The built-in effect that is visible now, or null.</summary>
    BuiltIn BuiltOn { get { var l = s.Dev["led"]; return fx.Spec.On || Edit.LightsOff(s.Dev) || l[2] == 0 ? null : BuiltIn.All.FirstOrDefault(b => b.Mode == l[0]); } }
    async void UseBuilt(BuiltIn b, byte[] led) { if (!FlashingOk(b)) return; fxNote = null; BuiltIn.Remember(s.Dev["led"]); BuiltIn.Remember(led); BuiltIn.Keep(); if (!await s.SetLights(led)) fxNote = "That didn't work: " + (s.Error ?? "the keyboard is busy. Try again."); else Preview(b, led); Build(); }
    async void LightsOut() { var l = (byte[])s.Dev["led"].Clone(); l[0] = 0; fxNote = null; await s.SetLights(l); Build(); }
    static readonly string[] FxGroups = { "All", "Built in", "Reacts to typing", "Always on", "Animations", "Pictures", "Flashing", "Mine" };

    /// <summary>Search, groups and the state of this profile. Stays in place while the effects scroll.</summary>
    FrameworkElement FxBar() {
      var cur = Mine4; var find = new TextBox { Text = fxFind, Width = 190, VerticalAlignment = VerticalAlignment.Center }; System.Windows.Automation.AutomationProperties.SetName(find, "Search effects"); var hint = T("Search effects", 13, true); hint.IsHitTestVisible = false; hint.Margin = new Thickness(11, 0, 0, 0); hint.VerticalAlignment = VerticalAlignment.Center; hint.Visibility = fxFind == "" ? Visibility.Visible : Visibility.Collapsed;
      find.TextChanged += (o, a) => { fxFind = find.Text; hint.Visibility = fxFind == "" ? Visibility.Visible : Visibility.Collapsed; FxFilter(); }; var box = new Grid { Margin = new Thickness(0, 0, 10, 0) }; box.Children.Add(find); box.Children.Add(hint);
      var groups = H(); foreach (var g in FxGroups) { string id = g; var r = Radio(g, "fxgroup", g == fxGroup, () => { fxGroup = id; FxFilter(); }); r.Padding = new Thickness(9, 6, 9, 6); groups.Children.Add(r); }
      var first = new DockPanel(); first.Children.Add(H(box, groups)); fxTitle = T("", 13); fxTitle.VerticalAlignment = VerticalAlignment.Center; fxTitle.TextWrapping = TextWrapping.NoWrap; fxTitle.TextTrimming = TextTrimming.CharacterEllipsis;
      var make = Btn("New effect", () => { fxView = "new"; fxNote = null; Build(); }, true); var play = Btn("Play preview", () => { if (fxBuilt != null) { if (FlashingOk(fxBuilt)) Preview(fxBuilt, fxLed, true); } else if (fxShown != null && FlashingOk(fxShown)) Preview(fxShown, true); }); play.Margin = new Thickness(8, 0, 0, 0); var buttons = H(make, play); if (cur.On) buttons.Children.Add(M(Btn("Turn off", () => fx.Choose(s.Active, new LiveEffect())), 8, 0, 0, 0));
      var second = new DockPanel { Margin = new Thickness(0, 8, 0, 0) }; DockPanel.SetDock(buttons, Dock.Right); second.Children.Add(buttons);
      string blocked = cur.Flashing && !LiveEffect.FlashingAllowed ? " Waiting for you to confirm the flashing warning." : ""; fxTitle.Text = fxNote ?? (fx.Problem != null ? "Stopped: " + fx.Problem : (cur.On ? "On " + ProfileNames.Say(s.Active) + ": " + (cur.Name ?? "your own mix") + ", drawn by the app." + blocked : BuiltOn != null ? "On " + ProfileNames.Say(s.Active) + ": " + BuiltOn.Name + "." : "Light on " + ProfileNames.Say(s.Active) + ": " + (Edit.LightsOff(s.Dev) ? "switched off" : Edit.Effects[Math.Min(Edit.Effects.Length - 1, (int)s.Dev["led"][0])]) + ".")); second.Children.Add(fxTitle); return V(first, second);
    }
    void FxFilter() {
      int n = 0; var words = fxFind.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); var heads = new HashSet<FrameworkElement>();
      foreach (var c in fxCards) {
        bool show = (fxGroup == "All" || c.Group == fxGroup || fxGroup == "Built in" && c.Built || fxGroup == "Reacts to typing" && c.Reacts || fxGroup == "Always on" && !c.Reacts || fxGroup == "Flashing" && c.Flashing || fxGroup == "Mine" && c.Mine) && words.All(c.Text.Contains);
        c.Card.Visibility = show ? Visibility.Visible : Visibility.Collapsed; if (show) { n++; heads.Add(c.Head); }
      }
      foreach (var h in fxCards.Select(c => c.Head).Distinct()) h.Visibility = heads.Contains(h) ? Visibility.Visible : Visibility.Collapsed;
      if (fxNone == null) return; fxNone.Visibility = n == 0 ? Visibility.Visible : Visibility.Collapsed; fxNone.Text = fxGroup == "Mine" && fxFind == "" ? "Nothing of your own yet. Click New effect to draw something, or Customize on any effect to make your own version." : "No effect matches.";
    }

    FrameworkElement FxPage() {
      var cur = Mine4; var now = BuiltOn; thumbs.Clear(); fxCards.Clear(); fxNone = null;
      if (Studio) { FxWatch(); fxHost.Child = StudioBar(); return fxView == "anim" ? AnimationPage() : DrawingPage(); }
      if (fxPaint == null) { if (cur.On) Preview(cur); else { var b = now ?? BuiltIn.All[0]; Preview(b, b.With(s.Dev["led"])); } } FxWatch();
      if (fxView == "new") { fxHost.Child = H(M(Btn("Back to all effects", Back), 0, 0, 12, 0), Head("New effect")); return NewPage(); }
      if (fxView == "built" || fxView == "live") { var play = Tool("Play preview", "Show it on the keyboard above", () => { if (fxView == "built") { if (FlashingOk(fxBuilt)) Preview(fxBuilt, fxLed, true); } else if (FlashingOk(fxShown)) Preview(fxShown, true); }); play.Background = R("Accent"); play.Foreground = R("Bg"); var row = H(M(play, 0, 0, 12, 5), Trigger()); fxHost.Child = V(EditorHead(), row); return fxView == "built" ? FxBuiltEditor() : FxEditor(); }
      fxHost.Child = FxBar();
      var all = V(fxNone = T("", 13, true)); var led = s.Dev["led"]; bool lit = !fx.Spec.On && !Edit.LightsOff(s.Dev) && led[2] > 0;
      Action<string, string, IEnumerable<Func<FrameworkElement>>> section = (title, text, cards) => { int from = fxCards.Count; var w = new WrapPanel(); foreach (var c in cards) w.Children.Add(c()); if (w.Children.Count == 0) return; var h = M(V(Head(title), T(text, 12, true)), 2, all.Children.Count > 1 ? 10 : 0, 0, 10); for (int i = from; i < fxCards.Count; i++) fxCards[i].Head = h; all.Children.Add(h); all.Children.Add(w); };
      var own = BuiltIn.Own(); var ownOn = lit ? own.FirstOrDefault(m => m.Led.SequenceEqual(led)) : null; var mine = LiveEffect.Mine(); var pictures = Drawing.Mine();
      var ours = own.Select(m => (Func<FrameworkElement>)(() => FxCard(m, m == ownOn))).Concat(mine.Select(m => (Func<FrameworkElement>)(() => FxCard(m, cur)))).Concat(pictures.Select(d => (Func<FrameworkElement>)(() => FxCard(d, lit)))).ToList(); if (cur.On && !Presets.Any(l => l.Looks(cur))) ours.Insert(0, () => FxCard(cur, cur));
      section("Mine", "What you made and saved.", ours);
      section("Built into the keyboard", "Smooth, without lag, and they work without this app. Every profile has its own light, and every effect keeps its own colour.", BuiltIn.All.Select(b => (Func<FrameworkElement>)(() => FxCard(b, ownOn == null ? now : null))));
      section("Animations", "Made of frames; click Customize to see how. OpenFun60 has to keep running to play them, the tray is enough.", LiveEffect.Library.Where(l => l.Kind == "frames").Select(l => (Func<FrameworkElement>)(() => FxCard(l, cur))));
      section("Pictures", "Every key its own colour. Stored in the keyboard.", Drawing.Library.Select(d => (Func<FrameworkElement>)(() => FxCard(d, lit))));
      section("Drawn by the app (experimental)", "One per profile. The lights are only fully on or off here, so nothing fades. They can lag and use more battery over the dongle.", LiveEffect.Library.Where(l => l.Kind != "frames").Select(l => (Func<FrameworkElement>)(() => FxCard(l, cur))));
      FxFilter(); all.Children.Add(M(T("Hover over an effect to preview it. Nothing you type is recorded. If moving lights bother you, leave them off.", 12, true), 2, 2, 0, 0)); return all;
    }
    FrameworkElement FxCard(BuiltIn b, BuiltIn now) { return FxCard(b.Name, b.About, b, b.With(s.Dev["led"]), b == now, null); }
    FrameworkElement FxCard(BuiltIn.Mine m, bool on) { return FxCard(m.Name, "Your version of " + m.Of.Name, m.Of, m.Led, on, m.Name); }
    FrameworkElement FxCard(string title, string about, BuiltIn b, byte[] led, bool on, string own) {
      return FxCard(title, about, on, b.Flashing, new FxThumb(b, led), b.Reacts ? "On key press" : "Always on", on ? Btn("Turn off", LightsOut) : Btn("Use", () => UseBuilt(b, led), true), () => { if (!FlashingOk(b)) return; Preview(b, (byte[])led.Clone(), true); Open("built", own); },
        () => Preview(b, led), new FxEntry { Text = "built in smooth " + (b.Reacts ? "reacts typing keys" : ""), Reacts = b.Reacts, Built = own == null, Mine = own != null });
    }
    FrameworkElement FxCard(Drawing d, bool lit) {
      bool on = lit && s.Dev["led"][0] == 13 && d.Shown(s.Dev["pic"]); var still = StillPainter.Of(d);
      return FxCard(d.Name, d.Own ? "Your own picture" : "Full-colour picture", on, false, new FxThumb(still), "Still picture", on ? Btn("Turn off", LightsOut) : Btn("Use", () => UseDrawing(d), true), () => OpenDrawing(d, d.Own ? d.Name : null, d.Own ? null : d.Name), () => { Preview(BuiltIn.All[0], BuiltIn.All[0].With(s.Dev["led"])); fxPaint = still; kv.InvalidateVisual(); }, new FxEntry { Text = "picture colour drawing", Group = "Pictures", Mine = d.Own });
    }
    FrameworkElement FxCard(LiveEffect e, LiveEffect cur) {
      bool on = cur.On && e.Looks(cur) && (e == cur || cur.Name == null || cur.Name == e.Name || !Presets.Any(l => l.Name == cur.Name && l.Looks(cur))); bool frames = e.Kind == "frames";
      var others = Enumerable.Range(0, 4).Where(p => p != s.Active && fx.All[p].On && e.Looks(fx.All[p])).Select(ProfileNames.Say).ToList();
      return FxCard(e.Name ?? "Your own mix", e.About ?? "Not saved yet", on, e.Flashing, new FxThumb(e), e.When + (others.Count > 0 ? "|Also on: " + string.Join(", ", others) : ""), on ? Btn("Turn off", () => fx.Choose(s.Active, new LiveEffect())) : Btn("Use", () => UseFx(e), true),
        () => { if (!FlashingOk(e)) return; bool loose = !e.Own && !LiveEffect.Library.Contains(e); if (frames) OpenAnimation(e, e.Own ? e.Name : null, e.Own || loose ? null : e.Name); else { fxColor = 0; Preview(e.Copy()); Open("live", e.Own ? e.Name : null, e.Own || loose ? null : e.Name); } if (loose) { dirty = true; ShowState(); } }, () => Preview(e), new FxEntry { Text = e.Kind + " app " + (frames ? "animation" : "") + (e.Loops ? "" : " reacts typing"), Group = frames ? "Animations" : "", Reacts = !e.Loops, Mine = e.Own || e.Name == null });
    }
    FrameworkElement FxCard(string title, string text, bool on, bool flashing, FxThumb thumb, string note, Button use, Action edit, Action preview, FxEntry entry) {
      thumbs.Add(thumb); var name = T(title, 13); name.FontWeight = FontWeights.SemiBold; name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis; var head = new DockPanel();
      Action<string, Color> chip = (t, c) => { var tag = T(t, 11); tag.Foreground = R("Bg"); var b = new Border { Child = tag, Background = new SolidColorBrush(c), CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 0, 6, 1), Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(b, Dock.Right); head.Children.Add(b); };
      if (on) chip("On", Color.FromRgb(0x8C, 0xE9, 0xA0)); if (flashing) chip("⚠ Flashing", Color.FromRgb(0xFF, 0xB8, 0x5C)); head.Children.Add(name);
      var change = Btn(entry.Mine ? "Edit" : "Customize", edit); change.ToolTip = entry.Mine ? "Change this effect" : entry.Built ? "Change its colour, speed and more" : "Make your own version. This one stays as it is"; var notes = note.Split('|'); use.Padding = change.Padding = new Thickness(14, 4, 14, 5); change.Margin = new Thickness(6, 0, 0, 0); var also = T(notes[0], 11, true); also.HorizontalAlignment = HorizontalAlignment.Right; also.ToolTip = "When it plays: " + notes[0] + (notes.Length > 1 ? "\n" + notes[1] : ""); also.Margin = new Thickness(8, 0, 0, 0); also.VerticalAlignment = VerticalAlignment.Center; also.TextWrapping = TextWrapping.NoWrap; also.TextTrimming = TextTrimming.CharacterEllipsis;
      var row = new DockPanel { Margin = new Thickness(0, 7, 0, 0) }; var left = H(use, change); DockPanel.SetDock(left, Dock.Left); row.Children.Add(left); also.HorizontalAlignment = HorizontalAlignment.Left; also.Text = notes[0] == "Still picture" ? notes[0] : "Plays: " + char.ToLower(notes[0][0]) + notes[0].Substring(1); also.Margin = new Thickness(0, 7, 0, 0); var about = T(text, 12, true); about.TextWrapping = TextWrapping.NoWrap; about.TextTrimming = TextTrimming.CharacterEllipsis; about.ToolTip = text;
      var card = new Border { Width = 252, Margin = new Thickness(0, 0, 10, 10), Padding = new Thickness(12, 9, 12, 11), CornerRadius = new CornerRadius(8), Background = on ? new SolidColorBrush(Color.FromRgb(0x2A, 0x36, 0x58)) : R("Panel"), Child = V(head, M(about, 0, 1, 0, 8), thumb, also, row) };
      // Flashing previews stay still until the warning has been confirmed.
      card.MouseEnter += (o, a) => { if (flashing && !LiveEffect.FlashingAllowed) return; fxHover = true; preview(); if (SystemParameters.ClientAreaAnimation) thumb.Moving = true; }; card.MouseLeave += (o, a) => { fxHover = false; thumb.Moving = false; };
      entry.Card = card; entry.Flashing = flashing; entry.Text = (title + " " + text + " " + entry.Text).ToLowerInvariant(); fxCards.Add(entry); return card;
    }
    /// <summary>Colour, brightness, speed and direction of a built-in effect.</summary>
    FrameworkElement FxBuiltEditor() {
      var b = fxBuilt; var led = fxLed; Action<Action<byte[]>> alter = change => { var l = (byte[])fxLed.Clone(); change(l); if (OnlySettings) BuiltIn.Remember(l); Preview(b, l, true); Dirty(); };
      var colours = V(Head("Colour")); if (!b.HasColor) colours.Children.Add(T("This effect always runs through all colours.", 13, true));
      else {
        bool rainbow = Edit.IsRainbow(led); colours.Children.Add(Check("Rainbow colours", rainbow, x => { alter(l => { Edit.SetRainbow(l, x); if (!x && l[4] == l[5] && l[5] == l[6]) LedColor.ToLed(new byte[] { 160, 0, 255 }).CopyTo(l, 4); }); Build(); }));
        if (!rainbow) colours.Children.Add(ColorPicker(Color.FromRgb(LedColor.ToScreen(led[4]), LedColor.ToScreen(led[5]), LedColor.ToScreen(led[6])), c => alter(l => { l[4] = LedColor.ToLed(c.R); l[5] = LedColor.ToLed(c.G); l[6] = LedColor.ToLed(c.B); })));
      }
      Func<double, string> of4 = v => v.ToString("0") + " of 4"; var move = V(Head("Light and movement"), Slide("Brightness", 1, 4, 1, led[2], of4, v => alter(l => l[2] = (byte)v), "Lower saves battery.")); if (b.HasSpeed) move.Children.Add(Slide("Speed", 0, 4, 1, 4 - led[1], of4, v => alter(l => l[1] = (byte)(4 - v))));
      var ways = Edit.Directions(b.Mode); if (ways != null) move.Children.Add(V(T("Direction", 12, true), Combo(ways, Math.Min(ways.Length - 1, led[3] >> 4), x => alter(l => l[3] = (byte)(l[3] & 15 | x << 4)), "Direction")));
      return Cols(new[] { 1.25, 1 }, colours, move);
    }

    void Alter(Action<LiveEffect> change) { var m = fxShown.Copy(); m.Name = null; m.Own = false; m.About = null; change(m); Preview(m, true); Dirty(); }
    FrameworkElement FxEditor() {
      var e = fxShown; bool many = e.WholeKeyboard; var colours = V(Head("Colours"), Check(many ? "The effect's own colours" : "Rainbow (keeps cycling; the keyboard does that itself)", e.Colors == null, b => { Alter(m => m.Colors = b ? null : LiveEffect.ParseColors(many ? "3060FF,FF4090" : "8A5CFF")); fxColor = 0; Build(); }));
      if (e.Colors != null) {
        fxColor = Math.Min(fxColor, e.Colors.Length - 1);
        if (many) {
          var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
          for (int i = 0; i < e.Colors.Length; i++) { int k = i; var c = e.Colors[i]; var chip = new Button { Width = 34, Height = 26, Padding = new Thickness(0), Margin = new Thickness(0, 0, 6, 0), Background = new SolidColorBrush(Color.FromRgb(c[0], c[1], c[2])), Content = i == fxColor ? new TextBlock { Text = "●", Foreground = c[0] * .3 + c[1] * .59 + c[2] * .11 > 130 ? Brushes.Black : Brushes.White } : null }; System.Windows.Automation.AutomationProperties.SetName(chip, "Colour " + (i + 1)); chip.Click += (o, a) => { fxColor = k; Build(); }; chips.Children.Add(chip); }
          if (e.Colors.Length < 5) chips.Children.Add(Btn("Add", () => { Alter(m => m.Colors = m.Colors.Concat(new[] { new byte[] { 255, 160, 60 } }).ToArray()); fxColor = fxShown.Colors.Length - 1; Build(); })); if (e.Colors.Length > 1) chips.Children.Add(M(Btn("Remove", () => { Alter(m => m.Colors = m.Colors.Where((x, i) => i != fxColor).ToArray()); Build(); }), 6, 0, 0, 0)); colours.Children.Add(chips);
        }
        var now = e.Colors[fxColor]; colours.Children.Add(ColorPicker(Color.FromRgb(now[0], now[1], now[2]), c => Alter(m => m.Colors[Math.Min(fxColor, m.Colors.Length - 1)] = new[] { c.R, c.G, c.B })));
        if (many && e.Colors.Length > 1) colours.Children.Add(T(e.Kind == "heat" ? "First: slow typing. Last: fast typing." : e.Kind == "flash" ? "First: keys on the left. Last: keys on the right." : "The light drifts through these as you type.", 12, true));
      }
      Func<double, string> times = v => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "x"; var move = V(Head("Movement")); if (e.HasSpeed) move.Children.Add(Slide("Speed", .25, LiveEffect.Max, .25, e.Speed, times, v => Alter(m => m.Speed = v))); if (e.Kind != "creature") move.Children.Add(Slide("Fade", .25, LiveEffect.Max, .25, e.Fade, times, v => Alter(m => m.Fade = v), "Higher fades out sooner."));
      if (e.HasDirection) move.Children.Add(V(T("Direction", 12, true), Combo(e.Kind == "creature" ? new[] { "Follows the key", "Only walks left", "Only walks right" } : new[] { "Both ways", "Only to the left", "Only to the right" }, Array.IndexOf(LiveEffect.Directions, e.Direction), x => Alter(m => m.Direction = LiveEffect.Directions[x]), "Direction")));
      if (e.Kind == "creature") { move.Children.Add(M(T("Shape: click to set the height", 12, true), 0, 12, 0, 5)); move.Children.Add(new ShapeEditor(e.Shape, h => Alter(m => m.Shape = h))); move.Children.Add(M(T("The keyboard fills columns from the bottom, so only an outline is possible.", 12, true), 0, 6, 0, 0)); }
      return Cols(new[] { 1.25, 1 }, colours, move);
    }
  }
}
