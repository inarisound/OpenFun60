using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenFun60 {
  public sealed partial class MainWindow {
    // ================================================================ Keys
    static readonly int[] HidOrder = KeyValue.Hid.Keys.Where(h => h < 224).OrderBy(h => h >= 4 && h < 30 ? h : h >= 30 && h < 40 ? 100 + h : h >= 58 && h < 70 ? 200 + h : h >= 104 ? 900 + h : 400 + h).ToArray();
    bool recordKey; Button recordBtn; int fnGroup;
    void Assign(uint v) { s.Edit.SetKey(Map, Sel, v); Touch(); Build(); }

    FrameworkElement KeysPage() {
      int i = Sel; var k = KeyValue.ByIndex[i]; uint cur = s.Edit.GetKey(Map, i), dev = s.Dev.GetKey(Map, i);
      uint def = layer == 0 ? KeyValue.Factory(i) : KeyValue.FactoryFn(layer - 1, i);
      var left = V(T(layer == 0 ? "Selected key" : "Fn + key", 12, true), M(T(Labels.Spoken(i), 26), 0, 0, 0, 4), T(cur == 0 && layer > 0 ? "Does nothing" : "Does: " + KeyValue.Name(cur), 14), cur != dev ? T("On the keyboard now: " + KeyValue.Name(dev), 12, true) : null,
        M(Btn("Default (" + (def == 0 ? "nothing" : KeyValue.Name(def)) + ")", () => Assign(def)), 0, 14, 0, 6), Btn("Disable this key", () => Assign(0)));
      if (layer == 0 && s.Edit[Mg(7)][i] != 0 && (s.Edit[Mg(7)][i] & 127) != 0) left.Children.Add(M(T("This key has a special mode on the Performance page, which uses its own actions.", 12, true), 0, 10, 0, 0));

      var printed = new TextBox { Text = Labels.Printed(i), MaxLength = Labels.MaxLength, ToolTip = "What is printed on your keycap. Only changes the drawing here. Leave empty for the factory label." }; System.Windows.Automation.AutomationProperties.SetName(printed, "Printed on your keycap");
      Action keep = () => { if (printed.Text.Trim() == Labels.Printed(i)) return; try { Labels.Set(i, printed.Text); } catch (IOException ex) { s.Error = ex.Message; } catch (UnauthorizedAccessException ex) { s.Error = ex.Message; } if (lastKey >= 0) lastSaid = ""; Dispatcher.BeginInvoke((Action)(() => { Build(); Refresh(); })); };
      printed.LostFocus += (o, e) => keep(); printed.KeyDown += (o, e) => { if (e.Key == Key.Enter) { e.Handled = true; keep(); } };
      left.Children.Add(M(T("Printed on your keycap", 12, true), 0, 12, 0, 3)); left.Children.Add(printed);

      int mods = 0, k1 = 0, k2 = 0; if ((cur & 255) == 0) foreach (int x in new[] { (int)(cur >> 8 & 255), (int)(cur >> 16 & 255), (int)(cur >> 24) }) { if (x >= 224 && x < 228) mods |= 1 << (x - 224); else if (x != 0) { if (k1 == 0) k1 = x; else k2 = x; } }
      var checks = new WrapPanel(); var cb = new CheckBox[4]; for (int m = 0; m < 4; m++) { cb[m] = Check(KeyValue.ModNames[m], (mods >> m & 1) == 1, b => { }); cb[m].Margin = new Thickness(0, 0, 16, 10); checks.Children.Add(cb[m]); }
      var names = new[] { "None" }.Concat(HidOrder.Select(h => KeyValue.Hid[h])).ToList(); var c1 = Combo(names, Array.IndexOf(HidOrder, k1) + 1, x => { }, "Key"); var c2 = Combo(names, Array.IndexOf(HidOrder, k2) + 1, x => { }, "Second key"); var err = T("", 12); err.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x9A, 0x9A));
      Action set = () => { int m = 0; for (int j = 0; j < 4; j++) if (cb[j].IsChecked == true) m |= 1 << j; Func<ComboBox, int> h = c => c.SelectedIndex <= 0 ? 0 : HidOrder[c.SelectedIndex - 1]; try { uint v = m == 0 && h(c1) == 0 && h(c2) == 0 ? 0 : KeyValue.Combo(m, h(c1), h(c2)); Assign(v); } catch (ArgumentException ex) { err.Text = ex.Message; } };
      recordBtn = Btn("Record keys", () => { recordKey = true; recordBtn.Content = "Press keys… (Esc cancels)"; });
      var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) }); g.ColumnDefinitions.Add(new ColumnDefinition()); var a1 = V(T("Key", 12, true), c1); var a2 = V(T("Second key (optional)", 12, true), c2); Grid.SetColumn(a2, 2); g.Children.Add(a1); g.Children.Add(a2);
      var mid = V(Head("Key or shortcut"), checks, g, M(H(M(Btn("Assign", set, true), 0, 0, 8, 0), recordBtn), 0, 14, 0, 8), err);

      var groups = new[] { "Media", "Apps & system", "Mouse", "Keyboard", "Macros" }; var list = new ListBox { Height = 205 };
      var macroType = Combo(new[] { "Play once per press", "Press to start, press to stop", "Repeat while held" }, 0, x => { }, "Macro playback"); macroType.Margin = new Thickness(0, 8, 0, 0);
      Action fill = null; List<uint> vals = new List<uint>(); bool filling = false;
      fill = () => { filling = true; list.Items.Clear(); vals.Clear(); macroType.Visibility = fnGroup == 4 ? Visibility.Visible : Visibility.Collapsed; list.Height = fnGroup == 4 ? 166 : 205;
        if (fnGroup == 4) for (int n = 0; n < Macros.Slots.Length; n++) { int rep; var ev = Macros.Decode(s.Edit[Snap.Macro(Macros.Slots[n])], out rep); list.Items.Add("Macro " + (n + 1) + (ev.Count == 0 ? " (empty)" : "  " + Preview(ev))); vals.Add(KeyValue.Macro(Macros.Slots[n], 0)); }
        else foreach (var f in KeyValue.Functions.Where(f => f.Group == groups[fnGroup])) { list.Items.Add(f.Name); vals.Add(f.Value); }
        list.SelectedIndex = vals.FindIndex(v => v == cur || (fnGroup == 4 && (cur & 0xFF00FF) == (v & 0xFF00FF))); filling = false; };
      list.SelectionChanged += (o, e) => { if (filling || list.SelectedIndex < 0) return; uint v = vals[list.SelectedIndex]; if ((v & 255) == 9) v |= (uint)macroType.SelectedIndex << 8; Dispatcher.BeginInvoke((Action)(() => Assign(v))); };
      if ((cur & 255) == 9) macroType.SelectedIndex = Math.Min(2, (int)(cur >> 8 & 255)); macroType.SelectionChanged += (o, e) => { if ((cur & 255) == 9) Assign((cur & 0xFFFF00FF) | (uint)macroType.SelectedIndex << 8); };
      var gc = Combo(groups, fnGroup, x => { fnGroup = x; fill(); }, "Function group"); fill(); gc.Margin = new Thickness(0, 0, 0, 8);
      return Cols(new[] { 1, 1.45, 1.25 }, left, mid, V(Head("Function or macro"), gc, list, macroType));
    }
    static string Preview(List<MacroEvent> ev) { string t = string.Join(" ", ev.Where(e => e.Down).Take(8).Select(e => KeyValue.Hid.ContainsKey(e.Hid) ? KeyValue.Hid[e.Hid] : "?")); return t; }

    // Windows virtual key -> USB key code
    static int ToHid(KeyEventArgs e) {
      var key = e.Key == Key.System ? e.SystemKey : e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key; int v = KeyInterop.VirtualKeyFromKey(key);
      if (v >= 65 && v <= 90) return v - 61; if (v == 48) return 39; if (v >= 49 && v <= 57) return v - 19; if (v >= 112 && v <= 123) return v - 54; if (v >= 124 && v <= 135) return v - 20; if (v == 96) return 98; if (v >= 97 && v <= 105) return v - 8;
      switch (v) { case 13: return 40; case 27: return 41; case 8: return 42; case 9: return 43; case 32: return 44; case 189: return 45; case 187: return 46; case 219: return 47; case 221: return 48; case 220: return 49; case 186: return 51; case 222: return 52; case 192: return 53; case 188: return 54; case 190: return 55; case 191: return 56; case 20: return 57; case 44: return 70; case 145: return 71; case 19: return 72; case 45: return 73; case 36: return 74; case 33: return 75; case 46: return 76; case 35: return 77; case 34: return 78; case 39: return 79; case 37: return 80; case 40: return 81; case 38: return 82; case 144: return 83; case 111: return 84; case 106: return 85; case 109: return 86; case 107: return 87; case 110: return 99; case 93: return 101; case 162: case 17: return 224; case 163: return 228; case 160: case 16: return 225; case 161: return 229; case 164: case 18: return 226; case 165: return 230; case 91: return 227; case 92: return 231; }
      return 0;
    }
    readonly Stopwatch recWatch = new Stopwatch(); List<MacroEvent> recEvents; Action recDone;
    void StopRecording() { if (recordKey) { recordKey = false; if (recordBtn != null) recordBtn.Content = "Record keys"; } if (recEvents != null) { recEvents = null; recWatch.Reset(); if (recDone != null) recDone(); } }
    void OnRecordDown(object o, KeyEventArgs e) {
      int h = ToHid(e);
      if (recordKey) {
        e.Handled = true; if (h == 41 && System.Windows.Input.Keyboard.Modifiers == ModifierKeys.None) { StopRecording(); return; } if (h == 0 || h >= 224) return;
        var m = System.Windows.Input.Keyboard.Modifiers; int mods = (m.HasFlag(ModifierKeys.Control) ? 1 : 0) | (m.HasFlag(ModifierKeys.Shift) ? 2 : 0) | (m.HasFlag(ModifierKeys.Alt) ? 4 : 0) | (m.HasFlag(ModifierKeys.Windows) ? 8 : 0); recordKey = false;
        try { Assign(KeyValue.Combo(mods, h, 0)); } catch (ArgumentException ex) { s.Error = ex.Message; Build(); Refresh(); }
      } else if (recEvents != null) { e.Handled = true; if (!e.IsRepeat && h != 0) AddRec(h, true); }
    }
    void OnRecordUp(object o, KeyEventArgs e) { if (recEvents == null) return; e.Handled = true; int h = ToHid(e); if (h != 0 && recEvents.Any(x => x.Hid == h && x.Down)) AddRec(h, false); }
    void AddRec(int h, bool down) { if (recEvents.Count > 0) recEvents[recEvents.Count - 1].Delay = (int)Math.Min(60000, recWatch.ElapsedMilliseconds); recWatch.Restart(); recEvents.Add(new MacroEvent(h, down, 0)); if (recChanged != null) recChanged(); }
    Action recChanged;

    // ================================================================ Performance
    static readonly string[] Switches = { "Glare / Outdo (default)", "Jade", "Jade Pro", "Jade Gaming", "Uranus", "King", "Ketai", "Mechanical", "Magnetic White", "Jade Red", "King Pro", "Uranus SE", "King RGB", "King POM", "Type 14", "Kailh", "TTC King", "Crystal White", "Magnetic Orange", "Type 19", "Ice King", "Aquarius", "Magnetic Pink", "Ice Mint", "Gravity" };
    static readonly int[] Wasd = { 14, 9, 15, 21 };
    void EachU16(int sub, double v) { foreach (int i in kv.Selected) s.Edit.SetU16(Mg(sub), i, (int)Math.Round(v)); Touch(); }
    void EachB(int sub, Func<byte, byte> f) { foreach (int i in kv.Selected) s.Edit[Mg(sub)][i] = f(s.Edit[Mg(sub)][i]); Touch(); }

    FrameworkElement PerfPage() {
      if (kv.Selected.Count == 0) return Cols(new[] { 1.0 }, V(Head("No keys selected"), T("Click a key, drag across several, or hold Ctrl to add more.", 13, true), M(QuickSelect(), 0, 12, 0, 0)));
      int i = Sel; var e = s.Edit; int mode = e[Mg(7)][i], kind = mode & 127; bool rt = (mode & 128) != 0; string who = kv.Selected.Count == 1 ? Labels.Spoken(i) : kv.Selected.Count + " keys";
      var rtBox = V(Slide("Press again after", 1, 200, 1, Math.Max(1, e.U16(Mg(2), i)), MmU, v => EachU16(2, v), "Rapid Trigger: how far down the key must move to register again."), Slide("Release after", 1, 200, 1, Math.Max(1, e.U16(Mg(3), i)), MmU, v => EachU16(3, v), "Rapid Trigger: how far up the key must move to release.")); rtBox.IsEnabled = rt;
      var left = V(Head("Travel: " + who), QuickSelect(), M(V(Slide("Actuation point", 10, 340, 5, e.U16(Mg(0), i), MmU, v => EachU16(0, v), "How far down the key registers."), Slide("Release setting", 10, 340, 5, e.U16(Mg(1), i), MmU, v => EachU16(1, v), "The keyboard's separate release value (factory: 2.80). Used when Rapid Trigger is off."), Slide("Dead zone", 0, 100, 5, e.U16(Mg(6), i), MmU, v => EachU16(6, v), "Movement ignored at the ends of the travel. Raise it if a key triggers by itself.")), 0, 12, 0, 0));

      int uiKind = kind == 5 ? 5 : kind; var kinds = new[] { 0, 2, 3, 4, 5, 7 }; var modeBox = Combo(new[] { "Normal", "DKS: up to 4 actions by depth", "Tap-hold: two actions", "Toggle: stays held", "Toggle: repeats", "Snap: last pressed of two keys wins" }, Math.Max(0, Array.IndexOf(kinds, uiKind)), x => SetMode(kinds[x]), "Key mode");
      var mid = V(Head("Behaviour"), Check("Rapid Trigger", rt, b => { EachB(7, m => (byte)(b ? m | 128 : m & 127)); Build(); }, "The key resets as soon as it moves up, instead of at a fixed point."), rtBox, T("Mode", 12, true), modeBox, M(ModePanel(i, kind), 0, 12, 0, 0));

      var sw = Combo(Switches, Math.Min(Switches.Length - 1, (int)e["switch"][i]), x => { foreach (int n in kv.Selected) s.Edit["switch"][n] = (byte)x; Touch(); }, "Switch type"); sw.ToolTip = "Only change this if you swapped the switches.";
      var right = V(Head("Check and calibrate"), Check("Show live key travel", liveOn, b => SetLive(b)), T("Switch type (all profiles)", 12, true), sw, M(Btn(calibrating ? "Finish calibration" : "Calibrate switches", Calibrate, calibrating), 0, 14, 0, 6), T(s.Kb.Wireless ? "Calibration needs the USB cable." : calibrating ? "Now press every key all the way down once, then click Finish." : "Only needed after changing switches, or when keys register wrongly.", 12, true));
      if (e.U16("mag_p" + s.Active + "_0", i) != 0) right.Children.Add(M(Btn("Factory values for selection", () => { foreach (int n in kv.Selected) Edit.FactoryTravel(s.Edit, s.Active, n); SetMode(0); }), 0, 14, 0, 0));
      return Cols(new[] { 1.1, 1.4, 1 }, left, mid, right);
    }
    WrapPanel QuickSelect() {
      var w = new WrapPanel(); Action<string, Func<IEnumerable<int>>> b = (n, f) => { var x = Btn(n, () => kv.Select(f())); x.Padding = new Thickness(10, 4, 10, 4); x.Margin = new Thickness(0, 0, 6, 4); w.Children.Add(x); };
      b("All", () => KeyValue.Layout.Select(k => k.Index)); b("WASD", () => Wasd); b("Letters", () => KeyValue.Layout.Where(k => k.Name.Length == 1 && char.IsLetter(k.Name[0])).Select(k => k.Index)); b("Row 1-0", () => KeyValue.Layout.Where(k => k.Name.Length == 1 && char.IsDigit(k.Name[0])).Select(k => k.Index)); return w;
    }
    void SetMode(int m) { foreach (int i in kv.Selected.ToList()) Edit.SetMode(s.Edit, s.Active, i, m); Touch(); Build(); }
    static readonly List<uint> ActVals = new uint[] { 0 }.Concat(HidOrder.Concat(new[] { 224, 225, 226, 227, 228, 229, 230 }).Select(h => KeyValue.Combo(0, h, 0))).Concat(KeyValue.Functions.Select(f => f.Value)).ToList();
    ComboBox ActionBox(int l, int i, string name) { uint cur = s.Edit.GetKey(Snap.Keys(s.Active, l), i); var vals = ActVals.Contains(cur) ? ActVals : ActVals.Concat(new[] { cur }).ToList(); return Combo(vals.Select(v => v == 0 ? "Nothing" : KeyValue.Name(v)), vals.IndexOf(cur), x => { foreach (int n in kv.Selected) s.Edit.SetKey(Snap.Keys(s.Active, l), n, vals[x]); Touch(); }, name); }

    FrameworkElement ModePanel(int i, int kind) {
      var e = s.Edit; if (kind == 0) return T("One action at the actuation point.", 12, true);
      if (kv.Selected.Count > 1 && kind != 0) return T("Select one key to edit its actions.", 12, true);
      if (kind == 3) return V(T("When held", 12, true), ActionBox(0, i, "When held"), M(T("When tapped", 12, true), 0, 8, 0, 0), ActionBox(1, i, "When tapped"), M(Slide("Counts as held after", 5, 100, 1, Math.Max(5, (int)e[Mg(5)][i]), v => (v * 10).ToString("0") + " ms", v => { e = s.Edit; e[Mg(5)][i] = (byte)v; Touch(); }), 0, 10, 0, 0));
      if (kind == 4 || kind == 5) return V(T(kind == 4 ? "Tap to hold this down, tap again to let go" : "Tap to start repeating, tap again to stop", 12, true), ActionBox(0, i, "Toggle action"));
      if (kind == 7) {
        var others = KeyValue.Layout.Where(k => k.Index != i).ToList(); int p = e[Mg(9)][i]; return V(T("Paired with (for example A and D)", 12, true), Combo(others.Select(k => Labels.Spoken(k.Index)), others.FindIndex(k => k.Index == p), x => { Edit.Pair(s.Edit, s.Active, i, others[x].Index); Touch(); Build(); }, "Paired key"), M(T("Some games ban this feature. Check the rules before using it online.", 12, true), 0, 8, 0, 0));
      }
      if (kind == 2) {
        var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.7, GridUnitType.Star) }); for (int c = 0; c < 4; c++) g.ColumnDefinitions.Add(new ColumnDefinition()); for (int r = 0; r < 5; r++) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        string[] pts = { "Start", "Bottom", "Rising", "Top" }, tips = { "Key passes the start depth going down", "Key reaches the bottom", "Key starts coming back up", "Key returns to the start depth" };
        for (int c = 0; c < 4; c++) { var t = T(pts[c], 11, true); t.ToolTip = tips[c]; t.Margin = new Thickness(4, 0, 0, 3); Grid.SetColumn(t, c + 1); g.Children.Add(t); }
        for (int r = 0; r < 4; r++) {
          int l = r; var a = ActionBox(r, i, "DKS action " + (r + 1)); a.Margin = new Thickness(0, 0, 0, 5); Grid.SetRow(a, r + 1); g.Children.Add(a); byte tb = e[Snap.Dks(s.Active)][i * 4 + r];
          for (int c = 0; c < 4; c++) { int cc = c; var x = Combo(new[] { "–", "Tap", "Hold", "Hold+" }, tb >> (2 * c) & 3, n => { var d = s.Edit[Snap.Dks(s.Active)]; d[i * 4 + l] = (byte)(d[i * 4 + l] & ~(3 << 2 * cc) | n << 2 * cc); Touch(); }, "Action " + (r + 1) + " at " + pts[c]); x.ToolTip = "Tap: press and release here. Hold: keep pressed until the next point. Hold+: keep pressed past the next point."; x.Margin = new Thickness(4, 0, 0, 5); Grid.SetRow(x, r + 1); Grid.SetColumn(x, c + 1); g.Children.Add(x); }
        }
        return V(g, Slide("Start depth", 10, 300, 5, e.U16(Mg(4), i), MmU, v => { s.Edit.SetU16(Mg(4), i, (int)v); Touch(); }));
      }
      return T("This key uses mode " + kind + ", which OpenFun60 can't edit. Choose another mode to replace it.", 12, true);
    }

    async void SetLive(bool on) { if (liveOn == on) return; liveOn = on; if (on) liveTimer.Start(); if (!on) travel = null; kv.InvalidateVisual(); var kb = s.Kb; if (kb != null) try { await Task.Run(() => kb.TravelReport(on)); } catch (Exception) { } }

    // ---------------------------------------------------------------- showing pressed keys
    // The keyboard reports how deep every physical key is, so this also sees Fn, disabled and remapped keys. Read only while this window is in front; nothing is stored.
    const int PressedAt = 40; int lastKey = -1; string lastSaid = ""; readonly HashSet<int> osDown = new HashSet<int>(); readonly Dictionary<int, int> until = new Dictionary<int, int>(); int stayUntil = Environment.TickCount + 60000;
    /// <summary>Somebody is using the window: keep watching for another minute. Afterwards the keyboard is left alone, so it can sleep.</summary>
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    /// <summary>IsActive can be true although another program is in front (Windows refused to bring us forward), so ask Windows itself.</summary>
    bool InFront { get { return s.Fake || IsActive && GetForegroundWindow() == new System.Windows.Interop.WindowInteropHelper(this).Handle; } }
    void Stay() { stayUntil = Environment.TickCount + 60000; if (!liveTimer.IsEnabled && (cfg.ShowPresses || liveOn)) liveTimer.Start(); }
    void ClearPresses() { until.Clear(); if (kv.Pressed.Count > 0) { kv.Pressed.Clear(); kv.InvalidateVisual(); } }
    int Physical(KeyEventArgs e) { int h = ToHid(e); if (h == 0 || !s.Connected) return -1; string m = Snap.Keys(s.Active, 0); var f = KeyValue.Layout.Where(k => s.Dev.GetKey(m, k.Index) == (uint)h << 16).ToList(); return f.Count == 1 ? f[0].Index : -1; }
    void SeenDown(object o, KeyEventArgs e) { Stay(); if (!cfg.ShowPresses || e.IsRepeat) return; int i = Physical(e); if (i >= 0) { osDown.Add(i); Update(null); } }
    void SeenUp(object o, KeyEventArgs e) { int i = Physical(e); if (i >= 0) { osDown.Remove(i); Update(null); } }

    async void LiveTick() {
      int now = Environment.TickCount; bool watch = cfg.ShowPresses && kbHost.Visibility == Visibility.Visible && InFront && now - stayUntil < 0;
      if (!watch && !liveOn) { if (kv.Pressed.Count > 0) Update(null); else liveTimer.Stop(); /* nothing to show: no timer at all */ return; }
      if (liveBusy || s.Busy || !s.Connected) return; liveBusy = true; var kb = s.Kb;
      try { var shared = fx.Depth; var t = shared != null && now - fx.DepthAt < 250 ? shared : await Task.Run(() => kb.LiveTravel()); if (liveOn) travel = t; if (watch) Update(t); if (liveOn) kv.InvalidateVisual(); }
      catch (Exception) { if (!liveOn) stayUntil = Environment.TickCount; /* asleep: wait until somebody uses the window or a key again */ }
      liveBusy = false;
    }
    /// <summary>Merges key depths and Windows key events; a quick tap stays lit for a moment so it can be seen.</summary>
    void Update(int[] depth) {
      int now = Environment.TickCount; var hit = new HashSet<int>(osDown); if (depth != null) foreach (var k in KeyValue.Layout) if (depth[k.Index] >= PressedAt) hit.Add(k.Index);
      if (hit.Count > 0) Stay(); var fresh = hit.Where(i => !kv.Pressed.Contains(i)).ToList(); foreach (int i in hit) until[i] = now + 220;
      foreach (int i in until.Where(x => x.Value - now < 0).Select(x => x.Key).ToList()) until.Remove(i);
      if (!kv.Pressed.SetEquals(until.Keys)) { kv.Pressed.Clear(); foreach (int i in until.Keys) kv.Pressed.Add(i); kv.InvalidateVisual(); }
      if (fresh.Count == 0) return;
      if (Page == "FX") { foreach (int i in fresh) fxPressed.Enqueue(i); return; }
      string m = Snap.Keys(s.Active, 0); Func<int, bool> isFn = i => (s.Edit.GetKey(m, i) & 0xFFFF) == 0x010A; int key = fresh.FirstOrDefault(i => !isFn(i)); if (key == 0) key = fresh[0]; int fn = hit.Where(i => i != key && isFn(i)) /* really held, not just still lit */.DefaultIfEmpty(-1).First();
      lastKey = key; string name = Labels.Spoken(key);
      if (fn >= 0) { uint v = s.Edit.GetKey(Snap.Fn(s.Edit["kbopt"][0] & 1, s.Edit["kbopt"][1] & 1), key); lastSaid = (Labels.Spoken(fn).ToLowerInvariant() == "fn" ? Labels.Spoken(fn) : "Fn (the " + Labels.Spoken(fn) + " key)") + " + " + name + ": " + (v == 0 ? "nothing assigned" : KeyValue.Name(v)); }
      else { string does = Edit.Mode(s.Edit, s.Active, key) != 0 ? Edit.ModeText(s.Edit, s.Active, key) : KeyValue.Name(s.Edit.GetKey(m, key)); lastSaid = "Last pressed: " + name + " key" + (does.ToLowerInvariant() == name.ToLowerInvariant() || !Labels.Has(key) && does == KeyValue.Name(KeyValue.Factory(key)) && s.Edit.GetKey(m, key) == KeyValue.Factory(key) ? "" : ", does " + does); }
      ShowLast();
    }
    void ShowLast() { lastText.Text = lastSaid == "" ? "Press a key to see it here" : lastSaid; lastText.Foreground = R(lastSaid == "" ? "Dim" : "Text"); pick.Visibility = lastKey >= 0 && Page != "Lighting" ? Visibility.Visible : Visibility.Collapsed; }

    async void Calibrate() {
      var kb = s.Kb; if (calibrating) { calibrating = false; EndCalibration(); return; }
      if (MessageBox.Show(this, "Take your hands off the keyboard, then click OK. The keyboard measures the released position for two seconds. After that you press every key down once.", "Calibrate switches", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
      if (await s.Run("Measuring the released position. Don't touch the keyboard", pr => kb.CalibrationStart())) { calibrating = true; builtFor = null; Refresh(); }
    }
    async void EndCalibration() { var kb = s.Kb; if (kb != null) await s.Run("Finishing calibration", pr => kb.CalibrationEnd()); builtFor = null; if (IsVisible) Refresh(); }

    // ================================================================ Lighting
    static string[] Fx { get { return Edit.Effects; } }
    static readonly int[] FxOrder = { 0, 1, 13, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 14, 15, 16, 17, 18, 19, 23, 24, 20, 22, 21 };
    TextBlock darkNote; Color brush = Color.FromRgb(0x86, 0xA3, 0xFF);
    bool? paintOff;
    /// <summary>Same rule as in the studio: a key that already has the colour is turned off, and dragging repeats what the first key got.</summary>
    void PaintKey(int i, bool erase = false) { var p = s.Edit["pic"]; if (paintOff == null) paintOff = erase || p[3 * i] == LedColor.ToLed(brush.R) && p[3 * i + 1] == LedColor.ToLed(brush.G) && p[3 * i + 2] == LedColor.ToLed(brush.B); var c = paintOff.Value ? Colors.Black : brush; p[3 * i] = LedColor.ToLed(c.R); p[3 * i + 1] = LedColor.ToLed(c.G); p[3 * i + 2] = LedColor.ToLed(c.B); Touch(); }
    FrameworkElement LightPage() {
      var led = s.Edit["led"]; int fx = led[0]; bool own = fx == 13;
      var list = new ListBox { Height = 246 }; foreach (int f in FxOrder) list.Items.Add(Fx[f]); list.SelectedIndex = Array.IndexOf(FxOrder, fx); list.Loaded += (o, e) => { if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem); };
      list.SelectionChanged += (o, e) => { if (list.SelectedIndex < 0) return; int f = FxOrder[list.SelectedIndex]; Dispatcher.BeginInvoke((Action)(() => { Edit.SetEffect(s.Edit, f); Touch(); Build(); })); };
      var mid = V(Head("Effect settings"), Check("Lights on", !Edit.LightsOff(s.Edit), b => { s.Edit["ledon"][0] = (byte)(b ? 0 : 1); Touch(); Build(); }, "Saved for this profile. When off, no effect or colour is visible. Fn+L switches the lights only until you change the profile."), Slide("Brightness", 0, 4, 1, led[2], v => v.ToString("0") + " of 4", v => { s.Edit["led"][2] = (byte)v; if (darkNote != null) darkNote.Visibility = v == 0 && s.Edit["led"][0] != 0 ? Visibility.Visible : Visibility.Collapsed; Touch(); }), Slide("Speed", 0, 4, 1, 4 - Math.Min(4, (int)led[1]), v => v.ToString("0") + " of 4", v => { s.Edit["led"][1] = (byte)(4 - v); Touch(); }));
      var ways = Edit.Directions(fx); if (ways != null) mid.Children.Add(V(T("Direction", 12, true), Combo(ways, Math.Min(ways.Length - 1, led[3] >> 4), x => { var l = s.Edit["led"]; l[3] = (byte)(l[3] & 15 | x << 4); Touch(); }, "Direction")));
      if (fx == 20 || fx == 22) mid.Children.Add(M(T(live.Problem ?? "Follows whatever your PC is playing. OpenFun60 has to stay running (the tray is enough). Nothing is recorded.", 12, true), 0, 10, 0, 0));
      if (fx == 21) mid.Children.Add(M(T(live.Problem ?? "Shows the average colour of your main screen. OpenFun60 has to stay running (the tray is enough).", 12, true), 0, 10, 0, 0));
      var dark = M(T("Brightness is 0, so the lights stay off. Raise it to see this effect.", 12), 0, 8, 0, 0); dark.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x5C)); dark.Visibility = led[2] == 0 && fx != 0 ? Visibility.Visible : Visibility.Collapsed; darkNote = dark; mid.Children.Add(dark);
      mid.Children.Add(M(T("Every profile has its own light. The app sets it when you switch, so keep it running in the tray.", 12, true), 0, 12, 0, 0));
      FrameworkElement col;
      if (own) col = V(Head("Paint keys"), ColorPicker(brush, c => brush = c), M(T("Click a key to colour it, click it again to turn it off. Drag to do several.", 12, true), 0, 8, 0, 8), H(M(Btn("Fill all", () => { paintOff = false; foreach (var k in KeyValue.Layout) PaintKey(k.Index); }), 0, 0, 8, 0), Btn("Clear all", () => { Array.Clear(s.Edit["pic"], 0, 378); Touch(); })));
      else { bool rainbow = Edit.IsRainbow(led); var pick = ColorPicker(Color.FromRgb(LedColor.ToScreen(led[4]), LedColor.ToScreen(led[5]), LedColor.ToScreen(led[6])), c => { var l = s.Edit["led"]; l[4] = LedColor.ToLed(c.R); l[5] = LedColor.ToLed(c.G); l[6] = LedColor.ToLed(c.B); Touch(); }); pick.IsEnabled = !rainbow; pick.Opacity = rainbow ? .4 : 1; col = V(Head("Colour"), Check("Rainbow colours", rainbow, b => { var l = s.Edit["led"]; Edit.SetRainbow(l, b); Touch(); Build(); }), pick); if (fx == 0 || fx == 3 || fx == 21) col.IsEnabled = false; }
      var main = Cols(new[] { 1, 1.1, 1.3 }, V(Head("Effect"), list), mid, col); return V(main, M(T("The FX page shows previews of all effects.", 12, true), 4, 12, 0, 0));
    }
    static StackPanel ColorPicker(Color c, Action<Color> set) {
      var sw = new Border { Height = 28, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(c), Margin = new Thickness(0, 0, 8, 0) }; var hex = new TextBox { Text = c.ToString().Substring(3), Width = 82, MaxLength = 6 }; System.Windows.Automation.AutomationProperties.SetName(hex, "Hex colour");
      var sl = new Slider[3]; bool busy = false; var p = new StackPanel(); Action<Color, bool> show = (x, fromHex) => { busy = true; c = x; sw.Background = new SolidColorBrush(x); if (!fromHex) hex.Text = x.ToString().Substring(3); sl[0].Value = x.R; sl[1].Value = x.G; sl[2].Value = x.B; busy = false; set(x); };
      var pal = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) }; foreach (var h in new[] { "FFFFFF", "FF0000", "FF6A00", "FFC800", "30FF00", "00FFB0", "00B4FF", "0030FF", "8A00FF", "FF00B0", "000000" }) { var x = (Color)ColorConverter.ConvertFromString("#" + h); var b = new Button { Width = 25, Height = 25, Padding = new Thickness(0), Margin = new Thickness(0, 0, 6, 4), Background = new SolidColorBrush(x), ToolTip = "#" + h }; System.Windows.Automation.AutomationProperties.SetName(b, "Colour #" + h); b.Click += (o, e) => show(x, false); pal.Children.Add(b); }
      p.Children.Add(pal); var d = new DockPanel { Margin = new Thickness(0, 0, 0, 6) }; DockPanel.SetDock(hex, Dock.Right); d.Children.Add(hex); d.Children.Add(sw); p.Children.Add(d);
      for (int i = 0; i < 3; i++) { sl[i] = new Slider { Maximum = 255, SmallChange = 1, LargeChange = 16, Value = i == 0 ? c.R : i == 1 ? c.G : c.B }; System.Windows.Automation.AutomationProperties.SetName(sl[i], "Red Green Blue".Split(' ')[i]); sl[i].ValueChanged += (o, e) => { if (!busy) show(Color.FromRgb((byte)sl[0].Value, (byte)sl[1].Value, (byte)sl[2].Value), false); }; var l = T("RGB"[i].ToString(), 12, true); l.Width = 16; l.VerticalAlignment = VerticalAlignment.Center; var r = new DockPanel(); r.Children.Add(l); r.Children.Add(sl[i]); p.Children.Add(r); }
      hex.TextChanged += (o, e) => { int v; if (!busy && hex.Text.Length == 6 && int.TryParse(hex.Text, System.Globalization.NumberStyles.HexNumber, null, out v)) show(Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v), true); }; return p;
    }

    // ================================================================ Macros
    int macroSel;
    void PutMacro(int n, int repeat, List<MacroEvent> ev) {
      try { Edit.SetMacro(s.Edit, n, repeat, ev); } catch (DeviceException ex) { s.Error = ex.Message; Refresh(); return; }
      s.Error = null; Touch();
    }
    FrameworkElement MacroPage() {
      if (!Model.Current.Tested) return Cols(new[] { 1.0 }, V(Head("Macros"), T("Not available on the " + Model.Current + " yet. Storing macros depends on a firmware quirk that has only been checked on one model.", 13, true)));
      int rep; var ev = Macros.Decode(s.Edit[Snap.Macro(Macros.Slots[macroSel])], out rep); int repeat = rep;
      var left = new ListBox { Height = 400 }; for (int n = 0; n < Macros.Slots.Length; n++) { int r; var e0 = Macros.Decode(s.Edit[Snap.Macro(Macros.Slots[n])], out r); left.Items.Add("Macro " + (n + 1) + (e0.Count == 0 ? "  (empty)" : "  " + Preview(e0))); }
      left.SelectedIndex = macroSel; left.SelectionChanged += (o, e) => { if (left.SelectedIndex >= 0) { StopRecording(); macroSel = left.SelectedIndex; Dispatcher.BeginInvoke((Action)Build); } };
      var steps = new ListBox { Height = 300, SelectionMode = SelectionMode.Extended }; Action show = () => { steps.Items.Clear(); foreach (var x in ev) steps.Items.Add(x.ToString()); if (steps.Items.Count > 0 && recEvents != null) steps.ScrollIntoView(steps.Items[steps.Items.Count - 1]); }; show();
      Button rec = null; rec = Btn("Record", () => {
        if (recEvents != null) { StopRecording(); return; }
        ev = new List<MacroEvent>(); recEvents = ev; recWatch.Reset(); rec.Content = "Stop recording"; rec.Background = new SolidColorBrush(Color.FromRgb(0xE0, 0x5A, 0x5A)); show(); steps.Focus(); recChanged = show;
        recDone = () => { recDone = null; recChanged = null; var held = ev.Where(x => x.Down).Select(x => x.Hid).Distinct().Where(h => ev.Last(x => x.Hid == h).Down).ToList(); foreach (int h in held) ev.Add(new MacroEvent(h, false, 0)); PutMacro(macroSel, repeat, ev); Build(); };
      }, true);
      var mid = V(Head("Steps of macro " + (macroSel + 1)), steps, M(H(M(rec, 0, 0, 8, 0), M(Btn("Delete selected", () => { var idx = steps.SelectedItems.Cast<object>().Count(); if (idx == 0) return; var keep = new List<MacroEvent>(); for (int n = 0; n < ev.Count; n++) if (!((ListBoxItem)steps.ItemContainerGenerator.ContainerFromIndex(n) ?? new ListBoxItem()).IsSelected) keep.Add(ev[n]); PutMacro(macroSel, repeat, keep); Build(); }), 0, 0, 8, 0), Btn("Clear", () => { PutMacro(macroSel, 1, new List<MacroEvent>()); Build(); })), 0, 12, 0, 0));
      var text = new TextBox { AcceptsReturn = true, Height = 66, TextWrapping = TextWrapping.Wrap }; System.Windows.Automation.AutomationProperties.SetName(text, "Text to type"); var wait = new TextBox { Width = 80, Text = "20" }; System.Windows.Automation.AutomationProperties.SetName(wait, "Wait in milliseconds");
      int bytes = 2 + ev.Sum(x => x.Delay >= 1 && x.Delay <= 127 ? 2 : 4);
      var right = V(Head("Options"), Slide("Repeat", 1, 50, 1, Math.Min(50, repeat), v => v.ToString("0") + "×", v => { repeat = (int)v; if (ev.Count > 0) PutMacro(macroSel, repeat, ev); }), M(T("Set the wait after every step (ms)", 12, true), 0, 6, 0, 4), H(M(wait, 0, 0, 8, 0), Btn("Apply", () => { int w; if (int.TryParse(wait.Text, out w)) { foreach (var x in ev) x.Delay = Math.Max(0, Math.Min(60000, w)); PutMacro(macroSel, repeat, ev); Build(); } })),
        M(T("Or type out a text (US layout)", 12, true), 0, 14, 0, 4), text, M(Btn("Create from text", () => { PutMacro(macroSel, 1, Macros.FromText(text.Text.Replace("\r", ""))); if (s.Error == null) Build(); }), 0, 8, 0, 12), T("Memory used: " + bytes + " of 254 bytes", 12, true), M(T("Put a macro on a key on the Keys page, under Macros. Don't store passwords here: macros can be read by any program.", 12, true), 0, 10, 0, 0));
      return Cols(new[] { 1, 1.4, 1.1 }, V(Head("Macros"), left), mid, right);
    }

    // ================================================================ Settings
    static readonly int[] SleepV = { 0, 60, 120, 300, 600, 900, 1200, 1800, 3600, 7200 };
    static string SleepN(int v) { return v == 0 ? "Never" : v < 60 ? v + " seconds" : v % 60 != 0 ? v + " seconds" : v < 3600 ? v / 60 + " minute" + (v == 60 ? "" : "s") : v / 3600 + " hour" + (v == 3600 ? "" : "s"); }
    FrameworkElement SleepBox(string label, int off) { int cur = BitConverter.ToUInt16(s.Edit["sleep"], off); var v = SleepV.Concat(new[] { cur }).Distinct().OrderBy(x => x).ToList(); var c = Combo(v.Select(SleepN), v.IndexOf(cur), x => { Array.Copy(BitConverter.GetBytes((ushort)v[x]), 0, s.Edit["sleep"], off, 2); Touch(); }, label); c.Margin = new Thickness(0, 3, 0, 10); return V(T(label, 12, true), c); }
    bool AnyShortcut { get { return Enumerable.Range(0, 4).Any(p => Shortcuts.Of(s.Dev, p).Count > 0); } }
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static bool Autostart { get { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("OpenFun60") != null; } set { using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey)) if (value) k.SetValue("OpenFun60", "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\" --tray"); else k.DeleteValue("OpenFun60", false); } }

    /// <summary>For people who switch profiles by accident. Shortcuts can be set again in the profile list.</summary>
    Button RemoveShortcuts() { var b = Btn("Remove all profile shortcuts", async () => { if (MessageBox.Show(this, "Remove the Fn shortcuts of all profiles? You can then switch only in OpenFun60. Each one can be set again in the profile list.", "Remove shortcuts", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK) return; for (int p = 0; p < 4; p++) if (Shortcuts.Of(s.Dev, p).Count > 0 && !await s.SetShortcut(p, null, -1)) break; Build(); }); b.IsEnabled = AnyShortcut; b.ToolTip = "Against switching by accident, which makes your own keys seem to vanish"; return b; }
    FrameworkElement SettingsPage() {
      var e = s.Edit;
      var a = V(Head("Protect my settings"),
        M(RemoveShortcuts(), 0, 0, 0, 10),
        Check("Always return to " + ProfileNames.Say(cfg.LockProfile < 0 ? s.Active : cfg.LockProfile), cfg.LockProfile >= 0, b => { cfg.LockProfile = b ? s.Active : -1; cfg.Save(); Build(); }, "If the keyboard switches profile by itself, OpenFun60 switches back. Needs OpenFun60 in the tray."),
        Check("Restore lost settings automatically", cfg.AutoRestore, b => { cfg.AutoRestore = b; cfg.Save(); }, "On connect, compares the keyboard with its last saved state and puts back what is missing. Leave off if you also use another configurator."),
        M(Btn("Copy " + ProfileNames.Say(s.Active) + " to all profiles", CopyAll), 0, 4, 0, 6), T("Then an accidental switch changes nothing.", 12, true),
        M(Btn("Reset this profile's keys to factory", () => { s.Edit[Snap.Keys(s.Active, 0)] = (byte[])KeyValue.FactoryMap.Clone(); Touch(); s.Info = "Factory keys loaded. Click Save to keyboard to apply."; Refresh(); }), 0, 12, 0, 0));
      var b2 = V(Head("Keyboard"), T("System", 12, true), M(Combo(new[] { "Windows", "Mac" }, e["kbopt"][0] & 1, x => { s.Edit["kbopt"][0] = (byte)x; Touch(); }, "System"), 0, 3, 0, 10),
        Slide("Rapid Trigger stability", 0, 4, 1, Math.Min(4, (int)e["kbopt"][3]), v => (v * 25).ToString("0") + "%", v => { s.Edit["kbopt"][3] = (byte)v; Touch(); }, "Higher filters out jitter, lower reacts faster."),
        Slide("Debounce", 0, 10, 1, Math.Min(10, (int)e["debounce"][0]), v => v.ToString("0"), v => { s.Edit["debounce"][0] = (byte)v; Touch(); }, "Raise only if a key types twice."), Slide("Low battery warning", 5, 50, 5, Math.Max(5, (int)e["lowbatt"][0]), v => v.ToString("0") + "%", v => { s.Edit["lowbatt"][0] = (byte)v; Touch(); }));
      var c = V(Head("Sleep on " + ProfileNames.Say(s.Active)), SleepBox("Lights off, Bluetooth", 0), SleepBox("Lights off, 2.4 GHz", 2), SleepBox("Deep sleep, Bluetooth", 4), SleepBox("Deep sleep, 2.4 GHz", 6));
      var d = V(Head("App"), Check("Start with Windows (in the tray)", !s.Fake && Autostart, b => { if (!s.Fake) Autostart = b; }), Check("Show the keys I press on the on-screen keyboard", cfg.ShowPresses, b => { cfg.ShowPresses = b; cfg.Save(); Stay(); lastSaid = ""; lastKey = -1; ClearPresses(); }, "Only while this window is in front. Nothing is recorded. Uses a little more keyboard battery over the dongle."), Check("Keep running in the tray when closed", cfg.CloseToTray, b => { cfg.CloseToTray = b; cfg.Save(); }), T("OpenFun60 has no account, no telemetry and no network access. It doesn't include firmware flashing.", 12, true));
      var g = Cols(new[] { 1.35, 1, 1 }, a, b2, c); var bottom = Cols(new[] { 1.35, 1 }, AppsCard(), d); bottom.Margin = new Thickness(0, 12, 0, 0); return V(g, bottom);
    }
    void CopyAll() {
      if (MessageBox.Show(this, "Copy the key assignments of " + ProfileNames.Say(s.Active) + " over the other three profiles? A backup is kept, so you can go back.", "Copy profile", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
      foreach (int p in Enumerable.Range(0, 4)) if (p != s.Active) {
        Edit.CopyProfile(s.Edit, s.Active, p);
      }
      s.Info = "Copied. Click Save to keyboard to apply."; kv.InvalidateVisual(); Refresh();
    }

    void Rename(int p) {
      var box = new TextBox { Text = ProfileNames.Has(p) ? ProfileNames.Say(p) : "", MaxLength = ProfileNames.MaxLength, Margin = new Thickness(0, 6, 0, 0) }; System.Windows.Automation.AutomationProperties.SetName(box, "Profile name"); var err = T("", 12); err.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x9A, 0x9A));
      var w = new Window { Owner = this, Title = "Rename profile " + (p + 1), Width = 340, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, Background = R("Panel"), Foreground = R("Text"), FontFamily = FontFamily, FontSize = 13 };
      Action ok = () => { try { if (box.Text.Trim() != "") Shelf.Clean(box.Text, ProfileNames.Plain(p) ?? "Profile " + (p + 1)); string was = AppRules.NameOf(p); ProfileNames.Set(p, box.Text); AppRules.Renamed(was, AppRules.NameOf(p)); w.Close(); } catch (ArgumentException ex) { err.Text = ex.Message; } catch (IOException ex) { err.Text = ex.Message; } };
      box.KeyDown += (o, e) => { if (e.Key == Key.Enter) { e.Handled = true; ok(); } else if (e.Key == Key.Escape) w.Close(); };
      w.Content = M(V(T("Name for profile " + (p + 1) + " (leave empty for the number)"), box, err, M(H(M(Btn("Rename", ok, true), 0, 0, 8, 0), Btn("Cancel", () => w.Close())), 0, 10, 0, 0)), 18, 16, 18, 18);
      w.Loaded += (o, e) => { box.Focus(); box.SelectAll(); }; w.ShowDialog(); builtFor = null; Refresh();
    }

    // ================================================================ Backups
    FrameworkElement BackupPage() {
      var files = Store.Backups(); var list = new ListBox { Height = 400 }; foreach (var f in files) { string n = Path.GetFileNameWithoutExtension(f); list.Items.Add(n.Length > 19 && n[10] == ' ' ? n.Substring(0, 10) + "  " + n.Substring(11, 8).Replace('-', ':') + "   " + n.Substring(20) : n); }
      var info = T("Select a backup to see what restoring it would change.", 13, true); Snap chosen = null; Button go = null;
      Action<string> load = f => { try { chosen = Snap.Load(f); if (chosen.ModelId != s.Kb.Id) throw new InvalidDataException("it is from a different keyboard model."); var d = chosen.Diff(s.Dev); info.Text = d.Count == 0 ? "Same as the keyboard's current settings." : "Restoring would change: " + string.Join(", ", d.Select(Snap.Friendly).Distinct()) + "."; go.IsEnabled = d.Count > 0; } catch (Exception ex) { chosen = null; go.IsEnabled = false; info.Text = "Can't read this file: " + ex.Message; } };
      go = Btn("Restore this backup", async () => { if (chosen == null) return; if (s.Pending.Count > 0 && MessageBox.Show(this, "Unsaved changes will be discarded. Continue?", "Restore", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return; await s.Restore(chosen); }, true); go.IsEnabled = false;
      list.SelectionChanged += (o, e) => { if (list.SelectedIndex >= 0) load(files[list.SelectedIndex]); };
      var import = Btn("Open a backup file…", () => { var d = new Microsoft.Win32.OpenFileDialog { Filter = "Backups (*.json)|*.json" }; if (d.ShowDialog(this) == true) { list.SelectedIndex = -1; load(d.FileName); } });
      var right = V(Head("Restore"), info, M(go, 0, 14, 0, 0), M(Head("Create"), 0, 24, 0, 10), M(Btn("Back up now", async () => { if (s.Pending.Count > 0) { s.Info = "Save or discard your changes first."; Refresh(); } else if (await s.BackupNow()) { builtFor = null; Refresh(); } }), 0, 0, 0, 8), M(import, 0, 0, 0, 8), Btn("Open backup folder", () => { Directory.CreateDirectory(Store.BackupDir); Process.Start("explorer.exe", "\"" + Store.BackupDir + "\""); }), M(T("A backup is also made on first connection and after every save. The newest 40 automatic ones are kept.", 12, true), 0, 14, 0, 0));
      return Cols(new[] { 1.5, 1 }, V(Head("Backups"), files.Count == 0 ? (FrameworkElement)T("None yet.", 13, true) : list), right);
    }
  }
}
