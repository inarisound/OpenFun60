using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenFun60 {
  /// <summary>Software stand-in for the keyboard that reproduces its firmware's quirks. Used by the tests and by "OpenFun60.exe --fake".</summary>
  public sealed class FakeTransport : ITransport {
    public event Action<byte[]> Event;
    public bool Simulated { get { return true; } }
    public int Active, Busy, DropWrites, Id; public bool Gone;
    public readonly byte[][] Keys = new byte[16][], Fn = new byte[4][], Macros = new byte[32][];
    public readonly Dictionary<int, byte[]>[] Mag = new Dictionary<int, byte[]>[4];
    public readonly byte[][] Dks = new byte[4][];
    public byte[] Led = { 1, 4, 0, 7, 180, 180, 180 }, Pic = new byte[384], Sleep = { 0x2c, 1, 0x2c, 1, 0x90, 6, 0x90, 6 }, KbOpt = new byte[6], LedOn = new byte[2];
    public byte[] Switch = new byte[128]; public readonly byte[] Tables = new byte[FreeLight.Size]; public byte Debounce, LowBatt = 30; public int Writes; public readonly int[] Depth = new int[128]; public byte[] LastLive;
    byte[] req = new byte[64];

    public FakeTransport(int id = 2307) {
      Id = id; var model = Model.Find(id) ?? Model.Default;
      var f = model.Arrange(LayoutData.FactoryKeys);
      for (int i = 0; i < 16; i++) Keys[i] = i % 4 == 0 ? (byte[])f.Clone() : new byte[512];
      for (int i = 0; i < 4; i++) Fn[i] = model.Arrange(i < 2 ? LayoutData.FnWin : LayoutData.FnMac);
      for (int i = 0; i < 32; i++) Macros[i] = Enumerable.Repeat((byte)(i < 2 ? 0 : 0xFF), 256).ToArray();
      for (int p = 0; p < 4; p++) {
        Dks[p] = new byte[512]; Mag[p] = new Dictionary<int, byte[]>();
        foreach (int s in Keyboard.MagSubs) {
          var b = new byte[Keyboard.IsU16(s) ? 256 : 128]; int d = s == 0 ? 200 : s == 1 ? 280 : s == 6 ? 30 : 50;
          if (Keyboard.IsU16(s)) for (int i = 0; i < 126; i++) { b[2 * i] = (byte)d; b[2 * i + 1] = (byte)(d >> 8); }
          if (s == 9) for (int i = 0; i < 128; i++) b[i] = 0xFF;
          for (int i = b.Length - 4; i < b.Length && b.Length == 256; i++) b[i] = 0xFF;
          Mag[p][s] = b;
        }
      }
    }
    public void Raise(params byte[] b) { var h = Event; if (h != null) h(b); }
    public void Dispose() { }

    void Commit() { Busy = 3; Writes++; }
    public void Set(byte[] r) {
      if (Gone) throw new DeviceException("The keyboard stopped responding.");
      req = (byte[])r.Clone(); int ck = r[0] == 7 ? 8 : 7, s = 0; for (int i = 0; i < ck; i++) s += r[i];
      if (r[ck] != (byte)(255 - (s & 255))) return;               // bad checksum: ignored
      if ((r[0] & 0x80) != 0) return;                              // read request
      if (r[0] != 4 && DropWrites > 0) { DropWrites--; return; }
      switch (r[0]) {
        case 4: Active = r[1] & 3; Commit(); break;
        case 7: Array.Copy(r, 1, Led, 0, 7); Commit(); break;
        case 9: Array.Copy(r, 1, KbOpt, 0, 6); Commit(); break;
        case 5: LedOn[0] = r[1]; LedOn[1] = r[2]; Commit(); break;
        case 6: Debounce = r[1]; Commit(); break;
        case 2: LowBatt = r[1]; Commit(); break;
        case 0x11: Array.Copy(r, 8, Sleep, 0, 8); Commit(); break;
        case 0x0C: if (FreeLight.Take(r, Tables)) break; if (r[2] == 0xFF) { Array.Copy(r, 8, Pic, r[3] * 56, r[4]); if (r[5] == 1) Commit(); } else { Array.Copy(r, 8, Pic, r[2] * 3, 3); Commit(); } break;
        case 0x0D: case 0x0E: LastLive = r; break;
        case 0x10:
          if (r[2] != (KbOpt[1] & 1)) Fn[r[1] * 2 + r[2]] = (byte[])Fn[r[1] * 2 + (KbOpt[1] & 1)].Clone();   // firmware bug, see Keyboard.InFnLayer
          Array.Copy(r, 8, Fn[r[1] * 2 + r[2]], r[3] * 4, 4); Commit(); break;
        case 0x0A:
          int p = r[1];
          if (p != Active) for (int l = 0; l < 4; l++) Keys[p * 4 + l] = (byte[])Keys[Active * 4 + l].Clone();   // firmware bug
          Array.Copy(r, 8, Keys[p * 4 + r[6]], r[2] * 4, 4); if (r[5] == 1) Commit(); break;
        case 0x0B:
          if (r[1] % 2 == 1 || r[1] / 2 > 31) break;                                                                // firmware bug
          int off = r[2] * 56; Array.Copy(r, 8, Macros[r[1] / 2], off, Math.Min(r[3], 256 - off)); if (r[4] == 1) Commit(); break;
        case 0x65:
          if (r[2] == 1) { var m = r[1] == 252 ? Switch : Mag[Active][r[1]]; int o = r[3] * 56, keep = m.Length == 256 ? 252 : 128; for (int i = 0; i < 56 && o + i < keep; i++) m[o + i] = r[8 + i]; }
          else if (r[1] == 8) Array.Copy(r, 8, Dks[Active], r[3] * 4, 4);
          else { int z = Keyboard.IsU16(r[1]) ? 2 : 1; Array.Copy(r, 8, Mag[Active][r[1]], r[3] * z, z); }
          if (r[4] == 1) Commit(); break;
      }
    }
    static byte[] Page(byte[] b, int g) { var r = new byte[64]; if (g * 64 < b.Length) Array.Copy(b, g * 64, r, 0, 64); return r; }
    public byte[] Get() {
      if (Gone) throw new DeviceException("The keyboard stopped responding.");
      if (Busy > 0) { Busy--; return (byte[])req.Clone(); }
      var r = (byte[])req.Clone(); if (Array.IndexOf(new byte[] { 0x8F, 0x84, 0x82, 0x87, 0x89, 0x85, 0x86, 0x91 }, req[0]) >= 0) r[1] = 0;
      switch (req[0]) {
        case 0x8F: r[1] = (byte)Id; r[2] = (byte)(Id >> 8); r[7] = 6; r[8] = 3; break;
        case 0x84: r[1] = (byte)Active; break;
        case 0x82: r[1] = 87; r[2] = 1; r[3] = LowBatt; break;
        case 0x87: Led.CopyTo(r, 1); break;
        case 0x89: KbOpt.CopyTo(r, 1); break;
        case 0x85: LedOn.CopyTo(r, 1); break;
        case 0x86: r[1] = Debounce; break;
        case 0x91: Sleep.CopyTo(r, 8); break;
        case 0x8A: return Page(Keys[req[1] * 4 + req[4]], req[3]);
        case 0x90: return Page(Fn[req[1] * 2 + req[2]], req[4]);
        case 0x8B: return Page(Macros[req[1]], req[2]);
        case 0x8C: return Page(Pic, req[3]);
        case 0xE5:
          if (req[1] == 0xFE) { var v = new byte[64]; for (int i = 0; i < 32; i++) { int x = Depth[Math.Min(127, req[3] * 32 + i)]; v[2 * i] = (byte)x; v[2 * i + 1] = (byte)(x >> 8); } return v; }
          if (req[1] == 252) return Page(Switch, req[3]);
          if (req[2] == 1) return Page(Mag[Active][req[1]], req[3]);
          if (req[1] == 8) Array.Copy(Dks[Active], req[3] * 4, r, 0, 4); break;
      }
      return r;
    }
  }
}
