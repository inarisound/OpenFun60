using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenFun60 {
  /// <summary>
  /// The light and the sleep timers each profile should have. The keyboard has only one set for all profiles, so the choice lives in a file
  /// on the PC and the app sets it when the profile changes. Without this, a light chosen on one profile shows up on all the others.
  /// </summary>
  public static class ProfileLights {
    public static readonly string[] Items = { "led", "ledon", "pic", "sleep" };
    static string F { get { return Path.Combine(Store.Data, "profile-lights.txt"); } }
    public static bool Known { get { return Store.Data != null && File.Exists(F); } }
    static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", ""); }
    /// <summary>One entry per profile, null where nothing was chosen yet. "pic" is only there when the light shows the picture.</summary>
    public static Snap[] Load() {
      var r = new Snap[4]; if (!Known) return r; string[] lines = null; for (int n = 0; lines == null; n++) try { lines = File.ReadAllLines(F); } catch (IOException) when (n < 5) { System.Threading.Thread.Sleep(30); }
      foreach (var l in lines) try { var p = l.Split('=', '|'); int i; if (p.Length < 3 || !int.TryParse(p[0], out i) || i < 1 || i > 4) continue; var s = new Snap(); s["led"] = Snap.Unhex(p[1]); s["ledon"] = Snap.Unhex(p[2]); foreach (var x in p.Skip(3)) if (x.StartsWith("sleep:")) { var z = Snap.Unhex(x.Substring(6)); if (z.Length == 8) s["sleep"] = z; } else s["pic"] = Snap.Unhex(x); if (s["led"].Length == 7 && s["ledon"].Length == 2) r[i - 1] = s; } catch (FormatException) { } return r;
    }
    static void Write(Snap[] all) { File.WriteAllLines(F, Enumerable.Range(0, 4).Where(i => all[i] != null).Select(i => (i + 1) + "=" + Hex(all[i]["led"]) + "|" + Hex(all[i]["ledon"]) + (all[i].Has("pic") ? "|" + Hex(all[i]["pic"]) : "") + (all[i].Has("sleep") ? "|sleep:" + Hex(all[i]["sleep"]) : ""))); }
    /// <summary>The light and sleep part of a complete state.</summary>
    public static Snap Of(Snap s) { var r = new Snap(); r["led"] = (byte[])s["led"].Clone(); r["ledon"] = (byte[])s["ledon"].Clone(); if (s["led"][0] == 13 && s.Has("pic")) r["pic"] = (byte[])s["pic"].Clone(); if (s.Has("sleep")) r["sleep"] = (byte[])s["sleep"].Clone(); return r; }
    public static void Set(int profile, Snap s) { var all = Load(); all[profile] = Of(s); Write(all); }
    /// <summary>
    /// Takes over a light that was changed on the keyboard itself with Fn keys, except the master switch: Fn+L is only for the moment.
    /// Otherwise pressing it once, for example to see the battery colour, would turn a dark profile into a bright one for good.
    /// </summary>
    public static void Found(int profile, Snap s) { var was = Load()[profile]; var now = Of(s); if (was != null) now["ledon"] = was["ledon"]; var all = Load(); all[profile] = now; Write(all); }
    /// <summary>The same light, whether or not it is switched on.</summary>
    public static bool Alike(Snap a, Snap b) { if (a == null || b == null) return false; var c = b.Clone(); c["ledon"] = a["ledon"]; return Same(a, c); }
    /// <summary>Profiles from before the sleep timers were kept per profile get the current ones.</summary>
    public static void FillSleep(Snap s) { var all = Load(); bool any = false; foreach (var l in all) if (l != null && !l.Has("sleep") && s.Has("sleep")) { l["sleep"] = (byte[])s["sleep"].Clone(); any = true; } if (any) Write(all); }
    /// <summary>Call before anything profile-specific is changed: from then on every profile has light and timers of its own.</summary>
    public static void Begin(Snap s) { if (!Known) { SetAll(s); return; } FillSleep(s); var all = Load(); if (all.Any(l => l == null)) { for (int p = 0; p < 4; p++) if (all[p] == null) all[p] = Of(s); Write(all); } }
    public static void SetAll(Snap s) { Write(Enumerable.Range(0, 4).Select(_ => Of(s)).ToArray()); }
    public static bool Same(Snap a, Snap b) { return a != null && b != null && a["led"].SequenceEqual(b["led"]) && a["ledon"].SequenceEqual(b["ledon"]) && (!a.Has("pic") || !b.Has("pic") || Snap.Same("pic", a["pic"], b["pic"])); }
    /// <summary>What has to be written so the keyboard shows this profile's light. Empty = nothing.</summary>
    public static Snap Missing(int profile, Snap now) { var r = new Snap(); var w = Load()[profile]; if (w != null) foreach (var k in w.D) if (now.Has(k.Key) && !Snap.Same(k.Key, k.Value, now[k.Key])) r[k.Key] = (byte[])k.Value.Clone(); return r; }
  }
}
