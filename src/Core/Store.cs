using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace OpenFun60 {
  /// <summary>Files shared by the app and the MCP server: the last known-good state, backups and app settings.</summary>
  public static class Store {
    public static string Data { get; private set; }
    public static string StatePath { get { return Path.Combine(Data, "state.json"); } }
    public static string BackupDir { get { return Path.Combine(Data, "backups"); } }
    public static string SettingsPath { get { return Path.Combine(Data, "settings.txt"); } }

    public static void Init(bool fake, string folder = null) {
      string d = folder ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, fake ? "data-demo" : "data");
      try { Directory.CreateDirectory(d); string t = Path.Combine(d, ".w" + Process.GetCurrentProcess().Id); File.WriteAllText(t, ""); File.Delete(t); }
      catch (Exception) when (folder == null) { d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "OpenFun60"); Directory.CreateDirectory(d); }
      Data = d;
    }
    /// <summary>Null when there is no readable saved state yet.</summary>
    public static Snap Load() {
      for (int i = 0; ; i++) try { return File.Exists(StatePath) ? Snap.Load(StatePath) : null; } catch (IOException) when (i < 5) { Thread.Sleep(40); } catch (Exception) { return null; }
    }
    public static void Save(Snap s, string label) { s.Save(StatePath); Backup(s, label); }
    public static string Backup(Snap s, string label) {
      string b = Path.Combine(BackupDir, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + " " + label), f = b + ".json"; for (int n = 2; File.Exists(f); n++) f = b + " (" + n + ").json";
      s.Save(f);
      // Only the routine ones are thinned out; named backups stay.
      foreach (var kind in new[] { "Automatic", "By Claude" }) foreach (var old in Backups().Where(x => Label(x).StartsWith(kind)).Skip(40)) try { File.Delete(old); } catch (IOException) { }
      return f;
    }
    static string Label(string path) { var n = Path.GetFileNameWithoutExtension(path); return n.Length > 20 ? n.Substring(20) : n; }
    public static List<string> Backups() { return Directory.Exists(BackupDir) ? Directory.GetFiles(BackupDir, "*.json").OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal).ToList() : new List<string>(); }

    public static bool VendorRunning() { foreach (var p in Process.GetProcesses()) using (p) { string n = p.ProcessName; if (n.StartsWith("iot_driver", StringComparison.OrdinalIgnoreCase) || n.Equals("MonsGeek Driver", StringComparison.OrdinalIgnoreCase)) return true; } return false; }
    public static bool AppRunning() { Mutex m; if (!Mutex.TryOpenExisting("OpenFun60", out m)) return false; m.Dispose(); return true; }
    /// <summary>Profile the app keeps the keyboard on (0-3), or -1.</summary>
    public static int LockedProfile() { int v; if (File.Exists(SettingsPath)) foreach (var l in File.ReadAllLines(SettingsPath)) if (l.StartsWith("lockprofile=") && int.TryParse(l.Substring(12), out v) && v >= 0 && v < 4) return v; return -1; }
  }
}
