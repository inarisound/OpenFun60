using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OpenFun60 {
  /// <summary>Developer check: opens every page against the demo keyboard and saves pictures ("--shots folder").</summary>
  static class Shots {
    public static async void Run(Session s, Settings cfg, string dir) {
      Directory.CreateDirectory(dir); try {
        s.Start(); while (!s.Connected || s.Busy) await Task.Delay(100);
        var w = new MainWindow(s, cfg, new LiveLight(b => { })); w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = w.Top = 0; w.ShowActivated = false; w.Show(); w.Width = 1120; w.Height = 820;
        foreach (var p in new[] { "Keys", "Performance", "Lighting", "Macros", "Settings", "Backups" }) { w.Go(p); await Snap(w, Path.Combine(dir, p + ".png")); }
        w.Demo(); w.Go("Keys"); await Snap(w, Path.Combine(dir, "Keys2.png")); w.Go("Performance"); await Snap(w, Path.Combine(dir, "Performance2.png")); w.Go("Lighting"); await Snap(w, Path.Combine(dir, "Lighting2.png"));
        Labels.Set(17, "fn"); Labels.Set(65, "code"); Labels.Set(71, "code"); Labels.Set(81, "ascend"); ProfileNames.Set(0, "Original"); ProfileNames.Set(1, "Typing"); ProfileNames.Set(2, "osu!"); w.Refresh(); w.Go("Keys"); kv0(w); s.FakeKb.Depth[17] = 330; await Task.Delay(300); await Snap(w, Path.Combine(dir, "Press1.png")); s.FakeKb.Depth[41] = 300; await Task.Delay(300); await Snap(w, Path.Combine(dir, "Press2.png")); s.FakeKb.Depth[17] = s.FakeKb.Depth[41] = 0; await Task.Delay(700); await Snap(w, Path.Combine(dir, "Press3.png")); w.Go("Performance"); s.FakeKb.Depth[3] = 90; await Task.Delay(300); await Snap(w, Path.Combine(dir, "Press4.png")); s.FakeKb.Depth[3] = 0;
        bool ok = await s.Apply(); File.WriteAllText(Path.Combine(dir, "result.txt"), "apply=" + ok + " pending=" + s.Pending.Count + " error=" + s.Error); await Docs(s, w, dir); w.Go("Macros"); w.Width = 900; w.Height = 640; w.UpdateLayout(); await Task.Delay(400); await Snap(w, Path.Combine(dir, "Macros-small.png"));
        s.FakeKb.Keys[0] = (byte[])s.FakeKb.Keys[4].Clone(); s.Reconnect(); await Task.Delay(300); while (s.Busy) await Task.Delay(100); w.Go("Keys"); await Snap(w, Path.Combine(dir, "Lost.png")); int n = s.Lost.Count; await s.RestoreLost(); File.AppendAllText(Path.Combine(dir, "result.txt"), " lost=" + n + " afterRestore=" + s.Lost.Count + " remapBack=" + (s.FakeKb.Keys[0][17 * 4] == 10));
      } catch (Exception e) { File.WriteAllText(Path.Combine(dir, "result.txt"), e.ToString()); }
      Application.Current.Shutdown();
    }
    /// <summary>Pictures for the project page: the remaining pages, and frames of keys being pressed (frame-number-milliseconds.png).</summary>
    static async Task Docs(Session s, MainWindow w, string dir) {
      w.PickMacro(1); foreach (var p in new[] { "Macros", "Settings", "Backups" }) { w.Go(p); await Snap(w, Path.Combine(dir, "doc-" + p + ".png")); }
      w.Go("Keys"); w.Pick(9); int n = 0;
      Func<int, int[], Task> press = async (ms, keys) => { foreach (int k in keys) s.FakeKb.Depth[k] = 320; await Task.Delay(330); await Snap(w, Path.Combine(dir, "frame-" + (n++).ToString("00") + "-" + ms + ".png")); foreach (int k in keys) s.FakeKb.Depth[k] = 0; };
      int H = 39, E = 20, L = 57, O = 56, Fn = 17, Space = 41, Win = 65, Enter = 81;
      await press(900, new int[0]); foreach (int k in new[] { H, E, L, O }) await press(450, new[] { k }); await press(900, new[] { Enter }); await press(1300, new[] { Fn }); await press(2000, new[] { Fn, Space }); await press(1500, new[] { Fn, Enter }); await press(1500, new[] { Win }); await Task.Delay(500); await press(700, new int[0]);
    }
    static void kv0(MainWindow w) { w.Pick(65); }
    static async Task Snap(Window w, string f) { await Task.Delay(250); var v = (FrameworkElement)w.Content; var r = new RenderTargetBitmap((int)v.ActualWidth, (int)v.ActualHeight, 96, 96, PixelFormats.Pbgra32); var d = new DrawingVisual(); using (var c = d.RenderOpen()) { c.DrawRectangle(w.Background, null, new Rect(v.RenderSize)); c.DrawRectangle(new VisualBrush(v), null, new Rect(v.RenderSize)); } r.Render(d); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(r)); using (var o = File.Create(f)) e.Save(o); }
  }
  public sealed partial class MainWindow {
    internal void PickMacro(int n) { macroSel = n; }
    internal void Pick(int i) { kv.Select(new[] { i }); }
    internal void Demo() {
      var e = s.Edit; e.SetKey(OpenFun60.Snap.Keys(0, 0), 17, 0x010A); e.SetKey(OpenFun60.Snap.Keys(0, 0), 65, 0xE300); e.SetKey(OpenFun60.Snap.Keys(0, 0), 27, KeyValue.Combo(3, 6, 0)); e.SetKey(OpenFun60.Snap.Keys(0, 0), 71, KeyValue.Macro(0, 0)); PutMacro(1, 2, Macros.FromText("Hello"));
      kv.Select(new[] { 27 }); foreach (int i in Wasd) { e[Mg(7)][i] = 128; e.SetU16(Mg(0), i, 80); } e[Mg(7)][3] = 2; e[OpenFun60.Snap.Dks(0)][12] = 0x12; e["led"][0] = 13; for (int i = 0; i < 126; i++) { e["pic"][3 * i] = (byte)(i * 3); e["pic"][3 * i + 1] = 90; e["pic"][3 * i + 2] = (byte)(255 - i * 3); } kv.Select(new[] { 3 });
    }
  }
}
