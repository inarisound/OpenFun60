using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace OpenFun60 {
  /// <summary>Settings page: which profile belongs to which game or program. Everything here is the user's own choice; the list starts empty.</summary>
  public sealed partial class MainWindow {
    readonly AppWatch Apps;
    List<string> AllProfiles { get { return s.Order.Select(AppRules.NameOf).Concat(Shelf.Names()).ToList(); } }
    void SetRule(string app, string profile) { try { AppRules.Set(app, profile); Apps.Reload(); } catch (Exception ex) when (ex is IOException || ex is ArgumentException) { s.Error = ex.Message; Refresh(); } }
    /// <summary>First what happens without a profile, then all profiles. A profile that was deleted is still shown, so nobody wonders.</summary>
    ComboBox ProfileBox(string none, string now, Action<string> chosen, string name) {
      var names = AllProfiles; var show = new List<string> { none }; show.AddRange(names); int at = string.IsNullOrEmpty(now) ? 0 : names.FindIndex(n => AppRules.Same(n, now)) + 1; if (at == 0 && !string.IsNullOrEmpty(now)) { show.Add(now + " (deleted)"); at = show.Count - 1; }
      var c = Combo(show, at, i => { if (i <= names.Count) chosen(i == 0 ? null : names[i - 1]); }, name); c.Width = 190; return c;
    }
    FrameworkElement AppRow(string label, bool on, FrameworkElement box, Action remove) {
      var d = new DockPanel { Margin = new Thickness(0, 0, 0, 7) }; if (remove != null) { var x = M(Btn("Remove", remove), 8, 0, 0, 0); System.Windows.Automation.AutomationProperties.SetName(x, "Remove " + label); DockPanel.SetDock(x, Dock.Right); d.Children.Add(x); } DockPanel.SetDock(box, Dock.Right); d.Children.Add(box);
      var t = T(label + (on ? "  (open now)" : "")); t.VerticalAlignment = VerticalAlignment.Center; t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; t.ToolTip = label; d.Children.Add(t); return d;
    }
    FrameworkElement AppsCard() {
      var rows = new List<UIElement> { Head("Switch profile for games and apps"), M(T("When one of these opens, the keyboard switches to its profile. When it closes, it switches back. If you switch by hand in the meantime, that stays. OpenFun60 has to keep running (the tray is enough).", 12, true), 0, 0, 0, 12) };
      foreach (var r in Apps.Rules) { var x = r; rows.Add(AppRow(x.Name, Apps.IsOpen(x.Exe), ProfileBox("Don't switch", x.Profile, p => SetRule(x.Exe, p ?? ""), "Profile for " + x.Name), () => SetRule(x.Exe, null))); }
      rows.Add(M(Btn("Add a game or app", () => AskApp(null)), 0, 3, 0, 14)); rows.Add(AppRow("Any other program that fills the screen", false, ProfileBox("Off", Apps.FullProfile, p => SetRule(AppRules.Fullscreen, p), "Profile for fullscreen programs"), null));
      rows.Add(T("Fullscreen videos count too. To leave a program out, add it to the list and choose \"Don't switch\".", 12, true)); var after = AppRow("When it closes, go back to", false, ProfileBox("The profile I had before", Apps.AfterProfile, p => SetRule(AppRules.After, p), "Profile after closing"), null); after.Margin = new Thickness(0, 14, 0, 0); rows.Add(after); foreach (FrameworkElement q in rows.OfType<Button>()) q.HorizontalAlignment = HorizontalAlignment.Left; return V(rows.ToArray());
    }
    internal void AskApp(string profile) {
      var open = Apps.Choices(); string file = null; var list = new ListBox { Height = 210, Margin = new Thickness(0, 6, 0, 8) }; System.Windows.Automation.AutomationProperties.SetName(list, "Open programs"); foreach (var o in open) list.Items.Add(AppRules.Short(o.Item1) + (o.Item2 == "" ? "" : "   " + (o.Item2.Length > 60 ? o.Item2.Substring(0, 60) + "…" : o.Item2)));
      var err = T("", 12); err.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFF, 0x9A, 0x9A)); var picked = T("", 12, true); string goes = profile ?? AppRules.NameOf(s.Active);
      var w = new Window { Owner = this, Title = "Add a game or app", Width = 480, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, Background = R("Panel"), Foreground = R("Text"), FontFamily = FontFamily, FontSize = 13 };
      list.SelectionChanged += (o, e) => { if (list.SelectedIndex >= 0) { file = open[list.SelectedIndex].Item1; picked.Text = ""; } };
      var other = Btn("Choose a file instead", () => { var d = new Microsoft.Win32.OpenFileDialog { Filter = "Programs (*.exe)|*.exe", DereferenceLinks = true }; if (d.ShowDialog(w) == true) { list.SelectedIndex = -1; file = Path.GetFileName(d.FileName); picked.Text = file; } }); other.HorizontalAlignment = HorizontalAlignment.Left;
      Action ok = () => { try { if (file == null) { err.Text = "Choose a program first."; return; } AppRules.Clean(file); w.Close(); SetRule(file, goes ?? ""); } catch (ArgumentException ex) { err.Text = ex.Message; } };
      w.Content = M(V(T("Open the game first, then choose it here. Only its file name is saved."), list, H(other, M(picked, 10, 7, 0, 0)), M(AppRow("Switch to", false, ProfileBox("Don't switch", goes, p => goes = p, "Profile"), null), 0, 14, 0, 0), err, M(H(M(Btn("Add", ok, true), 0, 0, 8, 0), Btn("Cancel", () => w.Close())), 0, 10, 0, 0)), 18, 16, 18, 18); w.ShowDialog();
    }
  }
}
