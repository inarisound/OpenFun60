using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenFun60 {
  public class KeyInfo { public int Index, X, Row, W; public string Name; }

  /// <summary>Meaning of the 4-byte value assigned to a key (little-endian uint: byte 0 is the type).</summary>
  public static class KeyValue {
    public static readonly List<KeyInfo> Layout = LayoutData.Keys.Select(k => new KeyInfo { Index = (int)k[0], Name = (string)k[1], X = (int)k[2], Row = (int)k[3], W = (int)k[4] }).ToList();
    public static readonly Dictionary<int, KeyInfo> ByIndex = Layout.ToDictionary(k => k.Index);
    public static readonly Dictionary<int, string> Hid = new Dictionary<int, string>();
    public class Fn { public string Group, Name; public uint Value; }
    public static readonly List<Fn> Functions = new List<Fn>();

    static uint V(int a, int b, int c, int d) { return (uint)(a | b << 8 | c << 16 | d << 24); }
    static void F(string g, string n, int a, int b, int c, int d) { Functions.Add(new Fn { Group = g, Name = n, Value = V(a, b, c, d) }); }

    static KeyValue() {
      for (int i = 0; i < 26; i++) Hid[4 + i] = ((char)('A' + i)).ToString();
      for (int i = 0; i < 10; i++) Hid[30 + i] = ((i + 1) % 10).ToString();
      for (int i = 0; i < 12; i++) { Hid[58 + i] = "F" + (i + 1); Hid[104 + i] = "F" + (i + 13); }
      string[] n = { "40:Enter", "41:Esc", "42:Backspace", "43:Tab", "44:Space", "45:-", "46:=", "47:[", "48:]", "49:\\", "51:;", "52:'", "53:`", "54:,", "55:.", "56:/", "57:Caps Lock", "70:Print Screen", "71:Scroll Lock", "72:Pause", "73:Insert", "74:Home", "75:Page Up", "76:Delete", "77:End", "78:Page Down", "79:Right", "80:Left", "81:Down", "82:Up", "83:Num Lock", "84:Num /", "85:Num *", "86:Num -", "87:Num +", "88:Num Enter", "99:Num .", "100:ISO \\", "101:Menu", "224:Ctrl", "225:Shift", "226:Alt", "227:Win", "228:Right Ctrl", "229:Right Shift", "230:Right Alt", "231:Right Win" };
      foreach (var s in n) { int c = s.IndexOf(':'); Hid[int.Parse(s.Substring(0, c))] = s.Substring(c + 1); }
      for (int i = 0; i < 10; i++) Hid[89 + i] = "Num " + ((i + 1) % 10);
      F("Media", "Play / Pause", 3, 0, 205, 0); F("Media", "Next track", 3, 0, 181, 0); F("Media", "Previous track", 3, 0, 182, 0); F("Media", "Stop", 3, 0, 183, 0); F("Media", "Mute", 3, 0, 226, 0); F("Media", "Volume up", 3, 0, 233, 0); F("Media", "Volume down", 3, 0, 234, 0);
      F("Media", "Screen brighter", 3, 0, 111, 0); F("Media", "Screen dimmer", 3, 0, 112, 0); F("Media", "Media player", 3, 0, 131, 1);
      F("Apps & system", "Calculator", 3, 0, 146, 1); F("Apps & system", "Mail", 3, 0, 138, 1); F("Apps & system", "My Computer", 3, 0, 148, 1); F("Apps & system", "Browser home", 3, 0, 35, 2); F("Apps & system", "Browser search", 3, 0, 33, 2); F("Apps & system", "Browser back", 3, 0, 36, 2); F("Apps & system", "Browser refresh", 3, 0, 39, 2);
      F("Apps & system", "Lock PC", 0, 227, 15, 0); F("Apps & system", "PC sleep", 2, 130, 0, 0); F("Apps & system", "PC power", 2, 129, 0, 0); F("Apps & system", "PC wake", 2, 131, 0, 0);
      F("Mouse", "Left click", 1, 0, 240, 0); F("Mouse", "Right click", 1, 0, 241, 0); F("Mouse", "Middle click", 1, 0, 242, 0); F("Mouse", "Mouse back", 1, 0, 243, 0); F("Mouse", "Mouse forward", 1, 0, 244, 0);
      F("Keyboard", "Fn", 10, 1, 0, 0); F("Keyboard", "Fn (right)", 10, 1, 1, 0); F("Keyboard", "Win lock", 10, 3, 0, 0); F("Keyboard", "Battery check (Esc colour)", 10, 8, 0, 0); F("Keyboard", "Lights on/off", 10, 12, 0, 0); F("Keyboard", "Fn lock", 10, 11, 0, 0);
      for (int i = 0; i < 4; i++) F("Keyboard", "Profile " + (i + 1), 8, 0, 4, i);
      F("Keyboard", "Next profile", 8, 0, 3, 0);
      F("Keyboard", "Bluetooth 1", 14, 0, 0, 0); F("Keyboard", "Bluetooth 2", 14, 0, 1, 0); F("Keyboard", "Bluetooth 3", 14, 0, 2, 0); F("Keyboard", "2.4 GHz", 14, 0, 5, 0); F("Keyboard", "USB cable mode", 14, 0, 6, 0);
      F("Keyboard", "Light: next effect", 13, 1, 0, 0); F("Keyboard", "Light: brightness +", 13, 2, 1, 0); F("Keyboard", "Light: brightness -", 13, 2, 2, 0); F("Keyboard", "Light: speed +", 13, 3, 1, 0); F("Keyboard", "Light: speed -", 13, 3, 2, 0); F("Keyboard", "Light: colour", 13, 5, 0, 0); F("Keyboard", "Light: next colour", 13, 5, 1, 0);
    }

    public static readonly string[] ModNames = { "Ctrl", "Shift", "Alt", "Win" };
    /// <summary>mods: bit 0 Ctrl, 1 Shift, 2 Alt, 3 Win. The hardware stores at most three key codes, so two modifiers leave room for one key.</summary>
    public static uint Combo(int mods, int key, int key2) {
      var c = new List<int>(); for (int i = 0; i < 4; i++) if ((mods >> i & 1) == 1) c.Add(224 + i);
      if (key != 0) c.Add(key); if (key2 != 0) c.Add(key2);
      if (c.Count > 3) throw new ArgumentException("The keyboard can store at most three keys in one shortcut. Use a macro for longer ones.");
      if (c.Count == 1) return V(0, 0, c[0], 0);
      while (c.Count < 3) c.Add(0);
      return V(0, c[0], c[1], c[2]);
    }
    public static uint Macro(int slot, int type) { return V(9, type, slot, 0); }
    public static bool IsMacro(uint v, out int slot, out int type) { slot = (int)(v >> 16 & 255); type = (int)(v >> 8 & 255); return (v & 255) == 9; }

    public static string Name(uint v) {
      if (v == 0) return "Disabled";
      int a = (int)(v & 255), b = (int)(v >> 8 & 255), c = (int)(v >> 16 & 255), d = (int)(v >> 24);
      var f = Functions.FirstOrDefault(x => x.Value == v); if (f != null) return f.Name;
      if (a == 0) return string.Join("+", new[] { b, c, d }.Where(x => x != 0).Select(x => Hid.ContainsKey(x) ? Hid[x] : "key " + x));
      if (a == 9) return "Macro " + (OpenFun60.Macros.SlotToNumber(c) > 0 ? OpenFun60.Macros.SlotToNumber(c).ToString() : "slot " + c);
      if (a == 10) return "Fn function " + b; if (a == 13) return "Light function " + b + "." + c;
      return "Special " + a + "." + b + "." + c + "." + d;
    }
    /// <summary>Moves everything that depends on key numbers to the connected model.</summary>
    public static void Rebuild() {
      ByIndex.Clear(); for (int n = 0; n < Layout.Count; n++) { Layout[n].Index = Model.Current.Move((int)LayoutData.Keys[n][0]); ByIndex[Layout[n].Index] = Layout[n]; }
      FactoryMap = Model.Current.Arrange(LayoutData.FactoryKeys);
    }
    /// <summary>Factory action of Fn + key, for Windows (0) or Mac (1).</summary>
    public static uint FactoryFn(int system, int idx) { return BitConverter.ToUInt32(Model.Current.Arrange(system == 0 ? LayoutData.FnWin : LayoutData.FnMac), idx * 4); }
    public static uint Factory(int idx) { return BitConverter.ToUInt32(FactoryMap, idx * 4); }
    public static byte[] FactoryMap = Model.Current.Arrange(LayoutData.FactoryKeys);
  }

  public class MacroEvent {
    public int Hid, Delay; public bool Down;
    public MacroEvent(int hid, bool down, int delay) { Hid = hid; Down = down; Delay = delay; }
    public override string ToString() { string n; KeyValue.Hid.TryGetValue(Hid, out n); return (Down ? "Press    " : "Release  ") + (n ?? "key " + Hid) + (Delay > 0 ? "    then wait " + Delay + " ms" : ""); }
  }

  public static class Macros {
    /// <summary>
    /// Slot numbers used for macros 1..11. The firmware stores an upload for slot n at n/2, and it isn't known whether
    /// playback halves the number too. Each macro is therefore stored in both n and n/2; this set never overlaps itself.
    /// </summary>
    public static readonly int[] Slots = { 0, 2, 6, 8, 10, 14, 18, 22, 24, 26, 30 };
    public static int SlotToNumber(int slot) { return Array.IndexOf(Slots, slot) + 1; }

    public static byte[] Encode(int repeat, List<MacroEvent> ev) {
      var b = new List<byte> { (byte)repeat, (byte)(repeat >> 8) };
      foreach (var e in ev) {
        int d = Math.Max(0, Math.Min(65535, e.Delay)); byte f = (byte)(e.Down ? 0x80 : 0);
        b.Add((byte)e.Hid);
        if (d >= 1 && d <= 127) b.Add((byte)(f | d)); else { b.Add(f); b.Add((byte)d); b.Add((byte)(d >> 8)); }
      }
      if (b.Count > 254) throw new DeviceException("This macro is too long for the keyboard (" + b.Count + " of 254 bytes). Remove some steps or shorten long waits.");
      while (b.Count < 256) b.Add(0);
      return b.ToArray();
    }
    public static List<MacroEvent> Decode(byte[] b, out int repeat) {
      var r = new List<MacroEvent>(); repeat = 1;
      if (b == null || (b[0] == 0xFF && b[1] == 0xFF)) return r;
      repeat = Math.Max(1, b[0] | b[1] << 8);
      for (int i = 2; i + 1 < b.Length && b[i] != 0;) {
        int hid = b[i], f = b[i + 1], d = f & 127; i += 2;
        if (hid == 0xF9) { i += 2; continue; }
        if (d == 0 && i + 1 < b.Length) { d = b[i] | b[i + 1] << 8; i += 2; }
        r.Add(new MacroEvent(hid, (f & 128) != 0, d));
      }
      return r;
    }
    const string Plain = "abcdefghijklmnopqrstuvwxyz1234567890", Shifted = "!@#$%^&*()";
    static readonly string P2 = "-=[]\\ ;'`,./", S2 = "_+{}| :\"~<>?";
    /// <summary>Text for a US keyboard layout.</summary>
    public static List<MacroEvent> FromText(string s) {
      var r = new List<MacroEvent>();
      foreach (char ch in s) {
        char lo = char.ToLowerInvariant(ch); int h = 0, i; bool sh = char.IsUpper(ch);
        if ((i = Plain.IndexOf(lo)) >= 0) h = 4 + i; else if ((i = Shifted.IndexOf(ch)) >= 0) { h = 30 + i; sh = true; }
        else if (ch == ' ') h = 44; else if (ch == '\n') h = 40; else if (ch == '\t') h = 43;
        else if ((i = P2.IndexOf(ch)) >= 0) h = 45 + i; else if ((i = S2.IndexOf(ch)) >= 0) { h = 45 + i; sh = true; }
        if (h == 0) continue;
        if (sh) r.Add(new MacroEvent(225, true, 5)); r.Add(new MacroEvent(h, true, 10)); r.Add(new MacroEvent(h, false, 5)); if (sh) r.Add(new MacroEvent(225, false, 5));
      }
      return r;
    }
  }
}
