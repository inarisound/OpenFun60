using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenFun60 {
  public class KeyVis { public string Main = "", Sub = ""; public Color Fill = Color.FromRgb(0x2B, 0x30, 0x3A); public bool Changed; public double Level = -1; }

  public sealed class KeyboardView : FrameworkElement {
    public Func<KeyInfo, KeyVis> Look; public readonly HashSet<int> Selected = new HashSet<int>(), Pressed = new HashSet<int>(); public bool Multi, Paint, ShowSelection = true, ShowPressed = true;
    public event Action SelectionChanged = () => { }; /// <summary>Key, and whether it is erased (right mouse button). PaintStarted comes before the first key of a stroke.</summary>
    public event Action<int, bool> Painted = (i, erase) => { }; public event Action PaintStarted = () => { }, PaintEnded = () => { };
    bool rubbing; bool dragging, dragAdd; static readonly Typeface Face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    const double PitchY = 46, W0 = 687, H0 = 230;
    public KeyboardView() { ClipToBounds = false; Focusable = false; }

    static Rect Cell(KeyInfo k) {
      double x = k.X - 93, w = k.W + 12;
      return new Rect(x, k.Row * PitchY, w, 42);
    }
    double S { get { return Math.Min(ActualWidth / W0, ActualHeight / H0); } }
    double OX { get { return (ActualWidth - W0 * S) / 2; } }
    protected override Size MeasureOverride(Size a) { double w = double.IsInfinity(a.Width) ? 900 : a.Width; return new Size(w, Math.Min(w * H0 / W0, double.IsInfinity(a.Height) ? 330 : a.Height)); }

    static readonly Brush TextB = Frozen(0xE8, 0xEA, 0xF0), DarkB = Frozen(0x15, 0x17, 0x1C), DimB = Frozen(0xA3, 0xA9, 0xB8), AccB = Frozen(0x86, 0xA3, 0xFF), ChgB = Frozen(0xFF, 0xB8, 0x5C), LevelB = Frozen(0x86, 0xA3, 0xFF);
    static Brush Frozen(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
    FormattedText Txt(string s, double size, Brush b, double max) {
      var f = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxTextWidth = Math.Max(1, max), MaxLineCount = 2, Trimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center };
      return f;
    }
    protected override void OnRender(DrawingContext d) {
      d.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); double s = S; if (s <= 0) return;
      foreach (var k in KeyValue.Layout) {
        var v = Look == null ? new KeyVis { Main = k.Name } : Look(k); var c = Cell(k); var r = new Rect(OX + c.X * s, c.Y * s, c.Width * s, c.Height * s);
        var fill = new SolidColorBrush(v.Fill); fill.Freeze(); bool light = v.Fill.R * .3 + v.Fill.G * .59 + v.Fill.B * .11 > 140;
        bool hit = ShowPressed && Pressed.Contains(k.Index); if (hit) { fill = new SolidColorBrush(Color.FromRgb(0x8C, 0xE9, 0xA0)); fill.Freeze(); light = true; r.Offset(0, 1.5); }
        d.DrawRoundedRectangle(fill, null, r, 6, 6);
        if (v.Level > 0 && !hit) { d.PushClip(new RectangleGeometry(r, 6, 6)); d.PushOpacity(.55); double h = r.Height * Math.Min(1, v.Level); d.DrawRectangle(LevelB, null, new Rect(r.X, r.Y, r.Width, h)); d.Pop(); d.Pop(); }
        if (ShowSelection && Selected.Contains(k.Index)) d.DrawRoundedRectangle(null, new Pen(AccB, 2.5), new Rect(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), 5, 5);
        if (v.Changed) d.DrawEllipse(ChgB, null, new Point(r.Right - 8, r.Y + 8), 3, 3);
        double fs = v.Main.Length > 5 && c.Width < 60 ? 10.5 : 13; var t = Txt(v.Main, fs, light ? DarkB : TextB, r.Width - 6); double sub = v.Sub == "" ? 0 : 13;
        if (t.Height + sub > r.Height - 4) t.MaxLineCount = 1;
        d.DrawText(t, new Point(r.X + 3, r.Y + (r.Height - t.Height - sub) / 2));
        if (sub > 0) { var u = Txt(v.Sub, 10, light ? DarkB : DimB, r.Width - 6); u.MaxLineCount = 1; d.DrawText(u, new Point(r.X + 3, r.Y + (r.Height - t.Height - sub) / 2 + t.Height)); }
      }
    }
    int Hit(Point p) { double s = S; foreach (var k in KeyValue.Layout) if (Cell(k).Contains(new Point((p.X - OX) / s, p.Y / s))) return k.Index; return -1; }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) {
      int i = Hit(e.GetPosition(this)); if (i < 0) return;
      if (Paint) { Stroke(i, false); return; }
      bool ctrl = (System.Windows.Input.Keyboard.Modifiers & ModifierKeys.Control) != 0;
      if (!Multi || !ctrl) { bool only = Selected.Count == 1 && Selected.Contains(i); Selected.Clear(); if (!only || !Multi) Selected.Add(i); dragAdd = true; }
      else { dragAdd = !Selected.Contains(i); if (dragAdd) Selected.Add(i); else Selected.Remove(i); }
      if (Multi) { dragging = true; CaptureMouse(); }
      SelectionChanged(); InvalidateVisual();
    }
    protected override void OnMouseMove(MouseEventArgs e) {
      int i = Hit(e.GetPosition(this)); Cursor = i < 0 ? Cursors.Arrow : Cursors.Hand; if (!dragging || i < 0) return;
      if (Paint) { Painted(i, rubbing); InvalidateVisual(); } else if (dragAdd ? Selected.Add(i) : Selected.Remove(i)) { SelectionChanged(); InvalidateVisual(); }
    }
    void Stroke(int i, bool rub) { dragging = true; rubbing = rub; CaptureMouse(); PaintStarted(); Painted(i, rub); InvalidateVisual(); }
    void Stop() { if (!dragging) return; dragging = false; ReleaseMouseCapture(); if (Paint) PaintEnded(); }
    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e) { int i = Hit(e.GetPosition(this)); if (Paint && i >= 0 && !dragging) Stroke(i, true); }
    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { if (rubbing) Stop(); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { Stop(); }
    public void Select(IEnumerable<int> k) { Selected.Clear(); foreach (int i in k) Selected.Add(i); SelectionChanged(); InvalidateVisual(); }
  }
}
