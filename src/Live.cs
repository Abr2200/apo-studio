using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace ApoStudio
{
    /// Moving background that follows the mouse, clicks and how loud the PC is playing.
    public class LiveView : FrameworkElement
    {
        public static readonly string[] Names = { "None", "Particles", "Waves", "Sound bars", "Stars", "Bubbles", "Ripples" };
        class Dot { public double X, Y, Vx, Vy, R, P; } class Ring { public Point At; public double Age; }
        readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Render); readonly Random rnd = new Random(); Dot[] dots = new Dot[0]; readonly System.Collections.Generic.List<Ring> rings = new System.Collections.Generic.List<Ring>(); readonly double[] bars = new double[48];
        string kind = "None"; Point mouse = new Point(-999, -999); double level, t, power = 1; DateTime last = DateTime.UtcNow, look = DateTime.MinValue; Endpoint sound; Brush[] ink; Pen[] lines; bool paused; public int Drawn;
        public LiveView() { IsHitTestVisible = false; timer.Interval = TimeSpan.FromMilliseconds(33); timer.Tick += delegate { Step(); }; }
        public void Set(ThemeData d)
        {
            Opacity = Num.Clamp(d.LiveStrength / 100, 0, 1); power = d.LiveSound ? 1 : 0; Color a = Theming.Col(d.Accent, Colors.DodgerBlue), b = Theming.Col(d.CurveHigh, Colors.Red); ink = new[] { 0.9, 0.55, 0.28, 0.13 }.SelectMany(o => new[] { a, b }.Select(c => { SolidColorBrush s = new SolidColorBrush(Color.FromArgb((byte)(255 * o), c.R, c.G, c.B)); s.Freeze(); return (Brush)s; })).ToArray(); lines = ink.Select(x => { Pen p = new Pen(x, 1.2); p.Freeze(); return p; }).ToArray();
            string k = Names.Contains(d.Live) ? d.Live : "None"; if (k != kind) { kind = k; int n = k == "Particles" ? 60 : k == "Stars" ? 130 : k == "Bubbles" ? 34 : 0; dots = Enumerable.Range(0, n).Select(i => new Dot { X = rnd.NextDouble(), Y = rnd.NextDouble(), Vx = rnd.NextDouble() - 0.5, Vy = rnd.NextDouble() - 0.5, R = rnd.NextDouble(), P = rnd.NextDouble() * 6.28 }).ToArray(); rings.Clear(); }
            Go(); InvalidateVisual();
        }
        public void Pause(bool p) { paused = p; Go(); }
        void Go() { if (paused || kind == "None") timer.Stop(); else if (!timer.IsEnabled) { last = DateTime.UtcNow; timer.Start(); } }
        public void Mouse(Point p, bool click) { mouse = p; if (click && kind != "None") { if (rings.Count > 12) rings.RemoveAt(0); rings.Add(new Ring { At = p }); } else if (kind == "Ripples" && rnd.Next(14) == 0 && rings.Count < 12) rings.Add(new Ring { At = p, Age = 0.4 }); }
        void Step()
        {
            DateTime now = DateTime.UtcNow; double dt = Math.Min(0.1, (now - last).TotalSeconds); last = now; double p = 0;
            if (power > 0) try { if ((now - look).TotalSeconds > 5) { look = now; AudioDevice d = Audio.Devices().FirstOrDefault(x => !x.Input && x.Default); sound = d == null ? null : Audio.Open(d); } if (sound != null) p = sound.Peak; } catch (COMException) { sound = null; } catch (InvalidCastException) { sound = null; }
            level = Math.Max(p, level * Math.Pow(0.04, dt)); t += dt * (1 + level * 2); double w = Math.Max(1, ActualWidth), h = Math.Max(1, ActualHeight);
            foreach (Dot d in dots)
            {
                double dx = d.X * w - mouse.X, dy = d.Y * h - mouse.Y, m = Math.Sqrt(dx * dx + dy * dy) + 1, push = m < 140 ? (140 - m) / 140 * 260 : 0, k = kind == "Stars" ? 0.35 + d.R : 1; d.X += (d.Vx * 34 * k * (1 + level * 3) + dx / m * push) * dt / w; d.Y += ((kind == "Bubbles" ? -(18 + d.R * 45) * (1 + level * 2) : d.Vy * 34 * k * (1 + level * 3)) + dy / m * push) * dt / h; if (d.X < -0.05) d.X = 1.05; if (d.X > 1.05) d.X = -0.05; if (d.Y < -0.08) d.Y = 1.05; if (d.Y > 1.08) d.Y = -0.05; d.P += dt * (1 + d.R);
            }
            for (int i = 0; i < bars.Length; i++) { double want = level * (0.35 + 0.65 * Math.Abs(Math.Sin(t * (2.1 + i % 7 * 0.6) + i * 1.7))); bars[i] += (want - bars[i]) * Math.Min(1, dt * (want > bars[i] ? 18 : 6)); }
            foreach (Ring r in rings) r.Age += dt; rings.RemoveAll(r => r.Age > 1.4); Drawn++; InvalidateVisual();
        }
        protected override void OnRender(DrawingContext c)
        {
            double w = ActualWidth, h = ActualHeight; if (kind == "None" || ink == null || w < 1 || h < 1) return; switch (kind)
            {
                case "Particles": for (int i = 0; i < dots.Length; i++) { Point a = new Point(dots[i].X * w, dots[i].Y * h); for (int j = i + 1; j < dots.Length; j++) { double dx = dots[j].X * w - a.X, dy = dots[j].Y * h - a.Y, d = dx * dx + dy * dy; if (d < 16900) c.DrawLine(lines[d < 5600 ? 4 : 6], a, new Point(a.X + dx, a.Y + dy)); } double mx = mouse.X - a.X, my = mouse.Y - a.Y; if (mx * mx + my * my < 32400) c.DrawLine(lines[5], a, mouse); double r = 1.5 + dots[i].R * 2 + level * 3; c.DrawEllipse(ink[i % 5 == 0 ? 1 : 0], null, a, r, r); } break;
                case "Stars": foreach (Dot d in dots) { double r = (0.6 + d.R * 1.7) * (0.75 + 0.25 * Math.Sin(d.P * 2)) * (1 + level); c.DrawEllipse(ink[d.R > 0.75 ? 0 : d.R > 0.35 ? 2 : 4], null, new Point(d.X * w + (mouse.X < -900 ? 0 : (mouse.X - w / 2) * -0.03 * d.R), d.Y * h + (mouse.Y < -900 ? 0 : (mouse.Y - h / 2) * -0.03 * d.R)), r, r); } break;
                case "Bubbles": foreach (Dot d in dots) { double r = 8 + d.R * 34 + level * 14; c.DrawEllipse(ink[6], lines[4], new Point(d.X * w + Math.Sin(d.P) * 12, d.Y * h), r, r); } break;
                case "Sound bars": double bw = w / bars.Length; for (int i = 0; i < bars.Length; i++) { double near = Math.Max(0, 1 - Math.Abs((i + 0.5) * bw - mouse.X) / 130) * 40, bh = 6 + near + bars[i] * h * 0.62; c.DrawRoundedRectangle(ink[bars[i] > 0.75 ? 3 : 2], null, new Rect(i * bw + 2, h - bh, Math.Max(1, bw - 4), bh), 3, 3); } break;
                case "Waves": for (int k = 0; k < 4; k++) { StreamGeometry g = new StreamGeometry(); using (StreamGeometryContext s = g.Open()) { s.BeginFigure(new Point(0, h), true, true); for (double x = 0; x <= w + 16; x += 16) { double near = Math.Exp(-Math.Pow((x - mouse.X) / 120, 2)) * 34, y = h * (0.56 + k * 0.1) + Math.Sin(x / (130 + k * 40) + t * (0.7 + k * 0.23) + k) * (16 + level * 90) + Math.Sin(x / 57 + t * 1.3 + k * 2) * (5 + level * 22) - near; s.LineTo(new Point(x, y), false, true); } s.LineTo(new Point(w + 16, h), false, false); } g.Freeze(); c.DrawGeometry(ink[k == 1 ? 7 : 6], lines[4], g); } break;
            }
            foreach (Ring r in rings) { double k = r.Age / 1.4, q = 10 + k * 170; c.DrawEllipse(null, lines[k < 0.35 ? 0 : k < 0.65 ? 2 : k < 0.85 ? 4 : 6], r.At, q, q); if (kind == "Ripples" && q > 40) c.DrawEllipse(null, lines[k < 0.5 ? 5 : 7], r.At, q - 30, q - 30); }
        }
    }
}
