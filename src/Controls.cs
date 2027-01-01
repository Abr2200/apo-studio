using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ApoStudio
{
    /// Toggles that also react when a screen reader or automation tool switches them, not only to clicks.
    public class Tgl : ToggleButton { public event Action Toggled; public Tgl() { SetResourceReference(StyleProperty, typeof(ToggleButton)); } protected override void OnToggle() { base.OnToggle(); if (Toggled != null) Toggled(); } }
    public class Chk : CheckBox { public event Action Toggled; public Chk() { SetResourceReference(StyleProperty, typeof(CheckBox)); } protected override void OnToggle() { base.OnToggle(); if (Toggled != null) Toggled(); } }

    public static class Ui
    {
        public static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        public static T Res<T>(this T e, DependencyProperty p, string key) where T : FrameworkElement { e.SetResourceReference(p, key); return e; }
        public static T Margin<T>(this T e, double l, double t, double r, double b) where T : FrameworkElement { e.Margin = new Thickness(l, t, r, b); return e; }
        public static T Tip<T>(this T e, string tip) where T : FrameworkElement { e.ToolTip = tip; AutomationProperties.SetName(e, tip); return e; }
        public static T Named<T>(this T e, string n) where T : FrameworkElement { AutomationProperties.SetName(e, n); return e; }
        public static TextBlock Text(string s, string brush = "Text", double size = 12, bool bold = false)
        { TextBlock t = new TextBlock(); t.Text = s; t.FontSize = size; t.VerticalAlignment = VerticalAlignment.Center; if (bold) t.FontWeight = FontWeights.SemiBold; return t.Res(TextBlock.ForegroundProperty, brush); }
        public static TextBlock Wrap(string s, string brush = "Muted") { TextBlock t = Text(s, brush); t.TextWrapping = TextWrapping.Wrap; return t; }
        public static Button Btn(string s, Action a, string style = null)
        { Button b = new Button(); b.Content = s; if (a != null) b.Click += delegate { a(); }; if (style != null) b.SetResourceReference(FrameworkElement.StyleProperty, style); b.VerticalAlignment = VerticalAlignment.Center; return b; }
        public static TextBlock Glyph(string g, double size = 14) { TextBlock t = new TextBlock(); t.Text = g; t.FontFamily = IconFont; t.FontSize = size; t.HorizontalAlignment = HorizontalAlignment.Center; return t; }
        public static Button Icon(string g, string tip, Action a, double size = 14) { Button b = Btn("", a, "Ghost"); b.Content = Glyph(g, size); return b.Tip(tip); }
        public static CheckBox Check(string s, bool v, Action<bool> a) { Chk c = new Chk(); c.Content = s; c.IsChecked = v; c.VerticalAlignment = VerticalAlignment.Center; c.Toggled += delegate { a(c.IsChecked == true); }; return c; }
        public static ComboBox Combo(IEnumerable<object> items, object sel, Action<object> a)
        { ComboBox c = new ComboBox(); foreach (object o in items) c.Items.Add(o); c.SelectedItem = sel; c.VerticalAlignment = VerticalAlignment.Center; c.SelectionChanged += delegate { if (c.SelectedItem != null) a(c.SelectedItem); }; return c; }
        public static StackPanel H(params UIElement[] e) { StackPanel s = new StackPanel(); s.Orientation = Orientation.Horizontal; foreach (UIElement x in e) s.Children.Add(x); return s; }
        public static StackPanel V(params UIElement[] e) { StackPanel s = new StackPanel(); foreach (UIElement x in e) s.Children.Add(x); return s; }
        public static WrapPanel W(params UIElement[] e) { WrapPanel s = new WrapPanel(); foreach (UIElement x in e) s.Children.Add(x); return s; }
        public static MenuItem Item(string h, Action a, string key = null) { MenuItem m = new MenuItem(); m.Header = h; if (key != null) m.InputGestureText = key; if (a != null) m.Click += delegate { a(); }; return m; }
        public static MenuItem Sub(string h, params object[] items) { MenuItem m = Item(h, null); foreach (object o in items) m.Items.Add(o); return m; }
        /// File names may contain "_", which menus would swallow as an access key.
        public static string Esc(string s) { return s.Replace("_", "__"); }
        public static Action<ContextMenu> PopupHook; // set by the stress test
        public static void Popup(UIElement at, ContextMenu m) { if (PopupHook != null) { PopupHook(m); return; } m.PlacementTarget = at; m.Placement = PlacementMode.Bottom; m.IsOpen = true; }
        public static TextBox Box(string text, Action<string> commit, double width = double.NaN)
        {
            TextBox t = new TextBox(); t.Text = text; t.Width = width; t.VerticalAlignment = VerticalAlignment.Center; string last = text;
            Action go = delegate { if (t.Text != last) { last = t.Text; commit(t.Text); } };
            t.LostKeyboardFocus += delegate { go(); }; t.KeyDown += (s, e) => { if (e.Key == Key.Enter) { go(); e.Handled = true; } else if (e.Key == Key.Escape) { t.Text = last; e.Handled = true; } };
            t.Tag = (Action<string>)(v => { last = v; t.Text = v; }); return t;
        }
        /// Search box with a hint. Esc clears it, Enter runs "go".
        public static Grid Finder(string hint, string text, Action<string> changed, Action go)
        {
            Grid g = new Grid(); TextBox t = new TextBox(); t.Text = text; t.MinHeight = 32; t.FontSize = 13; t.Padding = new Thickness(28, 0, 4, 0); t.VerticalContentAlignment = VerticalAlignment.Center; t.Named(hint); TextBlock i = Glyph("\uE721", 13), h = Text(hint, "Muted", 13); i.Res(TextBlock.ForegroundProperty, "Muted"); i.HorizontalAlignment = h.HorizontalAlignment = HorizontalAlignment.Left; i.VerticalAlignment = VerticalAlignment.Center; i.Margin(10, 0, 0, 0); h.Margin(32, 0, 0, 0); i.IsHitTestVisible = h.IsHitTestVisible = false;
            Action show = () => h.Visibility = t.Text == "" ? Visibility.Visible : Visibility.Collapsed; show(); t.TextChanged += delegate { show(); changed(t.Text); }; t.KeyDown += (s, e) => { if (e.Key == Key.Escape && t.Text != "") { t.Text = ""; e.Handled = true; } else if (e.Key == Key.Enter && go != null) { go(); e.Handled = true; } }; g.Children.Add(t); g.Children.Add(i); g.Children.Add(h); g.Tag = t; return g;
        }
        /// In simple view a card that is not needed every day shows only its title until it is clicked. What was opened stays open.
        public static FrameworkElement Fold(this FrameworkElement card, Settings set)
        {
            Border b = card as Border; StackPanel s = b == null ? null : b.Child as StackPanel; if (!set.Simple || s == null || s.Children.Count < 2) return card; string title = ((TextBlock)s.Children[0]).Text; s.Children.RemoveAt(0); List<UIElement> rest = s.Children.Cast<UIElement>().ToList();
            TextBlock arrow = Glyph("", 11), t = Text(title, "Text", 15, true); arrow.VerticalAlignment = VerticalAlignment.Center; DockPanel d = new DockPanel(); DockPanel.SetDock(arrow, Dock.Right); d.Children.Add(arrow); d.Children.Add(t); Button h = new Button { Content = d, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(16, 11, 16, 11), Margin = new Thickness(-16, -13, -16, -15) }; h.SetResourceReference(FrameworkElement.StyleProperty, "Ghost"); s.Children.Insert(0, h);
            Action<bool> show = on => { foreach (UIElement e in rest) e.Visibility = on ? Visibility.Visible : Visibility.Collapsed; arrow.Text = on ? "\uE70E" : "\uE70D"; h.Named((on ? "Close " : "Open ") + title); h.Margin = new Thickness(-16, -13, -16, on ? 0 : -15); };
            h.Click += delegate { bool on = !set.Unfolded.Contains(title); if (on) set.Unfolded.Add(title); else set.Unfolded.Remove(title); show(on); if (MainWindow.I != null) MainWindow.I.SaveSettings(); }; b.Tag = (Action)(() => { if (!set.Unfolded.Contains(title)) set.Unfolded.Add(title); show(true); }); show(set.Unfolded.Contains(title)); return card;
        }
        public static Border Card(string title, string sub, UIElement body)
        {
            StackPanel s = V(Text(title, "Text", 15, true)); if (sub != null) s.Children.Add(Wrap(sub).Margin(0, 3, 0, 0)); if (body != null) { ((FrameworkElement)body).Margin(0, 12, 0, 0); s.Children.Add(body); }
            Border b = new Border(); b.Menu(m => { if (MainWindow.I != null) MainWindow.I.CardMenu(b, m); }); b.Uid = title; b.Child = s; b.BorderThickness = new Thickness(1); b.Padding = new Thickness(16, 13, 16, 15); b.Margin = new Thickness(0, 0, 0, 10);
            return b.Res(Border.BackgroundProperty, "Panel").Res(Border.BorderBrushProperty, "Line").Res(Border.CornerRadiusProperty, "Corner");
        }
        public static FormattedText Fmt(FrameworkElement e, string s, double size, Brush b) { return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, b, 1.0); }
        public static Brush Br(this FrameworkElement e, string k) { return e.TryFindResource(k) as Brush ?? Brushes.Gray; }
        public static string Hz(double f) { return f >= 1000 ? Num.F(f / 1000, f >= 10000 ? 1 : 2) + " kHz" : Num.F(f, f < 100 ? 1 : 0) + " Hz"; }
    }

    /// Dial: drag up/down, wheel, arrow keys, double-click to reset. Shift = fine.
    public class Knob : FrameworkElement
    {
        public double Min, Max, Default, Value; public bool Log; public event Action<double> Moved; Point from; double start;
        public Knob() { Width = Height = 34; Cursor = Cursors.SizeNS; Focusable = true; }
        double T { get { double t = Log ? Math.Log(Value / Min) / Math.Log(Max / Min) : (Value - Min) / (Max - Min); return Num.Clamp(t, 0, 1); } }
        double V(double t) { t = Num.Clamp(t, 0, 1); return Log ? Min * Math.Pow(Max / Min, t) : Min + (Max - Min) * t; }
        public void Show(double v) { Value = v; InvalidateVisual(); }
        void Go(double v) { v = Num.Clamp(v, Min, Max); if (v == Value) return; Show(v); if (Moved != null) Moved(v); }
        protected override void OnRender(DrawingContext d)
        {
            double r = Width / 2 - 3; Point c = new Point(Width / 2, Height / 2);
            d.DrawEllipse(Brushes.Transparent, null, c, r + 3, r + 3); d.DrawEllipse(this.Br("Btn"), new Pen(IsKeyboardFocused ? this.Br("Accent") : this.Br("Line"), 1), c, r - 4, r - 4);
            Arc(d, c, r, 0, 1, new Pen(this.Br("Line"), 3)); double zero = !Log && Min < 0 && Max > 0 ? -Min / (Max - Min) : 0; double t = T; Arc(d, c, r, Math.Min(zero, t), Math.Max(zero, t), new Pen(this.Br("Accent"), 3));
            d.DrawLine(new Pen(this.Br("Text"), 2), P(c, r * 0.25, t), P(c, r - 6, t));
        }
        static Point P(Point c, double r, double t) { double a = (135 + 270 * t) * Math.PI / 180; return new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a)); }
        static void Arc(DrawingContext d, Point c, double r, double a, double b, Pen p)
        {
            if (b - a < 0.002) return; StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext x = g.Open()) { x.BeginFigure(P(c, r, a), false, false); x.ArcTo(P(c, r, b), new Size(r, r), 0, (b - a) * 270 > 180, SweepDirection.Clockwise, true, false); }
            g.Freeze(); d.DrawGeometry(null, p, g);
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); if (e.ClickCount == 2) Go(Default); else { from = e.GetPosition(this); start = T; CaptureMouse(); } e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Go(V(start + (from.Y - e.GetPosition(this).Y) / (Keyboard.Modifiers == ModifierKeys.Shift ? 900.0 : 180.0))); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ReleaseMouseCapture(); }
        protected override void OnMouseWheel(MouseWheelEventArgs e) { if (!IsKeyboardFocused) return; Go(V(T + Math.Sign(e.Delta) * (Keyboard.Modifiers == ModifierKeys.Shift ? 0.002 : 0.01))); e.Handled = true; }
        protected override void OnKeyDown(KeyEventArgs e) { int s = e.Key == Key.Up || e.Key == Key.Right ? 1 : e.Key == Key.Down || e.Key == Key.Left ? -1 : 0; if (s == 0) return; Go(V(T + s * 0.01)); e.Handled = true; }
        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { InvalidateVisual(); }
        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { InvalidateVisual(); }
    }

    public class NumField : StackPanel
    {
        readonly Knob knob = new Knob(); readonly TextBox box; readonly int digits;
        public NumField(string label, string unit, double min, double max, double value, double def, bool log, int digits, Action<double> change)
        {
            Orientation = Orientation.Horizontal; Margin = new Thickness(0, 0, 14, 0); this.digits = digits;
            if (label != "") Children.Add(Ui.Text(label).Margin(0, 0, 5, 0));
            knob.Min = min; knob.Max = max; knob.Default = def; knob.Log = log; knob.Value = value; knob.Named(label + " dial"); Children.Add(knob);
            box = Ui.Box(Num.F(value, digits), s => { double v; if (Num.Try(s, out v) && (!log || v > 0) && (min < 0 || v >= 0)) { knob.Show(v); change(v); } SetText(knob.Value); }, 62); box.TextAlignment = TextAlignment.Right; box.Margin(5, 0, 4, 0); box.Named(label); Children.Add(box);
            if (unit != "") Children.Add(Ui.Text(unit, "Muted"));
            knob.Moved += v => { double r = Math.Round(v, log ? (v < 100 ? 1 : 0) : digits > 2 ? 3 : 1); if (log && digits > 2) r = Math.Round(v, 3); SetText(r); change(r); };
        }
        void SetText(double v) { ((Action<string>)box.Tag)(Num.F(v, digits)); }
        public void Show(double v) { knob.Show(v); SetText(v); }
    }

    /// Slider + number, used on the Audio and Settings pages.
    public class SliderRow : Grid
    {
        readonly Slider s = new Slider(); readonly TextBox box; bool quiet;
        public SliderRow(string label, string unit, double min, double max, double value, double def, double step, Action<double> change, double labelW = 130, bool twice = true)
        {
            Margin = new Thickness(0, 3, 0, 3); foreach (GridLength w in new[] { new GridLength(labelW), new GridLength(1, GridUnitType.Star), new GridLength(62), new GridLength(30) }) { ColumnDefinition c = new ColumnDefinition(); c.Width = w; ColumnDefinitions.Add(c); }
            int digits = step >= 1 ? 0 : step >= 0.1 ? 1 : 2; TextBlock l = Ui.Text(label); Children.Add(l); s.Minimum = min; s.Maximum = max; s.Value = value; s.SmallChange = step; s.LargeChange = step * 10; s.Margin(0, 0, 10, 0); s.Named(label); SetColumn(s, 1); Children.Add(s);
            Func<double, double> snap = v => Num.Clamp(Math.Round(Math.Round(v / step) * step, 6), min, max); if (twice) s.ToolTip = "Double-click to reset"; if (twice) s.PreviewMouseDoubleClick += delegate { Dispatcher.BeginInvoke((Action)delegate { s.Value = def; }); };
            box = Ui.Box(Num.F(value, digits), t => { double v; if (Num.Try(t, out v)) s.Value = snap(v); ((Action<string>)box.Tag)(Num.F(snap(s.Value), digits)); }); box.TextAlignment = TextAlignment.Right; box.Named(label + " value"); SetColumn(box, 2); Children.Add(box);
            TextBlock u = Ui.Text(unit, "Muted").Margin(5, 0, 0, 0); SetColumn(u, 3); Children.Add(u);
            Func<double, string> say = v => Num.F(v, digits) + (unit == "" ? "" : unit == "%" ? "%" : " " + unit); this.Menu(m =>
            {
                m.Add("Back to normal (" + say(def) + ")", () => s.Value = def); m.Add("Lowest (" + say(min) + ")", () => s.Value = min); m.Add("Highest (" + say(max) + ")", () => s.Value = max); if (MainWindow.I == null) return; m.Line(); m.Add("Copy value", () => MainWindow.I.CopyText(Num.F(snap(s.Value), digits))); m.Add("Paste value", () => { double v; if (Num.Try(MainWindow.I.ClipText().Trim(), out v)) s.Value = snap(v); else MainWindow.I.Say("There is no number to paste."); });
            });
            s.ValueChanged += delegate { double v = Math.Round(s.Value / step) * step; ((Action<string>)box.Tag)(Num.F(v, digits)); if (!quiet) change(v); };
        }
        public void Show(double v) { if (s.IsMouseCaptureWithin || box.IsKeyboardFocused) return; quiet = true; s.Value = v; quiet = false; }
    }

    public class Meter : FrameworkElement
    {
        double v, hold; public Meter() { Height = 10; MinWidth = 80; }
        public void Push(double peak) { double db = peak <= 0.00001 ? -60 : Math.Max(-60, 20 * Math.Log10(peak)); double t = (db + 60) / 60, nv = Math.Max(t, v - 0.03), nh = Math.Max(t, hold - 0.006); if (nv == v && nh == hold) return; v = nv; hold = nh; InvalidateVisual(); }
        protected override void OnRender(DrawingContext d)
        {
            Rect r = new Rect(0, 0, ActualWidth, ActualHeight); d.DrawRoundedRectangle(this.Br("InputSolid"), null, r, 3, 3); d.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth * v, ActualHeight)));
            d.DrawRoundedRectangle(this.Br("Good"), null, r, 3, 3); d.DrawRectangle(this.Br("Warn"), null, new Rect(ActualWidth * 0.95, 0, ActualWidth * 0.05, ActualHeight)); d.Pop();
            if (hold > 0.01) d.DrawRectangle(this.Br("Text"), null, new Rect(Math.Min(ActualWidth - 2, ActualWidth * hold), 0, 2, ActualHeight));
        }
    }

    public abstract class GraphBase : FrameworkElement
    {
        protected double YMax = 15, YMin = -15, FMin = 10, FMax = 22000; protected const double L = 34, B = 18, T = 6, R = 8;
        protected double PW { get { return Math.Max(1, ActualWidth - L - R); } } protected double PH { get { return Math.Max(1, ActualHeight - T - B); } }
        protected double X(double f) { return L + PW * Math.Log(f / FMin) / Math.Log(FMax / FMin); }
        protected double Y(double db) { return T + PH * (YMax - db) / (YMax - YMin); }
        protected double Fr(double x) { return FMin * Math.Pow(FMax / FMin, Num.Clamp((x - L) / PW, 0, 1)); }
        protected double Db(double y) { return YMax - (y - T) / PH * (YMax - YMin); }
        protected void GridLines(DrawingContext d)
        {
            d.DrawRectangle(this.Br("Input"), null, new Rect(0, 0, ActualWidth, ActualHeight)); Pen p = new Pen(this.Br("GridLine"), 1), strong = new Pen(this.Br("Muted"), 1); p.Freeze();
            GuidelineSet gs = new GuidelineSet(); for (double e = 10; e <= 10000; e *= 10) for (int i = 1; i < 10; i++) gs.GuidelinesX.Add(X(e * i) + 0.5); d.PushGuidelineSet(gs);
            for (double e = 10; e <= 10000; e *= 10) for (int i = 1; i < 10; i++) { double f = e * i; if (f < FMin || f > FMax) continue; d.DrawLine(p, new Point(X(f), T), new Point(X(f), T + PH)); if (i == 1 || i == 2 || i == 5) { FormattedText t = Ui.Fmt(this, f >= 1000 ? f / 1000 + "k" : f.ToString(), 11, this.Br("Muted")); double tx = X(f) - t.Width / 2; if (tx + t.Width < ActualWidth) d.DrawText(t, new Point(tx, T + PH + 2)); } }
            d.Pop(); double range = YMax - YMin, step = 1; foreach (double s in new double[] { 1, 3, 5, 10, 20, 40 }) { step = s; if (PH / (range / s) >= 20) break; }
            for (double v = Math.Ceiling(YMin / step) * step; v <= YMax + 0.01; v += step) { double y = Math.Round(Y(v)) + 0.5; d.DrawLine(Math.Abs(v) < 0.01 ? strong : p, new Point(L, y), new Point(L + PW, y)); FormattedText t = Ui.Fmt(this, Num.F(v, 0), 11, this.Br("Muted")); if (y - t.Height / 2 >= -3) d.DrawText(t, new Point(L - 6 - t.Width, y - t.Height / 2)); }
        }
        protected void Label(DrawingContext d, Point at, string s)
        {
            FormattedText t = Ui.Fmt(this, s, 12, this.Br("Text")); double x = Num.Clamp(at.X + 14, 0, Math.Max(0, ActualWidth - t.Width - 12)), y = Num.Clamp(at.Y - 28, 2, Math.Max(2, ActualHeight - t.Height - 8));
            d.DrawRoundedRectangle(this.Br("Solid"), new Pen(this.Br("Line"), 1), new Rect(x, y, t.Width + 12, t.Height + 6), 4, 4); d.DrawText(t, new Point(x + 6, y + 3));
        }
    }

    /// Drag the points of a GraphicEQ line. Custom mode also lets points be added, moved sideways and removed.
    public class GraphicEqView : GraphBase
    {
        public List<double[]> Pts = new List<double[]>(); public bool Custom; public event Action Edited; int hot = -1, drag = -1; Point mouse;
        public GraphicEqView() { Height = 190; FMin = 18; Focusable = true; this.Named("Graphic EQ. Drag points up or down."); Range(); }
        public double Least = 15; public void Range() { double m = Pts.Count == 0 ? 0 : Pts.Max(p => Math.Abs(p[1])); YMax = Math.Min(200, Math.Max(Least, Math.Ceiling(m / 5) * 5 + (m > 15 ? 5 : 0))); YMin = -YMax; }
        protected override void OnRender(DrawingContext d)
        {
            GridLines(d); if (Pts.Count == 0) return; if (hot >= Pts.Count) hot = -1; StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open()) { c.BeginFigure(new Point(L, Y(Pts[0][1])), false, false); foreach (double[] p in Pts) c.LineTo(new Point(X(p[0]), Y(p[1])), true, true); c.LineTo(new Point(L + PW, Y(Pts[Pts.Count - 1][1])), true, true); }
            d.PushClip(new RectangleGeometry(new Rect(L, 0, PW + R, ActualHeight))); d.DrawGeometry(null, new Pen(this.Br("CurveLine"), 1.5), g);
            double r = Pts.Count > 60 ? 2 : 5; for (int i = 0; i < Pts.Count; i++) d.DrawEllipse(i == hot ? this.Br("Text") : this.Br("Accent"), i == hot ? new Pen(this.Br("Accent"), 2) : null, new Point(X(Pts[i][0]), Y(Pts[i][1])), i == hot ? 6 : r, i == hot ? 6 : r);
            d.Pop(); if (hot >= 0) Label(d, mouse, Ui.Hz(Pts[hot][0]) + "   " + Num.F(Pts[hot][1], 1) + " dB");
        }
        int Hit(Point p) { int b = -1; double bd = Custom ? 14 : 1e9; for (int i = 0; i < Pts.Count; i++) { double dx = X(Pts[i][0]) - p.X, dy = Y(Pts[i][1]) - p.Y, q = Custom ? Math.Sqrt(dx * dx + dy * dy) : Math.Abs(dx); if (q < bd) { bd = q; b = i; } } return b; }
        void Fire() { InvalidateVisual(); if (Edited != null) Edited(); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            mouse = e.GetPosition(this); if (drag >= Pts.Count) drag = -1; if (drag < 0) { hot = Hit(mouse); InvalidateVisual(); return; }
            double[] p = Pts[drag]; p[1] = Math.Round(Num.Clamp(Db(mouse.Y), YMin, YMax), 1);
            if (Custom) { double lo = drag > 0 ? Pts[drag - 1][0] * 1.005 : 5, hi = drag < Pts.Count - 1 ? Pts[drag + 1][0] / 1.005 : 22000; p[0] = Math.Round(Num.Clamp(Fr(mouse.X), lo, Math.Max(lo, hi)), 1); } Fire();
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            mouse = e.GetPosition(this); int h = Hit(mouse); e.Handled = true;
            if (h < 0 && Custom && e.ClickCount == 2) { double[] n = { Math.Round(Fr(mouse.X), 1), Math.Round(Num.Clamp(Db(mouse.Y), YMin, YMax), 1) }; h = Pts.TakeWhile(p => p[0] < n[0]).Count(); Pts.Insert(h, n); hot = h; Fire(); }
            if (h >= 0) { drag = hot = h; CaptureMouse(); if (e.ClickCount == 1 || Custom) OnMouseMove(e); else { Pts[h][1] = 0; drag = -1; ReleaseMouseCapture(); Fire(); } }
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { drag = -1; ReleaseMouseCapture(); } protected override void OnLostMouseCapture(MouseEventArgs e) { drag = -1; base.OnLostMouseCapture(e); }
        bool ate; /* a point took this click, so no menu */ protected override void OnContextMenuOpening(ContextMenuEventArgs e) { if (ate) e.Handled = true; ate = false; base.OnContextMenuOpening(e); }
        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e) { Point at = e.GetPosition(this); int h = Hit(at); if (h >= 0 && (new Point(X(Pts[h][0]), Y(Pts[h][1])) - at).Length > 14) h = -1; /* the menu opens next to a point, not on it */ ate = h >= 0 || drag >= 0; if (h < 0 || drag >= 0) return; e.Handled = true; if (Custom && Pts.Count > 1) { Pts.RemoveAt(h); hot = -1; } else Pts[h][1] = 0; Fire(); }
        protected override void OnMouseLeave(MouseEventArgs e) { if (drag < 0) { hot = -1; InvalidateVisual(); } }
    }

    /// Analysis graph. Filters of the open file appear as handles that can be dragged.
    public class ResponseGraph : GraphBase
    {
        public class Handle { public ConfigLine Line; public FilterSpec Spec; }
        public Curve Data, Measured; public List<Handle> Handles = new List<Handle>(); public Action<ConfigLine, FilterSpec> Change; public Action<double, double> AddAt; int hot = -1, drag = -1; Point mouse; bool over;
        public ResponseGraph() { ClipToBounds = true; this.Named("Frequency response graph"); }
        Curve Main { get { return Measured ?? Data; } }
        public void Refresh()
        {
            if (drag < 0 && Main != null && Main.Db.Length > 0)
            {
                IEnumerable<double> v = Main.Db.Where((x, i) => Main.F[i] >= 20 && Main.F[i] <= 20000); if (Data != null) v = v.Concat(Data.Db.Where((x, i) => Data.F[i] >= 20 && Data.F[i] <= 20000)); v = v.Concat(Handles.Select(h => h.Spec.Gain ?? 0));
                YMax = Num.Clamp(Math.Ceiling((v.Max() + 3) / 5) * 5, 15, 90); YMin = Num.Clamp(Math.Floor((v.Min() - 3) / 5) * 5, -60, -15);
            }
            InvalidateVisual();
        }
        StreamGeometry Geo(Curve c, bool fill)
        {
            StreamGeometry g = new StreamGeometry(); using (StreamGeometryContext x = g.Open()) { x.BeginFigure(fill ? new Point(X(c.F[0]), Y(0)) : new Point(X(c.F[0]), Y(c.Db[0])), fill, fill); for (int i = 0; i < c.F.Length; i++) x.LineTo(new Point(X(c.F[i]), Y(c.Db[i])), !fill, true); if (fill) x.LineTo(new Point(X(c.F[c.F.Length - 1]), Y(0)), false, false); }
            g.Freeze(); return g;
        }
        protected override void OnRender(DrawingContext d)
        {
            if (hot >= Handles.Count) hot = -1; GridLines(d); Curve m = Main; if (m == null || m.Db.Length == 0) return; double y0 = Num.Clamp(Y(0), T, T + PH); d.PushClip(new RectangleGeometry(new Rect(L, T, PW, PH))); StreamGeometry f = Geo(m, true);
            d.PushClip(new RectangleGeometry(new Rect(L, T, PW, y0 - T))); d.DrawGeometry(this.Br("CurveHigh"), null, f); d.Pop();
            d.PushClip(new RectangleGeometry(new Rect(L, y0, PW, T + PH - y0))); d.DrawGeometry(this.Br("CurveLow"), null, f); d.Pop();
            if (Measured != null && Data != null && Handles.Count > 0) { Pen q = new Pen(this.Br("Accent"), 1.2); q.DashStyle = DashStyles.Dash; d.DrawGeometry(null, q, Geo(Data, false)); }
            d.DrawGeometry(null, new Pen(this.Br("CurveLine"), 1.6), Geo(m, false)); d.Pop();
            for (int i = 0; i < Handles.Count; i++) { Point p = At(Handles[i]); d.DrawEllipse(this.Br("Solid"), new Pen(this.Br(i == hot ? "Text" : "Accent"), i == hot ? 3 : 2), p, 8, 8); FormattedText t = Ui.Fmt(this, (i + 1).ToString(), 10, this.Br("Text")); d.DrawText(t, new Point(p.X - t.Width / 2, p.Y - t.Height / 2)); }
            if (hot >= 0) { FilterSpec s = Handles[hot].Spec; Label(d, mouse, Ui.Hz(s.Freq) + (s.HasGain ? "   " + Num.F(s.Gain ?? 0, 1) + " dB" : "") + (s.Q.HasValue ? (s.Bw ? "   BW " : "   Q ") + Num.F(s.Q.Value) : "")); }
            else if (over && mouse.X > L && mouse.X < L + PW) { double fr = Fr(mouse.X); int k = 0; while (k < m.F.Length - 1 && m.F[k] < fr) k++; d.DrawLine(new Pen(this.Br("Muted"), 1), new Point(mouse.X, T), new Point(mouse.X, T + PH)); Label(d, mouse, Ui.Hz(fr) + "   " + Num.F(m.Db[k], 1) + " dB"); }
        }
        Point At(Handle h) { return new Point(Num.Clamp(X(Math.Max(FMin, h.Spec.Freq)), L, L + PW), Num.Clamp(Y(h.Spec.HasGain ? h.Spec.Gain ?? 0 : 0), T + 8, T + PH - 8)); }
        int Hit(Point p) { int b = -1; double bd = 14; for (int i = 0; i < Handles.Count; i++) { double q = (At(Handles[i]) - p).Length; if (q < bd) { bd = q; b = i; } } return b; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            mouse = e.GetPosition(this); over = true;
            if (drag >= 0 && drag < Handles.Count) { Handle h = Handles[drag]; double f = Num.Clamp(Fr(mouse.X), 10, 22000); h.Spec.Freq = Math.Round(f, f < 100 ? 1 : 0); if (h.Spec.HasGain) h.Spec.Gain = Math.Round(Num.Clamp(Db(mouse.Y), YMin, YMax), 1); Change(h.Line, h.Spec); }
            else hot = Hit(mouse); InvalidateVisual();
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { mouse = e.GetPosition(this); int h = Hit(mouse); if (h >= 0) { hot = drag = h; CaptureMouse(); } else if (e.ClickCount == 2 && AddAt != null) AddAt(Math.Round(Fr(mouse.X)), Math.Round(Db(mouse.Y), 1)); e.Handled = true; }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { drag = -1; ReleaseMouseCapture(); Refresh(); } protected override void OnLostMouseCapture(MouseEventArgs e) { if (drag >= 0) { drag = -1; Refresh(); } base.OnLostMouseCapture(e); }
        protected override void OnMouseLeave(MouseEventArgs e) { over = false; if (drag < 0) hot = -1; InvalidateVisual(); }
        protected override void OnMouseWheel(MouseWheelEventArgs e) { if (hot < 0 || hot >= Handles.Count) return; Handle h = Handles[hot]; h.Spec.Q = Math.Round(Num.Clamp((h.Spec.Q ?? h.Spec.DefaultQ) * (e.Delta > 0 ? 1.1 : 1 / 1.1), 0.05, 50), 3); Change(h.Line, h.Spec); InvalidateVisual(); e.Handled = true; }
    }

    /// Colour swatch that opens a picker.
    public class ColorButton : Button
    {
        string hex; readonly Action<string> change; readonly Border sw = new Border();
        public ColorButton(string label, string hex, Action<string> change)
        {
            this.hex = hex; this.change = change; sw.Width = 22; sw.Height = 22; sw.CornerRadius = new CornerRadius(4); sw.BorderThickness = new Thickness(1); sw.Res(Border.BorderBrushProperty, "Muted"); Content = Ui.H(sw, Ui.Text(label).Margin(9, 0, 0, 0)); Width = 172; HorizontalContentAlignment = HorizontalAlignment.Left; Margin = new Thickness(0, 0, 8, 8); this.Named(label + " color"); Paint(); Click += delegate { Open(); }; SetResourceReference(StyleProperty, typeof(Button));
        }
        void Paint() { sw.Background = new SolidColorBrush(Theming.Col(hex, Colors.Gray)); }
        static void ToHsv(Color c, out double h, out double s, out double v) { double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)), d = mx - mn; v = mx; s = mx == 0 ? 0 : d / mx; h = d == 0 ? 0 : mx == r ? ((g - b) / d + 6) % 6 : mx == g ? (b - r) / d + 2 : (r - g) / d + 4; h *= 60; }
        static Color FromHsv(double h, double s, double v) { double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c, r = 0, g = 0, b = 0; int i = (int)(h / 60) % 6; if (i == 0) { r = c; g = x; } else if (i == 1) { r = x; g = c; } else if (i == 2) { g = c; b = x; } else if (i == 3) { g = x; b = c; } else if (i == 4) { r = x; b = c; } else { r = c; b = x; } return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255)); }
        void Open()
        {
            Popup p = new Popup(); p.PlacementTarget = this; p.StaysOpen = false; p.AllowsTransparency = true; double h, s, v; ToHsv(Theming.Col(hex, Colors.Gray), out h, out s, out v);
            Grid sv = new Grid(); sv.Width = 220; sv.Height = 140; sv.Cursor = Cursors.Cross; Rectangle a = new Rectangle(), b = new Rectangle(), c = new Rectangle(); b.Fill = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0); c.Fill = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90); Canvas dots = new Canvas(); Ellipse dot = new Ellipse(); dot.Width = dot.Height = 12; dot.Stroke = Brushes.White; dot.StrokeThickness = 2; dots.Children.Add(dot); sv.Children.Add(a); sv.Children.Add(b); sv.Children.Add(c); sv.Children.Add(dots);
            Slider hue = new Slider(); hue.Maximum = 359.9; hue.Value = h; hue.Margin = new Thickness(0, 8, 0, 8); hue.Named("Hue"); TextBox box = null; bool busy = false;
            Action<bool> show = send => { busy = true; a.Fill = new SolidColorBrush(FromHsv(h, 1, 1)); Canvas.SetLeft(dot, s * 220 - 6); Canvas.SetTop(dot, (1 - v) * 140 - 6); hue.Value = h; if (send) { hex = Theming.Hex(FromHsv(h, s, v)); Paint(); change(hex); } ((Action<string>)box.Tag)(hex); busy = false; };
            box = Ui.Box(hex, t => { if (!t.StartsWith("#")) t = "#" + t; if (t.Length == 7 && t.Skip(1).All(Uri.IsHexDigit)) { ToHsv(Theming.Col(t, Colors.Gray), out h, out s, out v); show(true); } else ((Action<string>)box.Tag)(hex); }, 90); box.Named("Hex code");
            Action<Point> pick = q => { s = Num.Clamp(q.X / 220, 0, 1); v = 1 - Num.Clamp(q.Y / 140, 0, 1); show(true); };
            sv.MouseLeftButtonDown += (o, e) => { sv.CaptureMouse(); pick(e.GetPosition(sv)); e.Handled = true; }; sv.MouseMove += (o, e) => { if (sv.IsMouseCaptured) pick(e.GetPosition(sv)); }; sv.MouseLeftButtonUp += delegate { sv.ReleaseMouseCapture(); }; hue.ValueChanged += delegate { if (!busy) { h = hue.Value; show(true); } };
            WrapPanel w = new WrapPanel(); w.Width = 220; w.Margin = new Thickness(0, 8, 0, 0); foreach (string x in new[] { "#FF4D67", "#FF9248", "#FFD24D", "#5BD68A", "#4CC2FF", "#6E7BFF", "#B78CFF", "#FF7AC6", "#FFFFFF", "#808080", "#000000" }) { string z = x; Button k = Ui.Btn("", () => { ToHsv(Theming.Col(z, Colors.Gray), out h, out s, out v); show(true); }); k.Width = 18; k.MinHeight = k.Height = 18; k.Padding = new Thickness(0); k.Margin = new Thickness(0, 0, 2, 0); k.Background = new SolidColorBrush(Theming.Col(z, Colors.Gray)); k.Named(z); w.Children.Add(k); }
            Border bd = new Border(); bd.Padding = new Thickness(12); bd.BorderThickness = new Thickness(1); bd.Child = Ui.V(sv, hue, box, w); bd.Res(Border.BackgroundProperty, "Solid").Res(Border.BorderBrushProperty, "Line"); p.Child = bd; show(false); p.IsOpen = true;
        }
    }
}
