using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenFun60 {
  /// <summary>The profile list at the top right: the four on the keyboard, any number on this PC, and what can be done with them.</summary>
  public sealed partial class MainWindow {
    readonly Popup profPop = new Popup { StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Bottom, VerticalOffset = 5 }; Button profBtn; int profClosed;

    void ProfileButton() {
      profBtn = new Button { Padding = new Thickness(14, 7, 12, 7), ToolTip = "Switch, create, rename or delete profiles" }; System.Windows.Automation.AutomationProperties.SetName(profBtn, "Profiles"); profPop.PlacementTarget = profBtn; profPop.Closed += (o, e) => profClosed = Environment.TickCount;
      // A click on the button while the list is open closes it first; without the pause it would open again at once.
      profBtn.Click += (o, e) => { if (Environment.TickCount - profClosed < 200) return; ProfileList(); profPop.IsOpen = true; }; profiles.Children.Add(profBtn);
    }
    void ProfileState(bool on) { profBtn.Visibility = on ? Visibility.Visible : Visibility.Collapsed; if (!on) { profPop.IsOpen = false; return; } profBtn.IsEnabled = !s.Busy; var arrow = T("▾", 13, true); arrow.Margin = new Thickness(9, 0, 0, 0); var name = T(ProfileNames.Say(s.Active)); name.FontWeight = FontWeights.SemiBold; profBtn.Content = H(T("Profile  ", 13, true), name, arrow); }
    void ShowInMenu(params UIElement[] rows) { var p = V(rows); p.MinWidth = 300; profPop.Child = new Border { Child = new ScrollViewer { Content = p, MaxHeight = 520, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }, Background = R("Panel"), BorderBrush = R("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9), Padding = new Thickness(8), Margin = new Thickness(4) }; TextElementFont(profPop.Child); }
    /// <summary>A popup is its own window and doesn't take over the font of this one.</summary>
    void TextElementFont(UIElement e) { System.Windows.Documents.TextElement.SetForeground(e, R("Text")); System.Windows.Documents.TextElement.SetFontFamily(e, FontFamily); System.Windows.Documents.TextElement.SetFontSize(e, 13); }
    static TextBlock Small(string t, double top = 6) { return M(T(t, 11, true), 9, top, 9, 3); }

    // ---------------------------------------------------------------- moving profiles by their dots
    /// <summary>One line of the list. Place: 0-3 in the list of the keyboard, -1 on this PC. Slot: which of the four in the keyboard.</summary>
    sealed class ProfileRow { public Border Frame; public int Place, Slot; public string Name; } readonly List<ProfileRow> profRows = new List<ProfileRow>();
    void Draggable(Button dots, ProfileRow row, Action more) {
      Point from = new Point(); bool armed = false, moving = false; ProfileRow over = null; Action clear = () => { armed = moving = false; row.Frame.Opacity = 1; row.Frame.RenderTransform = null; Panel.SetZIndex(row.Frame, 0); if (over != null) over.Frame.BorderBrush = Brushes.Transparent; over = null; };
      dots.PreviewMouseLeftButtonDown += (o, e) => { from = e.GetPosition(profPop.Child); armed = true; dots.CaptureMouse(); };
      dots.PreviewMouseMove += (o, e) => {
        if (!armed) return; var p = e.GetPosition(profPop.Child); if (!moving && Math.Abs(p.Y - from.Y) < 6) return; moving = true; row.Frame.Opacity = .75; Panel.SetZIndex(row.Frame, 5); row.Frame.RenderTransform = new TranslateTransform(0, p.Y - from.Y);
        var hit = profRows.FirstOrDefault(r => { if (r == row) return false; var y = e.GetPosition(r.Frame).Y; return y >= 0 && y < r.Frame.ActualHeight; }); if (hit == over) return; if (over != null) over.Frame.BorderBrush = Brushes.Transparent; over = hit; if (over != null) over.Frame.BorderBrush = R("Accent");
      };
      dots.PreviewMouseLeftButtonUp += (o, e) => { if (!moving) { armed = false; if (dots.IsMouseCaptured) dots.ReleaseMouseCapture(); if (dots.IsMouseOver) { e.Handled = true; more(); } return; } e.Handled = true; var to = over; clear(); dots.ReleaseMouseCapture(); if (to != null) DropProfile(row, to); else ProfileList(); }; dots.LostMouseCapture += (o, e) => { if (Mouse.Captured != dots) clear(); };
    }
    /// <summary>The only move that has to switch profiles: the active one leaves the keyboard. Asks first. Tests put their own answer here.</summary>
    internal Func<string, bool> AskSwitch;
    bool SwitchOk(string comes) { string text = "\"" + ProfileNames.Say(s.Active) + "\" is the profile you are using. If \"" + comes + "\" takes its place on the keyboard, you switch to \"" + comes + "\".\n\nGo on?"; return AskSwitch != null ? AskSwitch(comes) : MessageBox.Show(this, text, "This switches your profile", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) == MessageBoxResult.OK; }
    /// <summary>
    /// Within the keyboard or within the PC only the order of the list changes; nothing is written and shortcuts stay as they are. One from
    /// the PC takes the place it is dropped on. Moving never switches to another profile, except when the active one itself goes to the PC.
    /// </summary>
    async void DropProfile(ProfileRow a, ProfileRow b) {
      try {
        if (a.Place < 0 && b.Place < 0) { Shelf.Reorder(a.Name, b.Name); ProfileList(); return; }
        if (a.Place >= 0 && b.Place >= 0) { Places.Swap(a.Place, b.Place); ProfileList(); return; }
        var on = a.Place >= 0 ? a : b; string comes = a.Place >= 0 ? b.Name : a.Name; profPop.IsOpen = false; if (on.Slot == s.Active && !SwitchOk(comes)) return; if (await s.LoadShelf(comes, on.Slot, on.Slot == s.Active) && InFront) { ProfileList(); profPop.IsOpen = true; }
      } catch (IOException ex) { s.Error = ex.Message; Refresh(); }
    }

    void ProfileList() {
      profRows.Clear(); var rows = new List<UIElement> { Small("On the keyboard", 2) }; var order = s.Order; for (int i = 0; i < 4; i++) { int at = i, p = order[i]; rows.Add(Row(ProfileNames.Say(p), Shortcuts.Say(Shortcuts.Of(s.Dev, p)), p == s.Active, async () => await s.SelectProfile(p), () => ProfileActions(p, null), at, p)); }
      var more = Shelf.Names(); if (more.Count > 0) { rows.Add(Small("On this PC")); foreach (var n in more) { string name = n; rows.Add(Row(name, Shortcuts.Say(Shortcuts.Of(s.Dev, name)), false, async () => await s.LoadShelf(name), () => ProfileActions(-1, name), -1, -1)); } }
      rows.Add(new Border { Height = 1, Background = R("Line"), Margin = new Thickness(6, 7, 6, 7) }); rows.Add(M(Btn("New profile", AskNewProfile, true), 4, 0, 4, 4)); var why = Small("The keyboard has room for four. Choosing one from the PC moves the lowest of the four to the PC. Drag the dots to change the order, click them for shortcuts and more.", 3); why.MaxWidth = 280; why.HorizontalAlignment = HorizontalAlignment.Left; rows.Add(why); ShowInMenu(rows.ToArray());
    }
    FrameworkElement Row(string name, string note, bool on, Action pick, Action more, int place, int slot) {
      var d = new DockPanel(); var dots = new Button { Content = "⋯", Padding = new Thickness(9, 5, 9, 6), Background = Brushes.Transparent, ToolTip = "Drag to move, click for more" }; System.Windows.Automation.AutomationProperties.SetName(dots, "More for " + name); dots.Click += (o, e) => more(); DockPanel.SetDock(dots, Dock.Right); d.Children.Add(dots);
      var t = T(name); t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; t.MaxWidth = 190; t.HorizontalAlignment = HorizontalAlignment.Left; if (on) t.FontWeight = FontWeights.SemiBold; var n = T(note, 11, true); n.VerticalAlignment = VerticalAlignment.Center; n.HorizontalAlignment = HorizontalAlignment.Right; var g = new DockPanel(); DockPanel.SetDock(n, Dock.Right); g.Children.Add(n); g.Children.Add(t);
      var b = new Button { Content = g, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(10, 6, 10, 7), Background = on ? new SolidColorBrush(Color.FromRgb(0x33, 0x42, 0x6F)) : Brushes.Transparent }; System.Windows.Automation.AutomationProperties.SetName(b, name + (on ? ", active" : "")); b.Click += (o, e) => { profPop.IsOpen = false; if (!on) pick(); }; d.Children.Add(b); var row = new ProfileRow { Place = place, Slot = slot, Name = name, Frame = new Border { Child = d, BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, CornerRadius = new CornerRadius(8), Background = R("Panel") } }; profRows.Add(row); Draggable(dots, row, more); return row.Frame;
    }
    /// <summary>What can be done with one profile: place 0-3, or a name on this PC.</summary>
    void ProfileActions(int place, string name) {
      string say = place >= 0 ? ProfileNames.Say(place) : name; Func<string, Action, Button> item = (t, a) => M(Btn(t, () => { profPop.IsOpen = false; a(); }), 4, 0, 4, 5); var head = T(say, 14); head.FontWeight = FontWeights.SemiBold;
      var back = M(Btn("Back", ProfileList), 4, 4, 4, 4); var rows = new List<UIElement> { M(head, 9, 4, 9, 9), item("Rename", () => { if (place >= 0) Rename(place); else RenameOnPc(name); }), item((place >= 0 ? Shortcuts.Of(s.Dev, place) : Shortcuts.Of(s.Dev, name)).Count > 0 ? "Change shortcut (" + Shortcuts.Say(place >= 0 ? Shortcuts.Of(s.Dev, place) : Shortcuts.Of(s.Dev, name)) + ")" : "Set a shortcut", () => AskShortcut(place, name)) };
      rows.Add(item("Use it for a game or app", () => { Go("Settings"); AskApp(place >= 0 ? AppRules.NameOf(place) : name); }));
      if (place >= 0) rows.Add(item("Make a copy", () => AskName("Copy of " + say, "Name of the copy", "Make a copy", n => { if (s.Pending.Count > 0) throw new ArgumentException("Save or discard your changes first."); Shelf.Create(n, s.Dev, place, Shelf.Start.Copy); s.Info = "\"" + n.Trim() + "\" is in the profile list."; })));
      if (place < 0) {
        rows.Add(Small("Put it on the keyboard instead of")); foreach (int q in s.Order) { int p = q; var b = M(Btn(ProfileNames.Say(p), async () => { profPop.IsOpen = false; if (p == s.Active && !SwitchOk(name)) return; await s.LoadShelf(name, p, p == s.Active); }), 4, 0, 4, 4); b.Padding = new Thickness(10, 5, 10, 6); b.ToolTip = "It moves to this PC"; rows.Add(b); }
        rows.Add(item("Delete", () => { if (MessageBox.Show(this, "Delete the profile \"" + name + "\"? A copy stays in the backups folder.", "Delete profile", MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return; try { Shelf.Delete(name); s.Info = "Deleted \"" + name + "\"."; } catch (IOException ex) { s.Error = ex.Message; } Refresh(); }));
      }
      if (place >= 0) { var tip = Small("To delete a profile, first put another one in its place.", 2); rows.Add(tip); } rows.Add(back); ShowInMenu(rows.ToArray());
    }
    void RenameOnPc(string name) { AskName(name, "New name", "Rename", n => Shelf.Rename(name, n)); }
    void AskNewProfile() {
      profPop.IsOpen = false; var from = Shelf.Start.Copy; string who = ProfileNames.Say(s.Active); var about = M(T("", 12, true), 2, 8, 0, 0); about.MinHeight = 66; Action look = () => about.Text = from == Shelf.Start.Copy ? "The same keys, light and sleep timers as " + who + "." : from == Shelf.Start.Factory ? "Keys and travel settings as they came from the factory." : "The keys of " + who + ", made for a long battery life: lights off, deep sleep after 2 minutes without typing, no effects. The first key press wakes the keyboard. Over the dongle it answers a little slower, so it isn't for games.";
      Func<string, Shelf.Start, RadioButton> choice = (t, x) => Radio(t, "new-from", x == from, () => { from = x; look(); }); look();
      AskName("", "Name", "Create", async n => { Shelf.Clean(n); if (s.Pending.Count > 0) throw new ArgumentException("Save or discard your changes first."); await s.NewProfile(n, from); Build(); }, V(M(T("Start from", 12, true), 0, 12, 0, 4), H(choice("Copy of " + who, Shelf.Start.Copy), choice("Factory keys", Shelf.Start.Factory), choice("Battery saver", Shelf.Start.BatterySaver)), about), "New profile");
    }
    /// <summary>A small window with a name field. ok may refuse the name with an ArgumentException.</summary>
    void AskName(string text, string label, string button, Action<string> ok, FrameworkElement extra = null, string title = null) {
      var box = new TextBox { Text = text, MaxLength = ProfileNames.MaxLength, Margin = new Thickness(0, 6, 0, 0) }; System.Windows.Automation.AutomationProperties.SetName(box, label); var err = T("", 12); err.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x9A, 0x9A));
      var w = new Window { Owner = this, Title = title ?? button, Width = extra == null ? 360 : 470, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, Background = R("Panel"), Foreground = R("Text"), FontFamily = FontFamily, FontSize = 13 };
      Action go = () => { try { string n = box.Text; Shelf.Clean(n, button == "Rename" ? text : null); w.Close(); ok(n); Refresh(); } catch (ArgumentException ex) { if (w.IsVisible) err.Text = ex.Message; else { s.Error = ex.Message; Refresh(); } } catch (Exception ex) when (ex is IOException || ex is DeviceException) { s.Error = ex.Message; Refresh(); } };
      box.KeyDown += (o, e) => { if (e.Key == Key.Enter) { e.Handled = true; go(); } else if (e.Key == Key.Escape) w.Close(); };
      w.Content = M(V(T(label), box, err, extra, M(H(M(Btn(button, go, true), 0, 0, 8, 0), Btn("Cancel", () => w.Close())), 0, 14, 0, 0)), 18, 16, 18, 18); w.Loaded += (o, e) => { box.Focus(); box.SelectAll(); }; w.ShowDialog();
    }
  }
}
