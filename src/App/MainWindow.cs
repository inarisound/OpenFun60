using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace OpenFun60 {
  public sealed partial class MainWindow : Window {
    readonly Session s; readonly Settings cfg; readonly LiveLight live; readonly EffectRunner fx;
    readonly KeyboardView kv = new KeyboardView(); readonly ContentControl page = new ContentControl(); readonly Border kbHost, banner, layerHost;
    readonly TextBlock status = T("", 13), bannerText = T("", 13), pending = T("", 13); readonly WrapPanel bannerButtons = new WrapPanel(); readonly StackPanel profiles = H(), layers = H(), lastRow = H(); readonly TextBlock lastText = T("", 13); readonly ProgressBar bar;
    readonly Button save, discard, pick; readonly TextBlock empty = T("", 15); readonly Grid work = new Grid(); readonly List<RadioButton> navs = new List<RadioButton>();
    public string Page = "Keys"; int layer; Snap builtFor; int builtProfile = -1; bool vendor; readonly DispatcherTimer vendorTimer, liveTimer, fxTimer; bool liveOn, liveBusy; int[] travel; bool calibrating;

    public MainWindow(Session s, Settings cfg, LiveLight live, EffectRunner fx, BatteryWatch battery, AppWatch apps) {
      Apps = apps; Action ac = () => { if (Page == "Settings") builtFor = null; Refresh(); }; apps.Changed += ac; Closed += (o, e) => apps.Changed -= ac;
      Battery = battery; Action bat = () => { if (Page == "Battery") { builtFor = null; Refresh(); } }; battery.Changed += bat; Closed += (o, e) => battery.Changed -= bat;
      this.fx = fx; this.s = s; this.cfg = cfg; this.live = live;
      Title = "OpenFun60"; Width = 1120; Height = 820; MinWidth = 1030; MinHeight = 640; Background = R("Bg"); Foreground = R("Text"); FontFamily = new FontFamily("Segoe UI"); FontSize = 13; UseLayoutRounding = true; WindowStartupLocation = WindowStartupLocation.CenterScreen;
      Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/app.ico")); TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
      if (Height > SystemParameters.WorkArea.Height) Height = SystemParameters.WorkArea.Height - 20;

      var root = new DockPanel(); Content = root;
      var top = new DockPanel { Margin = new Thickness(18, 12, 18, 8) }; DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
      var nav = H(); foreach (var n in new[] { "Keys", "Performance", "Lighting", "FX", "Macros", "Battery", "Settings", "Backups" }) { string id = n; var r = Radio(n, "nav", n == Page, () => Go(id)); navs.Add(r); nav.Children.Add(r); }
      top.Children.Add(nav); DockPanel.SetDock(profiles, Dock.Right); profiles.HorizontalAlignment = HorizontalAlignment.Right; ProfileButton(); top.Children.Add(profiles);

      var foot = new Border { Background = R("Panel"), Padding = new Thickness(18, 9, 18, 9) }; DockPanel.SetDock(foot, Dock.Bottom); root.Children.Add(foot);
      var fd = new DockPanel(); foot.Child = fd; save = Btn("Save to keyboard", async () => await s.Apply(), true); discard = Btn("Discard", () => s.Discard()); save.Margin = new Thickness(8, 0, 0, 0);
      var fr = H(pending, discard, save); pending.VerticalAlignment = VerticalAlignment.Center; pending.Margin = new Thickness(0, 0, 14, 0); DockPanel.SetDock(fr, Dock.Right); fd.Children.Add(fr);
      bar = new ProgressBar { Width = 130, Height = 5, Maximum = 1, Margin = new Thickness(0, 0, 12, 0), Foreground = R("Accent"), Background = R("Line"), BorderThickness = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
      status.VerticalAlignment = VerticalAlignment.Center; status.TextTrimming = TextTrimming.CharacterEllipsis; fd.Children.Add(H(bar, status));

      var bd = new DockPanel(); DockPanel.SetDock(bannerButtons, Dock.Right); bd.Children.Add(bannerButtons); bannerText.TextWrapping = TextWrapping.Wrap; bannerText.VerticalAlignment = VerticalAlignment.Center; bd.Children.Add(bannerText);
      banner = new Border { Child = bd, CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 9, 9, 9), Margin = new Thickness(18, 2, 18, 8) }; DockPanel.SetDock(banner, Dock.Top); root.Children.Add(banner);
      empty.HorizontalAlignment = HorizontalAlignment.Center; empty.VerticalAlignment = VerticalAlignment.Center; empty.TextAlignment = TextAlignment.Center; empty.TextWrapping = TextWrapping.Wrap; empty.MaxWidth = 520; empty.Foreground = R("Dim");
      var lr = new DockPanel(); DockPanel.SetDock(lastRow, Dock.Right); lastText.VerticalAlignment = VerticalAlignment.Center; lastText.TextWrapping = TextWrapping.NoWrap; pick = Btn("Select it", () => { if (lastKey >= 0) kv.Select(new[] { lastKey }); }); pick.Padding = new Thickness(10, 4, 10, 4); pick.Margin = new Thickness(10, 0, 0, 0); pick.Focusable = false; lastRow.Children.Add(lastText); lastRow.Children.Add(pick); lastRow.MinHeight = 31; lr.Children.Add(lastRow); lr.Children.Add(layers); pick.Visibility = Visibility.Collapsed;
      layerHost = new Border { Child = lr, Margin = new Thickness(18, 0, 18, 6) };
      kbHost = new Border { Child = kv, Background = R("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 12, 12, 8), Margin = new Thickness(18, 0, 18, 10) };
      SizeChanged += (o, e) => kbHost.MaxHeight = Math.Max(190, Math.Min(400, ActualHeight - 500));
      fxHost = new Border { Margin = new Thickness(18, 0, 18, 10) }; DockPanel.SetDock(fxHost, Dock.Top); var col = new DockPanel(); DockPanel.SetDock(layerHost, Dock.Top); DockPanel.SetDock(kbHost, Dock.Top); col.Children.Add(layerHost); col.Children.Add(kbHost); col.Children.Add(fxHost);
      col.Children.Add(new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(18, 0, 18, 12), Focusable = false }); work.Children.Add(col); var g = new Grid(); g.Children.Add(empty); g.Children.Add(work); root.Children.Add(g);

      kv.Look = Look; kv.SelectionChanged += () => Build(); kv.Painted += (i, erase) => { if (Studio) StudioPaint(i, erase); else PaintKey(i, erase); }; kv.PaintStarted += () => { if (Studio) StrokeBegins(); else paintOff = null; }; kv.PaintEnded += () => { if (Studio) Build(); }; PreviewKeyDown += StudioKeys; kv.Select(new[] { 9 });
      Activated += (o, e) => Dispatcher.BeginInvoke((Action)(() => s.WindowActive = InFront), DispatcherPriority.Background); Deactivated += (o, e) => s.WindowActive = false; Closed += (o, e) => s.WindowActive = false; Action fc = () => { if (Page == "FX") { builtFor = null; Refresh(); } }; fx.Changed += fc; Closed += (o, e) => fx.Changed -= fc; Action ch = () => Refresh(); s.Changed += ch; PreviewKeyDown += SeenDown; PreviewKeyUp += SeenUp; PreviewKeyDown += OnRecordDown; PreviewKeyUp += OnRecordUp; Activated += (o, e) => Stay(); PreviewMouseMove += (o, e) => { Stay(); if (!s.WindowActive && InFront) s.WindowActive = true; }; Deactivated += (o, e) => { osDown.Clear(); ClearPresses(); }; Deactivated += (o, e) => StopRecording();
      vendorTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) }; vendorTimer.Tick += (o, e) => { if (InFront) CheckVendor(); else s.WindowActive = false; }; vendorTimer.Start(); Activated += (o, e) => CheckVendor(); CheckVendor();
      liveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) }; liveTimer.Tick += (o, e) => LiveTick(); fxTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) }; fxTimer.Tick += (o, e) => FxTick(); Activated += (o, e) => FxWatch();
      Closed += (o, e) => { s.Changed -= ch; vendorTimer.Stop(); liveTimer.Stop(); fxTimer.Stop(); SetLive(false); if (calibrating) { calibrating = false; EndCalibration(); } };
      Refresh();
    }
    async void CheckVendor() { if (s.Fake) return; bool v = await Task.Run(() => Store.VendorRunning()); if (v != vendor) { vendor = v; Refresh(); } }
    public bool CanClose() {
      if (EditorOpen && dirty) { var a = MessageBox.Show(this, "The " + Thing + " you are making isn't saved yet. Close without saving it?", "Not saved yet", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No); if (a != MessageBoxResult.Yes) return false; }
      if (s.Pending.Count == 0) return true;
      var r = MessageBox.Show(this, "You have changes that aren't on the keyboard yet. Close and discard them?", "Unsaved changes", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
      if (r == MessageBoxResult.Yes) { s.Discard(); return true; } return false;
    }

    // ---------------------------------------------------------------- small UI helpers
    static Brush R(string k) { return (Brush)Application.Current.Resources[k]; }
    static TextBlock T(string t, double size = 13, bool dim = false) { var b = new TextBlock { Text = t, FontSize = size, TextWrapping = TextWrapping.Wrap }; if (dim) b.Foreground = R("Dim"); return b; }
    static TextBlock Head(string t) { return new TextBlock { Text = t, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) }; }
    static StackPanel H(params UIElement[] c) { var p = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var x in c) p.Children.Add(x); return p; }
    static StackPanel V(params UIElement[] c) { var p = new StackPanel(); foreach (var x in c) if (x != null) p.Children.Add(x); return p; }
    static T1 M<T1>(T1 e, double l, double t, double r, double b) where T1 : FrameworkElement { e.Margin = new Thickness(l, t, r, b); return e; }
    static Button Btn(string t, Action a, bool primary = false) { var b = new Button { Content = t }; if (primary) { b.Background = R("Accent"); b.Foreground = R("Bg"); b.FontWeight = FontWeights.SemiBold; } b.Click += (o, e) => a(); return b; }
    static RadioButton Radio(string t, string group, bool on, Action a) { var r = new RadioButton { Content = t, GroupName = group, IsChecked = on, Margin = new Thickness(0, 0, 3, 0) }; r.Checked += (o, e) => a(); return r; }
    static CheckBox Check(string t, bool on, Action<bool> a, string tip = null) { var c = new CheckBox { Content = T(t), IsChecked = on, Margin = new Thickness(0, 0, 0, 11), ToolTip = tip }; c.Click += (o, e) => a(c.IsChecked == true); return c; }
    static ComboBox Combo(IEnumerable<string> items, int sel, Action<int> a, string name = null) { var c = new ComboBox(); foreach (var i in items) c.Items.Add(i); c.SelectedIndex = sel; c.SelectionChanged += (o, e) => { if (c.SelectedIndex >= 0) a(c.SelectedIndex); }; if (name != null) System.Windows.Automation.AutomationProperties.SetName(c, name); return c; }
    static FrameworkElement Slide(string label, double min, double max, double step, double val, Func<double, string> fmt, Action<double> a, string tip = null) {
      var v = T(fmt(val)); v.HorizontalAlignment = HorizontalAlignment.Right; var sl = new Slider { Minimum = min, Maximum = max, Value = val, SmallChange = step, LargeChange = step * 5, TickFrequency = step, IsSnapToTickEnabled = true }; System.Windows.Automation.AutomationProperties.SetName(sl, label);
      sl.ValueChanged += (o, e) => { v.Text = fmt(sl.Value); a(sl.Value); }; var g = new Grid(); g.Children.Add(T(label, 13, true)); g.Children.Add(v); var p = V(g, sl); p.Margin = new Thickness(0, 0, 0, 8); if (tip != null) p.ToolTip = tip; return p;
    }
    static Border Card(FrameworkElement c) { return new Border { Child = c, Background = R("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(18, 15, 18, 15) }; }
    static Grid Cols(double[] w, params FrameworkElement[] c) { var g = new Grid(); for (int i = 0; i < c.Length; i++) { g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w[i], GridUnitType.Star) }); var b = Card(c[i]); b.Margin = new Thickness(i == 0 ? 0 : 6, 0, i == c.Length - 1 ? 0 : 6, 0); Grid.SetColumn(b, i); g.Children.Add(b); } return g; }
    static readonly Color KeyC = Color.FromRgb(0x2B, 0x30, 0x3A);

    // ---------------------------------------------------------------- frame
    public void Go(string id) { StopRecording(); Page = id; foreach (var n in navs) if ((string)n.Content == id && n.IsChecked != true) n.IsChecked = true; if (id != "Performance") SetLive(false); s.Info = null; builtFor = null; Refresh(); }
    void Touch() { s.Info = null; kv.InvalidateVisual(); Refresh(); }

    public void Refresh() {
      bool on = s.Connected; work.Visibility = on ? Visibility.Visible : Visibility.Collapsed; empty.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
      empty.Text = s.Busy ? s.BusyText + "…" : s.Kb != null ? "This keyboard isn't supported." : (s.DongleOnly ? "The dongle is here, but the keyboard doesn't answer.\n\nPress a key to wake it, or connect the USB-C cable." : "Connect the keyboard with its USB-C cable or its 2.4 GHz dongle.\n\nSettings are saved in the keyboard, so afterwards they also work over Bluetooth.");
      work.IsEnabled = !s.Busy; var pend = s.Pending; discard.IsEnabled = on && !s.Busy && pend.Count > 0; save.IsEnabled = discard.IsEnabled && Model.Current.Allowed;
      pending.Text = !on || pend.Count == 0 ? "" : "Not saved yet: " + string.Join(", ", pend.Select(Snap.Friendly).Distinct().Take(2)) + (pend.Select(Snap.Friendly).Distinct().Count() > 2 ? " and more" : "");
      bar.Visibility = s.Busy ? Visibility.Visible : Visibility.Collapsed; bar.Value = s.Progress;
      string bat = s.Percent >= 0 ? "Battery " + s.Percent + "%" + (s.Charging == 1 ? ", charging" : s.Charging == 2 ? ", full" : "") + "   " : "";
      string facts = !on ? "" : bat + (s.Kb.Wireless ? "Wireless 2.4 GHz" : "USB") + "   " + (Model.Current.Tested ? "" : Model.Current + "   ") + "Firmware v" + s.Kb.Firmware.ToString("X");
      status.Text = !on ? s.Busy ? s.BusyText : "Not connected" : facts + (s.Busy ? "   " + s.BusyText : s.Info != null && pending.Text == "" ? "   " + s.Info : ""); status.ToolTip = status.Text + (on && s.Kb.BatteryUnknown ? "\nThe keyboard only tells the battery level over the dongle." : "");

      ProfileState(on);

      bannerButtons.Children.Clear(); banner.Visibility = Visibility.Visible; banner.Background = new SolidColorBrush(Color.FromRgb(0x4A, 0x38, 0x1C));
      if (s.Error != null) { bannerText.Text = s.Error; banner.Background = new SolidColorBrush(Color.FromRgb(0x55, 0x26, 0x2B)); bannerButtons.Children.Add(Btn("Dismiss", () => { s.Error = null; Refresh(); })); }
      else if (on && !Model.Current.Allowed) {
        bannerText.Text = Model.Current.Why + " You can look around; nothing is changed until you allow it.";
        var yes = Btn("Allow changes", () => {
          if (MessageBox.Show(this, Model.Current.Why + "\n\nEvery change is read back and checked, and a full backup is made first. Still, something could go wrong that a backup can't undo. Macros and calibration stay off.\n\nAllow OpenFun60 to change this keyboard, at your own risk?", "Untested model", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
          try { Model.Current.Allow(); s.Reconnect(); } catch (Exception ex) { s.Error = ex.Message; Refresh(); }
        }, true); yes.IsEnabled = !s.Busy; bannerButtons.Children.Add(yes);
      } else if (on && s.Lost.Count > 0) {
        bannerText.Text = "The keyboard differs from its last saved state: " + string.Join(", ", s.Lost.Select(Snap.Friendly).Distinct().Take(3)) + ".";
        bannerButtons.Children.Add(M(Btn("Restore my settings", async () => await s.RestoreLost(), true), 8, 0, 6, 0)); bannerButtons.Children.Add(Btn("Keep what's on the keyboard", () => s.KeepAsIs())); foreach (UIElement b in bannerButtons.Children) b.IsEnabled = !s.Busy;
      } else if (vendor) { bannerText.Text = "The MonsGeek driver is running. Close it (also from the tray) before changing settings: two programs writing at once can corrupt them."; bannerButtons.Children.Add(Btn("Check again", CheckVendor)); }
      else banner.Visibility = Visibility.Collapsed;

      if (on && (builtFor != s.Edit || builtProfile != s.Active)) Build();
      kv.InvalidateVisual();
    }

    void Build() {
      if (!s.Connected || s.Edit == null) return;
      builtFor = s.Edit; builtProfile = s.Active; kv.Paint = Studio || Page == "Lighting" && s.Edit["led"][0] == 13; kv.Multi = Page == "Performance"; kv.ShowSelection = Page == "Keys" || Page == "Performance"; kv.ShowPressed = Page != "FX";
      if (!kv.Multi && kv.Selected.Count != 1 && Page == "Keys") { int f = kv.Selected.Count > 0 ? kv.Selected.Min() : 9; kv.Selected.Clear(); kv.Selected.Add(f); }
      bool board = Page == "FX" || Page == "Keys" || Page == "Performance" || Page == "Lighting"; kbHost.Visibility = board ? Visibility.Visible : Visibility.Collapsed; fxHost.Visibility = Page == "FX" ? Visibility.Visible : Visibility.Collapsed; layerHost.Visibility = Page != "FX" && board && (Page == "Keys" || cfg.ShowPresses) ? Visibility.Visible : Visibility.Collapsed; layers.Visibility = Page == "Keys" ? Visibility.Visible : Visibility.Collapsed; lastRow.Visibility = cfg.ShowPresses ? Visibility.Visible : Visibility.Collapsed; ShowLast();
      layers.Children.Clear(); string[] ln = { "Normal layer", "Fn layer (Windows)", "Fn layer (Mac)" }; for (int i = 0; i < 3; i++) { int l = i; layers.Children.Add(Radio(ln[i], "layer", layer == i, () => { layer = l; Build(); })); }
      switch (Page) { case "Keys": page.Content = KeysPage(); break; case "Performance": page.Content = PerfPage(); break; case "Lighting": page.Content = LightPage(); break; case "FX": page.Content = FxPage(); break; case "Macros": page.Content = MacroPage(); break; case "Battery": page.Content = BatteryPage(); break; case "Settings": page.Content = SettingsPage(); break; default: page.Content = BackupPage(); break; }
      kv.InvalidateVisual();
    }

    // ---------------------------------------------------------------- key drawing
    string Map { get { return layer == 0 ? Snap.Keys(s.Active, 0) : Snap.Fn(layer - 1, s.Edit["kbopt"][1] & 1); } }
    int Sel { get { return kv.Selected.Count > 0 ? kv.Selected.First() : 9; } }
    string Mg(int sub) { return Snap.Mag(s.Active, sub); }
    static readonly string[] ModeNames = { "Normal", "", "DKS", "Tap-hold", "Toggle", "Toggle", "", "Snap" };
    KeyVis Look(KeyInfo k) {
      string cap = Labels.Printed(k.Index); var v = new KeyVis { Main = cap }; if (!s.Connected || s.Edit == null) return v; int i = k.Index; var e = s.Edit;
      if (Studio) { StudioLook(i, k.Row, v); return v; }
      if (Page == "FX") { var c = fxPaint == null ? null : fxPaint.Pixel(LightGrid.Column(i), k.Row); v.Fill = FxThumb.Glow(Color.FromRgb(0x24, 0x28, 0x30), c); return v; }
      if (Page == "Performance") {
        int m = e[Mg(7)][i], b = m & 127; bool rt = (m & 128) != 0; v.Sub = b < 8 && b > 0 ? ModeNames[b] : Mm(e.U16(Mg(0), i)) + (rt ? " RT" : ""); if (rt) v.Fill = Color.FromRgb(0x2A, 0x3D, 0x5E); if (b != 0) v.Fill = Color.FromRgb(0x4A, 0x35, 0x5E);
        foreach (int sub in new[] { 0, 1, 2, 3, 4, 6 }) if (e.U16(Mg(sub), i) != s.Dev.U16(Mg(sub), i)) v.Changed = true; foreach (int sub in new[] { 5, 7, 9 }) if (e[Mg(sub)][i] != s.Dev[Mg(sub)][i]) v.Changed = true;
        if (liveOn && travel != null) v.Level = travel[i] / 340.0; return v;
      }
      if (Page == "Lighting") { var p = e["pic"]; if (e["led"][0] == 13) v.Fill = Color.FromRgb(LedColor.ToScreen(p[3 * i]), LedColor.ToScreen(p[3 * i + 1]), LedColor.ToScreen(p[3 * i + 2])); else if (e["led"][0] != 0 && !Edit.IsRainbow(e["led"])) v.Fill = Color.FromRgb(LedColor.ToScreen(e["led"][4]), LedColor.ToScreen(e["led"][5]), LedColor.ToScreen(e["led"][6])); return v; }
      uint val = e.GetKey(Map, i); v.Changed = val != s.Dev.GetKey(Map, i);
      uint fac = layer == 0 ? KeyValue.Factory(i) : 0;
      if (layer == 0) { if (Labels.Has(i)) { string does = KeyValue.Name(val); if (does.ToLowerInvariant() != cap.ToLowerInvariant()) v.Sub = does; if (val != fac) v.Fill = Color.FromRgb(0x33, 0x42, 0x6F); } else if (val != fac) { v.Main = KeyValue.Name(val); v.Sub = cap; v.Fill = Color.FromRgb(0x33, 0x42, 0x6F); } }
      else if (val != 0) { v.Main = Shortcuts.Opens(e, i) ?? KeyValue.Name(val).Replace("Bluetooth", "BT").Replace("Profile ", "Prof ").Replace("Volume", "Vol").Replace("Light: ", ""); v.Sub = cap; v.Fill = Color.FromRgb(0x33, 0x42, 0x6F); } else v.Fill = Color.FromRgb(0x22, 0x25, 0x2D);
      return v;
    }
    static string Mm(double v) { return (v / 100).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); }
    static string MmU(double v) { return Mm(v) + " mm"; }
  }
}
