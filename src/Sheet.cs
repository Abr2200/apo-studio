using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ApoStudio
{
    /// A panel on top of the window for one small job. Esc or the X closes it.
    public partial class MainWindow
    {
        Grid sheet; Action sheetEnd; public bool SheetOpen { get { return sheet != null; } }
        public void Sheet(string title, FrameworkElement body, double width, Action closed = null)
        {
            for (int i = 0; i < 5 && sheet != null; i++) CloseSheet(); // closing one may open the next
            sheetEnd = closed; Border dim = new Border { Background = Brushes.Black, Opacity = 0.55 }; Button x = Ui.Icon("\uE711", "Close (Esc)", CloseSheet, 11); DockPanel top = new DockPanel(); DockPanel.SetDock(x, Dock.Right); top.Children.Add(x); top.Children.Add(Ui.Text(title, "Text", 17, true));
            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body, Focusable = false }; DockPanel d = new DockPanel(); DockPanel.SetDock(top, Dock.Top); top.Margin(0, 0, 0, 12); d.Children.Add(top); d.Children.Add(sv);
            Border c = new Border { Child = d, MaxWidth = width, Padding = new Thickness(20, 16, 20, 18), Margin = new Thickness(24), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; c.Res(Border.BackgroundProperty, "Solid").Res(Border.BorderBrushProperty, "Line").Res(Border.CornerRadiusProperty, "Corner"); c.LayoutTransform = shell.LayoutTransform; if (body.MinWidth == 0) body.MinWidth = Math.Min(width - 60, 420);
            sheet = new Grid(); sheet.Children.Add(dim); sheet.Children.Add(c); KeyboardNavigation.SetTabNavigation(sheet, KeyboardNavigationMode.Cycle); System.Windows.Automation.AutomationProperties.SetName(sheet, title); root.Children.Add(sheet); if (IsActive) x.Focus();
        }
        public void CloseSheet() { if (sheet == null) return; Commit(); Grid s = sheet; Action a = sheetEnd; sheet = null; sheetEnd = null; root.Children.Remove(s); if (a != null) a(); }
        /// Asks for one short text.
        public void Ask(string title, string text, string button, Action<string> done)
        {
            TextBox t = new TextBox { Text = text, MaxLength = 40, MinHeight = 32, VerticalContentAlignment = VerticalAlignment.Center }; t.Named(title); Action go = () => { string s = t.Text.Trim(); if (s == "") return; CloseSheet(); done(s); }; t.KeyDown += (o, e) => { if (e.Key == Key.Enter) { e.Handled = true; go(); } };
            Button ok = Ui.Btn(button, go, "Primary"); ok.HorizontalAlignment = HorizontalAlignment.Left; Sheet(title, Ui.V(t, ok.Margin(0, 12, 0, 0)), 420); t.Focus(); t.SelectAll();
        }
    }

    /// Picture of a sound with two edges to drag.
    public class Wave : FrameworkElement
    {
        public float[] Peaks = new float[0]; public double Length = 1, From, To = 1, FadeIn, FadeOut; public event Action Moved; int held;
        public Wave() { Height = 130; Cursor = Cursors.SizeWE; }
        double X(double s) { return s / Length * ActualWidth; }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { double x = e.GetPosition(this).X; held = Math.Abs(x - X(From)) <= Math.Abs(x - X(To)) ? 1 : 2; if (From == To) held = x < X(From) ? 1 : 2; CaptureMouse(); Drag(x); }
        protected override void OnMouseMove(MouseEventArgs e) { if (held != 0 && IsMouseCaptured) Drag(e.GetPosition(this).X); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { held = 0; ReleaseMouseCapture(); }
        void Drag(double x) { double s = Num.Clamp(x / Math.Max(1, ActualWidth) * Length, 0, Length), gap = Math.Min(0.05, Length); if (held == 1) From = Math.Max(0, Math.Min(s, To - gap)); else To = Math.Min(Length, Math.Max(s, From + gap)); InvalidateVisual(); if (Moved != null) Moved(); }
        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight, a = X(From), b = X(To); d.DrawRoundedRectangle(this.Br("InputSolid"), null, new Rect(0, 0, w, h), 4, 4); Brush on = this.Br("Accent"), off = this.Br("Line"); int n = Peaks.Length; double top = Math.Max(0.02, n == 0 ? 0 : Peaks.Max());
            for (int i = 0; i < n; i++) { double x = i * w / n, s = (i + 0.5) / n * Length, g = 1; bool inside = s >= From && s <= To; if (inside && FadeIn > 0 && s < From + FadeIn) g = (s - From) / FadeIn; if (inside && FadeOut > 0 && s > To - FadeOut) g *= Math.Max(0, (To - s) / FadeOut); double y = Math.Max(1, Peaks[i] / top * g * (h - 14)); d.DrawRectangle(inside ? on : off, null, new Rect(x, (h - y) / 2, Math.Max(0.6, w / n - 0.6), y)); }
            foreach (double x in new[] { a, b }) { double at = Num.Clamp(x, 1.5, Math.Max(1.5, w - 1.5)); d.DrawRectangle(this.Br("Text"), null, new Rect(at - 1.5, 0, 3, h)); d.DrawEllipse(this.Br("Text"), null, new Point(Num.Clamp(at, 5, Math.Max(5, w - 5)), h / 2), 5, 5); }
        }
    }
}
