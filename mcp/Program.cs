using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace OpenFun60 {
  using Obj = Dictionary<string, object>;

  /// <summary>MCP over stdin/stdout: one JSON-RPC message per line. Local only; opens no network port.</summary>
  static class Program {
    static readonly JavaScriptSerializer Js = new JavaScriptSerializer { MaxJsonLength = 4 << 20, RecursionLimit = 40 };
    static readonly string[] Versions = { "2025-06-18", "2025-03-26", "2024-11-05" };

    static int Main(string[] a) {
      bool fake = a.Contains("--fake"); int d = Array.IndexOf(a, "--data");
      Store.Init(fake, d >= 0 && d + 1 < a.Length ? a[d + 1] : null); int mi = Array.IndexOf(a, "--model"), model = 2307; if (mi >= 0 && mi + 1 < a.Length) int.TryParse(a[mi + 1], out model); var tools = new Tools(fake, model);
      var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false)); var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
      string line;
      while ((line = input.ReadLine()) != null) {
        if (line.Trim() == "") continue; Obj reply = null; object id = null; bool hasId = false;
        try {
          Obj m; try { m = Js.DeserializeObject(line) as Obj; } catch (Exception) { m = null; }
          if (m == null) { reply = Err(null, -32700, "Parse error"); }
          else {
            hasId = m.TryGetValue("id", out id); object method, p; m.TryGetValue("method", out method); m.TryGetValue("params", out p); var ps = p as Obj ?? new Obj();
            if (!hasId || method == null) continue;               // notification, or a reply we never asked for
            reply = Handle((string)method, ps, id, tools);
          }
        } catch (Exception ex) { reply = Err(id, -32603, ex.Message); }
        output.WriteLine(Js.Serialize(reply));
      }
      return 0;
    }
    static Obj Err(object id, int code, string msg) { return new Obj { { "jsonrpc", "2.0" }, { "id", id }, { "error", new Obj { { "code", code }, { "message", msg } } } }; }
    static Obj Ok(object id, object r) { return new Obj { { "jsonrpc", "2.0" }, { "id", id }, { "result", r } }; }

    static Obj Handle(string method, Obj p, object id, Tools tools) {
      switch (method) {
        case "initialize":
          object v, ci, cn = null; p.TryGetValue("protocolVersion", out v);
          if (p.TryGetValue("clientInfo", out ci) && ci is Obj && (((Obj)ci).TryGetValue("title", out cn) && cn is string && (string)cn != "" || ((Obj)ci).TryGetValue("name", out cn))) Tools.SetAgent(cn as string);
          return Ok(id, new Obj { { "protocolVersion", Versions.Contains(v as string) ? v : Versions[0] }, { "capabilities", new Obj { { "tools", new Obj() } } }, { "serverInfo", new Obj { { "name", "openfun60" }, { "title", "OpenFun60 keyboard" }, { "version", "1.3.0" } } },
            { "instructions", "Configures the user's MonsGeek FUN60 Ultra keyboard (61 keys, 4 profiles on the keyboard and any number more on the PC) over USB or its 2.4 GHz dongle. The user may have custom keycaps: names shown as \"Win [printed fn]\" mean the key called Win here has fn printed on it. Profiles may have names, shown in quotes after the number; tools accept the number or the name. Call read_profile before changing one, so existing shortcuts aren't lost, and list_options for valid names. Only write to the profile the user named; if they named none, ask or use preview=true. Key maps and travel settings are per profile; so is the light, which the OpenFun60 app switches along. The Fn layer, macros and options are shared by all profiles. Every write is checked on the keyboard and backed up." } });
        case "ping": return Ok(id, new Obj());
        case "tools/list": return Ok(id, new Obj { { "tools", Tools.Definitions } });
        case "tools/call":
          object n, args; p.TryGetValue("name", out n); p.TryGetValue("arguments", out args);
          if (!Tools.Exists(n as string)) return Err(id, -32602, "Unknown tool: " + n);
          string text; bool bad = false;
          try { text = tools.Call((string)n, new Args(args as Obj ?? new Obj(), "arguments")); } catch (Exception ex) when (ex is ArgumentException || ex is DeviceException || ex is InvalidDataException || ex is IOException) { text = ex.Message; bad = true; }
          return Ok(id, new Obj { { "content", new object[] { new Obj { { "type", "text" }, { "text", text } } } }, { "isError", bad } });
        default: return Err(id, -32601, "Method not found: " + method);
      }
    }
  }

  /// <summary>Checked access to tool arguments: wrong types, ranges and unknown names give a clear message instead of being ignored.</summary>
  sealed class Args {
    readonly Obj d; readonly string where; readonly HashSet<string> used = new HashSet<string>();
    public Args(Obj d, string where) { this.d = d; this.where = where; }
    public bool Has(string k) { used.Add(k); object v; return d.TryGetValue(k, out v) && v != null; }
    Exception Bad(string k, string want) { return new ArgumentException(where + "." + k + " must be " + want + "."); }
    public string Str(string k, string def = null) { if (!Has(k)) return def; if (d[k] is int) return d[k].ToString(); var s = d[k] as string; if (s == null) throw Bad(k, "text"); return s; }
    public bool Bool(string k, bool def = false) { if (!Has(k)) return def; if (d[k] is bool) return (bool)d[k]; throw Bad(k, "true or false"); }
    public double Num(string k, double min, double max) { double v; if (!Has(k)) throw Bad(k, "given"); if (d[k] is bool || d[k] is string) throw Bad(k, "a number"); try { v = Convert.ToDouble(d[k], System.Globalization.CultureInfo.InvariantCulture); } catch (Exception) { throw Bad(k, "a number"); } if (!(v >= min && v <= max)) throw Bad(k, "between " + min.ToString(System.Globalization.CultureInfo.InvariantCulture) + " and " + max.ToString(System.Globalization.CultureInfo.InvariantCulture)); return v; }
    public int Int(string k, int min, int max) { double v = Num(k, min, max); if (v != Math.Floor(v)) throw Bad(k, "a whole number"); return (int)v; }
    /// <summary>1-4 as given by the user, returned as 0-3.</summary>
    /// <summary>The value if it is a text, else null. Doesn't complain about other types.</summary>
    public string Text(string k) { return Has(k) ? d[k] as string : null; }
    public int Profile(string k = "profile") { if (Has(k) && d[k] is string) { int i = ProfileNames.Find((string)d[k]); if (i < 0) throw Bad(k, "1 to 4 or the name of a profile"); return i; } return Int(k, 1, 4) - 1; }
    public Obj Map(string k) { if (!Has(k)) return new Obj(); var o = d[k] as Obj; if (o == null) throw Bad(k, "an object"); return o; }
    public List<string> Strings(string k) { if (!Has(k)) return new List<string>(); if (d[k] is string) return new List<string> { (string)d[k] }; var l = d[k] as IEnumerable; if (l == null || d[k] is Obj) throw Bad(k, "a list of texts"); return l.Cast<object>().Select(x => x is string || x is int ? x.ToString() : throw Bad(k, "a list of texts")).ToList(); }
    public List<Args> List(string k) { if (!Has(k)) return new List<Args>(); var l = d[k] as object[]; if (l == null) throw Bad(k, "a list"); return l.Select((x, i) => new Args(x as Obj ?? throw Bad(k, "a list of objects"), k + "[" + i + "]")).ToList(); }
    public void Done() { var x = d.Keys.Where(k => !used.Contains(k)).ToList(); if (x.Count > 0) throw new ArgumentException("Unknown setting in " + where + ": " + string.Join(", ", x) + ". Nothing was changed."); }
  }
}
