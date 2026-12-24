using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace OpenFun60 {
  /// <summary>Battery level against the hours the keyboard was awake, one line per run.</summary>
  sealed class BatteryChart : FrameworkElement {
    public static readonly Color[] Lines = { Color.FromRgb(0x86, 0xA3, 0xFF), Color.FromRgb(0xFF, 0xB8, 0x5C), Color.FromRgb(0x8C, 0xE9, 0xA0), Color.FromRgb(0xFF, 0x7E, 0xB6), Color.FromRgb(0x5C, 0xD6, 0xE8), Color.FromRgb(0xD0, 0xA6, 0xFF) };
    readonly List<Tuple<BatteryLog.Run, Color>> runs; public BatteryChart(List<Tuple<BatteryLog.Run, Color>> r) { runs = r; Height = 250; System.Windows.Automation.AutomationProperties.SetName(this, "Battery level by hours in use"); }
    static FormattedText Txt(string s, Visual v) { return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, new SolidColorBrush(Color.FromRgb(0xA3, 0xA9, 0xB8)), VisualTreeHelper.GetDpi(v).PixelsPerDip); }
    protected override void OnRender(DrawingContext d) {
      const double L = 42, B = 30, T = 8, R = 14; double w = ActualWidth - L - R, h = ActualHeight - T - B; if (w <= 20 || h <= 20) return; double most = Math.Max(.5, runs.Select(r => r.Item1.Last.Awake / 3600).DefaultIfEmpty(1).Max()), step = new[] { .1, .25, .5, 1, 2, 5, 10, 20, 50, 100 }.First(x => most / x <= 8 || x == 100); most = Math.Ceiling(most / step) * step;
      int low = runs.Select(r => r.Item1.Last.Percent).DefaultIfEmpty(0).Min(); low = Math.Max(0, (low - 5) / 10 * 10); if (low > 80) low = 80; int ys = low >= 60 ? 5 : low >= 40 ? 10 : 20; var grid = new Pen(new SolidColorBrush(Color.FromRgb(0x2E, 0x33, 0x3D)), 1);
      Func<double, double> x = v => L + v / most * w; Func<double, double> y = v => T + (100 - v) / (100 - low) * h;
      for (int p = 100; p >= low; p -= ys) { d.DrawLine(grid, new Point(L, y(p)), new Point(L + w, y(p))); var t = Txt(p + "%", this); d.DrawText(t, new Point(L - t.Width - 7, y(p) - t.Height / 2)); }
      for (double v = 0; v <= most + step / 2; v += step) { var t = Txt(v.ToString("0.##", CultureInfo.InvariantCulture) + (v == 0 ? " h in use" : " h"), this); d.DrawText(t, new Point(Math.Min(L + w - t.Width + 8, v == 0 ? L : x(v) - t.Width / 2), T + h + 8)); }
      foreach (var r in runs) { var pen = new Pen(new SolidColorBrush(r.Item2), 2.2) { LineJoin = PenLineJoin.Round }; Point? at = null; foreach (var p in r.Item1.Points) { var q = new Point(x(p.Awake / 3600), y(p.Percent)); if (at != null) { var corner = new Point(q.X, at.Value.Y); d.DrawLine(pen, at.Value, corner); d.DrawLine(pen, corner, q); } at = q; } if (at != null) d.DrawEllipse(pen.Brush, null, at.Value, 4, 4); }
    }
  }

  public sealed partial class MainWindow {
    internal BatteryWatch Battery; readonly HashSet<DateTime> batHidden = new HashSet<DateTime>();
    FrameworkElement BatteryPage() {
      var b = Battery; b.Now(); var log = b.Log ?? new BatteryLog(System.IO.File.Exists(BatteryLog.DefaultFile) ? BatteryLog.DefaultFile : null); var runs = log.Runs.AsEnumerable().Reverse().ToList(); var colour = log.Runs.Select((r, i) => new { r, c = BatteryChart.Lines[i % BatteryChart.Lines.Length] }).ToDictionary(x => x.r, x => x.c); var shown = runs.Where(r => !batHidden.Contains(r.Start)).Take(6).ToList();
      var left = V(Head("Battery log"), Check("Keep a battery log", b.On, on => { b.Set(on); Build(); }, "Uses the battery level the app reads once a minute anyway, so the keyboard does no extra work"));
      left.Children.Add(T(!b.On ? "Off. Nothing is recorded." : !s.Connected ? "The keyboard isn't connected." : !s.Kb.Wireless ? "On the cable: a new run starts when you unplug it." : log.Current == null ? "Waiting for the first battery reading, up to a minute." : "Recording since " + log.Current.Start.ToString("d MMM, HH:mm", CultureInfo.InvariantCulture) + ": " + log.Current.Last.Percent + "% now.", 13));
      if (b.On && s.Connected && s.Kb.Wireless) left.Children.Add(M(T("Now: " + b.Condition, 12, true), 0, 6, 0, 8)); if (b.On && s.Connected && s.Kb.Wireless && log.Current != null) left.Children.Add(M(Btn("Start a new run now", () => { if (MessageBox.Show(this, "End the current run and start a new one? The current one stays in the list.", "New run", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return; log.Restart(DateTime.Now); b.Set(true); Build(); }), 0, 0, 0, 0));
      left.Children.Add(M(T("Only times, the settings, the level and the number of key presses are saved, never which keys. Holding a key counts several times.", 12, true), 0, 10, 0, 0));
      var chart = V(Head("Level by hours in use")); if (shown.Count == 0) chart.Children.Add(T("Nothing to show yet.", 13, true)); else { chart.Children.Add(new BatteryChart(shown.Select(r => Tuple.Create(r, colour[r])).ToList())); chart.Children.Add(T("In use = awake: from a key press until deep sleep. That makes days with much and little typing comparable. What it uses while asleep is included in the percent.", 11, true)); }
      var list = new StackPanel(); foreach (var item in runs) list.Children.Add(BatteryRow(log, item, colour[item], shown.Contains(item)));
      var how = V(Head("How to compare two settings"), T("1.  Charge the keyboard with the cable until it is full, then unplug it. A run starts by itself.\n2.  Choose the profile you want to test and stay on it. Use the keyboard as always.\n3.  Go on until at least 20% is used, better until it is nearly empty. Then charge fully and test the next profile.\n4.  Compare the lines over the same part, for example 100% to 80%.", 13), M(T("Close this window while testing: while it is open and in front, the app keeps the keyboard awake. The tray is enough. For a faster test without typing, set both sleep timers of the profile to Never and leave the keyboard alone for a few hours, once with lights and once without.", 12, true), 0, 8, 0, 0));
      var top = Cols(new[] { 1, 2.1 }, left, chart); var p = V(top); if (runs.Count > 0) p.Children.Add(M(Card(V(Head("Runs"), list)), 0, 12, 0, 0)); p.Children.Add(M(Card(how), 0, 12, 0, 0)); return p;
    }
    FrameworkElement BatteryRow(BatteryLog log, BatteryLog.Run r, Color c, bool on) {
      var see = new CheckBox { IsChecked = on, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), ToolTip = "Show in the chart" }; System.Windows.Automation.AutomationProperties.SetName(see, "Show " + r.Title); see.Click += (o, a) => { if (see.IsChecked == true) batHidden.Remove(r.Start); else batHidden.Add(r.Start); Build(); };
      var dot = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(c), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center }; var name = T(r.Title + (r.End == null ? "  (running)" : ""), 13); name.FontWeight = FontWeights.SemiBold; var facts = T(r.From + "% to " + r.Last.Percent + "% in " + BatteryLog.Long(r.Clock) + "   ·   " + BatteryLog.Hours(r.Last.Awake) + " in use, " + BatteryLog.Hours(r.Last.Typing) + " typing   ·   " + r.Last.Presses.ToString("N0", CultureInfo.InvariantCulture) + " key presses   ·   " + r.Start.ToString("d MMM, HH:mm", CultureInfo.InvariantCulture), 12, true);
      var says = T(BatteryLog.Verdict(r), 12); if (r.Ready) says.Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0xE9, 0xA0)); var text = V(name, facts, says); if (r.Mixed) { var m = T("Settings changed during this run, so don't compare it: " + string.Join("; ", r.Shares.Take(3).Select(x => x.Key + " (" + BatteryLog.Hours(x.Value) + ")")), 12); m.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x5C)); text.Children.Add(m); } if (!r.Fresh) text.Children.Add(T("Didn't start right after a full charge.", 12, true));
      var ren = Btn("Rename", () => { string n = AskText("Rename run", r.Name ?? ""); if (n != null) { log.Rename(r, n); Build(); } }); var del = Btn("Delete", () => { if (MessageBox.Show(this, "Delete this run?", "Delete run", MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) == MessageBoxResult.OK) { log.Delete(r); Build(); } }); var right = H(M(ren, 0, 0, 6, 0), del); right.VerticalAlignment = VerticalAlignment.Center;
      var d = new DockPanel { Margin = new Thickness(0, 0, 0, 14) }; DockPanel.SetDock(right, Dock.Right); d.Children.Add(right); d.Children.Add(H(see, dot)); d.Children.Add(text); return d;
    }
    /// <summary>A line of text from the user, or null when cancelled.</summary>
    string AskText(string title, string text) {
      string r = null; var box = new TextBox { Text = text, MaxLength = 60 }; System.Windows.Automation.AutomationProperties.SetName(box, title); var w = new Window { Owner = this, Title = title, Width = 380, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, Background = R("Panel"), Foreground = R("Text"), FontFamily = FontFamily, FontSize = 13 }; Action ok = () => { r = box.Text; w.Close(); };
      box.KeyDown += (o, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; ok(); } else if (e.Key == System.Windows.Input.Key.Escape) w.Close(); }; w.Content = M(V(T("Name (empty: the settings are the name)"), M(box, 0, 6, 0, 14), H(M(Btn("OK", ok, true), 0, 0, 8, 0), Btn("Cancel", () => w.Close()))), 18, 16, 18, 18); w.Loaded += (o, e) => box.Focus(); w.ShowDialog(); return r;
    }
  }
}
