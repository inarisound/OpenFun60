using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenFun60 {
  /// <summary>What is printed on the user's own keycaps, where it differs from the factory legend. Only for display; nothing is sent to the keyboard.</summary>
  public static class Labels {
    static Dictionary<int, string> own = new Dictionary<int, string>();
    /// <summary>The MCP server names both: "Win [printed fn]". The app shows only the printed label.</summary>
    public static bool ShowBoth; public const int MaxLength = 14;
    static string F { get { return Path.Combine(Store.Data, "labels.txt"); } }

    public static void Load() {
      var d = new Dictionary<int, string>();
      if (Store.Data != null && File.Exists(F)) foreach (var l in File.ReadAllLines(F)) { int c = l.IndexOf('='), i; if (c > 0 && int.TryParse(l.Substring(0, c), out i)) Put(d, Model.Current.Move(i), l.Substring(c + 1)); }
      own = d;
    }
    static void Put(Dictionary<int, string> d, int i, string text) {
      if (!KeyValue.ByIndex.ContainsKey(i)) return; text = new string((text ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim(); if (text.Length > MaxLength) text = text.Substring(0, MaxLength).Trim();
      if (text == "" || text == KeyValue.ByIndex[i].Name) d.Remove(i); else d[i] = text;
    }
    /// <summary>An empty label brings the factory legend back.</summary>
    public static void Set(int i, string text) { Put(own, i, text); File.WriteAllLines(F, own.OrderBy(x => x.Key).Select(x => Model.Current.Back(x.Key) + "=" + x.Value)); }
    public static bool Any { get { return own.Count > 0; } }
    public static bool Has(int i) { return own.ContainsKey(i); }
    public static string Printed(int i) { string s; return own.TryGetValue(i, out s) ? s : KeyValue.ByIndex[i].Name; }
    /// <summary>The printed label, numbered from left to right when several own labels are the same: "code 1", "code 2".</summary>
    public static string Spoken(int i) {
      if (!Has(i)) return KeyValue.ByIndex[i].Name;
      var same = KeyValue.Layout.Where(k => Has(k.Index) && string.Equals(own[k.Index], own[i], StringComparison.OrdinalIgnoreCase)).OrderBy(k => k.Row).ThenBy(k => k.X).ToList();
      return own[i] + (same.Count > 1 ? " " + (same.FindIndex(k => k.Index == i) + 1) : "");
    }
    public static string Say(int i) { KeyInfo k; if (!KeyValue.ByIndex.TryGetValue(i, out k)) return "key #" + i; return !ShowBoth ? Spoken(i) : k.Name + (Has(i) ? " [printed " + Spoken(i) + "]" : ""); }
    /// <summary>Keys whose printed label reads like this.</summary>
    public static List<int> Find(string s) { s = s.Trim(); return own.Keys.Where(i => string.Equals(Spoken(i), s, StringComparison.OrdinalIgnoreCase) || string.Equals(own[i], s, StringComparison.OrdinalIgnoreCase)).ToList(); }
  }
}
