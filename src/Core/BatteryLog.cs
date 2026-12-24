using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace OpenFun60 {
  /// <summary>
  /// How the battery drains under different conditions. A run goes from unplugging the cable to the next charge. The level comes in coarse
  /// steps, and the dongle only repeats the last one it heard, so runs are compared over a large drop and by the time the keyboard was
  /// awake, not by the clock. Awake is worked out from the key presses and the deep sleep timer; the keyboard is never asked for it.
  /// Nothing here says which keys were pressed, only how many.
  /// </summary>
  public sealed class BatteryLog {
    public sealed class Point { public DateTime Time; public int Percent; public double Awake, Typing; public long Presses; public string Condition; }
    public sealed class Run {
      public DateTime Start; public DateTime? End; public bool Fresh; public string Name; public readonly List<Point> Points = new List<Point>();
      public Point Last { get { return Points[Points.Count - 1]; } } public int From { get { return Points[0].Percent; } } public int Used { get { return From - Last.Percent; } }
      public TimeSpan Clock { get { return (End ?? Last.Time) - Start; } }
      /// <summary>Seconds awake under each condition, longest first.</summary>
      public List<KeyValuePair<string, double>> Shares { get { var r = new Dictionary<string, double>(); for (int i = 1; i < Points.Count; i++) { double t; string c = Points[i - 1].Condition; r.TryGetValue(c, out t); r[c] = t + Points[i].Awake - Points[i - 1].Awake; } if (r.Count == 0) r[Points[0].Condition] = 0; return r.OrderByDescending(x => x.Value).ToList(); } }
      public string Main { get { return Shares[0].Key; } }
      /// <summary>More than a tenth of the time awake was spent under other conditions: not a clean comparison.</summary>
      public bool Mixed { get { double all = Shares.Sum(x => x.Value); return all > 0 && Shares[0].Value < .9 * all; } }
      public string Title { get { return Name ?? Main; } }
      /// <summary>Below this drop, the coarse steps of the reading matter more than the settings.</summary>
      public const int Enough = 10; public bool Ready { get { return Used >= Enough && Last.Awake > 0; } }
      /// <summary>Percent per hour awake, and hours awake from full to empty if it went on like that. One step more or less gives the range.</summary>
      public double PerHour { get { return Used / (Last.Awake / 3600); } } public double Life { get { return 100 / PerHour; } } public double LifeLow { get { return Last.Awake / 3600 * 100 / (Used + 1.5); } } public double LifeHigh { get { return Last.Awake / 3600 * 100 / Math.Max(1, Used - 1.5); } }
      /// <summary>Hours awake until the level was this low, or null if it wasn't yet.</summary>
      public double? HoursTo(int percent) { if (From <= percent) return null; var p = Points.FirstOrDefault(x => x.Percent <= percent); return p == null ? (double?)null : p.Awake / 3600; }
    }

    readonly string file; public readonly List<Run> Runs = new List<Run>(); Run now; DateTime last, key; double awake, typing; long presses; DateTime written; int deep = 1680; bool busy; string condition = ""; bool charged;
    const double Pause = 5; static readonly TimeSpan Beat = TimeSpan.FromMinutes(15);
    public BatteryLog(string file) { this.file = file; Read(); if (Runs.Count > 0 && Runs[Runs.Count - 1].End == null) { now = Runs[Runs.Count - 1]; var p = now.Last; awake = p.Awake; typing = p.Typing; presses = p.Presses; condition = p.Condition; last = key = DateTime.MinValue; } }
    public Run Current { get { return now; } }
    public static string DefaultFile { get { return Path.Combine(Store.Data, "battery-log.txt"); } }

    // ---------------------------------------------------------------- recording
    /// <summary>Adds the time since the last call. Awake lasts until the deep sleep timer runs out after the last key; 0 means never.</summary>
    void Advance(DateTime t) {
      if (last == DateTime.MinValue) { last = t; key = t; return; } double from = (last - key).TotalSeconds, to = (t - key).TotalSeconds; if (to <= from) return;
      double limit = busy || deep == 0 ? double.MaxValue : deep; awake += Math.Max(0, Math.Min(to, limit) - Math.Min(from, limit)); typing += Math.Max(0, Math.Min(to, Pause) - Math.Min(from, Pause)); last = t;
    }
    public void Key(DateTime t) { if (now == null) return; Advance(t); key = t; presses++; }
    /// <summary>
    /// A reading of the level by radio. deepSleep in seconds; keptAwake: the app itself is talking to the keyboard all the time.
    /// </summary>
    public void Level(DateTime t, int percent, string conditionNow, int deepSleep, bool keptAwake) {
      if (percent <= 0 || percent > 100) return; conditionNow = Clean(conditionNow);
      if (now != null && percent > now.Last.Percent + 2) { Close(t); charged = true; } // it was charged while nobody was watching
      if (now == null) { Begin(t, percent, conditionNow); deep = deepSleep; busy = keptAwake; return; }
      Advance(t); deep = deepSleep; busy = keptAwake; bool changed = percent < now.Last.Percent || conditionNow != condition; condition = conditionNow; int level = Math.Min(percent, now.Last.Percent);
      if (changed || t - written >= Beat && awake > now.Last.Awake + 60) Add(t, level);
    }
    public void Cable(DateTime t) { charged = true; if (now != null) Close(t); }
    /// <summary>The user wants to start over now, for example with other settings.</summary>
    public void Restart(DateTime t) { if (now != null) Close(t); charged = false; }
    public void Flush(DateTime t) { if (now == null) return; Advance(t); if (awake > now.Last.Awake + 1 || presses > now.Last.Presses) Add(t, now.Last.Percent); }
    /// <summary>The PC slept or the app was closed: what happened in between isn't known, so it isn't counted.</summary>
    public void Skip(DateTime t) { if (last == DateTime.MinValue) return; var gap = t - last; if (gap.TotalMinutes < 5) return; last = t; key = t - TimeSpan.FromSeconds(deep == 0 ? 0 : deep); }

    void Begin(DateTime t, int percent, string c) { now = new Run { Start = t, Fresh = charged && percent >= 97 }; charged = false; Runs.Add(now); last = key = t; awake = typing = 0; presses = 0; condition = c; Append("R|" + Time(t) + "|" + (now.Fresh ? 1 : 0)); Add(t, percent); }
    void Close(DateTime t) { Flush(t); now.End = now.Last.Time; Append("E|" + Time(now.End.Value)); now = null; }
    void Add(DateTime t, int percent) { var p = new Point { Time = t, Percent = percent, Awake = awake, Typing = typing, Presses = presses, Condition = condition }; now.Points.Add(p); written = t; Append("P|" + Time(t) + "|" + percent + "|" + Num(awake) + "|" + Num(typing) + "|" + presses + "|" + condition); }

    // ---------------------------------------------------------------- file: one line per change, so it stays tiny
    static string Time(DateTime t) { return t.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture); } static string Num(double d) { return d.ToString("0", CultureInfo.InvariantCulture); }
    static string Clean(string s) { return new string((s ?? "").Where(c => c != '|' && !char.IsControl(c)).ToArray()); }
    void Append(string line) { if (file == null) return; for (int n = 0; ; n++) try { File.AppendAllText(file, line + Environment.NewLine, Encoding.UTF8); return; } catch (IOException) when (n < 5) { System.Threading.Thread.Sleep(30); } }
    void Read() {
      if (file == null || !File.Exists(file)) return; Run r = null;
      foreach (var l in File.ReadAllLines(file)) try {
        var p = l.Split('|'); if (p.Length < 2) continue; if (p[0] == "N") { int i; if (p.Length == 3 && int.TryParse(p[1], out i) && i >= 0 && i < Runs.Count) Runs[i].Name = p[2] == "" ? null : p[2]; continue; } var t = DateTime.ParseExact(p[1], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        if (p[0] == "R") { if (r != null && r.End == null && r.Points.Count > 0) r.End = r.Last.Time; Runs.RemoveAll(x => x.Points.Count == 0); Runs.Add(r = new Run { Start = t, Fresh = p.Length > 2 && p[2] == "1" }); }
        else if (p[0] == "P" && r != null && p.Length == 7) r.Points.Add(new Point { Time = t, Percent = int.Parse(p[2]), Awake = double.Parse(p[3], CultureInfo.InvariantCulture), Typing = double.Parse(p[4], CultureInfo.InvariantCulture), Presses = long.Parse(p[5]), Condition = p[6] }); else if (p[0] == "E" && r != null) r.End = t;
      } catch (FormatException) { } Runs.RemoveAll(x => x.Points.Count == 0);
    }
    void Rewrite() { var b = new StringBuilder(); foreach (var r in Runs) { b.AppendLine("R|" + Time(r.Start) + "|" + (r.Fresh ? 1 : 0)); foreach (var p in r.Points) b.AppendLine("P|" + Time(p.Time) + "|" + p.Percent + "|" + Num(p.Awake) + "|" + Num(p.Typing) + "|" + p.Presses + "|" + p.Condition); if (r.End != null) b.AppendLine("E|" + Time(r.End.Value)); } for (int i = 0; i < Runs.Count; i++) if (Runs[i].Name != null) b.AppendLine("N|" + i + "|" + Runs[i].Name); if (file != null) File.WriteAllText(file, b.ToString(), Encoding.UTF8); }
    public void Rename(Run r, string name) { name = Clean(name).Trim(); r.Name = name == "" ? null : name; Rewrite(); }
    public void Delete(Run r) { Runs.Remove(r); if (r == now) now = null; Rewrite(); }

    // ---------------------------------------------------------------- in words
    public static string Hours(double seconds) { return seconds < 3600 ? (int)(seconds / 60) + " min" : (seconds / 3600).ToString("0.0", CultureInfo.InvariantCulture) + " h"; }
    public static string Long(TimeSpan t) { return t.TotalHours >= 48 ? t.TotalDays.ToString("0.0", CultureInfo.InvariantCulture) + " days" : Hours(t.TotalSeconds); }
    static string H(double h) { return h.ToString(h < 10 ? "0.0" : "0", CultureInfo.InvariantCulture); }
    public static string Verdict(Run r) { return !r.Ready ? "Not enough yet: " + Math.Max(0, r.Used) + "% of the " + Run.Enough + "% it takes to say something" : "About " + H(r.Life) + " h in use from full to empty (" + H(r.LifeLow) + " to " + H(r.LifeHigh) + ")"; }
    public static string Describe(Run r) { return r.Title + (r.End == null ? " (running)" : "") + ": " + r.From + "% to " + r.Last.Percent + "% in " + Long(r.Clock) + ", " + Hours(r.Last.Awake) + " awake, " + Hours(r.Last.Typing) + " typing, " + r.Last.Presses + " key presses, since " + r.Start.ToString("d MMM HH:mm", CultureInfo.InvariantCulture) + ". " + Verdict(r) + "." + (r.Mixed ? " Mixed: settings changed during this run (" + string.Join("; ", r.Shares.Take(3).Select(x => x.Key + " " + Hours(x.Value))) + ")." : "") + (r.Fresh ? "" : " Didn't start freshly charged."); }
  }
}
