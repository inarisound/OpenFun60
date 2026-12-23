using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenFun60 {
  /// <summary>Choosing the Fn shortcut of a profile. Shows what every Fn key does now, and warns before one gets another job.</summary>
  public sealed partial class MainWindow {
    /// <summary>What the window says about a key: the text, whether it warns, and whether the key can be used.</summary>
    internal Tuple<string, bool, bool> AboutKey(int slot, string name, int key) {
      if (key < 0) return Tuple.Create("Click a key, or press it on your keyboard (without Fn).", false, false); string no = Shortcuts.Impossible(s.Dev, key); if (no != null) return Tuple.Create(no + " Choose another one.", true, false); string who = slot >= 0 ? ProfileNames.Say(slot) : name, text = Shortcuts.Text(key);
      if ((slot >= 0 ? Shortcuts.Of(s.Dev, slot) : Shortcuts.Of(s.Dev, name)).Contains(key)) return Tuple.Create(text + " already opens \"" + who + "\".", false, false); string other = Shortcuts.Opens(s.Dev, key); if (other != null) return Tuple.Create(text + " opens \"" + other + "\" now. If you use it here, \"" + other + "\" has no shortcut any more.", true, true);
      string does = Shortcuts.Does(s.Dev, key); if (does != null) return Tuple.Create(text + " is already used: " + does + ". If you use it here, that stops working. Removing the shortcut later brings it back.", true, true); string m = OpenFun60.Snap.Fn(s.Dev["kbopt"][0] & 1, s.Dev["kbopt"][1] & 1); if (s.Edit.GetKey(m, key) != s.Dev.GetKey(m, key)) return Tuple.Create("You have a change for " + text + " that isn't saved yet. Save or discard it first.", true, false); return Tuple.Create(text + " is free.", false, true);
    }
    void AskShortcut(int slot, string name) {
      string who = slot >= 0 ? ProfileNames.Say(slot) : name; var mine = slot >= 0 ? Shortcuts.Of(s.Dev, slot) : Shortcuts.Of(s.Dev, name); int key = -1; Button use = null; var say = T("", 13); say.Height = 38; var board = new KeyboardView { ShowPressed = false, Height = 262 };
      board.Look = k => {
        var v = new KeyVis { Main = Labels.Printed(k.Index), Fill = Color.FromRgb(0x24, 0x28, 0x30) }; string own = Shortcuts.Opens(s.Dev, k.Index); if (Shortcuts.Impossible(s.Dev, k.Index) != null) { v.Sub = "Fn"; v.Fill = Color.FromRgb(0x18, 0x1A, 0x1F); return v; } if (own != null) { v.Sub = own; v.Fill = own == who ? Color.FromRgb(0x2E, 0x6B, 0x46) : Color.FromRgb(0x4A, 0x35, 0x5E); return v; }
        string does = Shortcuts.Does(s.Dev, k.Index); if (does != null) { v.Sub = does.Replace("Bluetooth", "BT").Replace("Volume", "Vol").Replace("Light: ", ""); v.Fill = Color.FromRgb(0x2A, 0x31, 0x44); } return v;
      };
      var w = new Window { Owner = this, Title = "Shortcut for " + who, Width = 860, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, Background = R("Panel"), Foreground = R("Text"), FontFamily = FontFamily, FontSize = 13 };
      Action look = () => { var a = AboutKey(slot, name, key); say.Text = a.Item1; say.Foreground = a.Item2 ? new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x5C)) : key >= 0 && a.Item3 ? new SolidColorBrush(Color.FromRgb(0x8C, 0xE9, 0xA0)) : R("Text"); if (use != null) { use.IsEnabled = a.Item3; use.Content = key < 0 ? "Use this key" : (a.Item2 && a.Item3 ? "Use " + Shortcuts.Text(key) + " anyway" : "Use " + Shortcuts.Text(key)); } };
      Action<int> done = async k => { w.Close(); if (await s.SetShortcut(slot, name, k)) { s.Info = k < 0 ? "\"" + who + "\" has no shortcut now." : Shortcuts.Text(k) + " opens \"" + who + "\"."; Refresh(); if (InFront) { ProfileList(); profPop.IsOpen = true; } } };
      use = Btn("Use this key", () => done(key), true); var none = Btn("Remove the shortcut", () => done(-1)); none.IsEnabled = mine.Count > 0; board.SelectionChanged += () => { if (board.Selected.Count == 0) return; key = board.Selected.First(); look(); };
      // Only the physical key matters here, so nothing it normally does in a window may happen (Enter, Esc, Tab, Space).
      w.PreviewKeyDown += (o, e) => { if (e.SystemKey == Key.F4) return; int i = Physical(e); e.Handled = true; if (i >= 0) board.Select(new[] { i }); };
      var head = T(mine.Count > 0 ? "\"" + who + "\" opens with " + Shortcuts.Say(mine) + ". Choose another key to hold together with Fn." : "Choose the key that opens \"" + who + "\" together with Fn.", 13); string pc = slot >= 0 ? null : "\"" + who + "\" is on this PC. Its shortcut works while OpenFun60 is running, and loading it into the keyboard takes a few seconds."; look();
      w.Content = M(V(head, M(board, 0, 14, 0, 12), say, pc == null ? null : M(T(pc, 12, true), 0, 0, 0, 8), H(M(use, 0, 0, 8, 0), M(none, 0, 0, 8, 0), Btn("Cancel", () => w.Close()))), 20, 18, 20, 18); w.ShowDialog();
    }
  }
}
