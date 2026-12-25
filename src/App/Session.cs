using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace OpenFun60 {
  /// <summary>Connection, the last known-good state on disk, unsaved edits, and loss detection. Events arrive on the UI thread.</summary>
  public sealed class Session {
    public Keyboard Kb; public Snap Dev, Edit, Known; public List<string> Lost = new List<string>();
    public int Active, Percent = -1, Charging; public bool Busy; public string BusyText = "", Error, Info; public double Progress;
    public readonly bool Fake; public FakeTransport FakeKb;
    public event Action Changed = () => { }, LightsChanged = () => { }; /// <summary>A battery level read by radio.</summary>
    public event Action<int> Level = p => { }; public event Action<string, string> Notify = (a, b) => { };
    readonly Dispatcher ui = Dispatcher.CurrentDispatcher; readonly DispatcherTimer timer;
    readonly Settings cfg; bool polling;

    public Session(Settings c, bool fake) { cfg = c; Fake = fake; timer = new DispatcherTimer(DispatcherPriority.Background); timer.Tick += (s, e) => Poll(); }
    public bool Connected { get { return Kb != null && Dev != null; } }
    public List<string> Pending { get { return Connected ? Edit.Diff(Dev) : new List<string>(); } }

    public void Start() {
      Pace(); timer.Start(); TryConnect(); if (Fake) return;
      watchDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; watchDelay.Tick += (o, e) => { watchDelay.Stop(); StateChanged(); };
      watch = new FileSystemWatcher(Store.Data, "state.json"); FileSystemEventHandler h = (o, e) => ui.BeginInvoke((Action)(() => { watchDelay.Stop(); watchDelay.Start(); }));
      names = new FileSystemWatcher(Store.Data, "profiles.txt"); FileSystemEventHandler g = (o, e) => ui.BeginInvoke((Action)(() => { try { ProfileNames.Load(); } catch (IOException) { } Changed(); })); names.Changed += g; names.Created += g; names.EnableRaisingEvents = true;
      watch.Changed += h; watch.Created += h; watch.Renamed += (o, e) => h(o, e); watch.EnableRaisingEvents = true;
    }
    FileSystemWatcher watch, names; DispatcherTimer watchDelay;
    public bool DongleOnly; bool windowActive;
    public bool WindowActive { get { return windowActive; } set { if (windowActive == value) return; windowActive = value; Pace(); if (value) Poll(); } }
    /// <summary>
    /// How often to look by itself. Plugging in, profile switches and changes by an AI agent are reported to us, so in the background this is
    /// only a safety net and the battery reading. Full speed is kept for when somebody is looking.
    /// </summary>
    void Pace() {
      int s = windowActive ? 3 : Kb == null ? (DongleOnly ? 15 : 60) : Kb.Wireless ? 60 : 10;
      if (timer.Interval.TotalSeconds != s) timer.Interval = TimeSpan.FromSeconds(s);
    }
    int batteryAt;
    /// <summary>A device was plugged in or out. The cable always wins over the dongle.</summary>
    public async void DevicesChanged() {
      if (Busy) return; if (Kb == null) { TryConnect(); return; }
      if (!Fake && Kb.Wireless && Pending.Count == 0 && await Task.Run(() => HidTransport.CablePresent()) && !Busy && Kb != null && Kb.Wireless) Reconnect();
    }
    /// <summary>The keyboard reported a change made on the keyboard itself (0F only means it is saving).</summary>
    void KeyboardEvent(byte[] b) { if (b.Length > 1 && b[1] != 0x0F) ui.BeginInvoke((Action)(() => { changed = true; Poll(); })); }
    bool changed, lowShown;

    /// <summary>All keyboard access goes through here, off the UI thread and one at a time.</summary>
    public async Task<bool> Run(string text, Action<Action<string, double>> work) {
      if (Busy) return false;
      Busy = true; BusyText = text; Progress = 0; Error = null; Changed();
      bool ok = false;
      try { await Task.Run(() => work((t, p) => ui.BeginInvoke((Action)(() => { BusyText = t; Progress = p; Changed(); })))); ok = true; }
      catch (Exception ex) { Error = ex.Message; }
      Busy = false; Changed(); return ok;
    }

    async void TryConnect() {
      if (Kb != null || Busy) return;
      Keyboard kb = null;
      try {
        if (Fake) { FakeKb = FakeKb ?? new FakeTransport(); kb = new Keyboard(FakeKb); }
        else { kb = await Task.Run(() => { var t = HidTransport.Open(); return t == null ? null : new Keyboard(t); }); DongleOnly = HidTransport.DongleOnly; }
      } catch (Exception ex) { Error = ex.Message; }
      if (kb == null) { Pace(); Changed(); return; }
      if (Kb != null) { kb.Dispose(); return; }
      Kb = kb; Pace(); kb.Event += KeyboardEvent; Dev = Edit = null; Lost.Clear();
      if (!kb.Supported) { Error = "OpenFun60 doesn't know this keyboard (ID " + kb.Id + "), so editing is off. See the project page for the supported models."; Changed(); return; }
      Known = Store.Load(); if (Known != null && Known.ModelId != kb.Id) Known = null; Labels.Load();
      bool full = Model.Current.Allowed && (Known == null || !Enumerable.Range(0, 4).All(p => Known.Has(Snap.Mag(p, 0))));
      Snap s = null; var before = LiveEffect.Base();
      bool ok = await Run(full ? "First connection: reading everything and making a backup" : "Reading the keyboard", pr => { if (before != null && Model.Current.Allowed) { kb.Apply(before, new[] { "led", "ledon" }, null); LiveEffect.DropBase(); } s = !full && kb.Wireless ? kb.ReadQuick(Known, pr) : kb.ReadAll(full, pr, Known); });
      if (!ok) { Drop(); return; }
      if (Known != null) foreach (var k in Known.D.Keys) if (!s.Has(k)) s[k] = (byte[])Known[k].Clone();
      Active = s["profile"][0]; Dev = s; Edit = s.Clone();
      if (Known == null) { Save("First connection"); }
      else {
        // Lighting and similar options are often changed on the keyboard itself; losing these is what hurts.
        Lost = Known.Diff(Dev).Where(k => k.StartsWith("keys_") || k.StartsWith("fn_") || k.StartsWith("macro_") || k.StartsWith("mag_") || k.StartsWith("dks_")).ToList();
        if (Lost.Count > 0) {
          Store.Backup(Dev, "As found on the keyboard");
          if (cfg.AutoRestore) { await RestoreLost(); Notify("Settings restored", "The keyboard had lost or changed some settings, so OpenFun60 put them back."); }
          else Notify("Keyboard settings changed", "Something differs from the last saved state. Open OpenFun60 to restore it.");
        } else Dev.Save(Store.StatePath);
      }
      SortOutLight(); Changed(); await KeepLight();
    }
    void Drop() { if (Kb != null) { try { Kb.Dispose(); } catch (Exception) { } } Kb = null; Dev = Edit = null; Percent = -1; DongleOnly = !Fake && HidTransport.DonglePresent(); Pace(); Changed(); }
    public void Reconnect() { Drop(); Error = null; TryConnect(); }

    void Save(string label) { Dev["profile"] = new[] { (byte)Active }; Known = Dev.Clone(); Store.Save(Dev, label); }

    /// <summary>The MCP server saved a change: take it over, keeping edits that aren't saved yet.</summary>
    async void StateChanged() {
      if (Busy || polling) { watchDelay.Start(); return; }
      if (!Connected || Known == null) return;
      var kb = Kb; var n = await Task.Run(() => Store.Load()); if (n == null || Busy || Kb != kb || Dev == null) return;
      var keys = n.Diff(Known); int act = n.Has("profile") && Known.Has("profile") && n["profile"][0] != Known["profile"][0] ? n["profile"][0] & 3 : Active; if (keys.Count == 0 && act == Active) return;
      foreach (var k in keys) {
        if (!Dev.Has(k)) continue; byte[] old = Dev[k], mine = Edit[k], now = n[k], merged = (byte[])now.Clone();
        for (int i = 0; i < merged.Length; i++) if (mine[i] != old[i]) merged[i] = mine[i];
        Dev[k] = (byte[])now.Clone(); Edit[k] = merged; Lost.Remove(k);
      }
      if (keys.Contains("led") || keys.Contains("ledon")) LightsChanged();
      Known = n; if (cfg.LockProfile < 0) Active = act; Edit = Edit.Clone(); Info = "Updated: an AI agent changed the keyboard's settings."; Changed(); await KeepLight();
    }

    async void Poll() {
      if (Kb == null) { TryConnect(); return; }
      if (Busy || polling || Dev == null) return;
      polling = true; var kb = Kb; int act = -1; int[] bat = null;
      try {
        // Wirelessly, asking the keyboard itself costs battery and keeps it awake, so that only happens when something changed or the window is in use.
        int now = Environment.TickCount; bool b = Percent < 0 || now - batteryAt >= 45000, ask = !kb.Wireless || changed || WindowActive; changed = false; act = Active;
        await Task.Run(() => { if (b) bat = kb.Battery(); if (ask) act = kb.ActiveProfile(); });
        if (kb.Wireless && bat != null && bat[0] == 0) { if (!await Task.Run(() => kb.StillThere())) throw new DeviceException("gone"); bat = null; }
      }
      catch (Exception) { polling = false; if (!Busy && Kb == kb) Drop(); return; }
      polling = false;
      if (bat != null) {
        batteryAt = Environment.TickCount; Percent = bat[0]; Charging = bat[1]; bool low = Percent > 0 && Charging == 0 && Dev["lowbatt"][0] > 0 && Percent <= Dev["lowbatt"][0];
        if (kb.Wireless && Percent > 0 && Kb == kb) Level(Percent); if (low && !lowShown) Notify("Keyboard battery is at " + Percent + "%", "Connect the USB-C cable to charge it."); lowShown = low;
      }
      if (!Busy && Kb == kb && act != Active) {
        if (cfg.LockProfile >= 0 && act != cfg.LockProfile) {
          int back = cfg.LockProfile;
          if (await Run("Returning to " + ProfileNames.Say(back), pr => kb.SwitchProfile(back))) { Notify("Switched back to " + ProfileNames.Say(back), ProfileNames.Say(act) + " was selected on the keyboard, but " + ProfileNames.Say(back) + " is locked."); Active = back; }
        } else {
          bool mcp = File.Exists(Store.StatePath) && DateTime.Now - File.GetLastWriteTime(Store.StatePath) < TimeSpan.FromSeconds(10);
          if (!mcp) Notify(ProfileNames.Say(act) + " is now active", "It was switched on the keyboard" + (Shortcuts.Of(Dev, act).Count > 0 ? " (" + Shortcuts.Say(Shortcuts.Of(Dev, act)) + ")" : "") + ". Your other profiles are still there. You can change the shortcuts in the profile list.");
          await LoadActive(Active);
        }
      }
      if (bat != null || act != Active) Changed();
     
    }
    /// <summary>Set by the effect runner: it has the light at the moment, or is about to take it.</summary>
    public Func<bool> LightTaken = () => false;
    /// <summary>Gives the keyboard the light of the active profile. The keyboard itself has only one light for all of them.</summary>
    public async Task KeepLight() {
      if (!Connected || Busy || !Model.Current.Allowed || ProfileLights.Items.Any(Pending.Contains)) return; bool taken = LightTaken(); var miss = ProfileLights.Missing(Active, Dev); var keys = miss.D.Keys.Where(k => !taken || k == "sleep").ToList(); if (keys.Count == 0) return;
      var kb = Kb; if (!await Run("Setting light and sleep timers of " + ProfileNames.Say(Active), pr => kb.Apply(miss, keys, pr)) || Kb != kb) return;
      foreach (var k in keys) { Dev[k] = (byte[])miss[k].Clone(); Edit[k] = (byte[])miss[k].Clone(); if (Known != null) Known[k] = (byte[])miss[k].Clone(); } if (Known != null) Known.Save(Store.StatePath); Changed();
    }
    /// <summary>At the start: which profile does the light belong to that is on now?</summary>
    void SortOutLight() {
      if (!Model.Current.Allowed || !Dev.Has("led") || !Dev.Has("ledon")) return; if (!ProfileLights.Known) { ProfileLights.SetAll(Dev); return; } ProfileLights.FillSleep(Dev);
      // Something no profile has was chosen on the keyboard itself (Fn combinations) while the app wasn't there.
      var all = ProfileLights.Load(); var now = ProfileLights.Of(Dev); if (all[Active] == null || !all.Any(l => ProfileLights.Alike(l, now))) ProfileLights.Found(Active, Dev);
    }

    public event Action EffectsMoved = () => { };
    /// <summary>Puts a profile from this PC on the keyboard and selects it. The one that was in its place goes to the PC.</summary>
    /// <summary>The profiles on the keyboard in the order of the user's list.</summary>
    public int[] Order { get { return Places.Load(); } }
    /// <summary>Gives a profile (slot 0-3, or a name on the PC) its Fn shortcut; key -1 = none. Nothing else is written.</summary>
    public async Task<bool> SetShortcut(int slot, string name, int key) {
      if (!Connected || Busy) return false; var kb = Kb; var all = Dev.Clone(); List<Shortcuts.Change> c = null; if (!await Run("Changing the shortcut", pr => c = Shortcuts.Set(kb, all, slot, name, key))) { Changed(); return false; } TakeFnKeys(all); Changed(); return true;
    }
    /// <summary>Takes over Fn keys that were just written, without touching edits that aren't saved yet.</summary>
    void TakeFnKeys(Snap all) { foreach (var m in new[] { "fn_s0_0", "fn_s0_1", "fn_s1_0", "fn_s1_1" }) for (int i = 0; i < Keyboard.KeyCount; i++) { uint v = all.GetKey(m, i); if (v == Dev.GetKey(m, i)) continue; if (Edit.GetKey(m, i) == Dev.GetKey(m, i)) Edit.SetKey(m, i, v); Dev.SetKey(m, i, v); if (Known != null && Known.Has(m)) Known.SetKey(m, i, v); } if (Known != null) Known.Save(Store.StatePath); }
    public async Task<bool> LoadShelf(string name, int place = -1, bool select = true) {
      if (!Connected || Busy) return false; if (Pending.Count > 0) { Error = "Save or discard your changes first, then switch the profile."; Changed(); return false; }
      if (place < 0) place = Shelf.Slot(); var kb = Kb; var all = Dev.Clone(); if (!await Run("Loading " + name, pr => Shelf.Swap(kb, all, name, place, pr, select))) { Changed(); return false; }
      Dev = all; Edit = all.Clone(); if (select) Active = place; if (select && cfg.LockProfile >= 0) { cfg.LockProfile = place; cfg.Save(); } Lost.Clear(); Save("Automatic, before and after a profile swap"); EffectsMoved(); Changed(); await KeepLight(); return true;
    }
    public async Task<bool> NewProfile(string name, Shelf.Start from) { if (!Connected || Busy) return false; if (Pending.Count > 0) { Error = "Save or discard your changes first, then make a new profile."; Changed(); return false; } name = Shelf.Create(name, Dev, Active, from); return await LoadShelf(name); }

    async Task LoadActive(int from) {
      var s = new Snap(); int a = Active; var kb = Kb; bool free = !LightTaken() && LiveEffect.Base() == null && !ProfileLights.Items.Any(Pending.Contains); Snap light = null;
      if (!await Run("Reading profile", pr => { kb.ReadActiveMag(s); a = kb.ActiveProfile(); if (free) light = kb.Read(new[] { "led", "ledon" }, Dev); })) return;
      // Changed on the keyboard itself with an Fn combination: that belongs to the profile that was active until now.
      if (light != null && Model.Current.Allowed && ProfileLights.Items.Any(k => light.Has(k) && !Snap.Same(k, light[k], Dev[k]))) { foreach (var k in light.D) { Dev[k.Key] = k.Value; Edit[k.Key] = (byte[])k.Value.Clone(); } ProfileLights.Found(from, Dev); }
      Active = a; Dev["profile"] = new[] { (byte)a };
      foreach (var k in s.D.Keys.ToList()) { bool clean = Snap.Same(k, Edit[k], Dev[k]); Dev[k] = s[k]; if (clean) Edit[k] = (byte[])s[k].Clone(); }
      Changed(); await KeepLight();
    }
    public async Task SelectProfile(int p) { var kb = Kb; if (p == Active || !Connected) return; if (await Run("Switching to " + ProfileNames.Say(p), pr => kb.SwitchProfile(p))) { int from = Active; Active = p; if (cfg.LockProfile >= 0) { cfg.LockProfile = p; cfg.Save(); } await LoadActive(from); } }

    public async Task<bool> Apply(string label = "Automatic") {
      var keys = Pending; if (keys.Count == 0 || !Connected) return true;
      var kb = Kb; var want = Edit.Clone();
      bool ok = await Run("Saving", pr => kb.Apply(want, keys, pr));
      if (ok && (keys.Contains("led") || keys.Contains("ledon"))) LightsChanged();
      if (ok) { foreach (var k in keys) Dev[k] = (byte[])want[k].Clone(); if (ProfileLights.Items.Any(keys.Contains)) ProfileLights.Set(Active, Dev); Edit = Dev.Clone(); Lost.Clear(); Save(label); Info = "Saved to the keyboard and checked."; }
      else {
        // Find out what really is on the keyboard instead of assuming.
        string why = Error; Snap now = null;
        if (await Run("Checking what was saved", pr => { now = kb.ReadAll(false, pr, Dev); LiveEffect.Hide(now); })) { foreach (var k in now.D.Keys) Dev[k] = now[k]; Error = why + " Your changes are still here, so you can try again."; }
        else Error = why;
      }
      Changed(); return ok;
    }
    /// <summary>Changes only the light, at once. Other changes that aren't saved yet stay as they are. No backup file, so trying effects doesn't push out older backups.</summary>
    public async Task<bool> SetLights(byte[] led, byte[] pic = null) {
      if (!Connected || Busy) return false; var kb = Kb; var want = new Snap(); want["led"] = (byte[])led.Clone(); want["ledon"] = (byte[])Dev["ledon"].Clone(); want["ledon"][0] = 0; var keys = new List<string> { "led", "ledon" }; if (pic != null && !Snap.Same("pic", pic, Dev["pic"])) { want["pic"] = (byte[])pic.Clone(); keys.Add("pic"); Store.Backup(Dev, "Before a new picture"); }
      if (!await Run("Changing the light", pr => kb.Apply(want, keys, pr))) { Changed(); return false; }
      foreach (var k in keys) { Dev[k] = (byte[])want[k].Clone(); Edit[k] = (byte[])want[k].Clone(); if (Known != null) Known[k] = (byte[])want[k].Clone(); } if (Known != null) Known.Save(Store.StatePath); ProfileLights.Set(Active, Dev); LightsChanged(); Changed(); return true;
    }
    public void Discard() { if (Connected) { Edit = Dev.Clone(); Changed(); } }
    public async Task RestoreLost() { if (Known == null || !Connected) return; foreach (var k in Lost) Edit[k] = (byte[])Known[k].Clone(); await Apply("Restored after loss"); }
    public void KeepAsIs() { Lost.Clear(); Save("Kept as found"); Changed(); }

    /// <summary>Full restore: reads the real state of all four profiles first, then writes every difference.</summary>
    public async Task<bool> Restore(Snap b) {
      if (!Connected) return false;
      if (b.ModelId != Kb.Id) { Error = "This backup is from a different keyboard model."; Changed(); return false; }
      var kb = Kb; Snap now = null; Discard();
      if (!await Run("Reading the keyboard first", pr => { now = kb.ReadAll(Model.Current.Allowed, pr, Dev); LiveEffect.Hide(now); })) return false;
      Dev = now; Save("Before restore"); Edit = Dev.Clone();
      foreach (var e in b.D) if (e.Key != "profile" && Edit.Has(e.Key)) Edit[e.Key] = (byte[])e.Value.Clone();
      bool none = Pending.Count == 0, ok = await Apply("Restored"); if (ok && none) { Info = "The keyboard already matches this backup."; Changed(); } return ok;
    }
    public async Task<bool> BackupNow() { if (!Connected || Pending.Count > 0) return false; var kb = Kb; Snap now = null; if (!await Run("Making a full backup", pr => { now = kb.ReadAll(Model.Current.Allowed, pr, Dev); LiveEffect.Hide(now); })) return false; Dev = now; Edit = now.Clone(); Active = now["profile"][0]; Save("Manual backup"); Info = "Backup saved."; Changed(); return true; }
  }

  public sealed class Settings {
    public bool AutoRestore, CloseToTray = true, ShowPresses = true, BatteryLog; public int LockProfile = -1;
    static string F { get { return Store.SettingsPath; } }
    public static Settings Load() {
      var s = new Settings(); if (!File.Exists(F)) return s;
      foreach (var l in File.ReadAllLines(F)) { var p = l.Split('='); if (p.Length != 2) continue; int v; int.TryParse(p[1], out v); switch (p[0]) { case "autorestore": s.AutoRestore = v == 1; break; case "showpresses": s.ShowPresses = v == 1; break; case "batterylog": s.BatteryLog = v == 1; break; case "closetotray": s.CloseToTray = v == 1; break; case "lockprofile": s.LockProfile = v < 0 || v > 3 ? -1 : v; break; } }
      return s;
    }
    public void Save() { File.WriteAllLines(F, new[] { "autorestore=" + (AutoRestore ? 1 : 0), "closetotray=" + (CloseToTray ? 1 : 0), "showpresses=" + (ShowPresses ? 1 : 0), "lockprofile=" + LockProfile, "batterylog=" + (BatteryLog ? 1 : 0) }); }
  }
}
