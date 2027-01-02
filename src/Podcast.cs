using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace ApoStudio
{
    /// The volume Windows gives a mic, in dB. Above what the mic can take, a loud voice is cut off before any effect sees it, and nothing can repair that later.
    public static class MicLevel
    {
        public static double[] Fake = { -8, 14, 14 }; // lowest, highest and current volume while testing, so a test never touches a real mic
        public static bool Read(AudioDevice d, out double lo, out double hi, out double now)
        {
            lo = hi = now = 0; if (d == null) return false; if (Env.TestConfig) { lo = Fake[0]; hi = Fake[1]; now = Fake[2]; return true; } try { Endpoint e = Audio.Open(d); if (!e.Range(out lo, out hi)) return false; now = e.Level; return true; } catch (COMException) { return false; } catch (InvalidCastException) { return false; }
        }
        public static void Set(AudioDevice d, double db) { if (Env.TestConfig) { Fake[2] = Num.Clamp(db, Fake[0], Fake[1]); return; } Audio.Open(d).Level = (float)db; }
        /// Where a loud voice still fits: no extra gain, or 10 dB under the top on mics that only count down from 0.
        public static double Safe(double lo, double hi) { return Math.Max(lo, hi > 0 ? 0 : hi - 10); }
    }

    /// The close, deep sound of a podcast, made for the mic.
    public static class Podcast
    {
        /// Name, bass in dB, closeness in %, clarity in dB.
        public static readonly KeyValuePair<string, double[]>[] Looks = { new KeyValuePair<string, double[]>("Podcast", new double[] { 6, 60, 3 }), new KeyValuePair<string, double[]>("Deep podcast", new double[] { 10, 85, 3 }), new KeyValuePair<string, double[]>("Natural", new double[] { 2, 25, 2 }) };
        public static bool Any(AudioTools a) { return a.MicBass > 0 || a.MicClose > 0; }
        public static void Use(AudioTools a, string name) { double[] v = Looks.First(x => x.Key == name).Value; a.MicBass = v[0]; a.MicClose = v[1]; a.MicClear = v[2]; if (a.MicCut < 70) a.MicCut = 70; }
        public static string Match(AudioTools a) { foreach (KeyValuePair<string, double[]> x in Looks) if (a.MicBass == x.Value[0] && a.MicClose == x.Value[1] && a.MicClear == x.Value[2]) return x.Key; return ""; }
        /// Both sides the same, so the voice sits in the middle of the head, then what a mic right at the mouth does: more low voice, less room, more breath.
        public static List<string> Tone(AudioTools a)
        {
            List<string> r = new List<string>(); double c = Num.Clamp(a.MicClose, 0, 100) / 100; if (c > 0) r.AddRange(new[] { "If: outputChannelCount >= 2", "    Copy: 1=0.5*1+0.5*2 2=0.5*1+0.5*2", "EndIf:" }); if (a.MicBass > 0) r.Add("Filter: ON LSC Fc 120 Hz Gain " + Num.F(a.MicBass, 1) + " dB Q 0.7071");
            if (c > 0) r.AddRange(new[] { "Filter: ON PK Fc 180 Hz Gain " + Num.F(4 * c, 1) + " dB Q 0.9", "Filter: ON PK Fc 400 Hz Gain " + Num.F(-4 * c, 1) + " dB Q 1", "Filter: ON HSC Fc 9000 Hz Gain " + Num.F(3 * c, 1) + " dB Q 0.7071" }); return r;
        }
        /// The last rows: the volume, then a limiter that turns loud words down instead of letting them crackle. Without the limiter plugin the boosts get room instead.
        public static List<string> End(AudioTools a)
        {
            bool up = a.MicGain > 0 || a.MicClear > 0 || Any(a), limit = up && Fx.Has(Fx.LimitDll); double c = Num.Clamp(a.MicClose, 0, 100) / 100, gain = a.MicGain - (limit ? 0 : Math.Round(Math.Max(0, a.MicBass) + 4 * c, 1)); List<string> r = new List<string>(); if (gain != 0) r.Add("Preamp: " + Num.F(gain, 1) + " dB"); if (limit) r.Add(Fx.Limit(9 * c)); return r;
        }
    }

    /// One button for a Blue Yeti. Windows often has it at +14 dB, which cuts off every loud word; a noise canceler then makes that sound like a robot.
    public static class Yeti
    {
        public static AudioDevice Pretend; // tests put a Yeti here
        public static AudioDevice Find(MainWindow w) { List<AudioDevice> all = w.Devices.Where(d => d.Input && d.Name.IndexOf("Yeti", StringComparison.OrdinalIgnoreCase) >= 0).ToList(); return Pretend ?? all.FirstOrDefault(d => d.Default) ?? all.FirstOrDefault(d => d.ApoInstalled) ?? all.FirstOrDefault(); }
        public static string Use(Settings s, AudioDevice d)
        {
            double lo, hi, now; bool real = MicLevel.Read(d, out lo, out hi, out now); AudioTools a = s.Audio; if (s.MicWas == null || s.MicWasFor != d.Guid) { s.MicWas = a.Copy(); s.MicWasAt = now; s.MicWasFor = d.Guid; }
            double safe = MicLevel.Safe(lo, hi), down = real ? Math.Max(0, s.MicWasAt - safe) : 0; if (real && now > safe + 0.05) MicLevel.Set(d, safe);
            a.MicCut = 80; a.MicBass = 3; a.MicClose = 40; a.MicClear = 2; a.MicGain = Math.Min(8, Math.Round(down / 2)); a.MicGate = false; if (a.MicNoise) a.MicNoiseAt = Math.Min(a.MicNoiseAt, 50); return down > 0 ? "Your Yeti is set up. Its Windows volume went from " + Num.F(s.MicWasAt, 0) + " to " + Num.F(safe, 0) + " dB, so loud words fit." : "Your Yeti is set up.";
        }
        /// Everything as it was before the button. False when that mic is not plugged in, so its volume cannot be put back yet.
        public static bool Undo(Settings s, AudioDevice d)
        {
            if (s.MicWas == null) return true; double lo, hi, now; if (d == null || d.Guid != s.MicWasFor) return false; if (MicLevel.Read(d, out lo, out hi, out now)) MicLevel.Set(d, Num.Clamp(s.MicWasAt, lo, hi)); bool pack = s.Audio.Packing, keys = s.Audio.PackKeys; s.Audio.KeepMic(s.MicWas); s.Audio.Packing = pack; s.Audio.PackKeys = keys; s.MicWas = null; s.MicWasFor = ""; return true;
        }
    }

    public partial class AudioPage
    {
        FrameworkElement MicFader(string name, string tip, string unit, double lo, double hi, double at, Action<double> set)
        {
            string said = "Mic " + name.ToLowerInvariant(); /* the effects have a Bass, Clarity and Volume too */ Fader s = new Fader(lo, hi, at) { Unit = unit }; s.Named(said); s.ToolTip = tip + " Double-click for 0."; TextBox num = null; Action show = () => ((Action<string>)num.Tag)(s.Label); num = Ui.Box(s.Label, t => { double v; if (Fader.Read(t.Replace("%", ""), lo, out v)) s.Value = Num.Clamp(v, lo, hi); show(); }, 76); num.TextAlignment = TextAlignment.Center; num.HorizontalAlignment = HorizontalAlignment.Center; num.Named(said + " as a number");
            s.ValueChanged += delegate { show(); set(Math.Round(s.Value, unit == "%" ? 0 : 1)); if (!write.IsEnabled) write.Start(); }; TextBlock head = Ui.Text(name, "Text", 12, true); head.HorizontalAlignment = HorizontalAlignment.Center; s.HorizontalAlignment = HorizontalAlignment.Center;
            Border c = new Border { Child = Ui.V(head, s.Margin(0, 8, 0, 6), num), Width = 118, Padding = new Thickness(9), BorderThickness = new Thickness(1) }; c.Res(Border.BackgroundProperty, "Row").Res(Border.BorderBrushProperty, "Line").Res(Border.CornerRadiusProperty, "Corner"); return c.Margin(0, 0, 8, 8);
        }
        FrameworkElement PodcastCard()
        {
            AudioTools a = w.S.Audio; AudioDevice y = Yeti.Find(w); string cur = Podcast.Match(a); WrapPanel p = new WrapPanel(); Action<Button> add = b => { b.MinWidth = 92; b.Height = 36; p.Children.Add(b.Margin(0, 0, 8, 8)); }; Action done = () => { Commit(); w.SaveSettings(); Redraw(); };
            if (y != null) { Button b = Ui.Btn("Yeti", () => Try(() => { string t = Yeti.Use(w.S, y); done(); w.Say(t); }), w.S.MicWas == null ? "Primary" : null); b.ToolTip = "Stops loud words from cutting out on a Blue Yeti and gives it a warm, close sound"; add(b); }
            foreach (KeyValuePair<string, double[]> x in Podcast.Looks) { string n = x.Key; add(Ui.Btn(n, () => { Podcast.Use(w.S.Audio, n); done(); }, cur == n ? "Primary" : null)); } Button off = Ui.Btn("Off", () => { AudioTools o = w.S.Audio; o.MicBass = o.MicClose = o.MicClear = o.MicGain = o.MicCut = 0; done(); }).Named("Podcast voice off"); off.IsEnabled = Podcast.Any(a) || a.MicClear != 0 || a.MicGain != 0 || a.MicCut > 0; add(off);
            if (w.S.MicWas != null) { Button b = Ui.Btn("Undo Yeti", () => Try(() => { if (!Yeti.Undo(w.S, Yeti.Find(w))) { w.Say("Plug in your Yeti first, so its volume can go back too.", true); return; } done(); w.Say("Your mic is back to how it was."); })); b.ToolTip = "Puts back the volume and mic settings from before you pressed Yeti"; add(b); }
            WrapPanel f = Ui.W(MicFader("Bass", "A deeper voice.", "dB", 0, 15, a.MicBass, v => a.MicBass = v), MicFader("In your head", "Close and even, as if you talk right into their ears.", "%", 0, 100, a.MicClose, v => a.MicClose = v), MicFader("Clarity", "Easier to understand.", "dB", -10, 10, a.MicClear, v => a.MicClear = v), MicFader("Volume", "How loud friends hear you.", "dB", -20, 20, a.MicGain, v => a.MicGain = v));
            StackPanel s = Ui.V(p, LightRow().Margin(0, 2, 0, 0), f.Margin(0, 6, 0, 0), VoicesRow(), HearRow()); if (Line.Mic(w) == null) s.Children.Insert(0, Ui.Wrap("Set up your mic first, then friends hear this.", "Warn").Margin(0, 0, 0, 10)); if (!Fx.Has(Fx.LimitDll)) s.Children.Add(Ui.Wrap("Tip: install the GVST bundle from Get plugins. Its limiter keeps loud words even.").Margin(0, 2, 0, 4));
            if (y != null) s.Children.Add(Ui.Wrap("Still too loud after pressing Yeti? Turn the gain knob on the back of the Yeti down. In Discord, turn off noise suppression and Automatic Gain Control.").Margin(0, 2, 0, 0)); return Ui.Card("Podcast voice", "Faders for your mic, like in Voicemeeter Banana. They make you sound deep and close, like a podcast in someone's head. Record yourself below to hear the difference.", s);
        }
    }
}
