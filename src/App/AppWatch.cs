using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.Win32.SafeHandles;

namespace OpenFun60 {
  /// <summary>
  /// Switches to the profile of a game or program when it opens, and back when it closes. Windows tells us when another window comes to the
  /// front and when a program ends, so nothing is polled. Only the option for fullscreen programs looks at the front window every two seconds,
  /// because Windows doesn't report that. Without a list, nothing is watched at all.
  /// The user always wins: whoever switches by hand while a game is open stays on that profile, also when the game closes.
  /// </summary>
  public sealed class AppWatch {
    readonly Session s; readonly Dispatcher ui = Dispatcher.CurrentDispatcher; readonly bool listen; readonly DispatcherTimer retry, look; FileSystemWatcher watch;
    List<AppRules.Rule> all = new List<AppRules.Rule>(); public event Action Changed = () => { };
    public List<AppRules.Rule> Rules { get { return all.Where(r => r.Exe != AppRules.Fullscreen && r.Exe != AppRules.After).ToList(); } }
    /// <summary>The profile for everything that fills the screen, or null.</summary>
    public string FullProfile { get { var r = all.FirstOrDefault(x => x.Exe == AppRules.Fullscreen); return r == null || r.Ignored ? null : r.Profile; } }
    /// <summary>The profile to go to when a program closes, or null for the one from before.</summary>
    public string AfterProfile { get { var r = all.FirstOrDefault(x => x.Exe == AppRules.After); return r == null || r.Ignored ? null : r.Profile; } }
    string Home { get { string h = AfterProfile; return h != null && AppRules.Exists(h) ? h : back; } }
    /// <summary>Games are sometimes restarted at once, after an update for example. Until this time is over nothing is switched back.</summary>
    public int ReturnAfter = 3000;

    sealed class Open { public string Exe; public uint Pid; public Program Handle; public RegisteredWaitHandle Wait; }
    internal sealed class Front { public string Exe; public uint Pid; public IntPtr Window; }
    readonly List<Open> open = new List<Open>(); Front full, maybe; // programs of the list, the newest last; the one that fills the screen; one that was seen once
    string mine, back, target, last; bool returning, working, byHand; // the profile we switched to, the one before, where we want to go now, and what the open programs asked for last

