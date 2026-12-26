using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ApoStudio
{
    /// Lets people put the cards of a page, the tabs and the mixer strips in their own order. Every movable thing has its name in Uid.
    public static class Places
    {
        /// Sorts what a page just built. Things without a saved place (new in an update, or not there last time) stay right after their usual neighbor.
        public static void Apply(Settings s, string page, Panel p)
        {
            List<string> want; if (!s.Order.TryGetValue(page, out want) || want.Count == 0) return; List<UIElement> all = p.Children.Cast<UIElement>().ToList(), now = new List<UIElement>();
            foreach (string id in want) { UIElement e = all.FirstOrDefault(x => x.Uid == id && !now.Contains(x)); if (e != null) now.Add(e); }
            for (int i = 0; i < all.Count; i++) if (!now.Contains(all[i])) now.Insert(i == 0 ? 0 : now.IndexOf(all[i - 1]) + 1, all[i]);
            UIElement last = all.LastOrDefault(); if (last != null && last.Uid == "") { now.Remove(last); now.Add(last); } // a note or switch at the very end stays there
            if (now.SequenceEqual(all)) return; p.Children.Clear(); foreach (UIElement e in now) p.Children.Add(e);
        }
        public static List<string> Names(Panel p) { return p.Children.Cast<UIElement>().Select(x => x.Uid).Where(x => x != "").Distinct().ToList(); }
        /// Keeps the places of things that are not on the page right now, such as an app that is closed.
        public static List<string> Merge(List<string> old, List<string> now)
        {
            List<string> r = now.ToList(); if (old == null) return r; for (int i = 0; i < old.Count; i++) if (!r.Contains(old[i])) r.Insert(i == 0 ? 0 : r.IndexOf(old[i - 1]) + 1, old[i]); return r.Take(200).ToList();
        }
        /// A list that is reordered by dragging a row, with its arrows, or with Ctrl+Up and Ctrl+Down.
        public static StackPanel Rows(List<KeyValuePair<string, string>> items, Action<List<string>> save)
        {
            StackPanel list = new StackPanel(); FrameworkElement held = null; Action order = null; Action<UIElement, int> move = (e, to) => { int at = list.Children.IndexOf(e); if (to < 0 || to >= list.Children.Count || to == at) return; list.Children.RemoveAt(at); list.Children.Insert(to, e); order(); };
            Action done = () => save(list.Children.Cast<UIElement>().Select(x => x.Uid).ToList());
            foreach (KeyValuePair<string, string> x in items)
            {
                Border row = new Border { Uid = x.Key, Padding = new Thickness(10, 3, 4, 3), Margin = new Thickness(0, 0, 0, 4), BorderThickness = new Thickness(1), Cursor = Cursors.SizeNS }; row.Res(Border.BackgroundProperty, "Input").Res(Border.BorderBrushProperty, "Line").Res(Border.CornerRadiusProperty, "CornerSmall");
                string name = x.Value; Button up = null, down = null; Action<int, Button> step = (by, b) => { move(row, list.Children.IndexOf(row) + by); done(); list.UpdateLayout(); row.BringIntoView(); (b.IsEnabled ? b : b == up ? down : up).Focus(); };
                up = Ui.Icon("\uE70E", "Move up", () => step(-1, up), 11); down = Ui.Icon("\uE70D", "Move down", () => step(1, down), 11); up.Named("Move " + name + " up"); down.Named("Move " + name + " down");
                TextBlock grip = Ui.Glyph("\uE700", 12), t = Ui.Text(name); t.TextTrimming = TextTrimming.CharacterEllipsis; grip.Res(TextBlock.ForegroundProperty, "Muted"); grip.VerticalAlignment = VerticalAlignment.Center; grip.Margin(0, 0, 10, 0); StackPanel b2 = Ui.H(up, down); DockPanel d = new DockPanel(); DockPanel.SetDock(grip, Dock.Left); DockPanel.SetDock(b2, Dock.Right); d.Children.Add(grip); d.Children.Add(b2); d.Children.Add(t); row.Child = d; row.Tag = new[] { up, down };
                row.MouseLeftButtonDown += (o, e) => { held = row; row.Opacity = 0.6; list.CaptureMouse(); e.Handled = true; }; row.PreviewKeyDown += (o, e) => { if (Keyboard.Modifiers != ModifierKeys.Control || (e.Key != Key.Up && e.Key != Key.Down)) return; e.Handled = true; step(e.Key == Key.Up ? -1 : 1, e.Key == Key.Up ? up : down); };
                list.Children.Add(row);
            }
            order = () => { for (int i = 0; i < list.Children.Count; i++) { Button[] b = (Button[])((FrameworkElement)list.Children[i]).Tag; b[0].IsEnabled = i > 0; b[1].IsEnabled = i < list.Children.Count - 1; } }; order();
            list.MouseMove += (o, e) =>
            {
                if (held == null) return; double y = e.GetPosition(list).Y; int at = list.Children.IndexOf(held), to = 0; for (int i = 0; i < list.Children.Count; i++) if (i != at) { FrameworkElement c = (FrameworkElement)list.Children[i]; if (y > c.TranslatePoint(new Point(0, c.ActualHeight / 2), list).Y) to++; }
                if (to != at) { move(held, to); list.UpdateLayout(); } held.BringIntoView();
            };
            Action drop = () => { if (held == null) return; held.Opacity = 1; held = null; done(); }; list.MouseLeftButtonUp += delegate { drop(); list.ReleaseMouseCapture(); }; list.LostMouseCapture += delegate { drop(); }; return list;
        }
    }

    public partial class MainWindow
    {
        static readonly string[] pageNames = { "Equalizer", "Audio", "Settings", "Soundboard", "Mixer" }; StackPanel topTabs;
        /// Puts the pages in their order and gives Ctrl+1 to Ctrl+5 to them from left to right.
        void TopOrder() { Places.Apply(S, "Pages", topTabs); int n = 0; foreach (FrameworkElement t in topTabs.Children) t.ToolTip = t.Uid + " (Ctrl+" + ++n + ")"; }
        public int PageAt(int place) { return Array.IndexOf(pageNames, ((UIElement)topTabs.Children[place]).Uid); }
        void ArrangePart(StackPanel to, string head, string page, Panel p, Action show)
        {
            List<string> n = Places.Names(p); if (n.Count < 2) return; ArrangeList(to, head, n.Select(x => new KeyValuePair<string, string>(x, x)).ToList(), o => { List<string> was; S.Order.TryGetValue(page, out was); S.Order[page] = Places.Merge(was, o); SaveSettings(); show(); });
        }
        static void ArrangeList(StackPanel to, string head, List<KeyValuePair<string, string>> items, Action<List<string>> save) { to.Children.Add(Ui.Text(head, "Text", 13, true).Margin(0, 0, 0, 6)); to.Children.Add(Places.Rows(items, save).Margin(0, 0, 0, 14)); }
        /// The window behind Menu, Arrange. Shows what is on the page that is open.
        public void ArrangeSheet()
        {
            int i = at; StackPanel p = Ui.V(Ui.Wrap("Drag a row, or use its arrows. It changes right away.").Margin(0, 0, 0, 14)); string page = pageNames[i];
            if (i == 1) ArrangePart(p, "Cards on the Audio page", "Audio", AudioTab().Cards, AudioTab().Redraw); else if (i == 4) ArrangePart(p, "Apps in the mixer", "Mixer", MixTab().Cards, MixTab().Redraw);
            else if (i == 2) { SettingsP.Rebuild(); ArrangePart(p, "Settings list", "Settings", SettingsP.Nav, SettingsP.Rebuild); ArrangePart(p, "Cards on this settings page", SettingsP.OrderKey, SettingsP.Cards, SettingsP.Rebuild); }
            else if (i == 3) { BoardPage b = BoardTab(); ArrangePart(p, "Cards on the Soundboard page", "Soundboard", b.Cards, b.Build); List<Clip> c = b.InView(); if (c.Count > 1) ArrangeList(p, S.Folder == "" ? "Your sounds" : "Sounds in " + S.Folder, c.Select(x => new KeyValuePair<string, string>(x.Id, x.Name)).ToList(), b.Sort); }
            ArrangePart(p, "Pages at the top", "Pages", topTabs, TopOrder);
            Button ok = Ui.Btn("Done", CloseSheet, "Primary"), reset = Ui.Btn("Back to the normal order", () => { foreach (string k in new[] { page, "Pages", i == 2 ? SettingsP.OrderKey : page }) S.Order.Remove(k); SaveSettings(); topTabs.Children.Clear(); foreach (int k in Order) topTabs.Children.Add(pageTabs[k]); TopOrder(); if (i == 2) SettingsP.Rebuild(); else if (i == 1) AudioTab().Redraw(); else if (i == 3) BoardTab().Build(); else if (i == 4) MixTab().Redraw(); ArrangeSheet(); });
            Sheet("Arrange", Ui.V(p, Ui.H(ok.Margin(0, 0, 8, 0), reset)), 520);
        }
    }
    public partial class AudioPage { public Panel Cards { get { return body; } } }
    public partial class MixPage { public Panel Cards { get { return strips; } } }
    public partial class SettingsPage { StackPanel cards; public Panel Nav { get { return nav; } } public Panel Cards { get { return cards; } } public string OrderKey { get { return "Settings: " + tab; } } }
    public partial class BoardPage
    {
        public Panel Cards { get { return body; } }
        public List<Clip> InView() { return w.S.Clips.Where(Shown).ToList(); }
        /// Puts the sounds that are shown in this order. Sounds in other folders keep their places.
        public void Sort(List<string> ids)
        {
            List<Clip> all = w.S.Clips; List<int> spots = Enumerable.Range(0, all.Count).Where(i => ids.Contains(all[i].Id)).ToList(); List<Clip> now = ids.Select(x => all.FirstOrDefault(c => c.Id == x)).Where(c => c != null).ToList(); for (int i = 0; i < spots.Count && i < now.Count; i++) all[spots[i]] = now[i]; w.SaveSettings(); Build();
        }
    }
}
