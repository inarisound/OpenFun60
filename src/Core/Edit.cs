using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace OpenFun60 {
  /// <summary>Changes to a snapshot that touch several tables at once, and plain-language descriptions of them.</summary>
  public static class Edit {
    public static readonly string[] Effects = { "Off", "Static", "Breathing", "Neon", "Wave", "Ripple", "Raindrops", "Snake", "Light on press", "Converge", "Sine wave", "Kaleidoscope", "Line wave", "My own colours (per key)", "Laser", "Circle wave", "Dazzle", "Rain down", "Meteor", "Dark on press", "Follow music", "Follow screen", "Follow music 2", "Train", "Fireworks" };
    public static readonly string[] Points = { "start", "bottom", "rising", "top" };
    public static string KeyName(int i) { return Labels.Say(i); }
    static string Mm(int v) { return (v / 100.0).ToString("0.00", CultureInfo.InvariantCulture) + " mm"; }

    public static int Mode(Snap e, int p, int i) { return e[Snap.Mag(p, 7)][i] & 127; }
    /// <summary>0 normal, 2 DKS, 3 tap-hold, 4 toggle (held), 5 toggle (repeats), 7 snap. Keeps Rapid Trigger as it is.</summary>
    public static void SetMode(Snap e, int p, int i, int m) {
      if (Mode(e, p, i) == m) return;
      if (Mode(e, p, i) == 7) Unsnap(e, p, i);
      uint self = e.GetKey(Snap.Keys(p, 0), i); if (self == 0) self = KeyValue.Factory(i);
      e[Snap.Mag(p, 7)][i] = (byte)((e[Snap.Mag(p, 7)][i] & 128) | m);
      for (int l = 1; l < 4; l++) e.SetKey(Snap.Keys(p, l), i, 0);
      Array.Clear(e[Snap.Dks(p)], i * 4, 4); e.SetU16(Snap.Mag(p, 4), i, 50); e[Snap.Mag(p, 5)][i] = (byte)(m == 3 ? 20 : 0); e[Snap.Mag(p, 9)][i] = 0xFF;
      if (m == 2) e[Snap.Dks(p)][i * 4] = 0x2F;                       // first action held over the whole stroke, like a normal key
      if (m == 3) e.SetKey(Snap.Keys(p, 1), i, self);
    }
    static void Unsnap(Snap e, int p, int i) { var pair = e[Snap.Mag(p, 9)]; int o = pair[i]; pair[i] = 0xFF; if (o < 126 && pair[o] == i) { pair[o] = 0xFF; e[Snap.Mag(p, 7)][o] &= 128; } }
    public static void Pair(Snap e, int p, int a, int b) {
      foreach (int i in new[] { a, b }) { SetMode(e, p, i, 7); if (e[Snap.Mag(p, 9)][i] != 0xFF) { Unsnap(e, p, i); } }
      foreach (int i in new[] { a, b }) e[Snap.Mag(p, 7)][i] = (byte)((e[Snap.Mag(p, 7)][i] & 128) | 7);
      e[Snap.Mag(p, 9)][a] = (byte)b; e[Snap.Mag(p, 9)][b] = (byte)a;
    }
    public static void FactoryTravel(Snap e, int p, int i) { e.SetU16(Snap.Mag(p, 0), i, 200); e.SetU16(Snap.Mag(p, 1), i, 280); e.SetU16(Snap.Mag(p, 2), i, 50); e.SetU16(Snap.Mag(p, 3), i, 50); e.SetU16(Snap.Mag(p, 6), i, 30); }
    public static void FactoryProfile(Snap e, int p) {
      e[Snap.Keys(p, 0)] = (byte[])KeyValue.FactoryMap.Clone(); for (int l = 1; l < 4; l++) e[Snap.Keys(p, l)] = new byte[512];
      for (int i = 0; i < Keyboard.KeyCount; i++) { SetMode(e, p, i, 0); e[Snap.Mag(p, 7)][i] = 0; FactoryTravel(e, p, i); }
    }
    public static void CopyProfile(Snap e, int from, int to) {
      for (int l = 0; l < 4; l++) e[Snap.Keys(to, l)] = (byte[])e[Snap.Keys(from, l)].Clone();
      foreach (int sub in Keyboard.MagSubs) if (e.Has(Snap.Mag(from, sub))) e[Snap.Mag(to, sub)] = (byte[])e[Snap.Mag(from, sub)].Clone();
      if (e.Has(Snap.Dks(from))) e[Snap.Dks(to)] = (byte[])e[Snap.Dks(from)].Clone();
    }
    /// <summary>number is 0-based. Stored twice, see Macros.Slots.</summary>
    public static void SetMacro(Snap e, int number, int repeat, List<MacroEvent> ev) {
      var b = ev.Count == 0 ? new byte[256] : Macros.Encode(repeat, ev); int slot = Macros.Slots[number];
      e[Snap.Macro(slot)] = b; if (slot > 0) e[Snap.Macro(slot / 2)] = (byte[])b.Clone();
    }
    public static void SetEffect(Snap e, int f) {
      var l = e["led"]; bool was = l[0] == 13, rainbow = IsRainbow(l), music = Music(l); if (l[0] != f) l[3] &= 15; l[0] = (byte)f; if (music != Music(l)) { l[3] = 0; SetRainbow(l, rainbow); }
      if (f == 13) { l[3] = 0; l[4] = 0; l[5] = 200; l[6] = 200; } else if (was) { l[3] = 7; l[4] = l[5] = l[6] = 180; }
    }

    // ---------------------------------------------------------------- descriptions
    public static string DksText(byte b) {
      var r = new List<string>(); for (int i = 0; i < 4; i++) { int v = b >> 2 * i & 3; if (v == 0) continue; int j = i; while (j < 3 && (b >> 2 * j & 3) == 3) j++; if (v == 1) r.Add("tap at " + Points[i]); else { int end = Math.Min(3, (b >> 2 * j & 3) == 2 ? j + 1 : j); r.Add("held from " + Points[i] + " to " + Points[end]); i = end - 1; } }
      return r.Count == 0 ? "never" : string.Join(", ", r);
    }
    public static string ModeText(Snap e, int p, int i) {
      Func<int, string> a = l => KeyValue.Name(e.GetKey(Snap.Keys(p, l), i));
      switch (Mode(e, p, i)) {
        case 0: return "normal"; case 2: return "DKS from " + Mm(e.U16(Snap.Mag(p, 4), i)) + ": " + string.Join("; ", Enumerable.Range(0, 4).Where(l => e.GetKey(Snap.Keys(p, l), i) != 0).Select(l => a(l) + " " + DksText(e[Snap.Dks(p)][i * 4 + l])));
        case 3: return "tap-hold: tap = " + a(1) + ", hold = " + a(0) + " after " + e[Snap.Mag(p, 5)][i] * 10 + " ms"; case 4: return "toggle, stays held: " + a(0); case 5: return "toggle, repeats: " + a(0);
        case 7: int o = e[Snap.Mag(p, 9)][i]; return "snap, paired with " + (o < 126 ? KeyName(o) : "nothing"); default: return "mode " + Mode(e, p, i);
      }
    }
    /// <summary>What the high half of byte 4 means for an effect, in the keyboard's order. Null = nothing to choose.</summary>
    public static string[] Directions(int effect) { switch (effect) { case 4: return new[] { "Right", "Left", "Down", "Up" }; case 7: return new[] { "Zigzag", "Spiral" }; case 11: return new[] { "Outward", "Inward" }; case 12: return new[] { "Right", "Left" }; case 15: return new[] { "Anticlockwise", "Clockwise" }; default: return null; } }
    /// <summary>The music effects number their colour choice differently: 4 is one colour and everything else rainbow. Elsewhere 7 is rainbow and 8 one colour.</summary>
    static bool Music(byte[] l) { return l[0] == 20 || l[0] == 22; }
    public static bool IsRainbow(byte[] l) { return Music(l) ? (l[3] & 15) != 4 : (l[3] & 15) == 7; }
    public static void SetRainbow(byte[] l, bool on) { l[3] = (byte)(l[3] & 0xF0 | (Music(l) ? on ? 0 : 4 : on ? 7 : 8)); }
    /// <summary>The keyboard's master switch, also toggled by Fn+L. 1 means off, whatever effect and brightness are set.</summary>
    public static bool LightsOff(Snap e) { return e.Has("ledon") && e["ledon"][0] == 1; }
    public static string LightText(Snap e) {
      var l = e["led"]; string c = l[0] == 13 || l[0] == 0 || l[0] == 3 || l[0] == 21 ? "" : IsRainbow(l) ? ", rainbow" : ", colour " + LedColor.Text(l, 4);
      return (l[0] < Effects.Length ? Effects[l[0]] : "effect " + l[0]) + ", brightness " + l[2] + " of 4, speed " + (4 - Math.Min(4, (int)l[1])) + " of 4" + c + (LightsOff(e) ? " (lights are switched off, as with fn+L)" : l[2] == 0 && l[0] != 0 ? " (brightness 0: lights are dark)" : "");
    }
    static string MacroText(Snap e, int slot) { int rep; var ev = Macros.Decode(e[Snap.Macro(slot)], out rep); return ev.Count == 0 ? "empty" : rep + "x: " + string.Join(" ", ev.Where(x => x.Down).Take(24).Select(x => KeyValue.Hid.ContainsKey(x.Hid) ? KeyValue.Hid[x.Hid] : "?")) + (ev.Count(x => x.Down) > 24 ? " ..." : ""); }
    static IEnumerable<string> Group(IEnumerable<KeyValuePair<int, string>> items) { return items.GroupBy(x => x.Value).Select(g => (g.Count() >= KeyValue.Layout.Count ? "all keys" : string.Join(" ", g.Select(x => KeyName(x.Key)))) + ": " + g.Key); }
    static string TravelText(Snap e, int p, int i) { bool rt = (e[Snap.Mag(p, 7)][i] & 128) != 0; return "actuation " + Mm(e.U16(Snap.Mag(p, 0), i)) + ", release setting " + Mm(e.U16(Snap.Mag(p, 1), i)) + ", dead zone " + Mm(e.U16(Snap.Mag(p, 6), i)) + (rt ? ", Rapid Trigger press " + Mm(e.U16(Snap.Mag(p, 2), i)) + " / release " + Mm(e.U16(Snap.Mag(p, 3), i)) : ", Rapid Trigger off"); }

    /// <summary>One line per change from a to b.</summary>
    public static List<string> Describe(Snap a, Snap b) {
      var r = new List<string>(); var diff = b.Diff(a);
      for (int p = 0; p < 4; p++) {
        string pre = ProfileNames.Say(p) + ", ", k0 = Snap.Keys(p, 0); if (!diff.Any(k => k.StartsWith("keys_p" + p) || k.StartsWith("mag_p" + p) || k == Snap.Dks(p))) continue;
        bool mag = a.Has(Snap.Mag(p, 7)) && b.Has(Snap.Mag(p, 7));
        foreach (var k in KeyValue.Layout) {
          int i = k.Index; bool modeNow = mag && Mode(b, p, i) != 0; if (diff.Contains(k0) && a.GetKey(k0, i) != b.GetKey(k0, i) && !modeNow) r.Add(pre + KeyName(k.Index) + ": " + KeyValue.Name(a.GetKey(k0, i)) + " -> " + KeyValue.Name(b.GetKey(k0, i)));
          if (mag) { string x = ModeText(a, p, i), y = ModeText(b, p, i); if (x != y) r.Add(pre + KeyName(k.Index) + ": " + y + " (was " + x + ")"); }
        }
        if (mag) r.AddRange(Group(KeyValue.Layout.Where(k => TravelText(a, p, k.Index) != TravelText(b, p, k.Index)).Select(k => new KeyValuePair<int, string>(k.Index, TravelText(b, p, k.Index)))).Select(x => pre + x));
      }
      foreach (var k in diff) {
        if (k.StartsWith("fn_s")) { foreach (var y in KeyValue.Layout) if (a.GetKey(k, y.Index) != b.GetKey(k, y.Index)) r.Add("Fn+" + KeyName(y.Index) + " (" + (k[4] == '0' ? "Windows" : "Mac") + "): " + KeyValue.Name(a.GetKey(k, y.Index)) + " -> " + KeyValue.Name(b.GetKey(k, y.Index))); }
        else if (k.StartsWith("macro_")) { int s = int.Parse(k.Substring(6)), n = Macros.SlotToNumber(s); if (n > 0) r.Add("Macro " + n + ": " + MacroText(b, s)); }
        else if (k == "led") r.Add("Lighting: " + LightText(b)); else if (k == "ledon") r.Add("Lights switched " + (LightsOff(b) ? "off" : "on")); else if (k == "pic") r.Add("Per-key colours changed on " + KeyValue.Layout.Count(y => Enumerable.Range(0, 3).Any(c => a[k][3 * y.Index + c] != b[k][3 * y.Index + c])) + " key(s)");
        else if (!k.StartsWith("keys_p") && !k.StartsWith("mag_p") && !k.StartsWith("dks_p")) r.Add(Snap.Friendly(k) + ": " + OptionText(b, k) + " (was " + OptionText(a, k) + ")");
      }
      if (r.Count == 0 && diff.Count > 0) r.AddRange(diff.Select(Snap.Friendly).Distinct());
      return r;
    }
    public static string OptionText(Snap e, string k) {
      var v = e[k]; Func<int, string> t = o => { int s = BitConverter.ToUInt16(v, o); return s == 0 ? "never" : s % 60 == 0 ? s / 60 + " min" : s + " s"; };
      switch (k) { case "sleep": return "lights off after " + t(0) + " (Bluetooth), " + t(2) + " (2.4 GHz); deep sleep after " + t(4) + " (Bluetooth), " + t(6) + " (2.4 GHz)";
        case "kbopt": return ((v[0] & 1) == 0 ? "Windows" : "Mac") + " mode, Rapid Trigger stability " + v[3] * 25 + "%"; case "debounce": return v[0].ToString(); case "lowbatt": return v[0] + "%"; default: return "changed"; }
    }
    /// <summary>Everything in a profile that isn't factory default.</summary>
    public static List<string> Profile(Snap e, int p) {
      var r = new List<string>(); string k0 = Snap.Keys(p, 0);
      foreach (var k in KeyValue.Layout) { if (Mode(e, p, k.Index) != 0) r.Add(KeyName(k.Index) + ": " + ModeText(e, p, k.Index)); else if (e.GetKey(k0, k.Index) != KeyValue.Factory(k.Index)) r.Add(KeyName(k.Index) + " does " + KeyValue.Name(e.GetKey(k0, k.Index))); }
      if (r.Count == 0) r.Add("All keys are at factory default."); r.AddRange(Group(KeyValue.Layout.Select(k => new KeyValuePair<int, string>(k.Index, TravelText(e, p, k.Index)))).Select(x => "Travel, " + x)); return r;
    }
    public static List<string> Shared(Snap e) {
      var r = new List<string> { "Lighting: " + LightText(e), "Options: " + OptionText(e, "kbopt") + ", debounce " + e["debounce"][0] + ", low-battery warning " + e["lowbatt"][0] + "%", "Sleep: " + OptionText(e, "sleep") };
      int f = e["kbopt"][1] & 1; string k = Snap.Fn(e["kbopt"][0] & 1, f); r.Add("Fn layer: " + string.Join(", ", KeyValue.Layout.Where(y => e.GetKey(k, y.Index) != 0).Select(y => KeyName(y.Index) + "=" + KeyValue.Name(e.GetKey(k, y.Index)))));
      for (int n = 0; n < Macros.Slots.Length; n++) { string t = MacroText(e, Macros.Slots[n]); if (t != "empty") r.Add("Macro " + (n + 1) + ", " + t); } return r;
    }
  }

  /// <summary>Turns names people write ("Ctrl+Shift+C", "Volume up", "Macro 2 (while held)") into key values.</summary>
  public static class Names {
    static readonly Dictionary<string, int> Codes = new Dictionary<string, int>(), Keys = new Dictionary<string, int>();
    static string N(string s) { s = s.Trim().ToLowerInvariant(); return s.Length == 1 ? s : s.Replace(" ", "").Replace("_", ""); }
    /// <summary>Names are stored with the tested model's key numbers and moved to the connected one.</summary>
    static bool Known(string s, out int i) { bool ok = Keys.TryGetValue(N(s), out i); if (ok) i = Model.Current.Move(i); return ok; }
    static Names() {
      foreach (var h in KeyValue.Hid) Codes[N(h.Value)] = h.Key; foreach (var k in LayoutData.Keys) Keys[N((string)k[1])] = (int)k[0];
      foreach (var a in "control=ctrl,lctrl=ctrl,leftctrl=ctrl,lshift=shift,leftshift=shift,lalt=alt,leftalt=alt,option=alt,windows=win,lwin=win,leftwin=win,cmd=win,command=win,super=win,rctrl=rightctrl,rshift=rightshift,ralt=rightalt,altgr=rightalt,rwin=rightwin,escape=esc,return=enter,del=delete,ins=insert,pgup=pageup,pgdn=pagedown,pagedn=pagedown,bksp=backspace,caps=capslock,spacebar=space,prtsc=printscreen,printscrn=printscreen,rightarrow=right,leftarrow=left,uparrow=up,downarrow=down,application=menu,minus=-,equals=equal,plus==,comma=\u002c,backtick=`,grave=`,backslash=\\,slash=/,semicolon=;,quote=',period=.,dot=.".Split(',')) { int c = a.IndexOf('='); if (c < 1) continue; int v; if (Codes.TryGetValue(a.Substring(c + 1), out v)) Codes[a.Substring(0, c)] = v; }
      Codes["comma"] = 54; Codes["equal"] = Codes["equals"] = 46;
      foreach (var a in "capslock=caps,escape=esc,return=enter,bksp=backspace,spacebar=space,rightshift=rshift,rightalt=ralt,altgr=ralt,rightctrl=rctrl,rightcontrol=rctrl,leftshift=shift,lshift=shift,leftctrl=ctrl,lctrl=ctrl,control=ctrl,leftalt=alt,lalt=alt,leftwin=win,lwin=win,windows=win,application=menu,app=menu,rightfn=fn,minus=-,backslash=\\,slash=/,semicolon=;,quote=',period=.,dot=.".Split(',')) { int c = a.IndexOf('='); Keys[a.Substring(0, c)] = Keys[a.Substring(c + 1)]; }
      Keys["comma"] = Keys[","]; Keys["equal"] = Keys["equals"] = Keys["="];
    }
    /// <summary>A key on this keyboard, by its printed name.</summary>
    public static int Key(string s) {
      int i; bool known = Known(s, out i); var printed = Labels.Find(s);
      // "fn" may be printed on one key while another one is called Fn here. Guessing could change the wrong key.
      if (printed.Count == 1 && (!known || printed[0] == i)) return printed[0];
      if (printed.Count > 0) { var all = printed.ToList(); if (known && !all.Contains(i)) all.Add(i); throw new ArgumentException("\"" + s + "\" could mean more than one key: " + string.Join(" or ", all.Select(x => "\"" + KeyValue.ByIndex[x].Name + " key\" (printed " + Labels.Spoken(x) + ")")) + ". Use exactly one of the quoted names. Nothing was changed."); }
      if (known) return i; if (N(s).EndsWith("key") && Known(s.Trim().Substring(0, s.Trim().Length - 3), out i)) return i; throw new ArgumentException("There is no key called \"" + s + "\" on this keyboard. Keys: " + string.Join(" ", KeyValue.Layout.Select(k => k.Name))); }
    public static List<int> KeyGroup(string s) {
      switch (N(s)) { case "all": return KeyValue.Layout.Select(k => k.Index).ToList(); case "wasd": return "WASD".Select(c => Key(c.ToString())).ToList(); case "letters": return KeyValue.Layout.Where(k => k.Name.Length == 1 && char.IsLetter(k.Name[0])).Select(k => k.Index).ToList(); case "numbers": return KeyValue.Layout.Where(k => k.Name.Length == 1 && char.IsDigit(k.Name[0])).Select(k => k.Index).ToList(); }
      return new List<int> { Key(s) };
    }
    public static int Hid(string s) { int c; if (Codes.TryGetValue(N(s), out c)) return c; throw new ArgumentException("Unknown key name \"" + s + "\". See list_options for valid names."); }
    /// <summary>factory is what "default" means for this key.</summary>
    public static uint Action(string s, uint factory) {
      string n = N(s); if (n == "") throw new ArgumentException("Empty action. Use \"disabled\" for a key that does nothing, or \"default\"."); if (n == "default" || n == "factory") return factory; if (n == "disabled" || n == "none" || n == "nothing") return 0;
      var f = KeyValue.Functions.FirstOrDefault(x => N(x.Name) == n || N(x.Name).Replace("/", "") == n || (N(x.Name) == "play/pause" && n == "playpause")); if (f != null) return f.Value;
      if (n.StartsWith("macro")) { string d = new string(n.Substring(5).TakeWhile(char.IsDigit).ToArray()), rest = n.Substring(5 + d.Length).Trim('(', ')', ','); int m; int type = rest == "" || rest == "once" ? 0 : rest == "toggle" ? 1 : rest == "whileheld" || rest == "held" ? 2 : -1; if (!int.TryParse(d, out m) || m < 1 || m > Macros.Slots.Length || type < 0) throw new ArgumentException("Unknown macro \"" + s + "\". Use \"Macro 1\" to \"Macro " + Macros.Slots.Length + "\", optionally with (toggle) or (while held)."); return KeyValue.Macro(Macros.Slots[m - 1], type); }
      int one; if (Codes.TryGetValue(n, out one)) return KeyValue.Combo(0, one, 0);
      int mods = 0; var keys = new List<int>(); foreach (var part in s.Split('+')) { int h = Hid(part); if (h >= 224 && h <= 227) mods |= 1 << h - 224; else keys.Add(h); }
      if (keys.Count > 2) throw new ArgumentException("\"" + s + "\" has too many keys. Use a macro for it."); return KeyValue.Combo(mods, keys.Count > 0 ? keys[0] : 0, keys.Count > 1 ? keys[1] : 0);
    }
  }
}
