using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace OpenFun60 {
  public class DeviceException : Exception { public DeviceException(string m) : base(m) { } }

  /// <summary>Raw 64-byte feature-report pipe to the keyboard.</summary>
  public interface ITransport : IDisposable {
    void Set(byte[] report64);
    byte[] Get();
    event Action<byte[]> Event;
    bool Simulated { get; }
  }

  /// <summary>Talks to the keyboard's vendor HID collection directly. No driver, service or helper process.</summary>
  public sealed class HidTransport : ITransport {
    static readonly string[] Wired = { "vid_3151&pid_5030", "vid_3151&pid_5029", "vid_3151&pid_502f" };
    const string Dongle = "vid_3151&pid_502b";
    public bool Simulated { get { return false; } }
    public event Action<byte[]> Event;
    readonly SafeFileHandle cfg;
    SafeFileHandle evt;
    volatile bool closing;

    HidTransport(string cfgPath, string evtPath) {
      cfg = CreateFile(cfgPath, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
      if (cfg.IsInvalid) throw new DeviceException("Windows would not open the keyboard (error " + Marshal.GetLastWin32Error() + ").");
      if (evtPath == null) return;
      evt = CreateFile(evtPath, 0x80000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
      if (evt.IsInvalid) { evt = null; return; }
      new Thread(ReadLoop) { IsBackground = true, Name = "hid-events" }.Start();
    }

    void ReadLoop() {
      try {
        using (var fs = new FileStream(evt, FileAccess.Read, 1, true)) {
          var buf = new byte[64];
          while (!closing) {
            int n = fs.EndRead(fs.BeginRead(buf, 0, buf.Length, null, null));
            if (n < 4) continue;
            var copy = new byte[n]; Array.Copy(buf, copy, n);
            var h = Event; if (h != null) h(copy);
          }
        }
      } catch (Exception) { /* unplugged or closed */ }
    }

    public void Set(byte[] r) {
      var b = new byte[65]; Array.Copy(r, 0, b, 1, Math.Min(64, r.Length));
      if (!HidD_SetFeature(cfg, b, 65)) throw new DeviceException("The keyboard stopped responding.");
    }
    public byte[] Get() {
      var b = new byte[65];
      if (!HidD_GetFeature(cfg, b, 65)) throw new DeviceException("The keyboard stopped responding.");
      var r = new byte[64]; Array.Copy(b, 1, r, 0, 64); return r;
    }
    public void Dispose() {
      closing = true;
      if (evt != null) { CancelIoEx(evt, IntPtr.Zero); evt.Dispose(); }
      cfg.Dispose();
    }

    /// <summary>True after Open() found the dongle but no answering keyboard behind it.</summary>
    public static bool DongleOnly { get; private set; }
    public static bool DonglePresent() { return Paths().Any(p => p.IndexOf(Dongle, StringComparison.OrdinalIgnoreCase) >= 0); }
    public static bool CablePresent() { return Paths().Any(p => Wired.Any(w => p.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)); }

    /// <summary>The cable if connected, else the 2.4 GHz dongle. Null when the keyboard can't be reached.</summary>
    public static ITransport Open() {
      DongleOnly = false; HidTransport t; foreach (var w in Wired) if ((t = Open(w)) != null) return t;
      t = Open(Dongle); if (t == null) return null;
      var d = new DongleTransport(t);
      try { if (Keyboard.Alone(d.Reachable)) return d; } catch (DeviceException) { }
      d.Dispose(); DongleOnly = true; return null;
    }
    static HidTransport Open(string device) {
      string cfgPath = null, evtPath = null;
      foreach (var path in Paths()) {
        if (path.IndexOf(device, StringComparison.OrdinalIgnoreCase) < 0) continue;
        using (var h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) {
          if (h.IsInvalid) continue;
          IntPtr pp; if (!HidD_GetPreparsedData(h, out pp)) continue;
          var caps = new Caps(); HidP_GetCaps(pp, ref caps); HidD_FreePreparsedData(pp);
          if (caps.UsagePage != 0xFFFF) continue;
          if (caps.Usage == 2 && caps.FeatureLen == 65) cfgPath = path;
          else if (caps.Usage == 1 && caps.InputLen > 0) evtPath = path;
        }
      }
      return cfgPath == null ? null : new HidTransport(cfgPath, evtPath);
    }

    static IEnumerable<string> Paths() {
      Guid g; HidD_GetHidGuid(out g);
      IntPtr set = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);
      var list = new List<string>();
      if (set == new IntPtr(-1)) return list;
      try {
        for (int i = 0; ; i++) {
          var d = new IfData(); d.Size = Marshal.SizeOf(typeof(IfData));
          if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref d)) break;
          int need; SetupDiGetDeviceInterfaceDetail(set, ref d, IntPtr.Zero, 0, out need, IntPtr.Zero);
          IntPtr mem = Marshal.AllocHGlobal(need);
          try {
            Marshal.WriteInt32(mem, IntPtr.Size == 8 ? 8 : 6);
            if (SetupDiGetDeviceInterfaceDetail(set, ref d, mem, need, out need, IntPtr.Zero))
              list.Add(Marshal.PtrToStringUni(IntPtr.Add(mem, 4)));
          } finally { Marshal.FreeHGlobal(mem); }
        }
      } finally { SetupDiDestroyDeviceInfoList(set); }
      return list;
    }

    [StructLayout(LayoutKind.Sequential)] struct IfData { public int Size; public Guid G; public int Flags; public IntPtr R; }
    [StructLayout(LayoutKind.Sequential)] struct Caps {
      public ushort Usage, UsagePage, InputLen, OutputLen, FeatureLen;
      [MarshalAs(UnmanagedType.ByValArray, SizeConst = 27)] public ushort[] Rest;
    }
    [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] b, int n);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_GetFeature(SafeFileHandle h, byte[] b, int n);
    [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, ref Caps c);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr w, int f);
    [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid g, int i, ref IfData o);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref IfData d, IntPtr m, int n, out int need, IntPtr z);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string p, uint a, uint s, IntPtr sec, uint c, uint f, IntPtr t);
    [DllImport("kernel32.dll")] static extern bool CancelIoEx(SafeFileHandle h, IntPtr o);
  }
}
