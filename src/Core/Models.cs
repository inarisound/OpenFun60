using System;
using System.IO;
using System.Linq;

namespace OpenFun60 {
  /// <summary>
  /// The keyboards this program knows. Only 2307 was ever tested. The others use the same driver code, units and limits in the original
  /// software; on four of them the bottom-right keys sit one matrix column (6 numbers) further on.
  /// </summary>
  public sealed class Model {
    public int Id; public string Name; public bool Tested, Shifted;
    public static readonly Model[] All = {
      new Model { Id = 2307, Name = "FUN60 Ultra", Tested = true },
      new Model { Id = 2352, Name = "FUN60 Ultra" },
      new Model { Id = 2387, Name = "FUN60 Ultra", Shifted = true },
      new Model { Id = 2306, Name = "FUN60 MAX", Shifted = true },
      new Model { Id = 2305, Name = "FUN60 PRO", Shifted = true },
      new Model { Id = 2463, Name = "FUN60 PRO", Shifted = true },
    };
    public static readonly Model Default = All[0];
    public static Model Current { get; private set; } = Default;
    public static Model Find(int id) { return All.FirstOrDefault(m => m.Id == id); }
    public override string ToString() { return Name + (Tested ? "" : " (ID " + Id + ", untested)"); }

    /// <summary>Key numbers of the tested model, moved to where this model has them.</summary>
    public int Move(int i) { return Shifted && (i == 59 || i == 65 || i == 71 || i == 77) ? i + 6 : i; }
    public int Back(int i) { return Shifted && (i == 65 || i == 71 || i == 77 || i == 83) ? i - 6 : i; }
    /// <summary>A factory table (4 bytes per key) of the tested model, rearranged for this one.</summary>
    public byte[] Arrange(string hex) {
      var a = Snap.Unhex(hex); if (!Shifted) return a; var r = (byte[])a.Clone(); Array.Clear(r, 59 * 4, 4);
      foreach (int i in new[] { 59, 65, 71, 77 }) Array.Copy(a, i * 4, r, (i + 6) * 4, 4); return r;
    }
    /// <summary>Called when a keyboard is connected; key names, positions and factory values follow.</summary>
    public static void Use(Model m) { if (m == Current) return; Current = m; KeyValue.Rebuild(); Labels.Load(); }

    static string ConsentFile { get { return Path.Combine(Store.Data, "allowed-models.txt"); } }
    /// <summary>Changes on an untested model need its owner's OK, given in the app. An AI agent can't give it.</summary>
    public bool Allowed { get { return Tested || Store.Data != null && File.Exists(ConsentFile) && File.ReadAllLines(ConsentFile).Contains(Id.ToString()); } }
    public void Allow() { if (!Allowed) File.AppendAllText(ConsentFile, Id + Environment.NewLine); }
    public string Why { get { return "This is a " + Name + " (ID " + Id + "). OpenFun60 should work with it, but nobody has tested that yet."; } }
  }
}
