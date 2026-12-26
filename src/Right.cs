using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace ApoStudio
{
    /// Right-click menus. The innermost thing under the mouse that has a menu shows it. The menu key and Shift+F10 work too.
    public static class Right
    {
        static readonly DependencyProperty FillProperty = DependencyProperty.RegisterAttached("Fill", typeof(Action<ContextMenu>), typeof(Right)); static readonly ContextMenu one = new ContextMenu(); static ContextMenuEventArgs served;
        public static T Menu<T>(this T e, Action<ContextMenu> fill) where T : FrameworkElement
        {
            Panel p = e as Panel; if (p != null && p.Background == null) p.Background = Brushes.Transparent; // so the space between things counts too
            bool had = e.GetValue(FillProperty) != null; e.SetValue(FillProperty, fill); if (had) return e; e.ContextMenu = one;
            e.ContextMenuOpening += (o, a) => { if (served == a) return; served = a; if (!Build(e, one)) a.Handled = true; }; return e;
        }
        /// False when there is nothing to show right now.
        public static bool Build(FrameworkElement e, ContextMenu m) { m.Items.Clear(); Action<ContextMenu> f = e.GetValue(FillProperty) as Action<ContextMenu>; if (f != null) f(m); return m.Items.Count > 0; }
        public static bool Has(FrameworkElement e) { return e.GetValue(FillProperty) != null; }
        public static void Line(this ItemsControl m) { if (m.Items.Count > 0 && !(m.Items[m.Items.Count - 1] is Separator)) m.Items.Add(new Separator()); }
        public static MenuItem Add(this ItemsControl m, string text, Action a, bool on = false, bool can = true) { MenuItem i = Ui.Item(text, a); i.IsChecked = on; i.IsEnabled = can; m.Items.Add(i); return i; }
        /// Change or remove a hotkey.
        public static Button Keys(this Button b, MainWindow w, string id, Action done)
        {
            return b.Menu(m => { bool has = w.S.Hot.ContainsKey(id); m.Add(has ? "Change key…" : "Set a key…", () => w.Hot.Pick(b, id, done)); m.Add("Remove key", () => { w.Hot.Set(id, null); done(); }, false, has); });
        }
    }

    public partial class MainWindow
    {
        /// Moves one thing a place up or down, or left or right.
        void Nudge(string page, Panel p, string id, int by, Action show)
        {
            List<string> n = Places.Names(p), was; int i = n.IndexOf(id), to = i + by; if (i < 0 || to < 0 || to >= n.Count) return; n.RemoveAt(i); n.Insert(to, id); S.Order.TryGetValue(page, out was); S.Order[page] = Places.Merge(was, n); SaveSettings(); show();
        }
        public void MoveItems(ContextMenu m, string page, Panel p, string id, string back, string on, Action show) { List<string> n = Places.Names(p); int i = n.IndexOf(id); if (i < 0) return; m.Line(); m.Add(back, () => Nudge(page, p, id, -1, show), false, i > 0); m.Add(on, () => Nudge(page, p, id, 1, show), false, i < n.Count - 1); }
        void PageMenu(ContextMenu m) { m.Line(); m.Add("Arrange this page…", ArrangeSheet); m.Add("Colors and background…", () => { Go(2); SettingsP.Show("Appearance"); }); m.Add("Search settings and sounds", () => { Go(2); SettingsP.FocusSearch(); }); }
        /// Every card: open or close it, move it, and the page's own menu.
        public void CardMenu(Border b, ContextMenu m)
        {
            if (at == 0) return; Panel cards = at == 1 ? AudioTab().Cards : at == 3 ? BoardTab().Cards : at == 2 ? SettingsP.Cards : null; StackPanel s = b.Child as StackPanel; Button fold = s != null && s.Children.Count > 0 ? s.Children[0] as Button : null;
            if (fold != null) m.Add(System.Windows.Automation.AutomationProperties.GetName(fold).StartsWith("Close ") ? "Close" : "Open", () => fold.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, fold)));
            FrameworkElement e = b; while (e != null && e.Parent != cards) e = e.Parent as FrameworkElement; // some cards sit side by side and move together
            if (e != null && cards != null) MoveItems(m, at == 1 ? "Audio" : at == 3 ? "Soundboard" : SettingsP.OrderKey, cards, e.Uid, "Move up", "Move down", at == 1 ? (Action)AudioTab().Redraw : at == 3 ? (Action)BoardTab().Build : SettingsP.Rebuild); PageMenu(m);
        }
        void TabMenu(ContextMenu m, int page) { m.Add("Open", () => Go(page)); MoveItems(m, "Pages", topTabs, pageNames[page], "Move left", "Move right", TopOrder); m.Line(); m.Add("Arrange…", () => { Go(page); ArrangeSheet(); }); }
        void DocMenu(ContextMenu m, ConfigDoc d)
        {
            m.Add("Save", () => { Commit(); Save(d); }, false, d.Dirty || d.Path == null); m.Add("Save as…", () => SaveAs(d)); m.Add("Show in folder", () => Reveal(d.Path), false, d.Path != null); m.Line(); m.Add("Close file", () => CloseDoc(d)); m.Add("Close other files", () => { foreach (ConfigDoc x in Docs.Where(q => q != d).ToList()) CloseDoc(x); }, false, Docs.Count > 1);
        }
        public void Reveal(string file) { if (!File.Exists(file)) { Say("That file is not there anymore.", true); return; } try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + file + "\""); } catch (System.ComponentModel.Win32Exception ex) { Say(ex.Message, true); } }
    }

    public partial class MixPage
    {
        /// Opens the sliders of an app. Never turns its EQ off.
        void OpenEq(string key)
        {
            AppMix m; bool was = w.S.Apps.TryGetValue(key, out m) && m.Eq; sel = key; if (!was) w.Say(Flip(w, key, "eq")); Build(); Dispatcher.BeginInvoke((Action)detail.BringIntoView, System.Windows.Threading.DispatcherPriority.Loaded);
        }
        void EqOn(string key, bool on) { AppMix m; if ((w.S.Apps.TryGetValue(key, out m) && m.Eq) != on) w.Say(Flip(w, key, "eq")); Build(); }
        void Use(string key, string preset) { MixApp a = w.Mix.Apps.FirstOrDefault(x => x.Key == key); AppMix o = Of(w, key); if (a != null && !o.Eq) o.Mute = a.Mute; Preset(o, preset); o.Eq = preset != "Normal"; w.MixChanged(); Build(); }
        void AppMenu(ContextMenu m, string key, string name)
        {
            AppMix s; if (!w.S.Apps.TryGetValue(key, out s)) s = new AppMix(); MixApp a = w.Mix.Apps.FirstOrDefault(x => x.Key == key); if (a == null) return; m.Add("Change the EQ", () => OpenEq(key)); MenuItem set = m.Add("Sound", null), vol = null; foreach (string n in Easy.Names) { string q = n; set.Add(q, () => { sel = key; Use(key, q); }, s.Eq ? s.Preset == q : q == "Normal"); }
            vol = m.Add("Volume", null); foreach (int v in new[] { 100, 75, 50, 25, 10 }) { int x = v; vol.Add(x + "%", () => { w.Mix.Volume(key, x / 100.0); Build(); }, Math.Abs(a.Volume * 100 - x) < 0.6); }
            m.Line(); m.Add("EQ on", () => EqOn(key, !s.Eq), s.Eq); m.Add("Muted for me", () => { w.Say(Flip(w, key, "mute")); Build(); }, a.Mute); m.Add("Friends hear it", () => { w.Say(Flip(w, key, "mic")); Build(); }, s.Mic); m.Line(); Faces.Items(m, w, key, Build); w.MoveItems(m, "Mixer", strips, name, "Move left", "Move right", Build);
        }
        void MicMenu(ContextMenu m) { m.Add("Muted", () => { w.Hot.Do("mute"); Build(); }, Quick.MicMute == true); m.Add("Mic settings", () => w.Go(1)); m.Line(); Faces.Items(m, w, Faces.Mic, Build); w.MoveItems(m, "Mixer", strips, "My mic", "Move left", "Move right", Build); }
    }
}
