using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenFun60 {
  /// <summary>
  /// The line above every effect editor. It answers three questions at all times: is this a new effect or a change to one I have, is it
  /// saved, and when does it play. Saving under a name that is taken always asks first.
  /// </summary>
  public sealed partial class MainWindow {
    /// <summary>studioOwn: the user's effect being edited, "" for a new one. studioFrom: what a new one is based on.</summary>
    string studioFrom = ""; TextBlock fxState; Button fxSave; bool EditorOpen { get { return fxView == "anim" || fxView == "draw" || fxView == "built" || fxView == "live"; } }
    /// <summary>The settings of a built-in effect itself. They are kept as they are changed, so there is nothing to save.</summary>
    bool OnlySettings { get { return fxView == "built" && studioOwn == ""; } }
    string Thing { get { return fxView == "draw" ? "picture" : fxView == "anim" ? "animation" : "effect"; } }
    string EditorTitle { get { return studioOwn != "" ? "Editing \"" + studioOwn + "\"" : OnlySettings ? "Settings of " + fxBuilt.Name : "New " + Thing + (studioFrom != "" ? ", based on \"" + studioFrom + "\"" : ""); } }
    string EditorState { get { return OnlySettings ? "Kept automatically" : dirty ? studioOwn != "" ? "Changes not saved yet" : "Not saved yet" : studioOwn != "" ? "Saved" : studioFrom != "" ? "\"" + studioFrom + "\" stays as it is" : "Nothing drawn yet"; } }
    /// <summary>Something was changed. Only the line at the top is updated, so sliders keep moving smoothly.</summary>
    void Dirty() { fxNote = null; if (!OnlySettings) dirty = true; ShowState(); }
    void ShowState() { if (fxState == null || !EditorOpen) return; fxState.Text = EditorState; fxState.Foreground = !OnlySettings && dirty ? new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x5C)) : studioOwn != "" ? new SolidColorBrush(Color.FromRgb(0x8C, 0xE9, 0xA0)) : R("Dim"); if (fxSave != null) fxSave.IsEnabled = dirty || studioOwn == ""; }

    FrameworkElement EditorHead() {
      Func<string, string, Action, bool, Button> b = (t, tip, a, main) => { var x = Btn(t, a, main); x.Padding = new Thickness(12, 6, 12, 7); x.Margin = new Thickness(6, 0, 0, 0); x.ToolTip = tip; return x; }; var right = H(); bool own = studioOwn != "";
      if (own) { right.Children.Add(fxSave = b("Save changes", "Save to \"" + studioOwn + "\"", () => SaveFx(false), true)); right.Children.Add(b("Save as new", "Keep \"" + studioOwn + "\" as it was and save this under another name", () => SaveFx(true), false)); }
      else right.Children.Add(fxSave = b(OnlySettings ? "Save as my own" : "Save", OnlySettings ? "Keep these settings under a name of your own, next to " + fxBuilt.Name : "Give it a name and keep it under Mine", () => SaveFx(true), !OnlySettings));
      right.Children.Add(b("Use on " + ProfileNames.Say(s.Active), "Show it on the keyboard now", UseEdited, OnlySettings)); if (own) right.Children.Add(b("Delete", "Delete \"" + studioOwn + "\"", DeleteFx, false)); if (OnlySettings) right.Children.Add(b("Reset", "Back to the first colour, speed and direction", () => { var l = fxBuilt.Default(fxLed[2]); BuiltIn.Remember(l); Preview(fxBuilt, l, true); Build(); }, false));
      var back = Btn("← All effects", () => { if (Leave()) { } }); back.Padding = new Thickness(12, 6, 12, 7); var title = T(EditorTitle, 14); title.FontWeight = FontWeights.SemiBold; title.TextWrapping = TextWrapping.NoWrap; title.TextTrimming = TextTrimming.CharacterEllipsis; title.ToolTip = EditorTitle; fxState = T("", 11); fxState.TextWrapping = TextWrapping.NoWrap; fxState.TextTrimming = TextTrimming.CharacterEllipsis;
      var d = new DockPanel { Margin = new Thickness(0, 0, 0, 8) }; DockPanel.SetDock(right, Dock.Right); d.Children.Add(right); DockPanel.SetDock(back, Dock.Left); d.Children.Add(back); d.Children.Add(M(V(title, fxState), 12, 0, 8, 0)); ShowState(); if (fxNote == null) return d; return V(d, M(T(fxNote, 12), 2, 0, 0, 8));
    }

    // ---------------------------------------------------------------- when it plays
    /// <summary>The trigger of what is being edited. For effects that can't choose, it says when they play.</summary>
    FrameworkElement Trigger() {
      var label = T("When it plays", 13, true); label.VerticalAlignment = VerticalAlignment.Center; label.Margin = new Thickness(0, 0, 8, 0); Func<IEnumerable<string>, int, Action<int>, FrameworkElement> choice = (items, at, a) => { var c = Combo(items, at, a, "When it plays"); c.Width = 252; c.Focusable = false; var h = H(label, c); h.Margin = new Thickness(0, 0, 12, 5); return h; }; Func<string, FrameworkElement> fixedText = t => { var x = T(t); x.VerticalAlignment = VerticalAlignment.Center; return M(H(label, x), 0, 4, 12, 5); };
      if (fxView == "anim") { var p = LiveEffect.PlaysFor(an.Canvas); return choice(p.Select(x => LiveEffect.PlayNames[Array.IndexOf(LiveEffect.Plays, x)]), Array.IndexOf(p, an.Play), i => Do(() => an.Play = p[i])); }
      if (fxView == "draw") return fixedText("All the time. For one that waits for a key, make an animation.");
      if (fxView == "live") return fixedText(fxShown.Kind == "heat" || fxShown.Kind == "glow" ? "While you type. That's how this effect works." : "With every key press. That's how this effect works.");
      if (fxBuilt.Reacts) return fixedText("With every key press. That's how this effect works."); if (!FreeFits) return fixedText("All the time. The keyboard runs it by itself.");
      var plays = new[] { "loop", "typing", "press" }; return choice(plays.Select(x => LiveEffect.PlayNames[Array.IndexOf(LiveEffect.Plays, x)]), 0, i => { if (i > 0) Dispatcher.BeginInvoke((Action)(() => MakeAnimation(plays[i]))); });
    }
    /// <summary>A built-in effect can't wait for a key press. The same light as an animation can.</summary>
    void MakeAnimation(string play) { string from = fxBuilt.Name; var e = fxBuilt.ToAnimation(fxLed, play); BuiltIn.Keep(); OpenAnimation(e, null, from); dirty = true; fxNote = "The keyboard can only run " + from + " all the time. So this is now an animation with the same light, which OpenFun60 plays when you want it to."; Build(); Play(true); Build(); }

    // ---------------------------------------------------------------- saving
    static bool MineHas(string name) { return LiveEffect.Mine().Any(e => Eq(e.Name, name)) || BuiltIn.Own().Any(e => Eq(e.Name, name)) || Drawing.Mine().Any(e => Eq(e.Name, name)); }
    static bool Eq(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    static void MineDelete(string name) { LiveEffect.Delete(name); BuiltIn.Delete(name); Drawing.Delete(name); }
    static string FreeName(string name) { string t = name.Length > LiveEffect.NameLength - 3 ? name.Substring(0, LiveEffect.NameLength - 3).Trim() : name; if (!MineHas(name)) return name; for (int n = 2; ; n++) if (!MineHas(t + " " + n)) return t + " " + n; }
    /// <summary>Asks before something is replaced. Tests put their own answer here.</summary>
    internal Func<string, bool> AskReplace;
    bool Replace(string name) { if (AskReplace != null) return AskReplace(name); return MessageBox.Show(this, "You already have an effect called \"" + name + "\".\n\nReplace it with this one? The old one will be gone.", "Name already used", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes; }

    /// <summary>Saves under this name. False if the user doesn't want to replace the effect that has it. Bad names raise an ArgumentException.</summary>
    internal bool SaveUnder(string name) {
      name = LiveEffect.CleanName(name); if (Edit.Effects.Concat(Drawing.Library.Select(d => d.Name)).Any(e => Eq(e, name))) throw new ArgumentException("\"" + name + "\" is the name of a finished effect. Choose another one."); bool same = Eq(name, studioOwn); if (!same && MineHas(name) && !Replace(name)) return false;
      // Profiles that use the saved version should get the new one. Compared before saving, because afterwards the old one is gone.
      var old = LiveEffect.Mine().FirstOrDefault(e => Eq(e.Name, name)); var users = old == null ? new List<int>() : Enumerable.Range(0, 4).Where(p => fx.All[p].On && (Eq(fx.All[p].Name, name) || fx.All[p].Looks(old))).ToList(); var oldLed = BuiltIn.Own().FirstOrDefault(m => Eq(m.Name, name)); bool ledOn = oldLed != null && !fx.Spec.On && oldLed.Led.SequenceEqual(s.Dev["led"]); var oldPic = Drawing.Mine().FirstOrDefault(d => Eq(d.Name, name)); bool picOn = oldPic != null && !fx.Spec.On && s.Dev["led"][0] == 13 && oldPic.Shown(s.Dev["pic"]);
      if (!same) MineDelete(name); LiveEffect saved = null; if (fxView == "anim") saved = an.SaveAs(name); else if (fxView == "live") { saved = fxShown.SaveAs(name); Preview(saved.Copy()); } else if (fxView == "built") BuiltIn.SaveAs(name, fxLed); else dr.SaveAs(name);
      studioOwn = name; studioFrom = ""; dirty = false; fxNote = null; if (saved != null && same) foreach (int p in users) if (FlashingOk(saved) && FreeOk(saved)) { fx.Choose(p, saved); fxNote = "Saved, and updated where it is in use: " + string.Join(", ", users.Select(ProfileNames.Say)) + "."; }
      if (same && ledOn && fxView == "built") UseBuilt(fxBuilt, fxLed); if (same && picOn && fxView == "draw") UseDrawing(dr); Build(); return true;
    }
    /// <summary>asNew: ask for a name. Otherwise the effect being edited is updated.</summary>
    bool SaveFx(bool asNew) {
      if (studioOwn != "" && !asNew) { try { return SaveUnder(studioOwn); } catch (Exception ex) when (ex is ArgumentException || ex is IOException) { fxNote = ex.Message; Build(); return false; } }
      string suggest = studioOwn != "" ? FreeName(studioOwn) : studioFrom != "" ? FreeName("My " + studioFrom) : ""; if (suggest.Length > LiveEffect.NameLength) suggest = suggest.Substring(0, LiveEffect.NameLength); bool done = false;
      var box = new TextBox { Text = suggest, MaxLength = LiveEffect.NameLength, Margin = new Thickness(0, 6, 0, 0) }; System.Windows.Automation.AutomationProperties.SetName(box, "Name of the effect"); var hint = M(T("", 12), 0, 6, 0, 0);
      var w = new Window { Owner = this, Title = "Save as a new " + Thing, Width = 380, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, Background = R("Panel"), Foreground = R("Text"), FontFamily = FontFamily, FontSize = 13 };
      Button ok = null; Action look = () => { bool taken = MineHas(box.Text.Trim()); hint.Text = taken ? "You already have an effect with this name. Saving replaces it." : "It will be listed under Mine."; hint.Foreground = taken ? new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x5C)) : R("Dim"); if (ok != null) ok.Content = taken ? "Replace…" : "Save"; };
      Action go = () => { try { if (SaveUnder(box.Text)) { done = true; w.Close(); } } catch (Exception ex) when (ex is ArgumentException || ex is IOException) { hint.Text = ex.Message; hint.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x9A, 0x9A)); } }; ok = Btn("Save", go, true); box.TextChanged += (o, e) => look(); look();
      box.KeyDown += (o, e) => { if (e.Key == Key.Enter) { e.Handled = true; go(); } else if (e.Key == Key.Escape) w.Close(); }; w.Content = M(V(T("Name"), box, hint, M(H(M(ok, 0, 0, 8, 0), Btn("Cancel", () => w.Close())), 0, 14, 0, 0)), 18, 16, 18, 18); w.Loaded += (o, e) => { box.Focus(); box.SelectAll(); }; w.ShowDialog(); return done;
    }
    void DeleteFx() { if (MessageBox.Show(this, "Delete \"" + studioOwn + "\"? This can't be undone.", "Delete effect", MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return; MineDelete(studioOwn); string gone = studioOwn; Back(); fxNote = "Deleted \"" + gone + "\"."; Build(); }
    void UseEdited() {
      if (fxView == "draw") { UseDrawing(dr); return; } if (fxView == "built") { UseBuilt(fxBuilt, fxLed); return; }
      var e = (fxView == "anim" ? an : fxShown).Copy(); e.Name = studioOwn != "" && !dirty ? studioOwn : null; if (!FlashingOk(e) || !FreeOk(e)) return; bool playing = anPlaying; fx.Choose(s.Active, e); fxNote = "On " + ProfileNames.Say(s.Active) + " now." + (dirty ? " It isn't saved yet." : ""); Build();
    }
    /// <summary>Back to the list. Asks what to do with changes that aren't saved. False if the user wants to stay.</summary>
    bool Leave() {
      if (dirty) { var r = MessageBox.Show(this, (studioOwn != "" ? "Save your changes to \"" + studioOwn + "\"?" : "Save this " + Thing + " before you go back?"), "Not saved yet", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Yes); if (r == MessageBoxResult.Cancel || r == MessageBoxResult.Yes && !SaveFx(false)) return false; }
      Back(); return true;
    }
  }
}
