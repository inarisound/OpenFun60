using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace OpenFun60 {
  /// <summary>
  /// The keyboard's protocol plus the rules that keep it from losing settings:
  ///  * a profile is only ever written while it is active (writing another profile overwrites it with the active one);
  ///  * macro slot numbers are doubled on write (the firmware halves them and drops odd ones);
  ///  * everything written is read back and compared, and retried or reported if it didn't stick.
  /// </summary>
  public sealed class Keyboard : IDisposable {
    public const int KeyCount = 126, MacroSlots = 32;
    public static readonly int[] MagSubs = { 0, 1, 2, 3, 4, 5, 6, 7, 9 };
    public static bool IsU16(int sub) { return sub <= 4 || sub == 6; }

    readonly ITransport t; readonly object io = new object();
    public int Firmware, Id;
    public event Action<byte[]> Event;

    public Keyboard(ITransport tr) {
      t = tr; t.Event += b => { var h = Event; if (h != null) h(b); };
      var i = Io(() => Q(0x8F)); Id = i[1] | i[2] << 8; Firmware = i[7] | i[8] << 8;
      var m = Model.Find(Id); if (m != null) Model.Use(m);
    }
    public bool Wireless { get { return t is DongleTransport; } }
    /// <summary>What the keyboard held last time. A reply equal to it is accepted at once; anything else is read twice.</summary>
    Snap hint;
    public bool Supported { get { return Model.Find(Id) != null; } }
    public void Dispose() { t.Dispose(); }

    [DllImport("winmm.dll")] static extern int timeBeginPeriod(int ms);
    [DllImport("winmm.dll")] static extern int timeEndPeriod(int ms);
    // The app and the MCP server may both be running; this lock spans processes, so their steps never interleave.
    static readonly Mutex Shared = new Mutex(false, "OpenFun60-io");
    T Io<T>(Func<T> f) {
      lock (io) {
        bool real = !t.Simulated;
        if (real) return Alone(f); return f();
      }
    }
    /// <summary>Also used while connecting: a second program fetching answers from the dongle at the same time would steal ours.</summary>
    public static T Alone<T>(Func<T> f) {
      try { if (!Shared.WaitOne(90000)) throw new DeviceException("Another OpenFun60 program is still busy with the keyboard. Try again."); } catch (AbandonedMutexException) { /* the other program was closed; the lock is ours now */ }
      timeBeginPeriod(1); try { return f(); } finally { timeEndPeriod(1); Shared.ReleaseMutex(); }
    }
    /// <summary>Runs several steps without anyone else touching the keyboard in between.</summary>
    public T Exclusive<T>(Func<T> f) { return Io(f); }
    void Io(Action f) { Io(() => { f(); return 0; }); }

    /// <summary>Time the firmware needs; the simulated keyboard needs none.</summary>
    void Wait(int ms) { if (!t.Simulated) Thread.Sleep(ms); }

    // ---------------------------------------------------------------- packets
    static byte[] Packet(byte[] b, int ck) {
      var m = new byte[64]; Array.Copy(b, m, Math.Min(64, b.Length));
      int s = 0; for (int i = 0; i < ck; i++) s += m[i];
      m[ck] = (byte)(255 - (s & 255)); return m;
    }
    void W(params byte[] b) { t.Set(Packet(b, 7)); }
    static byte[] Join(byte[] a, byte[] d, int off, int n) { var r = new byte[8 + n]; Array.Copy(a, r, Math.Min(8, a.Length)); Array.Copy(d, off, r, 8, n); return r; }

    /// <summary>Reads until two replies in a row agree and the keyboard isn't just echoing the request (it does that while saving).</summary>
    byte[] QRaw(bool table, params byte[] cmd) { return Ask(table, cmd, null, 0); }
    byte[] Ask(bool table, byte[] cmd, byte[] known, int at) {
      // Settings overwrite byte 1 of the request, so a marker there tells a real answer from the "still saving" echo.
      if (!table) cmd = new byte[] { cmd[0], 0xEE };
      var req = Packet(cmd, 7); byte[] last = null;
      for (int i = 0; i < 60; i++) {
        t.Set(req); Wait(i < 4 ? 1 : i < 12 ? 7 : 25); // measured: no stale reply from 0.5 ms up; slower again if replies disagree
        var r = t.Get();
        bool bad = table ? r.Take(8).SequenceEqual(req.Take(8)) : r[0] != cmd[0] || r[1] == 0xEE;
        if (!bad && known != null && known.Length >= at + 64 && r.SequenceEqual(known.Skip(at).Take(64))) return r;
        if (!bad && last != null && last.SequenceEqual(r)) return r;
        last = bad ? null : r;
      }
      throw new DeviceException("The keyboard gave no stable answer. If the MonsGeek driver is open, close it: two programs can't configure the keyboard at once.");
    }
    byte[] Q(params byte[] cmd) { return QRaw(false, cmd); }
    byte[] Pages(string name, int n, Func<int, byte[]> cmd) { var k = hint == null ? null : hint[name]; var r = new byte[n * 64]; for (int g = 0; g < n; g++) Ask(true, cmd(g), k, g * 64).CopyTo(r, g * 64); return r; }

    // ---------------------------------------------------------------- reads
    public int ActiveProfile() { return Io(() => Q(0x84)[1] & 3); }
    /// <summary>percent, charging state (0 no, 1 charging, 2 full)</summary>
    /// <summary>False when the keyboard behind the dongle is off, asleep or on the cable.</summary>
    public bool StillThere() { return Io(() => { var d = t as DongleTransport; return d == null || d.Reachable(); }); }
    /// <summary>Firmware v306 of the FUN60 Ultra always answers 100% by cable, whatever the level is. Only the dongle knows it.</summary>
    public bool BatteryUnknown { get { return !Wireless && Id == 2307 && Firmware == 0x306; } }
    public int[] Battery() { return Io(() => { var d = t as DongleTransport; if (d != null) return new int[] { d.Percent, 0 }; if (BatteryUnknown) return new[] { -1, 0 }; var r = Q(0x82); return new int[] { r[1], r[2] }; }); }
    public byte[] ReadKeys(int p, int l) { return Io(() => Pages(Snap.Keys(p, l), 8, g => new byte[] { 0x8A, (byte)p, 0xFF, (byte)g, (byte)l })); }
    byte[] ReadMag(int sub, string name = "") { return Pages(name, IsU16(sub) ? 4 : 2, g => new byte[] { 0xE5, (byte)sub, 1, (byte)g }); }
    byte[] ReadMacro(int i) { return Pages(Snap.Macro(i), 4, g => new byte[] { 0x8B, (byte)i, (byte)g }); }
    byte[] ReadDks(byte[] modes) {
      var r = new byte[512];
      for (int i = 0; i < KeyCount; i++) if ((modes[i] & 0x7F) == 2) Array.Copy(QRaw(true, 0xE5, 8, 0, (byte)i), 0, r, i * 4, 4);
      return r;
    }
    /// <summary>Live key travel in 0.01 mm, all keys of one page (32 keys).</summary>
    public int[] LiveTravel() {
      return Io(() => { var r = new int[128]; for (int g = 0; g < 3; g++) { t.Set(Packet(new byte[] { 0xE5, 0xFE, 1, (byte)g }, 7)); Wait(1); var b = t.Get(); for (int i = 0; i < 32; i++) r[g * 32 + i] = BitConverter.ToUInt16(b, 2 * i); } return r; });
    }

    byte[] ReadItem(string k) {
      if (k.StartsWith("keys_p")) return ReadKeys(k[6] - '0', k[9] - '0');
      if (k.StartsWith("fn_s")) return Pages(k, 8, g => new byte[] { 0x90, (byte)(k[4] - '0'), (byte)(k[6] - '0'), 0xFF, (byte)g });
      if (k.StartsWith("macro_")) return ReadMacro(int.Parse(k.Substring(6)));
      switch (k) {
        case "led": return Q(0x87).Skip(1).Take(7).ToArray();
        case "pic": return Pages(k, 6, g => new byte[] { 0x8C, 0, 0xFF, (byte)g });
        case "sleep": return Q(0x91).Skip(8).Take(8).ToArray();
        case "kbopt": return Q(0x89).Skip(1).Take(6).ToArray();
        case "debounce": return new[] { Q(0x86)[1] };
        case "lowbatt": return new[] { Q(0x82)[3] };
        case "ledon": return Q(0x85).Skip(1).Take(2).ToArray();
        case "switch": return ReadMag(252, k); // switch type per key, shared by all profiles
        case "profile": return new[] { (byte)(Q(0x84)[1] & 3) };
      }
      throw new ArgumentException(k);
    }
    static readonly string[] Simple = { "led", "pic", "sleep", "kbopt", "debounce", "lowbatt", "ledon", "switch", "profile" };

    void ReadMagInto(Snap s, int p) {
      foreach (var sub in MagSubs) s[Snap.Mag(p, sub)] = ReadMag(sub, Snap.Mag(p, sub));
      s[Snap.Dks(p)] = ReadDks(s[Snap.Mag(p, 7)]);
    }
    /// <summary>Reads everything. With allProfiles=false, travel settings of inactive profiles are skipped (reading them means switching profiles).</summary>
    public Snap ReadAll(bool allProfiles, Action<string, double> progress, Snap known = null) {
      return Hinted(known, () => {
        var s = new Snap(); s["#model"] = BitConverter.GetBytes((ushort)Id); Action<string, double> pr = progress ?? ((a, b) => { });
        pr("Reading settings", 0);
        foreach (var k in Simple) s[k] = ReadItem(k);
        for (int p = 0; p < 4; p++) { pr("Reading key maps", .05 + p * .08); for (int l = 0; l < 4; l++) s[Snap.Keys(p, l)] = ReadKeys(p, l); }
        pr("Reading Fn layers", .37); foreach (var k in new[] { "fn_s0_0", "fn_s0_1", "fn_s1_0", "fn_s1_1" }) s[k] = ReadItem(k);
        for (int i = 0; i < MacroSlots; i++) { if (i % 4 == 0) pr("Reading macros", .45 + i * .008); s[Snap.Macro(i)] = ReadMacro(i); }
        int start = s["profile"][0];
        if (allProfiles) {
          try { for (int p = 0; p < 4; p++) { pr("Reading " + ProfileNames.Say(p), .7 + p * .07); Activate(p); ReadMagInto(s, p); } }
          finally { Activate(start); }
        } else { pr("Reading switch settings", .75); ReadMagInto(s, start); }
        pr("Done", 1); return s;
      });
    }
    /// <summary>Reads just the named items, switching profiles only where travel settings require it.</summary>
    T Hinted<T>(Snap known, Func<T> f) { return Io(() => { hint = known; try { return f(); } finally { hint = null; } }); }
    public Snap Read(IEnumerable<string> keys, Snap known = null) {
      return Hinted(known, () => {
        var s = new Snap(); int start = Q(0x84)[1] & 3; var want = keys.Distinct().ToList();
        foreach (var k in want.Where(k => !k.StartsWith("mag_p") && !k.StartsWith("dks_p"))) s[k] = ReadItem(k);
        try { foreach (int p in want.Where(k => k.StartsWith("mag_p") || k.StartsWith("dks_p")).Select(k => k[5] - '0').Distinct().ToList()) { Activate(p); ReadMagInto(s, p); } } finally { Activate(start); }
        return s;
      });
    }
    /// <summary>Everything that matters for noticing changes, on top of a known full state: about a second over the air.</summary>
    public Snap ReadQuick(Snap known, Action<string, double> progress) {
      return Hinted(known, () => {
        var s = known.Clone(); s["#model"] = BitConverter.GetBytes((ushort)Id); if (progress != null) progress("Checking the keyboard", .2);
        foreach (var k in Simple) if (k != "pic") s[k] = ReadItem(k);
        for (int p = 0; p < 4; p++) s[Snap.Keys(p, 0)] = ReadKeys(p, 0); var fn = Snap.Fn(s["kbopt"][0] & 1, s["kbopt"][1] & 1); s[fn] = ReadItem(fn);
        if (progress != null) progress("Checking the keyboard", .7); ReadMagInto(s, s["profile"][0]); return s;
      });
    }
    public void ReadActiveMag(Snap s) { Io(() => ReadMagInto(s, ActiveProfile())); }
    /// <summary>Fast read of what people notice when it goes missing: all four key maps and the Fn layer.</summary>
    public Snap ReadKeyMaps() { return Io(() => { var s = new Snap(); for (int p = 0; p < 4; p++) s[Snap.Keys(p, 0)] = ReadKeys(p, 0); s["fn_s0_0"] = ReadItem("fn_s0_0"); return s; }); }

    // ---------------------------------------------------------------- writes
    public void SwitchProfile(int p) { Io(() => Activate(p)); }
    void Activate(int p) {
      if ((Q(0x84)[1] & 3) == p) return;
      for (int n = 0; n < 3; n++) {
        W(4, (byte)p);
        for (int i = 0; i < 40; i++) { Wait(20); if (Q(0x84)[1] == p) { Wait(200); return; } }
      }
      throw new DeviceException("The keyboard refused to switch to " + ProfileNames.Say(p) + ". Nothing was written.");
    }

    void Verified(string what, Func<byte[]> read, byte[] want, Action<byte[]> write, string key) {
      // An answer that equals what we want settles it; anything else is read twice before acting on it.
      var before = hint; hint = new Snap(); hint[key] = want;
      try { VerifiedCore(what, read, want, write, key); } finally { hint = before; }
    }
    void VerifiedCore(string what, Func<byte[]> read, byte[] want, Action<byte[]> write, string key) {
      byte[] cur = read();
      for (int n = 0; n < 4; n++) {
        if (Snap.Same(key, cur, want)) return;
        write(cur);
        Wait(n == 0 ? 330 : 600);
        cur = read();
      }
      if (!Snap.Same(key, cur, want)) throw new DeviceException(what + " could not be saved: the keyboard still reports different values after 4 tries.");
    }

    void WriteKeyMap(int p, int l, byte[] want) {
      Verified(Snap.Friendly(Snap.Keys(p, l)), () => ReadKeys(p, l), want, cur => {
        // Checked again right before writing: a stray Fn+G/H/J/K press here would make the firmware clobber the profile.
        if ((Q(0x84)[1] & 3) != p) Activate(p);
        var idx = Changed(cur, want, 4);
        for (int n = 0; n < idx.Count; n++) { int i = idx[n]; W(Join(new byte[] { 0x0A, (byte)p, (byte)i, 0, 0, (byte)(n == idx.Count - 1 ? 1 : 0), (byte)l }, want, i * 4, 4)); Wait(8); }
      }, Snap.Keys(p, l));
    }
    static List<int> Changed(byte[] a, byte[] b, int size) {
      var r = new List<int>();
      for (int i = 0; i < KeyCount; i++) for (int j = 0; j < size; j++) if (a[i * size + j] != b[i * size + j]) { r.Add(i); break; }
      return r;
    }
    void WriteMag(int p, int sub, byte[] want) {
      Verified("Switch settings of " + ProfileNames.Say(p), () => ReadMag(sub, Snap.Mag(p, sub)), want, cur => {
        if ((Q(0x84)[1] & 3) != p) Activate(p);
        if (sub == 4 || sub == 5 || sub == 9) {
          int sz = IsU16(sub) ? 2 : 1; var idx = Changed(cur, want, sz);
          for (int n = 0; n < idx.Count; n++) { W(Join(new byte[] { 0x65, (byte)sub, 0, (byte)idx[n], (byte)(n == idx.Count - 1 ? 1 : 0) }, want, idx[n] * sz, sz)); Wait(12); }
          return;
        }
        WriteTable(sub, cur, want);
      }, Snap.Mag(p, sub));
    }
    void WriteTable(int sub, byte[] cur, byte[] want) {
      int pages = IsU16(sub) ? 5 : 3; var pad = new byte[pages * 56];
      Array.Copy(cur, pad, cur.Length); Array.Copy(want, pad, want.Length >= 256 ? 252 : 126);
      for (int g = 0; g < pages; g++) { W(Join(new byte[] { 0x65, (byte)sub, 1, (byte)g, (byte)(g == pages - 1 ? 1 : 0) }, pad, g * 56, 56)); Wait(12); }
    }
    void WriteDks(int p, byte[] want, byte[] modes) {
      // Trigger points exist only for DKS keys; other entries are kept as zero.
      var w = (byte[])want.Clone(); for (int i = 0; i < 128; i++) if ((modes[i] & 0x7F) != 2) Array.Clear(w, i * 4, 4);
      Verified("DKS settings of " + ProfileNames.Say(p), () => ReadDks(modes), w, cur => {
        if ((Q(0x84)[1] & 3) != p) Activate(p);
        var idx = Changed(cur, w, 4);
        for (int n = 0; n < idx.Count; n++) { W(Join(new byte[] { 0x65, 8, 0, (byte)idx[n], (byte)(n == idx.Count - 1 ? 1 : 0) }, w, idx[n] * 4, 4)); Wait(12); }
      }, Snap.Dks(p));
    }
    void WriteMacro(int slot, byte[] want) {
      Verified("Macro " + slot, () => ReadMacro(slot), want, cur => {
        for (int g = 0; g < 5; g++) { int n = Math.Min(56, 256 - 56 * g); W(Join(new byte[] { 0x0B, (byte)(slot * 2), (byte)g, (byte)n, (byte)(g == 4 ? 1 : 0) }, want, 56 * g, n)); Wait(30); }
        Wait(250);
      }, Snap.Macro(slot));
    }

    /// <summary>Changes single keys of the Fn layer in use and checks just those, which is much faster than going through whole layers.</summary>
    public void WriteFnKeys(IEnumerable<Tuple<string, int, uint>> keys) {
      if (!Model.Current.Allowed) throw new DeviceException(Model.Current.Why + " Changes stay off until its owner allows them in the OpenFun60 app. Nothing was written.");
      Io(() => {
        var left = keys.ToList(); int used = ReadItem("kbopt")[1] & 1; if (left.Any(k => k.Item1[6] - '0' != used)) throw new DeviceException("Another Fn layer is in use now. Try again."); for (int n = 0; n < 4 && left.Count > 0; n++) {
          foreach (var k in left) { W(Join(new byte[] { 0x10, (byte)(k.Item1[4] - '0'), (byte)(k.Item1[6] - '0'), (byte)k.Item2 }, BitConverter.GetBytes(k.Item3), 0, 4)); Wait(30); } Wait(n == 0 ? 250 : 600);
          var pages = new Dictionary<string, byte[]>(); left = left.Where(k => { int g = k.Item2 * 4 / 64; string id = k.Item1 + g; byte[] p; if (!pages.TryGetValue(id, out p)) pages[id] = p = QRaw(true, 0x90, (byte)(k.Item1[4] - '0'), (byte)(k.Item1[6] - '0'), 0xFF, (byte)g); return BitConverter.ToUInt32(p, k.Item2 * 4 % 64) != k.Item3; }).ToList();
        } if (left.Count > 0) throw new DeviceException("The Fn keys could not be changed: the keyboard still reports the old ones.");
      });
    }
    /// <summary>
    /// The firmware changes a key in its working copy of the Fn layer in use, and then saves that copy as the layer named in the command. So
    /// a key written to the other layer would replace all of it with the one in use. That layer has to be in use while it is written.
    /// </summary>
    void InFnLayer(int index, Action write) {
      var was = ReadItem("kbopt"); if ((was[1] & 1) == index) { write(); return; } var o = (byte[])was.Clone(); o[1] = (byte)(o[1] & ~1 | index);
      try { WriteItem("kbopt", o); Wait(250); write(); } finally { for (int n = 0; ; n++) try { WriteItem("kbopt", was); break; } catch (DeviceException) when (n < 4) { Thread.Sleep(400); } Wait(250); }
    }
    void WriteItem(string k, byte[] w) {
      if (k.StartsWith("fn_s")) { InFnLayer(k[6] - '0', () => WriteOne(k, w)); return; } WriteOne(k, w);
    }
    void WriteOne(string k, byte[] w) {
      Verified(Snap.Friendly(k), () => ReadItem(k), w, cur => {
        if (k.StartsWith("fn_s")) { foreach (int i in Changed(cur, w, 4)) { W(Join(new byte[] { 0x10, (byte)(k[4] - '0'), (byte)(k[6] - '0'), (byte)i }, w, i * 4, 4)); Wait(30); } return; }
        switch (k) {
          case "led": var m = new byte[8]; m[0] = 7; w.CopyTo(m, 1); t.Set(Packet(m, 8)); break;
          case "pic":
            // All 126 colours in one go. Sent key by key, the keyboard drops whatever arrives while it is still storing the previous one.
            for (int g = 0; g < 7; g++) { int n = g < 6 ? 56 : 42; W(Join(new byte[] { 0x0C, 0, 0xFF, (byte)g, (byte)n, (byte)(g == 6 ? 1 : 0) }, w, g * 56, n)); Wait(30); }
            Wait(200); break;
          case "sleep": W(Join(new byte[] { 0x11 }, w, 0, 8)); break;
          case "kbopt": W(new byte[] { 9 }.Concat(w).ToArray()); break;
          case "debounce": W(6, w[0]); break;
          case "lowbatt": W(2, w[0]); break;
          case "switch": WriteTable(252, cur, w); break;
          case "ledon": W(5, w[0], w[1]); break;
        }
      }, k);
    }

    /// <summary>Makes the keyboard match the snapshot, writing only what differs, and leaves the active profile as it was. Returns what changed.</summary>
    public List<string> Apply(Snap want, IEnumerable<string> only, Action<string, double> progress) {
      if (!Supported) throw new DeviceException("This keyboard model (" + Id + ") isn't supported, so nothing was written.");
      if (!Model.Current.Allowed) throw new DeviceException(Model.Current.Why + " Changes stay off until its owner allows them in the OpenFun60 app. Nothing was written.");
      // On the tested firmware macro slots are halved on write. Elsewhere that could hit the wrong slot.
      if (!Model.Current.Tested && (only ?? want.D.Keys).Any(k => k.StartsWith("macro_"))) throw new DeviceException("Macros can't be changed on this untested model yet. Nothing was written.");
      return Io(() => {
        var keys = new HashSet<string>(only ?? want.D.Keys); var done = new List<string>(); int start = Q(0x84)[1] & 3;
        int total = Math.Max(1, keys.Count), n = 0; Action<string> step = k => { if (progress != null) progress("Saving: " + Snap.Friendly(k), Math.Min(1, n++ / (double)total)); done.Add(k); };
        // Macros first, so a key never points at a macro that isn't there yet.
        foreach (var k in keys.Where(k => k.StartsWith("macro_"))) { step(k); WriteMacro(int.Parse(k.Substring(6)), want[k]); }
        try {
          for (int p = 0; p < 4; p++) {
            var mine = keys.Where(k => k.StartsWith("keys_p" + p) || k.StartsWith("mag_p" + p) || k == Snap.Dks(p)).ToList();
            if (mine.Count == 0) continue;
            Activate(p);
            for (int l = 0; l < 4; l++) { var k = Snap.Keys(p, l); if (mine.Contains(k)) { step(k); WriteKeyMap(p, l, want[k]); } }
            foreach (int sub in MagSubs) { var k = Snap.Mag(p, sub); if (mine.Contains(k)) { step(k); WriteMag(p, sub, want[k]); } }
            if (mine.Contains(Snap.Dks(p)) || mine.Contains(Snap.Mag(p, 7))) if (want.Has(Snap.Dks(p))) { step(Snap.Dks(p)); WriteDks(p, want[Snap.Dks(p)], want[Snap.Mag(p, 7)] ?? ReadMag(7)); }
          }
        } finally { Activate(start); }
        foreach (var k in keys.Where(k => k.StartsWith("fn_s"))) { step(k); WriteItem(k, want[k]); }
        foreach (var k in Simple) if (k != "profile" && keys.Contains(k)) { step(k); WriteItem(k, want[k]); }
        if (progress != null) progress("Saved and checked", 1);
        return done;
      });
    }

    // ---------------------------------------------------------------- live features
    public void ScreenColor(byte r, byte g, byte b) { Io(() => { var d = t as DongleTransport; if (d != null) d.Live(Packet(new byte[] { 0x0E, r, g, b }, 7), 8); else W(0x0E, r, g, b); }); }
    byte[] tables;
    /// <summary>Shows any colours, see FreeLight. The effect "Light on press" must be selected. all = also what should still be there, because pressed keys change it.</summary>
    public void Free(byte[] rgb, bool all) {
      if (!FreeLight.Fits(Id, Firmware)) throw new DeviceException("Free drawing only works with the firmware it was made for (v306 of the FUN60 Ultra)."); if (!FreeLight.Allowed) throw new DeviceException("Free drawing has to be allowed in the OpenFun60 app first.");
      var now = FreeLight.Tables(rgb); foreach (var m in FreeLight.Commands(all ? null : tables, now)) { var x = m; Io(() => W(x)); } tables = now;
    }
    /// <summary>16 levels for modes 20 and 22, see LightGrid. The keyboard drops values above 5 by radio, and by cable they would read past its tables.</summary>
    public void Levels(byte[] v16) {
      var v = v16.Select(x => Math.Min((byte)5, x)).ToArray(); var d = t as DongleTransport;
      // Over the air two levels share a byte and there is no checksum, because it would replace a level.
      if (d != null) { var m = new byte[64]; m[0] = 0x0D; for (int i = 0; i < 8; i++) m[i + 1] = (byte)(v[2 * i] | v[2 * i + 1] << 4); Io(() => d.Live(m, 16)); return; }
      Io(() => t.Set(Packet(Join(new byte[] { 0x0D }, v, 0, 16), 7)));
    }
    public void TravelReport(bool on) { Io(() => W(0x1B, (byte)(on ? 1 : 0))); }
    /// <summary>Step 1: released position (hands off for 2 s). Step 2 starts: press every key fully, then call CalibrationEnd.</summary>
    public void CalibrationStart() { if (!Model.Current.Tested) throw new DeviceException("Calibration is off for untested models."); if (Wireless) throw new DeviceException("Calibration needs the USB cable: a lost radio packet halfway could leave the keys uncalibrated."); Io(() => { W(0x1C, 1); Wait(2000); W(0x1C, 0); Wait(400); W(0x1E, 1); Wait(200); }); }
    public void CalibrationEnd() { Io(() => { W(0x1E, 0); Wait(500); }); }
  }
}
