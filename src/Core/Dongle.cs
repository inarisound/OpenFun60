using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace OpenFun60 {
  /// <summary>
  /// Reaches the keyboard through its 2.4 GHz dongle. The dongle relays ordinary commands and keeps the answer until it is fetched:
  /// F6 05 = talk to the keyboard, F7 = status (answered by the dongle itself, costs the keyboard no battery), FC = fetch the answer.
  /// </summary>
  public sealed class DongleTransport : ITransport {
    readonly ITransport raw; readonly Stopwatch sinceSend = new Stopwatch(); byte[] last; bool routed, unconfirmed;
    public DongleTransport(ITransport raw) { this.raw = raw; raw.Event += b => { var h = Event; if (h != null) h(b); }; }
    public event Action<byte[]> Event;
    public bool Simulated { get { return raw.Simulated; } }
    public void Dispose() { raw.Dispose(); }
    void Pause(int ms) { if (!Simulated) Thread.Sleep(ms); }
    void Local(params byte[] b) { var m = new byte[64]; b.CopyTo(m, 0); raw.Set(m); }

    /// <summary>[0] answer waiting, [1] battery percent (0 when unknown or the keyboard isn't on this dongle), [5] last command delivered.</summary>
    public byte[] Status() { Local(0xF7); Pause(1); return raw.Get(); }
    public int Percent { get { return Status()[1]; } }

    bool Until(Func<byte[], bool> ok, int ms) {
      var w = Stopwatch.StartNew();
      for (int n = 0; Simulated ? n < 60 : w.ElapsedMilliseconds < ms; n++) { if (ok(Status())) return true; }
      return false;
    }
    void Send(byte[] r, int length) {
      // Commands without an answer: give the radio time to deliver one before sending the next.
      if (unconfirmed) Until(s => s[5] == 1, 120);
      if (!routed || sinceSend.ElapsedMilliseconds > 500) { Local(0xF6, 5); Pause(5); }
      if (length > 0) { Local(0xFE, (byte)length); Pause(2); }
      raw.Set(r); routed = true; unconfirmed = (r[0] & 0x80) == 0; sinceSend.Restart();
    }
    public void Set(byte[] r) { last = (byte[])r.Clone(); Send(r, 0); }
    /// <summary>Short packet for live lighting; not waited for or repeated.</summary>
    public void Live(byte[] r, int length) { Send(r, length); }

    public byte[] Get() {
      if (last == null || (last[0] & 0x80) == 0) throw new InvalidOperationException("Nothing was asked.");
      for (int n = 0; n < 8; n++) {
        // Radio packets can get lost, and the first one may have to wake the keyboard, so reads are simply asked again.
        if (n > 0) Send(last, 0);
        // An answer never takes less than about 9 ms by radio, so asking earlier would only burn CPU time.
        Pause((int)Math.Max(1, 8 - sinceSend.ElapsedMilliseconds));
        if (!Until(s => s[0] == 1 && (Simulated || sinceSend.ElapsedMilliseconds >= 4), n == 0 ? 500 : 300)) continue;
        Local(0xFC); Pause(1); return raw.Get();
      }
      throw new DeviceException("The keyboard doesn't answer over the dongle. Press a key to wake it, or connect the cable, then try again.");
    }
    /// <summary>True if the keyboard is switched to this dongle and awake.</summary>
    public bool Reachable() { for (int n = 0; n < 2; n++) if (Probe()) return true; return false; }
    bool Probe() {
      // Not decided by the battery level: right after switching on, the dongle may not know it yet.
      var q = new byte[64]; q[0] = 0x8F; q[7] = 0x70; Set(q);
      if (!Until(s => s[0] == 1 && (Simulated || sinceSend.ElapsedMilliseconds >= 4), 450)) return false;
      Local(0xFC); Pause(2); return raw.Get()[0] == 0x8F;
    }
  }

  /// <summary>Simulated dongle in front of a simulated keyboard, with packet loss. For the tests.</summary>
  public sealed class FakeDongle : ITransport {
    public readonly FakeTransport Kb; readonly Random rnd = new Random(7); public double Loss; public bool Asleep; public int Sent, Local; int route = 0x0A, mode, ready = -1; byte[] cached = new byte[64];
    public FakeDongle(FakeTransport k) { Kb = k; k.Event += b => { var h = Event; if (h != null) h(b); }; }
    public event Action<byte[]> Event; public bool Simulated { get { return true; } } public void Dispose() { }
    public void Set(byte[] r) {
      switch (r[0]) { case 0xF6: route = r[1]; Local++; return; case 0xF7: case 0xFC: mode = r[0]; Local++; return; case 0xFE: Local++; return; }
      Sent++; mode = 0; ready = -1; if (route != 5 || Asleep || rnd.NextDouble() < Loss) return;
      Kb.Set(r); if ((r[0] & 0x80) == 0) return; var a = Kb.Get(); if (rnd.NextDouble() < Loss) return; cached = a; ready = 3;
    }
    public byte[] Get() {
      if (mode == 0xFC) return (byte[])cached.Clone(); if (mode != 0xF7) return new byte[64];
      if (ready > 0) ready--; var s = new byte[64]; s[0] = (byte)(ready == 0 ? 1 : 0); s[1] = 87; s[4] = s[5] = s[6] = 1; return s;
    }
  }
}
