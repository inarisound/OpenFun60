using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;

namespace OpenFun60 {
  /// <summary>
  /// Feeds the battery log. It uses the level the app reads from the dongle once a minute anyway, which the dongle answers by itself, and
  /// counts key presses as Windows reports them. The keyboard gets no extra traffic. Off unless the user switches it on.
  /// </summary>
  public sealed class BatteryWatch {
    readonly Session s; readonly Settings cfg; readonly EffectRunner fx; HwndSource sink; public BatteryLog Log; public event Action Changed = () => { }; int points; DateTime seen = DateTime.MinValue;
    public BatteryWatch(Session s, Settings cfg, EffectRunner fx) { this.s = s; this.cfg = cfg; this.fx = fx; s.Level += Read; s.Changed += () => { if (cfg.BatteryLog && Log != null && s.Connected && !s.Kb.Wireless) { Log.Cable(DateTime.Now); Tell(); } }; if (cfg.BatteryLog) Start(); }
    public bool On { get { return cfg.BatteryLog; } }
    public void Set(bool on) { cfg.BatteryLog = on; cfg.Save(); if (on) { Start(); if (s.Connected && s.Kb.Wireless && s.Percent > 0) Read(s.Percent); } else Stop(); Changed(); }
    void Start() { if (Log == null) Log = new BatteryLog(BatteryLog.DefaultFile); if (sink != null || s.Fake) return; sink = new HwndSource(new HwndSourceParameters("OpenFun60-battery") { ParentWindow = new IntPtr(-3), WindowStyle = 0 }); sink.AddHook(Hook); Register(0x100, sink.Handle); }
    void Stop() { if (Log != null) Log.Flush(DateTime.Now); if (sink == null) return; Register(1, IntPtr.Zero); sink.Dispose(); sink = null; }
    public void Close() { if (cfg.BatteryLog) Stop(); }
    int Count { get { return Log.Runs.Count * 100000 + (Log.Current == null ? 0 : Log.Current.Points.Count); } }
    /// <summary>For showing: writes down what was counted since the last entry.</summary>
    public void Now() { if (!cfg.BatteryLog || Log == null) return; Log.Flush(DateTime.Now); points = Count; }
    void Tell() { int n = Count; if (n != points) { points = n; Changed(); } }

    /// <summary>What is being compared: profile, light, effect of the app and deep sleep.</summary>
    public string Condition { get {
      var d = s.Dev; string light = fx.Spec.On ? "animation \"" + (fx.Spec.Name ?? "own mix") + "\"" : Edit.LightsOff(d) ? "lights off" : d["led"][0] == 0 || d["led"][2] == 0 ? "lights dark" : Edit.Effects[Math.Min(Edit.Effects.Length - 1, (int)d["led"][0])] + ", brightness " + d["led"][2]; int deep = Deep;
      return ProfileNames.Say(s.Active) + ": " + light + ", " + (deep == 0 ? "never sleeps" : "sleeps after " + (deep % 60 == 0 ? deep / 60 + " min" : deep + " s"));
    } }
    int Deep { get { return BitConverter.ToUInt16(s.Dev["sleep"], 6); } }
    void Read(int percent) {
      if (!cfg.BatteryLog || Log == null || !s.Connected || !s.Kb.Wireless) return; var t = DateTime.Now; if (seen != DateTime.MinValue && (t - seen).TotalMinutes > 5) Log.Skip(t); seen = t; Log.Level(t, percent, Condition, Deep, fx.Active || s.WindowActive); Tell();
    }

    // ---------------------------------------------------------------- counting key presses, never which ones
    [StructLayout(LayoutKind.Sequential)] struct Device { public ushort Page, Usage; public uint Flags; public IntPtr Window; }
    [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(Device[] d, uint n, uint size); [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint what, byte[] data, ref uint size, uint header); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint GetRawInputDeviceInfo(IntPtr h, uint what, StringBuilder s, ref uint size);
    static void Register(uint flags, IntPtr w) { RegisterRawInputDevices(new[] { new Device { Page = 1, Usage = 6, Flags = flags, Window = w } }, 1, (uint)Marshal.SizeOf(typeof(Device))); }
    readonly Dictionary<IntPtr, bool> mine = new Dictionary<IntPtr, bool>(); readonly byte[] head = new byte[8 + 2 * IntPtr.Size]; int half;
    IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) {
      if (msg != 0xFF || Log == null) return IntPtr.Zero; uint n = (uint)head.Length; // 0x10000005: only the header, which says from which keyboard it comes, not the key
      if (GetRawInputData(l, 0x10000005, head, ref n, n) != head.Length) return IntPtr.Zero; var dev = IntPtr.Size == 8 ? new IntPtr(BitConverter.ToInt64(head, 8)) : new IntPtr(BitConverter.ToInt32(head, 8)); bool ok;
      if (!mine.TryGetValue(dev, out ok)) { var b = new StringBuilder(400); uint len = 400; GetRawInputDeviceInfo(dev, 0x20000007, b, ref len); mine[dev] = ok = b.ToString().IndexOf("VID_3151", StringComparison.OrdinalIgnoreCase) >= 0; }
      // Down and up each make a message, so every second one counts as a press.
      if (ok && ++half % 2 == 0) Log.Key(DateTime.Now); return IntPtr.Zero;
    }
  }
}
