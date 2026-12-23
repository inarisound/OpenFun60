using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace OpenFun60 {
  /// <summary>Feeds the "follow music" and "follow screen" effects. Runs only while one of them is selected; nothing is recorded or stored.</summary>
  public sealed class LiveLight : IDisposable {
    volatile bool stop; Thread th; public int Mode { get; private set; } public string Problem; readonly Action<byte[]> send;
    public LiveLight(Action<byte[]> send) { this.send = send; }
    /// <summary>0 off, 1 screen, 2 music</summary>
    public void Set(int mode) {
      if (mode == Mode && (mode == 0 || th != null && th.IsAlive)) return;
      stop = true; if (th != null) th.Join(1500); Mode = mode; Problem = null; if (mode == 0) { th = null; return; }
      stop = false; th = new Thread(mode == 1 ? (ThreadStart)Screen : Music) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "live-light" }; th.Start();
    }
    public void Dispose() { Set(0); }

    void Screen() {
      IntPtr dst = CreateCompatibleDC(IntPtr.Zero), scr = GetDC(IntPtr.Zero), bmp = CreateCompatibleBitmap(scr, 16, 9), old = SelectObject(dst, bmp);
      var bi = new Bih { Size = 40, W = 16, H = 9, Planes = 1, Bits = 32 }; var px = new byte[16 * 9 * 4]; byte lr = 0, lg = 0, lb = 0;
      try {
        SetStretchBltMode(dst, 4);
        while (!stop) {
          StretchBlt(dst, 0, 0, 16, 9, scr, 0, 0, GetSystemMetrics(0), GetSystemMetrics(1), 0x00CC0020); SelectObject(dst, old); GetDIBits(dst, bmp, 0, 9, px, ref bi, 0); SelectObject(dst, bmp);
          // Saturated pixels count more, so a grey page with one picture still gives a colour.
          double r = 0, g = 0, b = 0, w = 0; for (int i = 0; i < px.Length; i += 4) { int hi = Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])), lo = Math.Min(px[i], Math.Min(px[i + 1], px[i + 2])); double k = 1 + (hi - lo) / 32.0; b += k * px[i]; g += k * px[i + 1]; r += k * px[i + 2]; w += k; }
          byte R = (byte)(r / w), G = (byte)(g / w), B = (byte)(b / w);
          if (Math.Abs(R - lr) + Math.Abs(G - lg) + Math.Abs(B - lb) > 5) { lr = R; lg = G; lb = B; send(new byte[] { R, G, B }); }
          Thread.Sleep(80);
        }
      } catch (Exception e) { Problem = e.Message; } finally { SelectObject(dst, old); DeleteObject(bmp); DeleteDC(dst); ReleaseDC(IntPtr.Zero, scr); }
    }

    void Music() {
      IAudioClient ac = null; IntPtr fmt = IntPtr.Zero;
      try {
        var en = (IMMDeviceEnumerator)new MMDeviceEnumerator(); IMMDevice dev; Check(en.GetDefaultAudioEndpoint(0, 1, out dev)); var iid = typeof(IAudioClient).GUID; object o; Check(dev.Activate(ref iid, 23, IntPtr.Zero, out o)); ac = (IAudioClient)o;
        Check(ac.GetMixFormat(out fmt)); int ch = Marshal.ReadInt16(fmt, 2), rate = Marshal.ReadInt32(fmt, 4), bits = Marshal.ReadInt16(fmt, 14); if (bits != 32) throw new Exception("Unsupported audio format (" + bits + " bit).");
        var none = Guid.Empty; Check(ac.Initialize(0, 0x20000, 2000000, 0, fmt, ref none)); var cid = typeof(IAudioCaptureClient).GUID; Check(ac.GetService(ref cid, out o)); var cc = (IAudioCaptureClient)o; Check(ac.Start());
        const int N = 1024; var ring = new float[N]; int pos = 0; var re = new double[N]; var im = new double[N]; var smooth = new double[16]; double peak = 1; var tmp = new float[0]; bool silent = false;
        while (!stop) {
          Thread.Sleep(33); int n; Check(cc.GetNextPacketSize(out n)); bool any = false;
          while (n > 0) { IntPtr p; int fr, fl; long a, b; Check(cc.GetBuffer(out p, out fr, out fl, out a, out b)); if (tmp.Length < fr * ch) tmp = new float[fr * ch]; Marshal.Copy(p, tmp, 0, fr * ch); for (int i = 0; i < fr; i++) { float v = 0; if ((fl & 2) == 0) for (int c = 0; c < ch; c++) v += tmp[i * ch + c]; ring[pos] = v / ch; pos = (pos + 1) % N; } any = true; Check(cc.ReleaseBuffer(fr)); Check(cc.GetNextPacketSize(out n)); }
          if (!any) Array.Clear(ring, 0, N);
          for (int i = 0; i < N; i++) { re[i] = ring[(pos + i) % N] * (.5 - .5 * Math.Cos(2 * Math.PI * i / N)); im[i] = 0; }
          Fft(re, im); var outb = new byte[16]; double top = 0; bool zero = true;
          for (int k = 0; k < 16; k++) { double f0 = 50 * Math.Pow(240, k / 16.0), f1 = 50 * Math.Pow(240, (k + 1) / 16.0); int i0 = Math.Max(1, (int)(f0 * N / rate)), i1 = Math.Min(N / 2 - 1, Math.Max(i0, (int)(f1 * N / rate))); double m = 0; for (int i = i0; i <= i1; i++) m = Math.Max(m, Math.Sqrt(re[i] * re[i] + im[i] * im[i])); m *= 1 + k / 12.0; top = Math.Max(top, m); smooth[k] = Math.Max(m, smooth[k] * .72); }
          peak = Math.Max(2, Math.Max(top, peak * .995));
          for (int k = 0; k < 16; k++) { outb[k] = (byte)Math.Min(5, Math.Round(5 * Math.Pow(smooth[k] / peak, .7))); if (outb[k] > 0) zero = false; }
          if (!(zero && silent)) send(outb); silent = zero;
        }
        ac.Stop();
      } catch (Exception e) { Problem = "Music lighting stopped: " + e.Message; } finally { if (fmt != IntPtr.Zero) Marshal.FreeCoTaskMem(fmt); if (ac != null) Marshal.ReleaseComObject(ac); }
    }
    static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
    public static void Fft(double[] re, double[] im) {
      int n = re.Length; for (int i = 1, j = 0; i < n; i++) { int b = n >> 1; for (; (j & b) != 0; b >>= 1) j ^= b; j ^= b; if (i < j) { double t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; } }
      for (int len = 2; len <= n; len <<= 1) { double a = -2 * Math.PI / len; for (int i = 0; i < n; i += len) for (int k = 0; k < len / 2; k++) { double c = Math.Cos(a * k), s = Math.Sin(a * k); int u = i + k, v = u + len / 2; double x = re[v] * c - im[v] * s, y = re[v] * s + im[v] * c; re[v] = re[u] - x; im[v] = im[u] - y; re[u] += x; im[u] += y; } }
    }

    [StructLayout(LayoutKind.Sequential)] struct Bih { public int Size, W, H; public short Planes, Bits; public int Comp, Img, X, Y, Used, Imp; }
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr h); [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr h, int w, int hh); [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr h, IntPtr o); [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o); [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr h);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr h, int m); [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int sw, int sh, int rop); [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr h, IntPtr b, int s, int n, byte[] p, ref Bih i, int u);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr w); [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr w, IntPtr h); [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IMMDeviceEnumerator { [PreserveSig] int EnumAudioEndpoints(int f, int m, out IntPtr c); [PreserveSig] int GetDefaultAudioEndpoint(int f, int r, out IMMDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IMMDevice { [PreserveSig] int Activate(ref Guid i, int c, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IAudioClient {
      [PreserveSig] int Initialize(int share, int flags, long dur, long per, IntPtr fmt, ref Guid s); [PreserveSig] int GetBufferSize(out int n); [PreserveSig] int GetStreamLatency(out long l); [PreserveSig] int GetCurrentPadding(out int p); [PreserveSig] int IsFormatSupported(int s, IntPtr f, out IntPtr c);
      [PreserveSig] int GetMixFormat(out IntPtr f); [PreserveSig] int GetDevicePeriod(out long d, out long m); [PreserveSig] int Start(); [PreserveSig] int Stop(); [PreserveSig] int Reset(); [PreserveSig] int SetEventHandle(IntPtr h); [PreserveSig] int GetService(ref Guid i, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }
    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IAudioCaptureClient { [PreserveSig] int GetBuffer(out IntPtr d, out int n, out int f, out long dp, out long q); [PreserveSig] int ReleaseBuffer(int n); [PreserveSig] int GetNextPacketSize(out int n); }
  }
}
