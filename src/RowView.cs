using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace ApoStudio
{
    class PlusOne : IValueConverter { public object Convert(object v, Type t, object p, System.Globalization.CultureInfo c) { return ((int)v + 1).ToString(); } public object ConvertBack(object v, Type t, object p, System.Globalization.CultureInfo c) { throw new NotSupportedException(); } }

    /// One config line, laid out like the original editor: number, +, power button, controls.
    public class RowView : ContentControl
    {
        ConfigLine line; Point press; bool pressed; Button del;
        MainWindow Win { get { return MainWindow.I; } }
        ConfigDoc Doc { get { return MainWindow.I.DocOf(line); } }
        public RowView() { Focusable = false; DataContextChanged += delegate { Bind(DataContext as ConfigLine); }; MouseEnter += delegate { if (del != null) del.Opacity = 1; }; MouseLeave += delegate { if (del != null) del.Opacity = del.IsKeyboardFocused ? 1 : 0; }; }
        void Bind(ConfigLine l) { if (line != null) line.Changed -= OnLine; line = l; if (l != null) l.Changed += OnLine; Build(); }
        void OnLine(object src) { if (src != this) Build(); }
        void Put(string args) { Doc.Edit(line, line.Compose(line.Enabled, args), this); }

        void Build()
        {
            if (line == null) { Content = null; return; }
            DockPanel g = new DockPanel();
            Border num = new Border(); num.Width = 27; num.BorderThickness = new Thickness(0, 0, 1, 0); num.Cursor = Cursors.SizeAll; num.ToolTip = "Drag to move this row"; num.Res(Border.BorderBrushProperty, "Line"); num.Background = Brushes.Transparent; TextBlock n = Ui.Text("", "Text", 12, true); n.HorizontalAlignment = HorizontalAlignment.Center;
            Binding b = new Binding("(ItemsControl.AlternationIndex)"); b.RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(ListBoxItem), 1); b.Converter = new PlusOne(); n.SetBinding(TextBlock.TextProperty, b); num.Child = n;
            num.PreviewMouseLeftButtonDown += (s, e) => { pressed = true; press = e.GetPosition(null); };
            num.PreviewMouseMove += (s, e) => { if (!pressed || e.LeftButton != MouseButtonState.Pressed) { pressed = false; return; } Vector v = e.GetPosition(null) - press; if (Math.Abs(v.Y) + Math.Abs(v.X) > 6) { pressed = false; Win.BeginRowDrag(this, line); } };
            DockPanel.SetDock(num, Dock.Left); g.Children.Add(num);
            Button plus = Ui.Icon("\uE710", "Add something below this row", null, 11); plus.Click += delegate { Win.ShowAddMenu(plus, line); }; plus.Width = 26; plus.Res(Control.ForegroundProperty, "Good"); DockPanel.SetDock(plus, Dock.Left); g.Children.Add(plus);
            Button bin = del = Ui.Icon("\uE74D", "Delete row", () => Doc.Remove(new[] { line }), 12); del.Opacity = IsMouseOver ? 1 : 0; del.VerticalAlignment = VerticalAlignment.Center; del.Margin(4, 0, 6, 0); bin.GotKeyboardFocus += delegate { bin.Opacity = 1; }; bin.LostKeyboardFocus += delegate { bin.Opacity = IsMouseOver ? 1 : 0; }; DockPanel.SetDock(del, Dock.Right); g.Children.Add(del);
            FrameworkElement body;
            if (line.Kind == Kind.Text) body = TextRow();
            else
            {
                Tgl pw = new Tgl(); pw.Content = Ui.Glyph("\uE7E8", 16); pw.IsChecked = line.Enabled; pw.Width = 34; pw.Height = 34; pw.Padding = new Thickness(0); pw.Margin(4, 0, 10, 0); pw.VerticalAlignment = VerticalAlignment.Center; pw.Tip(line.Enabled ? "On. Click to turn off" : "Off. Click to turn on"); pw.Toggled += delegate { Doc.Edit(line, line.Compose(!line.Enabled, line.Args), null); }; DockPanel.SetDock(pw, Dock.Left); g.Children.Add(pw);
                body = Body(); if (!line.Enabled) body.Opacity = 0.5;
            }
            body.VerticalAlignment = VerticalAlignment.Center; body.Margin(line.Kind == Kind.Text ? 6 : 0, 6, 0, 6); g.Children.Add(body); g.MinHeight = line.Kind == Kind.Text ? 34 : 46; Content = g;
        }

        FrameworkElement TextRow()
        {
            Match m = Regex.Match(line.Raw, @"^(\s*#+ ?)(.*)$", RegexOptions.Singleline); string pre = m.Success ? m.Groups[1].Value : "", text = m.Success ? m.Groups[2].Value : line.Raw;
            TextBox t = Ui.Box(text, s => Doc.Edit(line, s == "" ? "" : pre == "" && line.Raw == "" ? "# " + s : pre + s, null)); t.Background = Brushes.Transparent; t.BorderBrush = Brushes.Transparent; t.Named("Note"); if (pre != "" || text == "") t.Res(Control.ForegroundProperty, "Muted"); t.ToolTip = pre != "" ? "Note (not processed)" : text != "" ? "Equalizer APO ignores this line" : "Empty line. Type a note here"; return t;
        }
        TextBlock Lab(string s) { return Ui.Text(s).Margin(0, 0, 7, 0); }
        FrameworkElement Raw(string label)
        {
            DockPanel d = new DockPanel(); TextBlock l = Lab(label); DockPanel.SetDock(l, Dock.Left); d.Children.Add(l); TextBox t = Ui.Box(line.Args, Put); t.FontFamily = new FontFamily("Consolas"); t.Named(label); d.Children.Add(t); return d;
        }

        FrameworkElement Body()
        {
            Match m; double v;
            switch (line.Kind)
            {
                case Kind.Preamp:
                    m = Regex.Match(line.Args, @"^([-+]?\d+(?:\.\d+)?)\s*dB$", RegexOptions.IgnoreCase); if (!m.Success) return Raw("Preamp:");
                    v = double.Parse(m.Groups[1].Value, Num.C); return Ui.H(new NumField("Preamp:", "dB", -30, 30, v, 0, false, 2, x => Put(Num.F(x) + " dB")));
                case Kind.Filter: return Filter();
                case Kind.GraphicEQ: return Graphic();
                case Kind.Delay:
                    m = Regex.Match(line.Args, @"^(\d+(?:\.\d+)?)\s*(ms|samples)$", RegexOptions.IgnoreCase); if (!m.Success) return Raw("Delay:");
                    v = double.Parse(m.Groups[1].Value, Num.C); string unit = m.Groups[2].Value.ToLower(); double cur = v; StackPanel dl = Ui.H(new NumField("Delay:", "", 0, unit == "ms" ? 500 : 48000, v, 0, false, 2, x => { cur = Math.Max(0, x); Put(Num.F(cur) + " " + unit); })); ComboBox uc = Ui.Combo(new object[] { "ms", "samples" }, unit, o => { unit = (string)o; Put(Num.F(cur) + " " + unit); }); uc.Named("Delay unit"); dl.Children.Add(uc); return dl;
                case Kind.Channel: return Channels();
                case Kind.Device: return Devices();
                case Kind.Stage:
                    WrapPanel st = Ui.W(Lab("Stage:")); foreach (string s in new[] { "pre-mix", "post-mix", "capture" }) st.Children.Add(Tog(s, line.Args.Split(' ').Contains(s, StringComparer.OrdinalIgnoreCase))); return st;
                case Kind.Include: return Include();
                case Kind.Convolution:
                    DockPanel cv = new DockPanel(); Button br = Ui.Btn("Browse…", () => { Microsoft.Win32.OpenFileDialog f = new Microsoft.Win32.OpenFileDialog(); f.Filter = "Impulse responses|*.wav;*.flac;*.ogg|All files|*.*"; if (f.ShowDialog() == true) Doc.Edit(line, line.Compose(line.Enabled, Win.Relative(f.FileName, Doc)), null); }).Margin(6, 0, 0, 0); DockPanel.SetDock(br, Dock.Right); cv.Children.Add(br); cv.Children.Add(Raw("Convolution:")); return cv;
                case Kind.Vst: return Vst();
                case Kind.Copy:
                    DockPanel cp = new DockPanel(); Button pr = null; pr = Ui.Btn("Presets ▾", () => { ContextMenu cm = new ContextMenu(); string[][] ps = { new[] { "Swap left and right", "L=R R=L" }, new[] { "Mono", "L=0.5*L+0.5*R R=0.5*L+0.5*R" }, new[] { "Wider stereo", "L=1.25*L+-0.25*R R=1.25*R+-0.25*L" }, new[] { "Left only, on both sides", "R=L" }, new[] { "Right only, on both sides", "L=R" }, new[] { "Remove vocals (karaoke)", "L=L+-1*R R=R+-1*L" } }; foreach (string[] p in ps) { string[] q = p; cm.Items.Add(Ui.Item(q[0], () => Doc.Edit(line, line.Compose(line.Enabled, q[1]), null))); } Ui.Popup(pr, cm); }).Margin(6, 0, 0, 0); DockPanel.SetDock(pr, Dock.Right); cp.Children.Add(pr); cp.Children.Add(Raw("Copy channels:")); return cp;
                default: return Raw(line.Key + ":");
            }
        }

        FrameworkElement Filter()
        {
            FilterSpec f = FilterSpec.TryParse(line.Args); if (f == null) return Raw(line.Key + ":"); WrapPanel w = new WrapPanel(); string[] ty = FilterSpec.Types.First(t => t[0] == f.Base);
            ComboBox c = Ui.Combo(FilterSpec.Types.Select(t => (object)t[1]), ty[1], o => { f.ChangeType(FilterSpec.Types.First(t => t[1] == (string)o)[0]); Doc.Edit(line, line.Compose(line.Enabled, f.ToString()), null); }); c.Width = 148; c.Named("Filter type"); c.Margin(0, 0, 14, 0); w.Children.Add(c);
            w.Children.Add(new NumField("Freq", "Hz", 10, 22000, f.Freq, 1000, true, 2, x => { f.Freq = Math.Max(0.1, x); Put(f.ToString()); }));
            if (f.HasGain) w.Children.Add(new NumField("Gain", "dB", -30, 30, f.Gain ?? 0, 0, false, 2, x => { f.Gain = x; Put(f.ToString()); }));
            if (f.Q.HasValue) w.Children.Add(new NumField(f.Bw ? "Width" : "Q", f.Bw ? "oct" : "", 0.1, 30, f.Q.Value, f.Base == "PK" ? 1 : f.DefaultQ, true, 4, x => { f.Q = Math.Max(0.01, x); Put(f.ToString()); }));
            else if (f.Slope != "") w.Children.Add(Ui.Text(f.Slope + " dB/oct", "Muted")); else w.Children.Add(Ui.Btn("Set Q", () => { f.Q = f.DefaultQ; f.Bw = false; Doc.Edit(line, line.Compose(line.Enabled, f.ToString()), null); }));
            return w;
        }

        FrameworkElement Graphic()
        {
            List<double[]> p = Bands.Parse(line.Args); if (p == null) return Raw("GraphicEQ:"); GraphicEqView g = new GraphicEqView(); g.Pts = p; string mode = Bands.Same(p, Bands.B15) ? "15 bands" : Bands.Same(p, Bands.B31) ? "31 bands" : "Custom"; g.Custom = mode == "Custom"; g.Range(); g.Edited += () => Put(Bands.Format(g.Pts));
            Action<Action> all = a => { a(); g.Range(); g.InvalidateVisual(); Put(Bands.Format(g.Pts)); };
            TextBlock hint = Ui.Text("", "Muted").Margin(10, 0, 0, 0); Action sh = () => hint.Text = g.Custom ? "Double-click to add a point, right-click to remove" : "Double-click a band to reset it"; sh();
            ComboBox c = Ui.Combo(new object[] { "15 bands", "31 bands", "Custom" }, mode, o => { string s = (string)o; g.Custom = s == "Custom"; sh(); if (!g.Custom) { List<double[]> old = g.Pts; all(() => g.Pts = (s[0] == '1' ? Bands.B15 : Bands.B31).Select(f => new[] { f, Math.Round(Bands.At(old, f), 1) }).ToList()); } }); c.Named("Bands"); c.Width = 104;
            WrapPanel top = Ui.W(Lab("Graphic EQ:"), c, Ui.Btn("Flat", () => all(() => { foreach (double[] x in g.Pts) x[1] = 0; })).Margin(6, 0, 0, 0), Ui.Btn("Invert", () => all(() => { foreach (double[] x in g.Pts) x[1] = -x[1]; })).Margin(6, 0, 0, 0), Ui.Btn("Peak to 0 dB", () => all(() => { if (g.Pts.Count == 0) return; double mx = g.Pts.Max(x => x[1]); foreach (double[] x in g.Pts) x[1] = Math.Round(x[1] - mx, 2); })).Tip("Lower everything so nothing is boosted").Margin(6, 0, 0, 0), hint);
            return Ui.V(top, g.Margin(0, 6, 0, 0));
        }

        ToggleButton Tog(string s, bool on)
        {
            Tgl t = new Tgl(); t.Content = s; t.IsChecked = on; t.Margin(0, 0, 5, 0); t.MinWidth = 36;
            t.Toggled += delegate
            {
                List<string> x = line.Args.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList(); bool now = t.IsChecked == true; x.RemoveAll(q => q.Equals(s, StringComparison.OrdinalIgnoreCase)); if (now) { if (s == "all") x.Clear(); else x.RemoveAll(q => q.Equals("all", StringComparison.OrdinalIgnoreCase)); x.Add(s); }
                if (x.Count == 0) x.Add(line.Kind == Kind.Channel ? "all" : "post-mix"); Doc.Edit(line, line.Compose(line.Enabled, string.Join(" ", x)), null);
            }; return t;
        }
        FrameworkElement Channels()
        {
            WrapPanel w = Ui.W(Lab("Channels:")); List<string> cur = line.Args.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList(); foreach (string c in new[] { "all", "L", "R", "C", "LFE", "RL", "RR", "SL", "SR" }.Concat(cur).Distinct(StringComparer.OrdinalIgnoreCase)) w.Children.Add(Tog(c, cur.Contains(c, StringComparer.OrdinalIgnoreCase))); return w;
        }
        FrameworkElement Devices()
        {
            DockPanel d = new DockPanel(); Button b = null; b = Ui.Btn("Choose ▾", () =>
            {
                ContextMenu cm = new ContextMenu(); Action<string> set = a => Doc.Edit(line, line.Compose(line.Enabled, a), null); List<string> cur = line.Args.Split(';').Select(x => x.Trim()).Where(x => x != "").ToList(); MenuItem all = Ui.Item("All devices", () => set("all")); all.IsChecked = cur.Contains("all", StringComparer.OrdinalIgnoreCase); cm.Items.Add(all);
                foreach (bool inp in new[] { false, true }) { MenuItem h = Ui.Item(inp ? "Inputs" : "Outputs", null); h.IsEnabled = false; cm.Items.Add(h); foreach (AudioDevice x in Win.Devices.Where(q => q.Input == inp)) { AudioDevice a = x; string hit = cur.FirstOrDefault(p => !p.Equals("all", StringComparison.OrdinalIgnoreCase) && Analyzer.MatchDevice(p, a.Pattern)); MenuItem mi = Ui.Item(Ui.Esc(a.Name), () => { if (hit != null) cur.Remove(hit); else { cur.RemoveAll(q => q.Equals("all", StringComparison.OrdinalIgnoreCase)); cur.Add(a.Pattern.Replace(";", "")); } set(cur.Count == 0 ? "all" : string.Join("; ", cur)); }); mi.IsChecked = hit != null; cm.Items.Add(mi); } } Ui.Popup(b, cm);
            }).Margin(6, 0, 0, 0); DockPanel.SetDock(b, Dock.Right); d.Children.Add(b); d.Children.Add(Raw("Device:")); return d;
        }
        FrameworkElement Include()
        {
            string dir = Path.GetDirectoryName(Doc.Path ?? Env.MainConfig); List<string> f = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.txt").Select(Path.GetFileName).Where(x => !x.Equals(Doc.Name, StringComparison.OrdinalIgnoreCase)).ToList() : new List<string>(); string cur = f.FirstOrDefault(x => x.Equals(line.Args, StringComparison.OrdinalIgnoreCase)); if (cur == null) { cur = line.Args; f.Insert(0, cur); }
            ComboBox c = Ui.Combo(f, cur, o => Doc.Edit(line, line.Compose(line.Enabled, (string)o), null)); c.MinWidth = 220; c.Named("Included file"); string full = null; try { full = Path.Combine(dir, line.Args); } catch (ArgumentException) { }
            WrapPanel w = Ui.W(Lab("Include:"), c); if (full != null && File.Exists(full)) w.Children.Add(Ui.Btn("Open", () => Win.OpenFile(full)).Margin(6, 0, 0, 0)); else w.Children.Add(Ui.Text("File not found", "Warn").Margin(8, 0, 0, 0)); return w;
        }

        static readonly Dictionary<string, string> names = new Dictionary<string, string>();
        static string Product(string path)
        {
            string n; if (names.TryGetValue(path, out n)) return n; try { FileVersionInfo v = FileVersionInfo.GetVersionInfo(path); n = ((v.CompanyName ?? "").Trim() + " " + (v.ProductName ?? v.FileDescription ?? "").Trim()).Trim(); } catch (Exception) { return ""; } // only a caption, so any unreadable file simply has none
            names[path] = n; return n;
        }
        FrameworkElement Vst()
        {
            VstSpec v = VstSpec.Parse(line.Args); if (v == null) return Raw("VST plugin:"); bool ok = v.Library != "" && File.Exists(v.FullPath); ConfigLine l = line; ConfigDoc doc = Doc;
            Action<string> swap = lib => { VstSpec n = new VstSpec(); n.Library = lib; doc.Edit(l, l.Compose(l.Enabled, n.ToString()), null); };
            Button name = Ui.Btn(v.Library == "" ? "Choose plugin…" : Num.FileName(v.Library), () => Win.PickPlugin(swap)); name.ToolTip = "Swap for another plugin"; name.Res(Control.BackgroundProperty, "Input"); Button op = null;
            op = Ui.Btn("Options ▾", () =>
            {
                ContextMenu cm = new ContextMenu(); cm.Items.Add(Ui.Item("Copy settings", () => Win.CopyText(l.Args))); cm.Items.Add(Ui.Item("Paste settings", () => { VstSpec p = VstSpec.Parse(Win.ClipText().Trim()); if (p != null && Num.FileName(p.Library).Equals(Num.FileName(v.Library), StringComparison.OrdinalIgnoreCase)) { v.Rest = p.Rest; doc.Edit(l, l.Compose(l.Enabled, v.ToString()), null); } else Win.Say("The clipboard has no settings for this plugin.", true); }));
                cm.Items.Add(Ui.Item("Reset to default", () => swap(v.Library))); cm.Items.Add(new Separator()); MenuItem live = Ui.Item("Apply while tweaking", () => { Win.S.VstLive = !Win.S.VstLive; }); live.IsChecked = Win.S.VstLive; cm.Items.Add(live); cm.Items.Add(Ui.Item("Show file in folder", () => { if (ok) Process.Start("explorer.exe", "/select,\"" + v.FullPath + "\""); })); Ui.Popup(op, cm);
            }).Margin(6, 0, 0, 0);
            Button panel = Ui.Btn("Open panel", () => Win.OpenVst(doc, l)); panel.IsEnabled = ok; panel.Margin(6, 0, 0, 0); string prod = ok ? Product(v.FullPath) : "";
            return Ui.V(Ui.W(Lab("VST plugin:"), name, op, panel), ok ? (prod == "" ? (UIElement)new StackPanel() : Ui.Text(prod, "Muted").Margin(0, 4, 0, 0)) : Ui.Text(v.Library == "" ? "No plugin chosen yet" : "Plugin file is missing, so this row does nothing", "Warn").Margin(0, 4, 0, 0));
        }
    }
}
