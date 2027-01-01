using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ApoStudio
{
    /// Upright volume fader in dB, like the ones in Voicemeeter: even steps in dB, a scale beside it, double-click for 0 dB.
    /// The bottom of the scale is silence, except on a mic that cannot go down that far.
    public class Fader : Slider
    {
        const double Cap = 16, Groove = 20; // height of the cap and the middle of the groove, same as in Theme.xaml
        public const double Low = -60; public string Unit = "dB";
        public Fader(double min, double max, double value)
        {
            Orientation = Orientation.Vertical; Minimum = min; Maximum = max; Value = Num.Clamp(value, min, max); SmallChange = 1; LargeChange = 6; Width = 64; Height = 186; SetResourceReference(StyleProperty, "Fader");
            PreviewMouseDoubleClick += delegate { Dispatcher.BeginInvoke((Action)delegate { Value = Num.Clamp(0, Minimum, Maximum); }); };
        }
        public bool Silent { get { return Value <= Minimum + 0.05; } }
        public string Label { get { return Silent && Minimum <= Low ? "-\u221E dB" : Num.F(Value, Unit == "%" ? 0 : 1) + (Unit == "%" ? "%" : " " + Unit); } }
        /// How loud an app is (0 to 1) as dB, and back.
        public static double Db(double volume) { return volume <= 0.001 ? Low : Num.Clamp(20 * Math.Log10(volume), Low, 0); }
        public static double Volume(double db) { return db <= Low + 0.05 ? 0 : Math.Min(1, Math.Pow(10, db / 20)); }
        /// What someone typed: "-6", "-6 dB", "+3,5" or "-inf".
        public static bool Read(string s, double min, out double db)
        {
            s = (s ?? "").Trim().ToLowerInvariant().Replace("db", "").Replace('\u2212', '-').Trim(); if (s == "-inf" || s == "-\u221E") { db = min; return true; } return Num.Try(s, out db);
        }
        /// Like Knob, the wheel only works on the fader that was clicked, so scrolling the page never changes a volume.
        protected override void OnMouseWheel(MouseWheelEventArgs e) { if (!IsKeyboardFocusWithin) return; Value = Num.Clamp(Value + Math.Sign(e.Delta) * (Keyboard.Modifiers == ModifierKeys.Shift ? 0.1 : 1), Minimum, Maximum); e.Handled = true; }
        protected override void OnRender(DrawingContext d)
        {
            Brush line = this.Br("Line"), text = this.Br("Muted"), zero = this.Br("Accent"); double span = Maximum - Minimum, room = ActualHeight - Cap; if (span <= 0 || room <= 0) return; double step = span > 45 ? 10 : 5;
            for (double v = Math.Floor(Maximum / step) * step; v >= Minimum - 0.01; v -= step)
            {
                double y = Math.Round(Cap / 2 + (Maximum - v) / span * room) + 0.5; bool z = Math.Abs(v) < 0.01; d.DrawLine(new Pen(z ? zero : line, 1), new Point(Groove - 14, y), new Point(Groove + 18, y));
                FormattedText t = Ui.Fmt(this, (v > 0 && Unit != "%" ? "+" : "") + Num.F(v, 0), 9.5, z ? zero : text); d.DrawText(t, new Point(Groove + 21, y - t.Height / 2));
            }
        }
    }
}
