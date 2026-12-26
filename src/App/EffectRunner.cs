using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace OpenFun60 {
  /// <summary>Every profile can have its own live effect. Runs the one of the active profile and puts the normal lighting back afterwards.</summary>
  public sealed class EffectRunner {
    readonly Session s; readonly Dispatcher ui = Dispatcher.CurrentDispatcher; readonly DispatcherTimer retry; Thread th; volatile bool stop; volatile bool keep; Keyboard on; FileSystemWatcher watch;
    public LiveEffect[] All = LiveEffect.LoadAll(); public LiveEffect Running;
    static readonly LiveEffect Off = new LiveEffect();
    /// <summary>What the active profile should show. A flashing effect counts only once the user has confirmed the warning.</summary>
    public LiveEffect Spec { get { var e = s.Active >= 0 && s.Active < 4 ? All[s.Active] : Off; return e.Flashing && !LiveEffect.FlashingAllowed || e.Free && !(FreeLight.Allowed && s.Kb != null && FreeLight.Fits(s.Kb.Id, s.Kb.Firmware)) ? Off : e; } } public string Problem; public event Action Changed = () => { };
    /// <summary>Latest key depths, shared with the window so the keyboard isn't read twice.</summary>
    public volatile int[] Depth; public volatile int DepthAt;

    public EffectRunner(Session s) {
      this.s = s; retry = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) }; retry.Tick += (o, e) => { retry.Stop(); Update(); };
      s.Changed += Update; s.LightsChanged += () => { if (s.Active < 0 || s.Active > 3 || !All[s.Active].On) return; keep = Running != null; Choose(s.Active, new LiveEffect()); };
      s.LightTaken = () => th != null && th.IsAlive || Spec.On; s.EffectsMoved += () => { All = LiveEffect.LoadAll(); Update(); Changed(); };
      if (s.Fake) return;
      watch = new FileSystemWatcher(Store.Data, LiveEffect.ActiveFile); FileSystemEventHandler h = (o, e) => ui.BeginInvoke((Action)(() => { All = LiveEffect.LoadAll(); Update(); Changed(); })); watch.Changed += h; watch.Created += h; watch.EnableRaisingEvents = true;
    }
    public void Choose(int profile, LiveEffect e) { All[profile] = e; try { LiveEffect.SaveAll(All); } catch (IOException ex) { Problem = ex.Message; } Update(); Changed(); }

    bool Wanted { get { return Spec.On && s.Connected && Model.Current.Allowed; } }
    void Update() {
      if (th != null && !th.IsAlive) th = null;
      if (th != null) { if (!Wanted || !Spec.Looks(Running) || on != s.Kb) stop = true; if (stop) retry.Interval = TimeSpan.FromMilliseconds(300); if (stop && !retry.IsEnabled) retry.Start(); return; }
      if (!Wanted || s.Busy) { if (Wanted && !retry.IsEnabled) retry.Start(); return; }
      retry.Interval = TimeSpan.FromSeconds(4); stop = keep = false; Problem = null; Running = Spec; on = s.Kb; var spec = Spec; var kb = on; var lights = new Snap(); lights["led"] = (byte[])s.Dev["led"].Clone(); lights["ledon"] = (byte[])s.Dev["ledon"].Clone();
      th = new Thread(() => Loop(kb, spec, lights)) { IsBackground = true, Name = "live-effect" }; th.Start(); Changed();
    }
    /// <summary>Stops and waits until the normal lighting is back. For quitting.</summary>
    public void Dispose() { stop = true; var t = th; if (t != null) t.Join(6000); }

    void Loop(Keyboard kb, LiveEffect spec, Snap lights) {
      try {
        LiveEffect.KeepBase(lights); var mode = new Snap(); mode["led"] = spec.Led(); mode["ledon"] = new byte[2]; kb.Apply(mode, new[] { "led", "ledon" }, null);
        var paint = new EffectPainter(spec); var held = new HashSet<int>(); var w = Stopwatch.StartNew(); double last = 0; bool shown = false; byte[] sent = null; double at = 0, full = 0; int errors = 0;
        while (!stop) {
          // Reading key depths costs battery, so it only happens around the time something is being typed or clicked on the PC.
          if (!s.Fake && (spec.Loops ? IdleMs() > 60000 : !shown && held.Count == 0 && IdleMs() > 1500)) { if (spec.Loops && sent != null) { if (spec.Free) kb.Free(new byte[paint.Free.Length], true); else kb.Levels(new byte[16]); sent = null; } Thread.Sleep(40); last = w.Elapsed.TotalSeconds; continue; }
          if (s.Busy) { Thread.Sleep(50); continue; }
          try {
            // An animation that only loops doesn't need to know what is typed.
            var fresh = new List<int>(); if (!spec.Loops) { var d = kb.LiveTravel(); Depth = d; DepthAt = Environment.TickCount;
            foreach (var k in KeyValue.Layout) { int i = k.Index; if (d[i] >= 45) { if (held.Add(i)) fresh.Add(i); } else if (d[i] < 25) held.Remove(i); } }
            double now = w.Elapsed.TotalSeconds; shown = paint.Step(Math.Min(.25, now - last), fresh); last = now;
            var data = spec.Free ? paint.Free : spec.WholeKeyboard ? paint.Rgb : paint.Bands;
            if (sent == null || !sent.SequenceEqual(data) || shown && now - at > (spec.Free ? .25 : .5)) { if (spec.Free) { kb.Free(LedColor.ToLed(data), sent == null || now - full > .25); if (sent == null || now - full > .25) full = now; } else if (spec.WholeKeyboard) kb.ScreenColor(LedColor.ToLed(data[0]), LedColor.ToLed(data[1]), LedColor.ToLed(data[2])); else kb.Levels(data); sent = (byte[])data.Clone(); at = now; }
            errors = 0; int spent = (int)((w.Elapsed.TotalSeconds - now) * 1000); Thread.Sleep(Math.Max(1, 16 - spent));
          } catch (DeviceException) { if (++errors > 4) throw; held.Clear(); shown = false; Thread.Sleep(400); }
        }
      } catch (Exception e) { Problem = e.Message; }
      finally {
        // The profile may have changed in the meantime: its own light comes back, not the one from before.
        try { var mine = s.Active >= 0 && s.Active < 4 ? ProfileLights.Load()[s.Active] : null; if (mine != null) lights = mine; if (!keep) kb.Apply(lights, new[] { "led", "ledon" }, null); LiveEffect.DropBase(); } catch (Exception) { /* kept in the file; put back on the next connection */ }
        Depth = null; ui.BeginInvoke((Action)(() => { th = null; Running = null; Changed(); if (Wanted && !retry.IsEnabled) retry.Start(); var no = s.KeepLight(); }));
      }
    }
    public bool Active { get { return Running != null; } }

    [StructLayout(LayoutKind.Sequential)] struct LastInput { public int Size; public int Time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput l);
    /// <summary>Time since any keyboard or mouse input. Windows only gives a time here, not which key it was.</summary>
    static int IdleMs() { var l = new LastInput { Size = 8 }; return GetLastInputInfo(ref l) ? Environment.TickCount - l.Time : 0; }
    public static bool UsedWithin(int ms) { return IdleMs() < ms; }
  }
}
