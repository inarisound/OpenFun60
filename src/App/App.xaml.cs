using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace OpenFun60 {
  public partial class App : Application {
    Session s; Settings cfg; MainWindow win; Forms.NotifyIcon tray; LiveLight live; EffectRunner fx; BatteryWatch battery; AppWatch apps; Mutex one; HwndSource hidden; EventWaitHandle show;

    protected override void OnStartup(StartupEventArgs e) {
      base.OnStartup(e);
      bool fake = e.Args.Contains("--fake"), hide = e.Args.Contains("--tray"); int shot = Array.IndexOf(e.Args, "--shots");
      if (shot >= 0) fake = true; string part = shot >= 0 && shot + 2 < e.Args.Length ? e.Args[shot + 2] : null, demo = fake ? "-demo" + part : ""; // the parts of the check can run side by side, from two folders
      bool first; one = new Mutex(true, "OpenFun60" + demo, out first); bool created;
      show = new EventWaitHandle(false, EventResetMode.AutoReset, "OpenFun60-show" + demo, out created);
      var quit = new EventWaitHandle(false, EventResetMode.AutoReset, "OpenFun60-quit" + demo, out created);
      if (!first && OlderRunning()) {
        // Closing the window only hides the app in the tray, so after an update the old version may still be there. The new one takes its place.
        quit.Set(); try { first = one.WaitOne(8000); } catch (AbandonedMutexException) { first = true; }
        if (!first) MessageBox.Show("An older OpenFun60 is still running in the tray and didn't close. Right-click its icon next to the clock, choose Exit, then start OpenFun60 again.", "OpenFun60", MessageBoxButton.OK, MessageBoxImage.Information);
      }
      if (!first) { show.Set(); Shutdown(); return; }
      quit.Reset(); ThreadPool.RegisterWaitForSingleObject(quit, (o, t) => Dispatcher.BeginInvoke((Action)Quit), null, -1, false);
      DispatcherUnhandledException += (o, x) => { x.Handled = true; if (s != null) { s.Error = "Something went wrong in the app: " + x.Exception.Message; if (win != null) win.Refresh(); } };
      Store.Init(fake); Labels.Load(); ProfileNames.Load(); cfg = Settings.Load(); s = new Session(cfg, fake); int mi = Array.IndexOf(e.Args, "--model"), id; if (fake && mi >= 0 && mi + 1 < e.Args.Length && int.TryParse(e.Args[mi + 1], out id)) s.FakeKb = new FakeTransport(id);
      live = new LiveLight(b => { var k = s.Kb; if (k == null || s.Busy) return; try { if (b.Length == 3) k.ScreenColor(LedColor.ToLed(b[0]), LedColor.ToLed(b[1]), LedColor.ToLed(b[2])); else k.Levels(b); } catch (DeviceException) { } });
      s.Changed += () => { var d = s.Dev; int fx = s.Connected && !s.Busy && d.Has("led") ? d["led"][0] : s.Busy ? -1 : 0; if (fx >= 0) { int was = live.Mode; live.Set(fx == 21 ? 1 : fx == 20 || fx == 22 ? 2 : 0); if (was != live.Mode) Background(win == null || !win.IsActive); } if (tray != null) tray.Text = !s.Connected ? "OpenFun60: keyboard not connected" : "OpenFun60: " + ProfileNames.Say(s.Active) + (s.Percent >= 0 ? ", battery " + s.Percent + "%" + (s.Charging == 1 ? " (charging)" : "") : ""); };
      fx = new EffectRunner(s); battery = new BatteryWatch(s, cfg, fx); fx.Changed += () => Background(win == null || !win.IsActive);
      if (shot >= 0) { Shots.Run(s, cfg, e.Args[shot + 1], part); return; }

      tray = new Forms.NotifyIcon { Text = "OpenFun60", Visible = true, Icon = new System.Drawing.Icon(GetResourceStream(new Uri("pack://application:,,,/app.ico")).Stream, 16, 16) };
      tray.MouseClick += (o, m) => { if (m.Button == Forms.MouseButtons.Left) Open(); };
      var menu = new Forms.ContextMenu(); menu.MenuItems.Add("Open", (o, a) => Open()); var batt = menu.MenuItems.Add("Battery"); batt.Enabled = false; menu.MenuItems.Add("-");
      for (int i = 0; i < 4; i++) { int p = i; menu.MenuItems.Add(ProfileNames.Say(i), async (o, a) => await s.SelectProfile(s.Order[p])); }
      menu.Popup += (o, a) => { batt.Text = !s.Connected ? "Keyboard not connected" : s.Kb.BatteryUnknown ? "Battery: only shows over the dongle" : s.Percent < 0 ? "Battery: checking" : "Battery: " + s.Percent + "%" + (s.Charging == 1 ? ", charging" : s.Charging == 2 ? ", full" : ""); for (int i = 0; i < 4; i++) { int at = s.Connected ? s.Order[i] : i; menu.MenuItems[3 + i].Text = ProfileNames.Say(at).Replace("&", "&&"); menu.MenuItems[3 + i].Checked = s.Connected && s.Active == at; menu.MenuItems[3 + i].Enabled = s.Connected && !s.Busy; } };
      var other = menu.MenuItems.Add("Profiles on this PC"); menu.Popup += (o, a) => { other.MenuItems.Clear(); foreach (var x in Shelf.Names()) { string n = x; other.MenuItems.Add(n.Replace("&", "&&"), async (q, z) => await s.LoadShelf(n)); } other.Visible = other.MenuItems.Count > 0; other.Enabled = s.Connected && !s.Busy; }; menu.MenuItems.Add("-"); menu.MenuItems.Add("Exit", (o, a) => Quit()); tray.ContextMenu = menu;
      tray.BalloonTipClicked += (o, a) => Open();
      s.Notify += (t, m) => tray.ShowBalloonTip(6000, t, m, Forms.ToolTipIcon.Info);

      // Hidden top-level window: receives "devices changed" from Windows, so nothing has to be polled while unplugged.
      hidden = new HwndSource(new HwndSourceParameters("OpenFun60-devices") { Width = 0, Height = 0, WindowStyle = 0 });
      var later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) }; later.Tick += (o, a) => { later.Stop(); s.DevicesChanged(); };
      hidden.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) => { if (msg == 0x219) { later.Stop(); later.Start(); } else if (msg == 0x312) LoadByShortcut(w.ToInt32()); return IntPtr.Zero; }); s.Changed += Hotkeys;
      ThreadPool.RegisterWaitForSingleObject(show, (o, t) => Dispatcher.BeginInvoke((Action)Open), null, -1, false);
      s.Changed += () => { if (win == null && !s.Busy && s.Connected && !trimmed) Trim(); };
      apps = new AppWatch(s, true); Background(true); s.Start(); if (!hide) Open();
    }
    // Shortcuts of profiles on the PC: the keyboard sends a combination nothing else uses, and the profile is loaded.
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr w, int id, uint mods, uint vk); [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr w, int id);
    readonly System.Collections.Generic.List<string> hot = new System.Collections.Generic.List<string>(); string hotFor = "";
    void Hotkeys() {
      if (hidden == null || !s.Connected || s.Busy) return; var all = Shelf.Names().SelectMany(n => Shortcuts.Of(s.Dev, n).Select(k => new { n, k })).ToList(); string now = string.Join("|", all.Select(x => x.n + "=" + x.k)); if (now == hotFor) return; for (int i = 0; i < hot.Count; i++) UnregisterHotKey(hidden.Handle, 100 + i); hot.Clear(); hotFor = now;
      foreach (var x in all) { uint m, v; Shortcuts.Hotkey(x.k, out m, out v); hot.Add(x.n); if (!RegisterHotKey(hidden.Handle, 100 + hot.Count - 1, m | 0x4000, v)) tray.ShowBalloonTip(6000, "Shortcut not available", Shortcuts.Text(x.k) + " for \"" + x.n + "\" doesn't work, because another program uses the same signal. Choose another key.", Forms.ToolTipIcon.Warning); }
    }
    async void LoadByShortcut(int id) { if (id < 100 || id - 100 >= hot.Count) return; string n = hot[id - 100]; if (s.Pending.Count > 0) { tray.ShowBalloonTip(6000, "Profile not switched", "You have changes that aren't saved yet. Save or discard them, then try again.", Forms.ToolTipIcon.Info); return; } if (await s.LoadShelf(n)) tray.ShowBalloonTip(3000, n + " is active", "It was loaded from this PC.", Forms.ToolTipIcon.Info); }
    /// <summary>Is the running copy from before this program file was last updated?</summary>
    static bool OlderRunning() {
      var me = System.Diagnostics.Process.GetCurrentProcess(); var updated = System.IO.File.GetLastWriteTime(System.Reflection.Assembly.GetExecutingAssembly().Location);
      foreach (var p in System.Diagnostics.Process.GetProcessesByName(me.ProcessName)) using (p) try { if (p.Id != me.Id && p.SessionId == me.SessionId && p.StartTime < updated) return true; } catch (Exception) { }
      return false;
    }
    void Open() {
      if (win == null) {
        win = new MainWindow(s, cfg, live, fx, battery, apps);
        win.Closing += (o, e) => { if (!win.CanClose()) { e.Cancel = true; } };
        win.Activated += (o, e) => Background(false); win.Deactivated += (o, e) => Background(true); win.Closed += (o, e) => { win = null; Background(true); if (!cfg.CloseToTray) Quit(); else Trim(); };
      }
      win.Show(); if (win.WindowState == WindowState.Minimized) win.WindowState = WindowState.Normal; win.Activate();
    }
    /// <summary>The window is fully destroyed when closed to the tray, and the memory handed back.</summary>
    bool trimmed;
    /// <summary>Asks Windows to run us at the lowest power (efficiency cores, low clock) unless the window is in use or lights follow music or screen.</summary>
    void Background(bool on) {
      on = on && live.Mode == 0 && !fx.Active; try { var st = new Throttle { Version = 1, Control = 1, State = on ? 1u : 0u }; SetProcessInformation(new IntPtr(-1), 4, ref st, 12); SetPriorityClass(new IntPtr(-1), on ? 0x4000u : 0x20u); } catch (EntryPointNotFoundException) { }
    }
    [StructLayout(LayoutKind.Sequential)] struct Throttle { public uint Version, Control, State; }
    [DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr p, int kind, ref Throttle t, int size);
    [DllImport("kernel32.dll")] static extern bool SetPriorityClass(IntPtr p, uint c);
    void Trim() { trimmed = true; var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; t.Tick += (o, e) => { t.Stop(); if (win != null) return; GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); EmptyWorkingSet(System.Diagnostics.Process.GetCurrentProcess().Handle); }; t.Start(); }
    [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr p);
    void Quit() { if (tray == null) { Shutdown(); return; } if (win != null) { cfg.CloseToTray = true; if (!win.CanClose()) return; } apps.Close(); battery.Close(); fx.Dispose(); live.Dispose(); tray.Visible = false; tray.Dispose(); if (s.Kb != null) s.Kb.Dispose(); Shutdown(); }
  }
}
