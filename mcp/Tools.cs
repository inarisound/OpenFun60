using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace OpenFun60 {
  using Obj = Dictionary<string, object>;

  sealed class Tools {
    /// <summary>Which program is asking, as it introduced itself. Used to label backups.</summary>
    public static string Agent = "AI agent";
    public static void SetAgent(string name) {
      string n = Regex.Replace(name ?? "", @"[^\w .-]", "").Trim(' ', '.'); if (n.Length > 24) n = n.Substring(0, 24).Trim();
      Agent = n == "" ? "AI agent" : n.StartsWith("claude", StringComparison.OrdinalIgnoreCase) ? "Claude" : n;
    }
    readonly bool fake; FakeTransport fakeKb;
    readonly int fakeModel;
    public Tools(bool fake, int fakeModel) { this.fake = fake; this.fakeModel = fakeModel; }

    // ---------------------------------------------------------------- schemas
    static Obj S(string type, string desc) { return new Obj { { "type", type }, { "description", desc } }; }
    static Obj N(string desc, double min, double max, bool whole = false) { return new Obj { { "type", whole ? "integer" : "number" }, { "description", desc }, { "minimum", min }, { "maximum", max } }; }
    static Obj En(string desc, params string[] v) { return new Obj { { "type", "string" }, { "description", desc }, { "enum", v } }; }
    static Obj Arr(Obj items, string desc) { return new Obj { { "type", "array" }, { "description", desc }, { "items", items } }; }
    static Obj O(Obj props, params string[] req) { var o = new Obj { { "type", "object" }, { "properties", props }, { "additionalProperties", false } }; if (req.Length > 0) o["required"] = req; return o; }
    static Obj MapOf(string desc) { return new Obj { { "type", "object" }, { "description", desc }, { "additionalProperties", new Obj { { "type", "string" } } } }; }
    static readonly Obj Prof = new Obj { { "description", "Profile number (1-4) or its name" }, { "anyOf", new object[] { new Obj { { "type", "integer" }, { "minimum", 1 }, { "maximum", 4 } }, new Obj { { "type", "string" } } } } }, Prev = S("boolean", "Only show what would change; write nothing");
    static readonly Obj KeysArg = Arr(new Obj { { "type", "string" } }, "Key names, or the groups all, wasd, letters, numbers");
    static Obj T(string name, string title, string desc, Obj schema, bool read, bool destructive = false) { return new Obj { { "name", name }, { "title", title }, { "description", desc }, { "inputSchema", schema }, { "annotations", new Obj { { "readOnlyHint", read }, { "destructiveHint", destructive }, { "idempotentHint", true }, { "openWorldHint", false } } } }; }

    public static readonly object[] Definitions = {
      T("keyboard_status", "Keyboard status", "Connection, battery, firmware, active profile, a short summary of all four profiles, and whether anything differs from the last saved state.", O(new Obj()), true),
      T("list_options", "List valid names", "Every key name, action, lighting effect, key mode and limit the other tools accept. Doesn't need the keyboard.", O(new Obj()), true),
      T("read_profile", "Read a profile", "Everything in one profile that isn't factory default, plus the shared Fn layer, macros, lighting and options.", O(new Obj { { "profile", Prof } }, "profile"), true),
      T("configure_profile", "Configure a profile", "Set key assignments, Fn combinations, key travel, Rapid Trigger and special key modes for one profile. Only what is listed changes, unless start_from is given. Saved to the keyboard, checked and backed up.", O(new Obj {
        { "profile", Prof },
        { "start_from", En("Base to build on. 'current' (default) keeps everything not mentioned; 'factory' resets the profile first; 'profile 1' to 'profile 4' copies that profile first. The last two replace the whole profile.", "current", "factory", "profile 1", "profile 2", "profile 3", "profile 4") },
        { "keys", MapOf("Physical key -> action, e.g. {\"Caps\": \"Esc\", \"F\": \"Ctrl+Shift+C\", \"Menu\": \"Volume up\", \"P\": \"Macro 2\", \"Win\": \"disabled\", \"A\": \"default\"}. At most 3 keys per shortcut.") },
        { "fn_keys", MapOf("Fn + physical key -> action. Shared by all four profiles.") },
        { "fn_system", En("Which Fn layer fn_keys changes. Default: the system the keyboard is set to.", "windows", "mac") },
        { "travel", Arr(O(new Obj { { "keys", KeysArg }, { "actuation_mm", N("Depth at which the key registers", .1, 3.4) }, { "release_setting_mm", N("The keyboard's separate release value, factory 2.80; exact meaning unconfirmed, leave alone unless asked", .1, 3.4) }, { "dead_zone_mm", N("Movement ignored at the ends of the travel", 0, 1) }, { "rapid_trigger", S("boolean", "Rapid Trigger on or off") }, { "rt_press_mm", N("Downward movement that registers again", .01, 2) }, { "rt_release_mm", N("Upward movement that releases", .01, 2) } }, "keys"), "Travel settings, applied in order") },
        { "modes", Arr(O(new Obj {
          { "key", S("string", "Physical key") }, { "mode", En("normal; tap_hold (needs tap and hold); toggle_hold or toggle_repeat (needs action); snap (needs partner; the last pressed of the two wins; some games ban it); dks (needs dks_actions)", "normal", "tap_hold", "toggle_hold", "toggle_repeat", "snap", "dks") },
          { "tap", S("string", "tap_hold: action when tapped") }, { "hold", S("string", "tap_hold: action when held") }, { "hold_ms", N("tap_hold: counts as held after this long", 50, 1000, true) }, { "action", S("string", "toggle: the action") }, { "partner", S("string", "snap: the other key") },
          { "dks_start_mm", N("dks: depth of the start point", .1, 3) },
          { "dks_actions", Arr(O(new Obj { { "action", S("string", "Action") }, { "from", En("Point where it is pressed", Edit.Points) }, { "to", En("Point where it is released. Leave out for a tap at 'from'.", Edit.Points) } }, "action", "from"), "dks: up to 4 actions along the stroke: start (going down), bottom, rising, top (back up)") }
        }, "key", "mode"), "Special behaviour per key") },
        { "activate", S("boolean", "Switch the keyboard to this profile afterwards") }, { "preview", Prev } }, "profile"), false, true),
      T("set_macro", "Set a macro", "Store a macro (shared by all profiles). Give text, or steps, or neither to clear it. Assign it with configure_profile, action 'Macro N', 'Macro N (toggle)' or 'Macro N (while held)'. Never store passwords: any program can read macros.", O(new Obj {
        { "number", N("Macro number", 1, Macros.Slots.Length, true) }, { "repeat", N("Times to play, default 1", 1, 1000, true) }, { "text", S("string", "Text to type, US keyboard layout") },
        { "steps", Arr(O(new Obj { { "key", S("string", "Key name; for tap also a combination such as Ctrl+C") }, { "do", En("Default tap", "tap", "press", "release") }, { "wait_ms", N("Wait after this step, default 20", 0, 60000, true) } }, "key"), "Steps in order; about 60 taps fit") }, { "preview", Prev } }, "number"), false, true),
      T("set_lighting", "Set lighting", "Change the light of the active profile. Every profile has its own; the OpenFun60 app switches it along with the profile. Only what is given changes.", O(new Obj {
        { "lights_on", S("boolean", "Master switch, also toggled by Fn+L. Turned on by itself when an effect, brightness or colour is set.") }, { "effect", En("Effect", Edit.Effects) }, { "brightness", N("0 is dark", 0, 4, true) }, { "speed", N("Animation speed", 0, 4, true) }, { "color", S("string", "Single colour as #RRGGBB; turns rainbow off") }, { "rainbow", S("boolean", "Rainbow colours") },
        { "direction", En("Wave: right, left, down, up. Line wave: right, left. Kaleidoscope: out, in. Snake: zigzag, spiral. Circle wave: clockwise, anticlockwise.", "right", "left", "down", "up", "out", "in", "zigzag", "spiral", "clockwise", "anticlockwise") },
        { "key_colors", MapOf("Key or group (all, wasd, letters, numbers) -> #RRGGBB, applied in order; selects the per-key effect") }, { "preview", Prev } }), false),
      T("set_live_effect", "Set a live key effect", "Experimental light effects drawn by the app. The lights can only be fully on or off, and there can be lag over the dongle, so prefer set_lighting: its built-in effects are smooth, and \"Light on press\", \"Ripple\", \"Laser\" and \"Dark on press\" react to typing. Each profile can have its own; without 'profile' it is set for all four. The OpenFun60 app draws them, so it has to be running (tray is enough). Uses more battery wirelessly. The normal lighting comes back when the effect is off. set_lighting turns the active profile's effect off.", O(new Obj {
        { "preset", S("string", "A ready-made effect or one of the user's own; the other settings then only adjust it. Built in: " + string.Join("; ", LiveEffect.Library.Select(l => l.Name + (l.Flashing ? " (flashing)" : "") + " - " + l.About)) + ". list_options also shows the user's own.") },
        { "effect", En("Or build one. off; splash: a wave spreads from the key; bars: columns rise and sink; bounce: columns bounce; creature: an outline walks to the key pressed; burst: the key's row opens from the middle; sweep: a line grows along the key's row from the left; heat: the keyboard glows warmer the faster one types; glow: a soft light whose colour drifts to where one types; frames: an animation given with canvas, play and frames; flash: the whole keyboard flashes with every key. Flashing can trigger seizures, so it only works after the user confirmed a warning in the app.", LiveEffect.Kinds) },
        { "profile", Prof }, { "colors", Arr(new Obj { { "type", "string" } }, "#RRGGBB values, or [\"default\"] for rainbow or the effect's own colours. Column and row effects have one colour; heat runs from the first (slow typing) to the last (fast), glow drifts through them, flash picks by key position; up to 5.") },
        { "direction", En("splash: which way waves go; creature: follow the key (both) or only walk one way", LiveEffect.Directions) }, { "shape", Arr(new Obj { { "type", "integer" }, { "minimum", 0 }, { "maximum", 5 } }, "creature: height in rows of each column, left to right, 1 to 9 columns. A space invader is [2,5,3,3,5,2]. Only outlines filled from the bottom are possible.") },
        { "speed", N("How fast it moves", .25, LiveEffect.Max) }, { "fade", N("How quickly it fades out", .25, LiveEffect.Max) }, { "canvas", En("frames: columns = 16 heights of 0-5 standing on the bottom row, left to right; mirror = 5 widths of 0-8, top row first, growing from the middle to both sides; left = 5 lengths of 0-10 from the left, top row first; these have one colour or rainbow. free = every key its own colour, needs firmware v306 and the user's one-time permission in the app", LiveEffect.Canvases) },
        { "play", En("frames: loop = all the time; press = once per key press; step = one frame further with every key; typing = over and over while keys are pressed; here (free only) = once, around the key pressed; walk (columns and free) = moves to the key pressed, first frame is standing still", LiveEffect.Plays) },
        { "frames", Arr(new Obj { { "type", "string" } }, "frames: up to 60 texts \"milliseconds:values\", for example \"200:0,1,2,1,0\" for mirror. For free the values are 61 colours RRGGBB without separators, in reading order: Esc to Backspace (14), Tab to \\ (14), Caps to Enter (13), Shift to R Shift (12), Ctrl to R Ctrl (8). 80 to 3000 ms. Avoid big changes more than three times a second, they count as flashing") }, { "save_as", S("string", "Also save it as the user's own preset under this name") }, { "replace", new Obj { { "type", "boolean" }, { "description", "Only with save_as: replace the user's effect that already has this name. Ask the user first" } } } }), false),
      T("set_options", "Set keyboard options", "Options shared by all profiles, except the sleep timers: those belong to the active profile, and the OpenFun60 app switches them along. Only what is given changes.", O(new Obj {
        { "system", En("Windows or Mac mode", "windows", "mac") }, { "rt_stability_percent", N("Rapid Trigger jitter filter: 0, 25, 50, 75 or 100", 0, 100, true) }, { "debounce", N("Raise only if a key types twice", 0, 10, true) }, { "low_battery_percent", N("Low-battery warning", 5, 50, true) },
        { "lights_off_minutes_bluetooth", N("0 = never", 0, 1000) }, { "lights_off_minutes_24ghz", N("0 = never", 0, 1000) }, { "deep_sleep_minutes_bluetooth", N("0 = never", 0, 1000) }, { "deep_sleep_minutes_24ghz", N("0 = never", 0, 1000) }, { "preview", Prev } }), false),
      T("switch_profile", "Switch profile", "Make a profile the active one. The keyboard holds four; the user can have any number more on the PC (see keyboard_status). Naming one of those puts it on the keyboard; the lowest of the four in the user's list moves to the PC for it.", O(new Obj { { "profile", Prof } }, "profile"), false),
      T("create_profile", "Create a profile", "Make a new profile and select it. The lowest of the four in the user's list moves to the PC for it and can be selected again by name.", O(new Obj { { "name", S("string", "At most 24 characters") }, { "copy_of", N("Profile 1-4 to copy. Without it: factory keys", 1, 4, true) }, { "battery_saver", new Obj { { "type", "boolean" }, { "description", "Copy the keys and make everything else last long on battery: lights off, deep sleep after 2 minutes, no effects. Answers a little slower wirelessly" } } }, { "select", new Obj { { "type", "boolean" }, { "description", "false = only add it to the list on the PC, without switching to it. Default true" } } } }, "name"), false),
      T("set_profile_shortcut", "Set a profile shortcut", "Choose the key that opens a profile together with Fn. Only when the user asks for it, with the key they want. If the key already does something, nothing is changed and you get told what; ask the user before using replace.", O(new Obj { { "profile", Prof }, { "key", S("string", "Key name as in list_options, or none to remove the shortcut") }, { "replace", new Obj { { "type", "boolean" }, { "description", "Take the key even though it already does something. Ask the user first" } } } }, "profile", "key"), false),
      T("rename_profile", "Rename a profile", "Give a profile a name for the user's convenience. Stored on the PC, not in the keyboard.", O(new Obj { { "profile", Prof }, { "name", S("string", "At most 24 characters; empty brings the number back") } }, "profile", "name"), false),
      T("set_app_profile", "Choose a profile for a game or app", "The OpenFun60 app switches to this profile while the program is open, and back when it closes. The user's own list: only add what the user asks for. keyboard_status shows it.", O(new Obj { { "app", S("string", "File name of the program, like game.exe, or \"any fullscreen program\", or \"after closing\" for the profile to go to when a program closes (none = the one from before)") }, { "profile", new Obj { { "description", "Profile number (1-4) or its name; \"ignore\" = never switch for this program, also when it fills the screen; \"none\" = take it off the list" }, { "anyOf", Prof["anyOf"] } } } }, "app", "profile"), false),
      T("battery_statistics", "Battery statistics", "How long the battery lasted with different settings, from the battery log of the app.", O(new Obj()), true),
      T("list_backups", "List backups", "Saved backups, newest first.", O(new Obj { { "limit", N("How many, default 20", 1, 200, true) } }), true),
      T("backup_now", "Back up now", "Read the whole keyboard and save a named backup.", O(new Obj { { "label", S("string", "Short name for the backup") } }), false),
      T("restore_backup", "Restore a backup", "Put a backup back, completely or just one profile. The current state is backed up first.", O(new Obj { { "name", S("string", "Name from list_backups") }, { "profile", N("Restore only this profile's keys and travel settings", 1, 4, true) }, { "preview", Prev } }, "name"), false, true),
    };
    public static bool Exists(string n) { return Definitions.Any(t => (string)((Obj)t)["name"] == n); }

    // ---------------------------------------------------------------- keyboard access
    static readonly string[] SharedItems = { "led", "ledon", "pic", "sleep", "kbopt", "debounce", "lowbatt", "fn_s0_0", "fn_s0_1", "fn_s1_0", "fn_s1_1" };
    static IEnumerable<string> ProfileItems(int p) { return Enumerable.Range(0, 4).Select(l => Snap.Keys(p, l)).Concat(Keyboard.MagSubs.Select(m => Snap.Mag(p, m))).Concat(new[] { Snap.Dks(p) }); }
    static IEnumerable<string> MacroItems { get { return Macros.Slots.Select(Snap.Macro); } }

    T Use<T>(Func<Keyboard, T> f) {
      ITransport t = fake ? (ITransport)(fakeKb = fakeKb ?? new FakeTransport(fakeModel)) : HidTransport.Open();
      // A dozing keyboard often misses the first call but wakes up from it.
      for (int n = 0; n < 6 && t == null && HidTransport.DongleOnly; n++) { System.Threading.Thread.Sleep(250); t = HidTransport.Open(); }
      if (t == null) throw new DeviceException(HidTransport.DongleOnly ? "The dongle is plugged in, but the keyboard doesn't answer. The user should press a key to wake it, or connect the USB-C cable." : "The keyboard isn't connected. It needs the USB-C cable or its 2.4 GHz dongle; Bluetooth doesn't work for settings.");
      using (var k = new Keyboard(t)) { if (!k.Supported) throw new DeviceException("OpenFun60 doesn't know this keyboard model (ID " + k.Id + "). Supported: " + string.Join(", ", Model.All.Select(m => m.Name + " " + m.Id)) + "."); return k.Exclusive(() => f(k)); }
    }
    /// <summary>The state everything is compared with. Made from the keyboard, with a backup, the first time.</summary>
    static Snap Known(Keyboard k) { var s = Store.Load(); if (s != null && s.ModelId == k.Id) return s; s = k.ReadAll(Model.Current.Allowed, null); Store.Save(s, "First connection"); return s; }
    string Warn() { return !fake && Store.VendorRunning() ? "\n\nWarning: the MonsGeek driver is running. Two programs writing at once can corrupt settings; the user should close it (also from the tray)." : ""; }

    string Change(IEnumerable<string> items, bool preview, string label, Func<Keyboard, Snap, string> edit, Snap full = null) {
      return Use(k => {
        if (!preview && !Model.Current.Allowed) throw new DeviceException(Model.Current.Why + " Changes stay off until its owner allows them: open the OpenFun60 app and click Allow changes. An AI agent can't do that. Previews and reading work.");
        var known = Known(k); var now = full ?? k.Read(items, known); var want = now.Clone(); string note = edit(k, want); var diff = want.Diff(now); var lines = Edit.Describe(now, want); string list = string.Join("\n", lines.Select(l => "- " + l));
        if (preview) return (diff.Count == 0 ? "Nothing would change; the keyboard is already set this way." : "Preview, nothing written. This would change:\n" + list) + note + Warn();
        if (diff.Count == 0) return "Nothing to change; the keyboard is already set this way." + note + Warn();
        var drift = diff.Where(x => known.Has(x) && !Snap.Same(x, known[x], now[x])).ToList(); foreach (var x in items) if (now.Has(x) && !known.Has(x)) known[x] = now[x];
        if (drift.Count > 0) { var found = known.Clone(); foreach (var x in now.D) found[x.Key] = x.Value; Store.Backup(found, "As found on the keyboard"); }
        try { k.Apply(want, diff, null); }
        catch (Exception ex) {
          string undo; try { k.Apply(now, diff, null); undo = "The previous settings were put back."; } catch (Exception) { undo = "Putting the previous settings back failed too. Reconnect the cable, then restore the newest backup."; }
          throw new DeviceException("Not saved: " + ex.Message + " " + undo + Warn());
        }
        foreach (var x in diff) known[x] = want[x]; known["profile"] = new[] { (byte)k.ActiveProfile() }; Store.Save(known, label); if (ProfileLights.Items.Any(diff.Contains)) { if (!ProfileLights.Known) ProfileLights.SetAll(now); ProfileLights.Set(known["profile"][0] & 3, known); }
        return "Saved to the keyboard and checked:\n" + list + note + (drift.Count > 0 ? "\n\nNote: before this change the keyboard differed from its last saved state in: " + string.Join(", ", drift.Select(Snap.Friendly).Distinct()) + ". Both versions are in the backups." : "") + Warn();
      });
    }

    // ---------------------------------------------------------------- tools
    public string Call(string name, Args a) {
      Labels.ShowBoth = true; Labels.Load(); ProfileNames.Load();
      switch (name) {
        case "keyboard_status": a.Done(); return Status();
        case "list_options": a.Done(); return Options();
        case "read_profile": { int p = a.Profile(); a.Done(); return Use(k => { var s = k.Read(ProfileItems(p).Concat(SharedItems).Concat(MacroItems), Store.Load()); bool now = k.ActiveProfile() == p; var own = now ? null : ProfileLights.Load()[p]; if (own != null) foreach (var x in own.D) s[x.Key] = x.Value; var rest = Edit.Shared(s); Func<string, bool> mine = x => x.StartsWith("Lighting:") || x.StartsWith("Sleep:"); return ProfileNames.Say(p) + (k.ActiveProfile() == p ? " (active)" : "") + "\n- " + string.Join("\n- ", Edit.Profile(s, p).Concat(rest.Where(mine))) + "\n\nShared by all profiles\n- " + string.Join("\n- ", rest.Where(x => !mine(x))); }); }
        case "configure_profile": return Configure(a);
        case "set_macro": return SetMacro(a);
        case "set_lighting": return Lighting(a);
        case "set_options": return SetOptions(a);
        case "set_live_effect": {
          string pre = a.Str("preset"); var lib = pre == null ? null : LiveEffect.Find(pre); if (pre != null && lib == null) throw new ArgumentException("Unknown preset. Presets: " + string.Join(", ", LiveEffect.Library.Concat(LiveEffect.Mine()).Select(l => l.Name)) + ".");
          string kind = a.Str("effect", lib == null ? "" : lib.Kind); if (!LiveEffect.Kinds.Contains(kind)) throw new ArgumentException("Give a preset, or an effect: " + string.Join(", ", LiveEffect.Kinds) + ".");
          var e = lib == null ? new LiveEffect() : lib.Copy(); if (e.Kind != kind) e.Name = null; e.Kind = kind; int p = a.Has("profile") ? a.Profile() : -1; var plain = lib;
          if (a.Has("colors")) { var cs = a.Strings("colors"); if (cs.Count == 1 && (cs[0] == "default" || cs[0] == "rainbow")) e.Colors = null; else if ((e.Colors = LiveEffect.ParseColors(string.Join(",", cs))) == null) throw new ArgumentException("colors must be 1 to 5 values like #FF8000."); }
          if (a.Has("direction")) { e.Direction = a.Str("direction"); if (!LiveEffect.Directions.Contains(e.Direction)) throw new ArgumentException("direction must be both, left or right."); if (!e.HasDirection) throw new ArgumentException("The effect " + kind + " has no direction."); }
          if (a.Has("speed")) e.Speed = a.Num("speed", .25, LiveEffect.Max); if (a.Has("fade")) e.Fade = a.Num("fade", .25, LiveEffect.Max); if (a.Has("shape")) { var sh = LiveEffect.ParseShape(string.Join(",", a.Strings("shape"))); if (sh == null) throw new ArgumentException("shape needs 1 to 9 heights from 0 to 5, not all zero."); e.Shape = sh; }
          if (kind == "frames") {
            bool was = lib != null && lib.Kind == "frames"; if (a.Has("canvas")) { string cv = a.Str("canvas"); if (!LiveEffect.Canvases.Contains(cv)) throw new ArgumentException("canvas must be columns, mirror, left or free."); if (was && cv != e.Canvas && !a.Has("frames")) throw new ArgumentException("Another canvas needs new frames."); e.Canvas = cv; }
            if (a.Has("frames")) { var fr = a.Strings("frames").Select(x => LiveEffect.ParseFrame(x, e.Canvas)).ToList(); if (fr.Count == 0 || fr.Count > LiveEffect.MaxFrames || fr.Contains(null)) throw new ArgumentException(e.Canvas == "free" ? "frames needs 1 to " + LiveEffect.MaxFrames + " texts: milliseconds, a colon, then 61 colours RRGGBB without separators." : "frames needs 1 to " + LiveEffect.MaxFrames + " texts like \"200:" + string.Join(",", Enumerable.Repeat("1", LiveEffect.Values(e.Canvas))) + "\": milliseconds, then " + LiveEffect.Values(e.Canvas) + " values from 0 to " + LiveEffect.Most(e.Canvas) + "."); e.Frames = fr; } if (e.Frames.Count == 0) throw new ArgumentException("The effect frames needs the setting frames.");
            if (a.Has("play")) { e.Play = a.Str("play"); if (!LiveEffect.Plays.Contains(e.Play)) throw new ArgumentException("play must be " + string.Join(", ", LiveEffect.Plays) + "."); } if (!LiveEffect.PlaysFor(e.Canvas).Contains(e.Play)) throw new ArgumentException(e.Play + " doesn't work with the canvas " + e.Canvas + ". Possible: " + string.Join(", ", LiveEffect.PlaysFor(e.Canvas)) + ".");
          }
          string keep = a.Str("save_as"); bool over = a.Bool("replace"); a.Done(); if (keep != null && !over && (LiveEffect.Mine().Any(x => x.Name.Equals(keep.Trim(), StringComparison.OrdinalIgnoreCase)) || Drawing.Mine().Any(x => x.Name.Equals(keep.Trim(), StringComparison.OrdinalIgnoreCase)))) throw new ArgumentException("The user already has an effect called \"" + keep.Trim() + "\". Choose another name, or ask the user and set replace. Nothing was changed."); if (e.Flashing && !LiveEffect.FlashingAllowed) throw new ArgumentException("This effect flashes the whole keyboard, which can trigger seizures in people with photosensitive epilepsy. The user has to confirm the warning first: OpenFun60 app, FX page, any effect marked Flashing. An AI agent can't do that for them. Nothing was changed.");
          if (e.Free && !FreeLight.Allowed) throw new ArgumentException("Animations with single keys use an unofficial way to light the keys, so the user has to allow it once: OpenFun60 app, FX page, Use on any animation. An AI agent can't do that for them. Nothing was changed.");
          if (keep != null) e = e.SaveAs(keep); else if (plain != null && !e.Looks(plain)) e.Name = plain.Name + " (changed)"; var all = LiveEffect.LoadAll(); for (int i = 0; i < 4; i++) if (p < 0 || p == i) all[i] = e; LiveEffect.SaveAll(all);
          return "Live effect on " + (p < 0 ? "every profile" : ProfileNames.Say(p)) + ": " + e + "." + (keep != null ? " Saved as a preset." : "") + (fake || Store.AppRunning() || !e.On ? "" : " It starts as soon as the OpenFun60 app is running, which it isn't at the moment.");
        }
        case "create_profile": {
          string n = a.Str("name", ""); int c = a.Has("copy_of") ? a.Int("copy_of", 1, 4) - 1 : -1; bool save = a.Bool("battery_saver"), select = !a.Has("select") || a.Bool("select"); a.Done(); n = Shelf.Clean(n);
          return Use(k => { var all = Known(k); Shelf.Create(n, all, c < 0 ? k.ActiveProfile() : c, save ? Shelf.Start.BatterySaver : c < 0 ? Shelf.Start.Factory : Shelf.Start.Copy); return select ? Load(k, all, n) : "\"" + n + "\" is in the profile list on the PC. Nothing on the keyboard changed."; });
        }
        case "switch_profile" when a.Text("profile") is string w && ProfileNames.Find(w) < 0 && Shelf.Find(w) != null: a.Done(); return Use(k => Load(k, Known(k), Shelf.Find(w)));
        case "switch_profile": { int p = a.Profile(); a.Done(); return Use(k => { if (Model.Current.Allowed) ProfileLights.Begin(Known(k)); string s = Switch(k, p); var n = Known(k); n["profile"] = new[] { (byte)k.ActiveProfile() }; Light(k, n); n.Save(Store.StatePath); return s; }); }
        case "set_profile_shortcut": {
          string w = a.Text("profile"); int slot = w != null && ProfileNames.Find(w) < 0 && Shelf.Find(w) != null ? -1 : a.Profile(); string pcName = slot < 0 ? Shelf.Find(w) : null, ks = a.Str("key", ""); bool over = a.Bool("replace"); a.Done(); int key = ks.Trim().ToLowerInvariant() == "none" ? -1 : Names.Key(ks); string who = slot >= 0 ? ProfileNames.Say(slot) : "\"" + pcName + "\"";
          return Use(k => { if (!Model.Current.Allowed) throw new DeviceException(Model.Current.Why); var known = Known(k); var now = k.Read(SharedItems.Concat(Enumerable.Range(0, 4).Select(p => Snap.Keys(p, 0))), known); now["profile"] = new[] { (byte)k.ActiveProfile() }; if (key >= 0) { string no = Shortcuts.Impossible(now, key); if (no != null) throw new ArgumentException(no); bool mine = (slot >= 0 ? Shortcuts.Of(now, slot) : Shortcuts.Of(now, pcName)).Contains(key); string does = Shortcuts.Does(now, key); if (mine) return Shortcuts.Text(key) + " already opens " + who + "."; if (does != null && !over) throw new ArgumentException(Shortcuts.Text(key) + " is already used: " + does + ". Nothing was changed. Ask the user whether to replace it, or which other key to use."); }
            Shortcuts.Set(k, now, slot, pcName, key); foreach (var m in new[] { "fn_s0_0", "fn_s0_1", "fn_s1_0", "fn_s1_1" }) known[m] = now[m]; Store.Save(known, "By " + Agent + ", profile shortcut"); return key < 0 ? who + " has no shortcut now." : Shortcuts.Text(key) + " opens " + who + "." + (slot < 0 ? " Because that profile is on the PC, this works while the OpenFun60 app is running." : ""); });
        }
        case "rename_profile": { int p = a.Profile(); string n = a.Str("name", ""); a.Done(); if (n.Trim().Length > ProfileNames.MaxLength) throw new ArgumentException("A profile name can have at most " + ProfileNames.MaxLength + " characters."); string was = AppRules.NameOf(p); ProfileNames.Set(p, n); AppRules.Renamed(was, AppRules.NameOf(p)); return "Profile " + (p + 1) + (ProfileNames.Has(p) ? " is now called " + n.Trim() + "." : " has no name now."); }
        case "set_app_profile": return AppProfile(a);
        case "battery_statistics": { a.Done(); if (!File.Exists(BatteryLog.DefaultFile)) return "There is no battery log yet. The user can switch it on in the OpenFun60 app, page Battery."; var runs = new BatteryLog(BatteryLog.DefaultFile).Runs; return runs.Count == 0 ? "The battery log is empty so far." : "Runs, newest first. Awake means from a key press until deep sleep. Compare runs only over the same range and with a large drop, because the level comes in coarse steps.\n" + string.Join("\n", runs.AsEnumerable().Reverse().Take(20).Select(r => "- " + BatteryLog.Describe(r) + string.Concat(new[] { 95, 90, 80, 70, 50, 20 }.Where(p => r.HoursTo(p) != null).Select(p => " " + p + "% after " + r.HoursTo(p).Value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " h.")))); }
        case "list_backups": { int n = a.Has("limit") ? a.Int("limit", 1, 200) : 20; a.Done(); var b = Store.Backups(); return b.Count == 0 ? "No backups yet." : string.Join("\n", b.Take(n).Select(Path.GetFileNameWithoutExtension)) + (b.Count > n ? "\n(" + (b.Count - n) + " older ones not shown)" : ""); }
        case "backup_now": { string l = Regex.Replace(a.Str("label", "Manual backup"), @"[^\w \-]", "").Trim(); a.Done(); if (l == "") l = "Manual backup"; if (l.Length > 60) l = l.Substring(0, 60); return Use(k => { Known(k); var full = k.ReadAll(Model.Current.Allowed, null, Store.Load()); LiveEffect.Hide(full); return "Backup saved: " + Path.GetFileNameWithoutExtension(Store.Backup(full, l)); }); }
        case "restore_backup": return Restore(a);
      }
      throw new ArgumentException("Unknown tool " + name);
    }

    string Load(Keyboard k, Snap all, string name) {
      int place = Shelf.Slot();
      int l = fake ? -1 : Store.LockedProfile(); if (l >= 0 && l != place && Store.AppRunning()) throw new DeviceException("OpenFun60 is set to always return to " + ProfileNames.Say(l) + ". Turn that off on its Settings page first."); if (!Model.Current.Allowed) throw new DeviceException(Model.Current.Why);
      string old = ProfileNames.Has(place) ? ProfileNames.Plain(place) : null; var before = Shelf.Names(); Shelf.Swap(k, all, name, place, null); Light(k, all); Store.Save(all, "By " + Agent + ", profile " + System.Text.RegularExpressions.Regex.Replace(name, @"[^\w \-]", ""));
      return "\"" + name + "\" is active. " + (old == null ? "The profile that was there" : "\"" + old + "\"") + " is now on the PC" + (old == null ? " as \"" + Shelf.Names().Except(before).FirstOrDefault() + "\"" : "") + ".";
    }
    /// <summary>Every profile has its own light. The app takes care of that; without it, it is done here.</summary>
    void Light(Keyboard k, Snap all) { if (!fake && Store.AppRunning() || LiveEffect.Base() != null || !Model.Current.Allowed) return; var miss = ProfileLights.Missing(all["profile"][0] & 3, all); if (miss.D.Count == 0) return; k.Apply(miss, miss.D.Keys.ToList(), null); foreach (var x in miss.D) all[x.Key] = (byte[])x.Value.Clone(); }
    string Switch(Keyboard k, int p) {
      int l = fake ? -1 : Store.LockedProfile(); if (l >= 0 && l != p && Store.AppRunning()) throw new DeviceException("OpenFun60 is set to always return to " + ProfileNames.Say(l) + ". Turn that off on its Settings page first.");
      k.SwitchProfile(p); return ProfileNames.Say(p) + " is active.";
    }

    string AppProfile(Args a) {
      string app = a.Str("app", ""), exe = Regex.IsMatch(app, @"^\s*after clos", RegexOptions.IgnoreCase) ? AppRules.After : app.Trim() == "*" || Regex.IsMatch(app, @"full.?screen", RegexOptions.IgnoreCase) && !app.TrimEnd().EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? AppRules.Fullscreen : AppRules.Clean(app), p = a.Text("profile") as string ?? "", what = exe == AppRules.Fullscreen ? "Fullscreen programs" : exe; string t = p.Trim(), to;
      if (t.ToLowerInvariant() == "none") to = null; else if (t.ToLowerInvariant() == "ignore") { if (exe == AppRules.Fullscreen) throw new ArgumentException("For fullscreen programs give a profile, or none."); to = ""; } else if (Shelf.Find(t) != null && ProfileNames.Find(t) < 0) { to = Shelf.Find(t); } else to = AppRules.NameOf(a.Profile());
      if (exe == AppRules.After) { if (to == "") throw new ArgumentException("Give a profile, or none for the one from before."); a.Done(); AppRules.Set(exe, to); return "When a program from the list closes, the keyboard goes back to " + (to == null ? "the profile from before." : "\"" + to + "\"."); }
      a.Done(); AppRules.Set(exe, to); return what + (to == null ? ": taken off the list." : to == "" ? " is left alone, also when it fills the screen." : ": the keyboard switches to \"" + to + "\" while open, and back afterwards.") + (fake || Store.AppRunning() ? "" : " This needs the OpenFun60 app, which isn't running now (the tray is enough).");
    }
    static string AppList() { var l = AppRules.Load(); return l.Count == 0 ? "" : "Switches by itself (while the app runs): " + string.Join(", ", l.Select(x => (x.Exe == AppRules.Fullscreen ? "any fullscreen program" : x.Exe == AppRules.After ? "after closing" : x.Exe) + (x.Ignored ? " ignored" : " to \"" + x.Profile + "\"" + (AppRules.Exists(x.Profile) ? "" : " (deleted)")))); }

    string Status() {
      return Use(k => {
        var s = Store.Load(); string first = ""; if (s == null || s.ModelId != k.Id) { s = Known(k); first = "\nFirst connection: a full backup was saved."; }
        var now = k.Read(Enumerable.Range(0, 4).Select(p => Snap.Keys(p, 0)).Concat(SharedItems).Concat(MacroItems), s); var bat = k.Battery(); int act = k.ActiveProfile();
        var lost = s.Diff(now).Where(x => x.StartsWith("keys_") || x.StartsWith("fn_") || x.StartsWith("macro_")).Select(Snap.Friendly).Distinct().ToList();
        var r = new List<string> { "Connected " + (k.Wireless ? "wirelessly through the 2.4 GHz dongle" : "by USB") + ": " + Model.Current + ", firmware v" + k.Firmware.ToString("X") + (bat[0] < 0 ? ", battery level not available by cable" : ", battery " + bat[0] + "%") + (bat[1] == 1 ? " (charging)" : bat[1] == 2 ? " (full)" : ""), "Active profile: " + (act + 1) };
        for (int p = 0; p < 4; p++) { int n = KeyValue.Layout.Count(y => now.GetKey(Snap.Keys(p, 0), y.Index) != KeyValue.Factory(y.Index)); r.Add(ProfileNames.Say(p) + ": " + (n == 0 ? "factory keys" : n + " changed key" + (n == 1 ? "" : "s"))); }
        r.Add("Lighting: " + Edit.LightText(now)); if (!Model.Current.Allowed) r.Add("Read-only: this model is untested, and its owner hasn't allowed changes in the OpenFun60 app yet."); var fxs = LiveEffect.LoadAll(); for (int p = 0; p < 4; p++) if (fxs[p].On) r.Add("Live effect on " + ProfileNames.Say(p) + ": " + fxs[p]); var pc = Shelf.Names(); if (pc.Count > 0) r.Add("More profiles on the PC: " + string.Join(", ", pc.Select(x => "\"" + x + "\""))); now["profile"] = new[] { (byte)act }; r.Add("Profile shortcuts: " + string.Join(", ", Enumerable.Range(0, 4).Select(p => ProfileNames.Say(p) + " " + (Shortcuts.Of(now, p).Count > 0 ? Shortcuts.Say(Shortcuts.Of(now, p)) : "none")).Concat(pc.Select(n => "\"" + n + "\" " + (Shortcuts.Of(now, n).Count > 0 ? Shortcuts.Say(Shortcuts.Of(now, n)) : "none"))))); r.Add("OpenFun60 app: " + (!fake && Store.AppRunning() ? "running" : "not running"));
        if (AppList() != "") r.Add(AppList()); r.Add(lost.Count == 0 ? "Keys, Fn layer and macros match the last saved state." : "Differs from the last saved state: " + string.Join(", ", lost) + ". The newest backup has the saved version."); return string.Join("\n", r) + first + Warn();
      });
    }

    static string Options() {
      Func<string, string> g = n => string.Join(", ", KeyValue.Functions.Where(f => f.Group == n).Select(f => f.Name));
      return "Physical keys (left side of keys and fn_keys): " + string.Join(" ", KeyValue.Layout.Select(k => k.Name)) + (Labels.Any ? "\nThe user's own keycaps are printed differently: " + string.Join(", ", KeyValue.Layout.Where(k => Labels.Has(k.Index)).Select(k => "\"" + Labels.Spoken(k.Index) + "\" is " + k.Name)) + ". Talk to the user in printed labels. A name that fits two keys is refused; then add the word key to the name from this list, for example \"Fn key\"." : "") + "\nThere are no arrow, F, Delete or ` keys; those are only reachable through Fn or a remap.\n\nActions\n- Any key or shortcut of up to 3 keys: Ctrl+Shift+C, Win+D, Alt+F4, F13. Key names: " + string.Join(" ", KeyValue.Hid.OrderBy(h => h.Key).Select(h => h.Value.Replace(" ", "_"))) + " (spaces also work)\n- Media: " + g("Media") + "\n- Apps and system: " + g("Apps & system") + "\n- Mouse: " + g("Mouse") + "\n- Keyboard: " + g("Keyboard") + "\n- Macro 1 to Macro " + Macros.Slots.Length + ", optionally (toggle) or (while held)\n- disabled, default\n\nLighting effects: " + string.Join(", ", Edit.Effects) + "\nLive effect presets: " + string.Join(", ", LiveEffect.Library.Select(l => l.Name)) + (LiveEffect.Mine().Count > 0 ? "; the user's own: " + string.Join(", ", LiveEffect.Mine().Select(l => l.Name)) : "") + "\nFollow music and Follow screen only work while the OpenFun60 app is running.\n\nKey modes: normal, tap_hold, toggle_hold, toggle_repeat, snap, dks (points: start, bottom, rising, top)\nTravel: actuation 0.10-3.40 mm (factory 2.00), dead zone 0-1.00 (0.30), Rapid Trigger press and release 0.01-2.00 (0.50)\nMacro size: 254 bytes, about 60 taps with short waits.";
    }

    static void Need(Args m, string k, string mode) { if (!m.Has(k)) throw new ArgumentException("Mode " + mode + " needs \"" + k + "\"."); }
    string Configure(Args a) {
      int p = a.Profile(); bool preview = a.Bool("preview"), activate = a.Bool("activate"); string from = a.Str("start_from", "current").ToLowerInvariant(); int src = -1;
      if (from.StartsWith("profile ")) { if (!int.TryParse(from.Substring(8), out src) || src < 1 || src > 4) throw new ArgumentException("start_from must be current, factory or profile 1 to profile 4."); src--; } else if (from != "current" && from != "factory") throw new ArgumentException("start_from must be current, factory or profile 1 to profile 4.");
      var keys = a.Map("keys"); var fn = a.Map("fn_keys"); string sys = a.Str("fn_system"); if (sys != null && sys != "windows" && sys != "mac") throw new ArgumentException("fn_system must be windows or mac."); var travel = a.List("travel"); var modes = a.List("modes"); a.Done();
      var items = ProfileItems(p).Concat(fn.Count > 0 ? SharedItems.Where(x => x.StartsWith("fn_")) : new string[0]).Concat(new[] { "kbopt" }); if (src >= 0 && src != p) items = items.Concat(ProfileItems(src));
      string result = Change(items.ToList(), preview, "By " + Agent + ", profile " + (p + 1), (k, e) => {
        if (from == "factory") Edit.FactoryProfile(e, p); else if (src >= 0 && src != p) Edit.CopyProfile(e, src, p);
        var values = new List<uint>(); var seen = new HashSet<int>(); Func<object, string, string> txt = (v, w) => v as string ?? throw new ArgumentException("The action for " + w + " must be text.");
        foreach (var x in keys) { int i = Names.Key(x.Key); if (!seen.Add(i)) throw new ArgumentException("Key " + Edit.KeyName(i) + " is listed twice."); uint v = Names.Action(txt(x.Value, x.Key), KeyValue.Factory(i)); Edit.SetMode(e, p, i, 0); e.SetKey(Snap.Keys(p, 0), i, v); values.Add(v); }
        if (fn.Count > 0) {
          int s = sys == null ? e["kbopt"][0] & 1 : sys == "mac" ? 1 : 0; string map = Snap.Fn(s, e["kbopt"][1] & 1);
          foreach (var x in fn) { int i = Names.Key(x.Key); uint v = Names.Action(txt(x.Value, "Fn+" + x.Key), KeyValue.FactoryFn(s, i)); e.SetKey(map, i, v); values.Add(v); }
        }
        foreach (var t in travel) {
          var names = t.Strings("keys"); if (names.Count == 0) throw new ArgumentException("Each travel entry needs keys."); var idx = names.SelectMany(Names.KeyGroup).Distinct().ToList();
          Action<string, int, double, double> set = (n, sub, lo, hi) => { if (!t.Has(n)) return; int v = (int)Math.Round(t.Num(n, lo, hi) * 100); foreach (int i in idx) e.SetU16(Snap.Mag(p, sub), i, v); };
          set("actuation_mm", 0, .1, 3.4); set("release_setting_mm", 1, .1, 3.4); set("rt_press_mm", 2, .01, 2); set("rt_release_mm", 3, .01, 2); set("dead_zone_mm", 6, 0, 1);
          if (t.Has("rapid_trigger")) { bool on = t.Bool("rapid_trigger"); foreach (int i in idx) { var m = e[Snap.Mag(p, 7)]; m[i] = (byte)(on ? m[i] | 128 : m[i] & 127); } } t.Done();
        }
        foreach (var m in modes) {
          int i = Names.Key(m.Str("key", "")); string mode = m.Str("mode", ""); uint fac = KeyValue.Factory(i); Func<string, uint> act = n => { Need(m, n, mode); uint v = Names.Action(m.Str(n), fac); values.Add(v); return v; };
          if (Edit.Mode(e, p, i) != 0) Edit.SetMode(e, p, i, 0);
          switch (mode) {
            case "normal": break;
            case "tap_hold": { uint tap = act("tap"), hold = act("hold"); Edit.SetMode(e, p, i, 3); e.SetKey(Snap.Keys(p, 0), i, hold); e.SetKey(Snap.Keys(p, 1), i, tap); if (m.Has("hold_ms")) e[Snap.Mag(p, 5)][i] = (byte)Math.Round(m.Int("hold_ms", 50, 1000) / 10.0); break; }
            case "toggle_hold": case "toggle_repeat": { uint v = act("action"); Edit.SetMode(e, p, i, mode == "toggle_hold" ? 4 : 5); e.SetKey(Snap.Keys(p, 0), i, v); break; }
            case "snap": { Need(m, "partner", mode); int o = Names.Key(m.Str("partner")); if (o == i) throw new ArgumentException("A key can't be its own snap partner."); Edit.Pair(e, p, i, o); break; }
            case "dks": {
              var acts = m.List("dks_actions"); if (acts.Count < 1 || acts.Count > 4) throw new ArgumentException("Mode dks needs 1 to 4 dks_actions."); Edit.SetMode(e, p, i, 2); var trig = e[Snap.Dks(p)]; Array.Clear(trig, i * 4, 4); var order = new List<uint>();
              foreach (var x in acts) {
                uint v = Names.Action(x.Str("action", ""), fac); if (v == 0) throw new ArgumentException("A DKS action can't be disabled."); int f = Array.IndexOf(Edit.Points, x.Str("from", "")), to = x.Has("to") ? Array.IndexOf(Edit.Points, x.Str("to")) : f; x.Done(); if (f < 0 || to < f) throw new ArgumentException("DKS points run start, bottom, rising, top; 'to' can't come before 'from'.");
                int l = order.IndexOf(v); if (l < 0) { l = order.Count; order.Add(v); e.SetKey(Snap.Keys(p, l), i, v); values.Add(v); }
                int b = trig[i * 4 + l]; if (to == f) { if ((b >> 2 * f & 3) != 0) throw new ArgumentException("Two DKS spans of the same action overlap."); b |= 1 << 2 * f; } else for (int c = f; c < to; c++) { if ((b >> 2 * c & 3) != 0) throw new ArgumentException("Two DKS spans of the same action overlap."); b |= (c == to - 1 ? 2 : 3) << 2 * c; } trig[i * 4 + l] = (byte)b;
              }
              if (m.Has("dks_start_mm")) e.SetU16(Snap.Mag(p, 4), i, (int)Math.Round(m.Num("dks_start_mm", .1, 3) * 100)); break; }
            default: throw new ArgumentException("Unknown mode \"" + mode + "\".");
          }
          m.Done();
        }
        string note = ""; foreach (var v in values.Distinct()) { int slot, type, rep; if (KeyValue.IsMacro(v, out slot, out type) && Macros.Decode(k.Read(new[] { Snap.Macro(slot) })[Snap.Macro(slot)], out rep).Count == 0) note += "\n\nNote: " + KeyValue.Name(v) + " is still empty. Fill it with set_macro."; }
        if (from != "current" || keys.Count > 0) if (!Enumerable.Range(0, Keyboard.KeyCount).Any(i => (e.GetKey(Snap.Keys(p, 0), i) & 0xFFFF) == 0x010A)) note += "\n\nWarning: no key in this profile acts as Fn, so all Fn combinations stop working there.";
        return note;
      });
      if (activate && !preview) result += "\n\n" + Use(k => { string s = Switch(k, p); var n = Known(k); n["profile"] = new[] { (byte)k.ActiveProfile() }; Light(k, n); n.Save(Store.StatePath); return s; }); return result;
    }

    string SetMacro(Args a) {
      int n = a.Int("number", 1, Macros.Slots.Length) - 1, rep = a.Has("repeat") ? a.Int("repeat", 1, 1000) : 1; bool preview = a.Bool("preview"); string text = a.Str("text"); var steps = a.List("steps"); a.Done(); if (text != null && steps.Count > 0) throw new ArgumentException("Give either text or steps, not both.");
      var ev = new List<MacroEvent>();
      if (text != null) { ev = Macros.FromText(text.Replace("\r", "")); int bad = text.Count(c => c != '\r' && Macros.FromText(c.ToString()).Count == 0); if (bad > 0) throw new ArgumentException(bad + " character(s) can't be typed with a US keyboard layout. Nothing was changed."); }
      foreach (var s in steps) {
        string d = s.Str("do", "tap"); int w = s.Has("wait_ms") ? s.Int("wait_ms", 0, 60000) : 20; var codes = d == "tap" && Regex.IsMatch(s.Str("key", ""), @".\+.") ? s.Str("key").Split('+').Select(Names.Hid).ToList() : new List<int> { Names.Hid(s.Str("key", "")) }; s.Done();
        if (d == "press" || d == "release") ev.Add(new MacroEvent(codes[0], d == "press", w)); else if (d == "tap") { foreach (int c in codes) ev.Add(new MacroEvent(c, true, 10)); for (int i = codes.Count - 1; i >= 0; i--) ev.Add(new MacroEvent(codes[i], false, i == 0 ? w : 5)); } else throw new ArgumentException("\"do\" must be tap, press or release.");
      }
      var down = new HashSet<int>(); foreach (var x in ev) if (x.Down) down.Add(x.Hid); else down.Remove(x.Hid); if (down.Count > 0) throw new ArgumentException("The macro never releases: " + string.Join(", ", down.Select(h => KeyValue.Hid[h])) + ". Add release steps.");
      int slot = Macros.Slots[n]; return Change(new[] { Snap.Macro(slot), Snap.Macro(slot / 2) }, preview, "By " + Agent + ", macro " + (n + 1), (k, e) => { Edit.SetMacro(e, n, rep, ev); return ""; });
    }

    static byte[] Color(string s) { var m = Regex.Match(s ?? "", "^#?([0-9a-fA-F]{6})$"); if (!m.Success) throw new ArgumentException("\"" + s + "\" isn't a colour. Use #RRGGBB."); return Snap.Unhex(m.Groups[1].Value); }
    string Lighting(Args a) {
      bool preview = a.Bool("preview"); string fx = a.Str("effect"), dir = a.Str("direction"); int f = fx == null ? -1 : Array.FindIndex(Edit.Effects, x => x.Equals(fx, StringComparison.OrdinalIgnoreCase)); if (fx != null && f < 0) throw new ArgumentException("Unknown effect \"" + fx + "\". Effects: " + string.Join(", ", Edit.Effects));
      int br = a.Has("brightness") ? a.Int("brightness", 0, 4) : -1, sp = a.Has("speed") ? a.Int("speed", 0, 4) : -1; byte[] col = a.Has("color") ? Color(a.Str("color")) : null; bool hasRb = a.Has("rainbow"), rb = a.Bool("rainbow"); var kc = a.Map("key_colors"); bool hasOn = a.Has("lights_on"), on = a.Bool("lights_on"); a.Done();
      if (kc.Count > 0) { if (f >= 0 && f != 13) throw new ArgumentException("key_colors only works with the effect \"" + Edit.Effects[13] + "\"."); f = 13; } if (col != null && rb) throw new ArgumentException("Give a colour or rainbow, not both.");
      return Change(new[] { "led", "pic", "ledon" }, preview, "By " + Agent + ", lighting", (k, e) => {
        if (hasOn) e["ledon"][0] = (byte)(on ? 0 : 1); else if (f > 0 || br > 0 || col != null || rb) e["ledon"][0] = 0;
        var l = e["led"]; if (f >= 0) Edit.SetEffect(e, f); if (br >= 0) l[2] = (byte)br; if (sp >= 0) l[1] = (byte)(4 - sp);
        if ((col != null || hasRb) && l[0] == 13) throw new ArgumentException("The per-key effect takes its colours from key_colors."); if (col != null) { Edit.SetRainbow(l, false); LedColor.ToLed(col).CopyTo(l, 4); } if (hasRb) Edit.SetRainbow(l, rb);
        if (dir != null) { int o = Array.FindIndex(Edit.Directions(l[0]) ?? new string[0], x => x.StartsWith(dir, StringComparison.OrdinalIgnoreCase)); if (o < 0) throw new ArgumentException("Direction \"" + dir + "\" doesn't fit the effect " + Edit.Effects[l[0]] + "."); l[3] = (byte)(l[3] & 15 | o << 4); }
        foreach (var x in kc) { var c = LedColor.ToLed(Color(x.Value as string)); foreach (int i in Names.KeyGroup(x.Key)) c.CopyTo(e["pic"], 3 * i); }
        return (Edit.LightsOff(e) ? "\n\nNote: the lights are switched off (master switch)." : l[2] == 0 && l[0] != 0 ? "\n\nNote: brightness is 0, so the lights stay dark." : "") + (l[0] >= 20 && l[0] <= 22 ? "\n\nNote: this effect needs the OpenFun60 app to be running." : "");
      });
    }

    string SetOptions(Args a) {
      bool preview = a.Bool("preview"); string sys = a.Str("system"); if (sys != null && sys != "windows" && sys != "mac") throw new ArgumentException("system must be windows or mac."); int st = a.Has("rt_stability_percent") ? a.Int("rt_stability_percent", 0, 100) : -1; if (st >= 0 && st % 25 != 0) throw new ArgumentException("rt_stability_percent must be 0, 25, 50, 75 or 100.");
      int db = a.Has("debounce") ? a.Int("debounce", 0, 10) : -1, lb = a.Has("low_battery_percent") ? a.Int("low_battery_percent", 5, 50) : -1; string[] sl = { "lights_off_minutes_bluetooth", "lights_off_minutes_24ghz", "deep_sleep_minutes_bluetooth", "deep_sleep_minutes_24ghz" }; var mins = sl.Select(n => a.Has(n) ? a.Num(n, 0, 1000) : -1).ToArray();
      a.Done();
      return Change(new[] { "kbopt", "debounce", "lowbatt", "sleep" }, preview, "By " + Agent + ", options", (k, e) => { if (sys != null) e["kbopt"][0] = (byte)(sys == "mac" ? 1 : 0); if (st >= 0) e["kbopt"][3] = (byte)(st / 25); if (db >= 0) e["debounce"][0] = (byte)db; if (lb >= 0) e["lowbatt"][0] = (byte)lb; for (int i = 0; i < 4; i++) if (mins[i] >= 0) Array.Copy(BitConverter.GetBytes((ushort)Math.Round(mins[i] * 60)), 0, e["sleep"], 2 * i, 2); return ""; });
    }

    string Restore(Args a) {
      string name = a.Str("name", ""); bool preview = a.Bool("preview"); int p = a.Has("profile") ? a.Profile() : -1; a.Done(); if (name.EndsWith(".json")) name = name.Substring(0, name.Length - 5);
      string file = Store.Backups().FirstOrDefault(f => Path.GetFileNameWithoutExtension(f) == name); if (file == null) throw new ArgumentException("No backup called \"" + name + "\". Use a name from list_backups."); var b = Snap.Load(file); var items = b.D.Keys.Where(x => x != "profile" && !x.StartsWith("#")).ToList(); if (p >= 0) items = items.Intersect(ProfileItems(p)).ToList(); if (items.Count == 0) throw new ArgumentException("This backup has nothing for that profile.");
      return Use(k => { if (b.ModelId != k.Id) throw new DeviceException("This backup is from a different keyboard model (ID " + b.ModelId + ")."); if (!preview && !Model.Current.Allowed) throw new DeviceException("Changes on this untested model aren't allowed yet."); Snap all = null; if (!preview) { Known(k); all = k.ReadAll(Model.Current.Allowed, null, Store.Load()); Store.Backup(all, "Before restore"); } return Change(items, preview, "Restored by " + Agent, (kb, e) => { foreach (var x in items) if (e.Has(x)) e[x] = (byte[])b[x].Clone(); return p >= 0 && !items.Contains(Snap.Mag(p, 0)) ? "\n\nNote: this backup has no travel settings for that profile, so those were left alone." : ""; }, all); });
    }
  }
}