    public AppWatch(Session s, bool listen) {
      this.s = s; this.listen = listen; look = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) }; look.Tick += (o, e) => Look(); InFront = NowInFront; StillFull = Fills;
      retry = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) }; retry.Tick += (o, e) => { Ended(); if (target == null) { Pace(); return; } if (!Used()) return; if (s.Kb == null) s.DevicesChanged(); else Step(); };
      s.Changed += () => { if (mine == null && target == null || working || s.Busy || !s.Connected) return; if (target != null) ui.BeginInvoke((Action)Step); else if (!AppRules.Same(Current, mine)) { byHand = true; Forget(); } }; Remember(); AppRules.NameChanged += Renamed;
      if (listen) { watch = new FileSystemWatcher(Store.Data, AppRules.FileName); FileSystemEventHandler h = (o, e) => ui.BeginInvoke((Action)Reload); watch.Changed += h; watch.Created += h; watch.Deleted += h; watch.EnableRaisingEvents = true; }
      Reload(); if (Want == null && mine != null) Go(Home, true);
    }
    void Renamed(string old, string name) { if (AppRules.Same(mine, old)) mine = name; if (AppRules.Same(back, old)) back = name; if (AppRules.Same(target, old)) target = name; if (AppRules.Same(last, old)) last = name; if (mine != null) Note(); }
    public void Close() { AppRules.NameChanged -= Renamed; if (watch != null) watch.Dispose(); Hook(false); foreach (var o in open) Release(o); open.Clear(); retry.Stop(); look.Stop(); }

    /// <summary>The list was changed, here or by an AI agent.</summary>
    public void Reload() {
      try { all = AppRules.Load(); } catch (IOException) { return; }
      foreach (var o in open.Where(x => ProfileOf(x.Exe) == null).ToList()) { open.Remove(o); Release(o); } if (full != null && (FullProfile == null || RuleOf(full.Exe) != null)) full = null;
      int had = open.Count; if (listen) { bool any = Rules.Any(r => !r.Ignored); Hook(any); if (any) foreach (var p in Windows()) Add(p.Item1, p.Item2); look.IsEnabled = FullProfile != null; }
      Decide(open.Count > had); Pace(); Changed();
    }
    AppRules.Rule RuleOf(string exe) { return Rules.FirstOrDefault(r => AppRules.Same(r.Exe, exe)); }
    string ProfileOf(string exe) { var r = RuleOf(exe); return r == null || r.Ignored ? null : r.Profile; }
    public bool IsOpen(string exe) { return open.Any(o => AppRules.Same(o.Exe, exe)); }

    // ---------------------------------------------------------------- what to do
    string Current { get { return AppRules.NameOf(s.Active); } }
    /// <summary>The profile the open programs ask for. One from the list always comes before the fullscreen option.</summary>
    string Want { get { return open.Count > 0 ? ProfileOf(open.Last().Exe) : full != null ? FullProfile : null; } }
    bool Add(uint pid, string exe) { if (ProfileOf(exe) == null || open.Any(o => o.Pid == pid)) return false; var x = new Open { Exe = exe, Pid = pid }; open.Add(x); if (listen) Follow(x); return true; }
    internal void Opened(uint pid, string exe) { if (Add(pid, exe)) { Decide(true); Changed(); } }
    internal void Closed(uint pid) { var x = open.FirstOrDefault(o => o.Pid == pid); if (x == null) return; open.Remove(x); Release(x); Pace(); Changed(); Later(); }
    async void Later() { if (ReturnAfter > 0) await Task.Delay(ReturnAfter); Decide(false); }
    /// <summary>Acts only when the open programs ask for something else than before. After a switch by hand, only a newly opened one does.</summary>
    void Decide(bool opened) {
      string w = Want; if (w == last || w != null && AppRules.Same(w, last)) return; last = w; if (w != null && (opened || !byHand)) { byHand = false; Go(w, false); return; }
      if (w == null) { byHand = false; if (mine != null || working) Go(Home, true); else target = null; } Pace();
    }
    void Go(string profile, bool home) { target = profile; returning = home; Step(); }
    void Forget() { mine = back = null; Note(); }

    /// <summary>What fills the screen, and whether something still does. Tests put their own answers here.</summary>
    internal Func<bool> Used = () => EffectRunner.UsedWithin(4000); internal Func<Front> InFront; internal Func<Front, bool> StillFull;
    internal void Look() {
      if (FullProfile == null) return; if (full != null) { if (StillFull(full)) return; full = null; Later(); }
      // Seen twice in a row, so that a screenshot tool or a loading screen doesn't count.
      var f = InFront(); if (f == null || RuleOf(f.Exe) != null) { maybe = null; return; } if (maybe == null || maybe.Pid != f.Pid) { maybe = f; return; } maybe = null; full = f; Decide(true);
    }

    async void Step() {
      if (working) return; Pace(); if (target == null || !s.Connected || s.Busy || !Model.Current.Allowed || s.Pending.Count > 0) return; working = true;
      try {
        string t = target; bool home = returning, there = AppRules.Same(Current, t);
        // Switched by hand in the meantime: that stays.
        if (home && (mine == null || !AppRules.Same(Current, mine))) { Forget(); target = null; return; }
        if (!there) {
          int slot = AppRules.SlotOf(t); string pc = slot < 0 ? Shelf.Find(t) : null; if (slot < 0 && pc == null) { if (home) Forget(); target = null; s.Info = "The profile \"" + t + "\" doesn't exist any more, so nothing was switched."; return; }
          // A keyboard that is asleep can't be switched. It is tried again once the PC is being used.
          var kb = s.Kb; if (kb.Wireless && !await Task.Run(() => { try { return kb.StillThere(); } catch (Exception) { return false; } })) return; if (!s.Connected || s.Busy || s.Kb != kb || target != t) return;
          string from = Current; if (slot >= 0) await s.SelectProfile(slot); else { var order = s.Order; await s.LoadShelf(pc, order[3] == s.Active ? order[2] : order[3]); }
          if (!s.Connected || !AppRules.Same(Current, t)) { s.Error = null; return; } if (!home && mine == null) back = from;
          s.Info = home ? "Back to " + t + "." : "Switched to " + t + ", because " + (open.Count > 0 ? AppRules.Short(open.Last().Exe) + " is open." : (full == null ? "a program" : AppRules.Short(full.Exe)) + " fills the screen.");
        }
        if (home) mine = back = null; else { if (mine == null && there) back = t; mine = t; } Note(); if (target == t && returning == home) target = null;
        else if (returning && target == null) target = Home; // closed while the switch was still being made
      } finally { working = false; Pace(); Changed(); if (target != null && s.Connected && !s.Busy && !retry.IsEnabled) retry.Start(); }
    }
    /// <summary>The timer only runs while a switch is still waiting, or for a program that Windows doesn't let us wait for.</summary>
    void Pace() { bool need = target != null || open.Any(o => o.Handle != null && o.Wait == null); if (need != retry.IsEnabled) { if (need) retry.Start(); else retry.Stop(); } }

    // If the PC is switched off during a game, the way back is still known the next time.
    static string NoteFile { get { return Path.Combine(Store.Data, "app-now.txt"); } }
    void Note() { try { if (mine == null) File.Delete(NoteFile); else File.WriteAllText(NoteFile, mine + "|" + back); } catch (IOException) { } }
    void Remember() { try { if (!File.Exists(NoteFile)) return; var p = File.ReadAllText(NoteFile).Split('|'); if (p.Length == 2) { mine = p[0]; back = p[1]; } } catch (IOException) { } }

    // ---------------------------------------------------------------- Windows
    delegate void WinEvent(IntPtr hook, uint what, IntPtr window, int obj, int child, uint thread, uint time); delegate bool EachWindow(IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint from, uint to, IntPtr module, WinEvent f, uint pid, uint thread, uint flags); [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w, out uint pid); [DllImport("user32.dll")] static extern bool EnumWindows(EachWindow f, IntPtr l); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w); [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr w); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr w, StringBuilder s, int n);
    [DllImport("kernel32.dll")] static extern Program OpenProcess(uint access, bool inherit, uint pid); [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h); [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(Program h, uint flags, StringBuilder s, ref int n); [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(Program h, out uint code);
    sealed class Program : SafeHandleZeroOrMinusOneIsInvalid { Program() : base(true) { } protected override bool ReleaseHandle() { return CloseHandle(handle); } }
    sealed class Exit : WaitHandle { public Exit(Program p) { SafeWaitHandle = new SafeWaitHandle(p.DangerousGetHandle(), false); } }

    IntPtr hook; WinEvent keep;
    /// <summary>Asks Windows to tell when another window comes to the front (outside of context: nothing is loaded into other programs).</summary>
    void Hook(bool on) { if (on == (hook != IntPtr.Zero)) return; if (!on) { UnhookWinEvent(hook); hook = IntPtr.Zero; return; } keep = (h, what, w, obj, child, thread, time) => { uint pid; if (GetWindowThreadProcessId(w, out pid) == 0 || open.Any(o => o.Pid == pid)) return; string exe = ExeOf(pid); if (exe != null) Opened(pid, exe); }; hook = SetWinEventHook(3, 3, IntPtr.Zero, keep, 0, 0, 2); }
    /// <summary>File name of a program. Asks for the least access there is, which also anti-cheat software doesn't mind.</summary>
    static string ExeOf(uint pid) { using (var p = OpenProcess(0x1000, false, pid)) { if (p.IsInvalid) return null; var b = new StringBuilder(1024); int n = b.Capacity; return QueryFullProcessImageName(p, 0, b, ref n) ? Path.GetFileName(b.ToString()) : null; } }
    static List<Tuple<uint, string, string>> Windows() {
      var r = new List<Tuple<uint, string, string>>(); uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
      EnumWindows((w, l) => { uint pid; if (!IsWindowVisible(w) || GetWindowTextLength(w) == 0 || GetWindowThreadProcessId(w, out pid) == 0 || pid == me || r.Any(x => x.Item1 == pid)) return true; string exe = ExeOf(pid); if (exe == null) return true; var b = new StringBuilder(200); GetWindowText(w, b, 200); r.Add(Tuple.Create(pid, exe, b.ToString())); return true; }, IntPtr.Zero); return r;
    }
    /// <summary>Programs with a window right now, for choosing one: file name and window title. Only shown, never saved.</summary>
    public List<Tuple<string, string>> Choices() {
      var all = s.Fake ? new[] { Tuple.Create("SpaceGame.exe", "Space Game"), Tuple.Create("Painter.exe", "Untitled - Painter"), Tuple.Create("Racer.exe", "Racer 3") }.ToList() : Windows().Select(x => Tuple.Create(x.Item2, x.Item3)).ToList();
      return all.Where(x => AppRules.Usable(x.Item1) && RuleOf(x.Item1) == null).GroupBy(x => x.Item1, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).OrderBy(x => x.Item1, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
    [StructLayout(LayoutKind.Sequential)] struct Box { public int L, T, R, B; } [StructLayout(LayoutKind.Sequential)] struct Screen { public int Size; public Box All, Work; public uint Flags; }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w, out Box b); [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr w, uint flags); [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref Screen s);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w); [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr w); [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr w, int i);
    // Parts of Windows that cover the whole screen: desktop, lock screen, Start, search, screenshots.
    static readonly string[] System1 = { "explorer.exe", "lockapp.exe", "searchhost.exe", "searchapp.exe", "startmenuexperiencehost.exe", "shellexperiencehost.exe", "snippingtool.exe", "screenclippinghost.exe", "textinputhost.exe" };
    static Front NowInFront() {
      var w = GetForegroundWindow(); uint pid; if (w == IntPtr.Zero || !Covers(w) || GetWindowThreadProcessId(w, out pid) == 0 || pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id) return null;
      string exe = ExeOf(pid); return exe == null || exe.EndsWith(".scr", StringComparison.OrdinalIgnoreCase) || System1.Any(n => AppRules.Same(n, exe)) ? null : new Front { Exe = exe, Pid = pid, Window = w };
    }
    /// <summary>Covers its whole screen, and isn't just maximised (with a hidden taskbar that is as large).</summary>
    static bool Covers(IntPtr w) { Box b; var m = new Screen { Size = Marshal.SizeOf(typeof(Screen)) }; if (!IsWindowVisible(w) || !GetWindowRect(w, out b) || !GetMonitorInfo(MonitorFromWindow(w, 2), ref m)) return false; if (IsZoomed(w) && (GetWindowLong(w, -16) & 0xC00000) == 0xC00000) return false; return b.L <= m.All.L && b.T <= m.All.T && b.R >= m.All.R && b.B >= m.All.B; }
    /// <summary>A game that is minimised for a moment, or has another window in front of it, still counts.</summary>
    static bool Fills(Front f) { uint pid; return GetWindowThreadProcessId(f.Window, out pid) != 0 && pid == f.Pid && (IsIconic(f.Window) || Covers(f.Window)); }

    void Follow(Open x) {
      var p = OpenProcess(0x101000, false, x.Pid); uint pid = x.Pid; if (!p.IsInvalid) { x.Handle = p; x.Wait = ThreadPool.RegisterWaitForSingleObject(new Exit(p), (o, t) => ui.BeginInvoke((Action)(() => Closed(pid))), null, -1, true); return; }
      p = OpenProcess(0x1000, false, x.Pid); if (p.IsInvalid) { ui.BeginInvoke((Action)(() => Closed(pid))); return; } x.Handle = p; Pace();
    }
    /// <summary>For programs that can't be waited for: has one of them ended?</summary>
    void Ended() { foreach (var o in open.Where(x => x.Handle != null && x.Wait == null).ToList()) { uint code; if (!GetExitCodeProcess(o.Handle, out code) || code != 259) Closed(o.Pid); } }
    static void Release(Open x) { if (x.Wait != null) x.Wait.Unregister(null); if (x.Handle != null) x.Handle.Dispose(); }
  }
}
