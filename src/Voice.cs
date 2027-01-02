using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace ApoStudio
{
    /// The voice changer. The sound work happens in native\mic.c on the mic itself; this side only says which voice is wanted.
    public static class Vox
    {
        public static readonly string[] Names = { "Deep", "Monster", "High", "Robot", "Radio" }; // the order is the number native\mic.c knows
        public static string Now { get { int i = Line.Voice; return i > 0 && i <= Names.Length ? Names[i - 1] : ""; } }
        /// An empty name brings the normal voice back. The first time, this puts the plugin on the mic.
        public static bool Set(MainWindow w, string name)
        {
            int kind = Array.IndexOf(Names, name) + 1; if (kind == 0) { if (Line.Voice != 0) Line.SetVoice(0); return true; }
            if (Line.Mic(w) == null) { w.Say("Set up your mic first: press “Set up my mic” on the Audio page.", true); return false; }
            try { if (!Line.Used(w.S)) { Line.Prepare(); w.S.VoxOn = true; w.AudioTab().Commit(); w.SaveSettings(); } Line.SetVoice(kind); return true; } catch (IOException ex) { w.Say(ex.Message, true); } catch (UnauthorizedAccessException ex) { w.Say(ex.Message, true); } return false;
        }
    }

    /// Listens to ten seconds of talking and works out what the mic needs.
    public static class MicCheck
    {
        public static bool Busy; // while it listens, the mic file holds no changes of ours
        public class Result { public double Speech, Noise, Peak, Gain, Cut, Clear, GateDb = -50; public bool Heard, Silent, Clipped, WantNoise, Loud; public List<Tuple<bool, string>> Lines = new List<Tuple<bool, string>>(); public bool Any { get { return Gain != 0 || Cut > 0 || Clear != 0 || WantNoise; } } }
        static double Db(double power) { return 10 * Math.Log10(Math.Max(power, 1e-12)); }
        static double[] Filtered(float[] x, params string[] rows) { double[] y = x.Select(v => (double)v).ToArray(); foreach (string r in rows) { Biquad b = Biquad.From(FilterSpec.TryParse("ON " + r), 48000); double s1 = 0, s2 = 0; for (int i = 0; i < y.Length; i++) { double v = y[i], o = b.b0 * v + s1; s1 = b.b1 * v - b.a1 * o + s2; s2 = b.b2 * v - b.a2 * o; y[i] = o; } } return y; }
        static double[] Blocks(double[] x) { const int n = 960; double[] r = new double[x.Length / n]; for (int k = 0; k < r.Length; k++) { double s = 0; for (int i = k * n; i < (k + 1) * n; i++) s += x[i] * x[i]; r[k] = s / n; } return r; }
        /// Mono, 48 kHz.
        public static Result Look(float[] x)
        {
            Result r = new Result(); double[] all = Blocks(x.Select(v => (double)v).ToArray()); if (all.Length < 50) { r.Silent = true; return Say(r); } double[] sort = all.OrderBy(v => v).ToArray(); double quiet = Db(sort[sort.Length / 10]), loud = Db(sort[(int)(sort.Length * 0.95)]); r.Peak = 20 * Math.Log10(Math.Max(1e-6, x.Max(v => Math.Abs(v)))); r.Silent = loud < -72;
            double line = Math.Max(quiet + 8, loud - 22); int[] talk = Enumerable.Range(0, all.Length).Where(i => Db(all[i]) > line).ToArray(), rest = Enumerable.Range(0, all.Length).Where(i => Db(all[i]) <= quiet + 4).ToArray(); r.Noise = quiet; r.Heard = !r.Silent && loud - quiet > 10 && talk.Length >= 25; if (!r.Heard) return Say(r);
            Func<double[], int[], double> mean = (b, at) => at.Length == 0 ? -120 : Db(at.Average(i => b[i])); r.Speech = mean(all, talk); int run = 0, hits = 0; foreach (float v in x) { if (Math.Abs(v) > 0.985f) { if (++run == 3) hits++; } else run = 0; } r.Clipped = hits > 3;
            double[] low = Blocks(Filtered(x, "LPQ Fc 85 Hz Q 0.7071", "LPQ Fc 85 Hz Q 0.7071")), mid = Blocks(Filtered(x, "HPQ Fc 250 Hz Q 0.7071", "LPQ Fc 1000 Hz Q 0.7071")), high = Blocks(Filtered(x, "HPQ Fc 2200 Hz Q 0.7071", "LPQ Fc 5500 Hz Q 0.7071")); double rumble = mean(low, rest), bright = mean(high, talk) - mean(mid, talk);
            if (rumble > -62 && rumble > r.Speech - 38 && rumble > r.Noise - 7) r.Cut = 90; double noise = r.Cut > 0 ? mean(Blocks(Filtered(x, "HPQ Fc 90 Hz Q 0.7071", "HPQ Fc 90 Hz Q 0.7071")), rest) : r.Noise; r.Clear = bright < -27 ? 5 : bright < -22 ? 3 : 0;
            double need = -20 - r.Speech; r.Loud = need < -3; if (Math.Abs(need) >= 2 && !r.Clipped) r.Gain = Math.Round(Math.Max(-15, Math.Min(18, need > 0 ? Math.Min(need, -1.5 - r.Peak - r.Clear * 0.4) : need)) * 2) / 2; if (need > 0 && r.Gain < 1) r.Gain = 0; r.WantNoise = r.Speech - noise < 38 && noise > -70; r.GateDb = Math.Round(Num.Clamp(noise + 9, -70, -25)); return Say(r);
        }
        static Result Say(Result r)
        {
            Action<bool, string> a = (ok, t) => r.Lines.Add(Tuple.Create(ok, t)); if (r.Silent) { a(false, "Only silence came in. Check that the mic is not muted."); return r; } if (!r.Heard) { a(false, "I could not tell your voice from the background. Talk normally, close to the mic, with short pauses."); return r; }
            if (r.Clipped) a(false, "Too loud: your voice is cut off at the top. Turn the mic volume in Windows down, then check again."); else if (r.Loud) a(false, "A bit loud. Turning it down by " + Num.F(-r.Gain, 1) + " dB helps."); else if (r.Gain > 0) a(false, "Quiet. Turning it up by " + Num.F(r.Gain, 1) + " dB helps."); else if (r.Speech < -24) a(false, "Quiet, but some words are already very loud. Keep the same distance to the mic."); else a(true, "The volume is good.");
            a(!r.WantNoise, r.WantNoise ? "You can hear background noise between words." : "The background is quiet."); a(r.Cut == 0, r.Cut > 0 ? "There is low rumble, for example from a desk or fan." : "No low rumble."); a(r.Clear == 0, r.Clear > 0 ? "Your voice sounds a little dull. A bit more clarity helps." : "Your voice is clear."); return r;
        }
        public static void Use(AudioTools a, Result r) { a.MicGain = r.Gain; a.MicCut = r.Cut; a.MicClear = r.Clear; a.MicNoise = r.WantNoise && Fx.Has(Fx.NoiseDll); a.MicGate = r.WantNoise && !a.MicNoise && Fx.Has(Fx.GateDll); a.MicGateDb = r.GateDb; }
        public static void Clear(AudioTools a) { a.KeepMic(new AudioTools { Packing = a.Packing, PackKeys = a.PackKeys }); }
        /// Rows for the mic file. "Stage: capture" keeps them off speakers and headphones.
        public static List<string> Rows(AudioTools a)
        {
            List<string> r = new List<string> { "# From the mic check on APO Studio's Audio page. Only affects microphones.", "Stage: capture", "Channel: all" }; string light = a.Fixed() ? MicLight.Row() : null; if (light != null) r.Add(light); if (a.MicNoise && Fx.Has(Fx.NoiseDll)) r.AddRange(Fx.Noise(a.MicNoiseAt)); if (a.MicGate && Fx.Has(Fx.GateDll)) r.Add(Fx.Gate(a.MicGateDb));
            if (a.MicCut > 0) r.Add("Filter: ON HPQ Fc " + Num.F(a.MicCut, 0) + " Hz Q 0.7071"); r.AddRange(Podcast.Tone(a)); if (a.MicClear != 0) r.Add("Filter: ON PK Fc 3500 Hz Gain " + Num.F(a.MicClear, 1) + " dB Q 0.8"); r.AddRange(Podcast.End(a)); return r;
        }
        /// Robots hand in a recording here instead of listening.
        public static Func<float[]> Fake; public const int Seconds = 10;
    }

    public partial class AudioPage
    {
        FrameworkElement VoxCard()
        {
            WrapPanel p = new WrapPanel(); string cur = Vox.Now; bool ready = Line.Mic(w) != null; Action<string, string> add = (n, t) => { bool on = cur == n; Button b = Ui.Btn(t, () => { if (Vox.Set(w, n)) Redraw(); }, on ? "Primary" : null); b.MinWidth = 92; b.Height = 36; b.Named(n == "" ? "My normal voice" : "Voice " + n); b.IsEnabled = ready; p.Children.Add(b.Margin(0, 0, 8, 8)); }; add("", "Normal"); foreach (string n in Vox.Names) add(n, n);
            WrapPanel keys = new WrapPanel(); foreach (string n in Vox.Names) { string id = "vox:" + n; bool has = w.S.Hot.ContainsKey(id), bad = w.Hot.Failed.Contains(id); Button b = null; b = Ui.Btn(n + ": " + (!has ? "set key" : bad ? "key in use" : w.Hot.Label(id)), () => { if (w.S.Hot.ContainsKey(id)) { w.Hot.Set(id, null); Redraw(); } else w.Hot.Pick(b, id, Redraw); }); b.Named("Key for voice " + n); b.ToolTip = has ? "Click to remove this key" : "Set a key"; keys.Children.Add(b.Margin(0, 0, 8, 8)); }
            StackPanel s = Ui.V(p, Ui.Text("Keys", "Text", 13, true).Margin(0, 8, 0, 6), keys, Ui.Check("Only while I hold the key", w.S.VoxHold, v => { w.S.VoxHold = v; w.SaveSettings(); }).Margin(0, 2, 0, 0)); if (!ready) s.Children.Insert(0, Ui.Wrap("Set up your mic first, then these work.", "Warn").Margin(0, 0, 0, 10)); s.Children.Add(Ui.Wrap("Friends hear it, you don't. Use “Voice recorder” on the Soundboard page to listen to it. Your normal voice comes back when you close APO Studio.").Margin(0, 8, 0, 0));
            if (w.S.VoxOn && w.S.BoardSend != Line.Id) s.Children.Add(Ui.W(Ui.Btn("Take the voice changer off my mic", () => { Vox.Set(w, ""); w.S.VoxOn = false; Commit(); Redraw(); })).Margin(0, 10, 0, 0)); return Ui.Card("Voice changer", "Hold a key and sound deep, high or like a robot. Let go and you sound normal again.", s);
        }
        Recorder checkRec; DispatcherTimer checkT; MicCheck.Result checkGot;
        /// Ends a check that is still listening and puts the mic file back.
        public void EndCheck() { if (checkT == null) return; checkT.Stop(); checkT = null; checkRec.Stop(); MicCheck.Busy = false; try { ToolsFile.WriteMic(w.S.Audio); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        static SliderRow NoiseRow(double at, Action<double> set) { SliderRow r = new SliderRow("Noise removal", "%", 0, 100, at, 100, 1, set, 104); r.ToolTip = "100% removes everything it can. Lower keeps more of your natural voice, and a little noise."; return r; }
        FrameworkElement NoiseCard()
        {
            AudioTools a = w.S.Audio; const string about = "Removes fans, keyboards and hum from your mic. It never changes what you hear."; if (!Fx.Has(Fx.NoiseDll)) return Ui.Card("Noise canceler", about, Ui.W(Ui.Wrap("This needs the free RNNoise plugin.").Margin(0, 0, 8, 0), Ui.Btn("Get it", () => { w.Go(2); w.SettingsP.Show("Plugins"); })));
            SliderRow s = NoiseRow(a.MicNoiseAt, v => { a.MicNoiseAt = v; if (!write.IsEnabled) write.Start(); }); s.IsEnabled = a.MicNoise; s.Opacity = a.MicNoise ? 1 : 0.5; return Ui.Card("Noise canceler", about, Ui.V(Ui.Check("Remove noise from my mic", a.MicNoise, v => { a.MicNoise = v; Commit(); Redraw(); }), s.Margin(0, 8, 0, 0), Ui.Wrap("If your voice sounds robotic, turn it down a little. After a change it needs a few seconds of talking to settle.").Margin(0, 6, 0, 0)));
        }
        FrameworkElement CheckCard()
        {
            AudioTools a = w.S.Audio; StackPanel said = new StackPanel(); Meter m = new Meter(); m.Visibility = Visibility.Collapsed; TextBlock st = Ui.Wrap(""); Button go = null; Action<MicCheck.Result> show = r =>
            {
                said.Children.Clear(); if (r == null) return; foreach (Tuple<bool, string> x in r.Lines) said.Children.Add(Ui.Wrap((x.Item1 ? "✓  " : "•  ") + x.Item2, x.Item1 ? "Good" : "Text").Margin(0, 0, 0, 5)); if (!r.Heard) return; double lo, hi, at; AudioDevice ear = Line.Mic(w) ?? w.Devices.FirstOrDefault(x => x.Input && x.Default) ?? w.Devices.FirstOrDefault(x => x.Input); if (r.Clipped && MicLevel.Read(ear, out lo, out hi, out at) && at > lo + 0.5) { double to = Math.Max(lo, Math.Min(at - 6, MicLevel.Safe(lo, hi))); said.Children.Add(Ui.W(Ui.Btn("Turn the mic down", () => Try(() => { MicLevel.Set(ear, to); checkGot = null; w.Say("The mic volume in Windows is now " + Num.F(to, 0) + " dB. Check again."); Redraw(); }), "Primary")).Margin(0, 0, 0, 6)); } if (r.WantNoise && !Fx.Has(Fx.NoiseDll) && !Fx.Has(Fx.GateDll)) said.Children.Add(Ui.W(Ui.Wrap("To remove the noise, get RNNoise first.").Margin(0, 0, 8, 0), Ui.Btn("Get it", () => { w.Go(2); w.SettingsP.Show("Plugins"); })).Margin(0, 0, 0, 6)); AudioTools t = new AudioTools(); MicCheck.Use(t, r);
                if (t.Fixed()) said.Children.Add(Ui.W(Ui.Btn("Use these settings", () => { MicCheck.Use(w.S.Audio, r); checkGot = null; Commit(); w.Say("Your mic uses the new settings."); Redraw(); }, "Primary")).Margin(0, 8, 0, 0)); else if (!r.Any && !r.Clipped) said.Children.Add(Ui.Wrap("Nothing needs to change.", "Good"));
            };
            AudioDevice d = Line.Mic(w) ?? w.Devices.FirstOrDefault(x => x.Input && x.Default) ?? w.Devices.FirstOrDefault(x => x.Input); go = Ui.Btn("Check my mic", async () =>
            {
                if (checkT != null || d == null) return; go.IsEnabled = false; checkGot = null; show(null); st.Text = "Get ready…"; Vox.Set(w, ""); MicCheck.Busy = true; checkRec = new Recorder(); DispatcherTimer t = checkT = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) }; try { ToolsFile.WriteMic(a); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                float[] fake = MicCheck.Fake == null ? null : MicCheck.Fake(); await Task.Delay(fake == null ? 900 : 1); if (checkT != t) return; m.Visibility = Visibility.Visible; if (fake == null) checkRec.Start(d.Id); DateTime end = DateTime.UtcNow.AddSeconds(MicCheck.Seconds + 5); t.Tick += async delegate
                {
                    double sec = fake != null ? MicCheck.Seconds : checkRec.Seconds; string err = checkRec.Error; if (err == "" && fake == null && sec < MicCheck.Seconds && DateTime.UtcNow > end) err = "No sound is coming from this microphone. If it belongs to Voicemeeter, open Voicemeeter first."; m.Push(checkRec.Peak); st.Text = "Talk normally, with short pauses… " + Num.F(Math.Max(0, MicCheck.Seconds - sec), 0); if (sec < MicCheck.Seconds && err == "") return; t.Stop(); Pcm p = checkRec.Stop(); EndCheck(); m.Visibility = Visibility.Collapsed; if (err != "") { st.Text = err; go.IsEnabled = true; return; }
                    float[] x = fake; if (x == null && p != null) { x = new float[p.Data.Length / 4]; for (int i = 0; i < x.Length; i++) x[i] = (BitConverter.ToInt16(p.Data, i * 4) + BitConverter.ToInt16(p.Data, i * 4 + 2)) / 65536f; } float[] y = x ?? new float[0]; st.Text = "Working it out…"; checkGot = await Task.Run(() => MicCheck.Look(y)); st.Text = ""; go.IsEnabled = true; show(checkGot); Redraw();
                }; t.Start();
            }, "Primary"); go.IsEnabled = d != null && checkT == null; if (checkT != null) st.Text = "Listening…"; show(checkGot); WrapPanel row = Ui.W(go.Margin(0, 0, 8, 0)); if (a.Fixed()) { List<string> on = new List<string>(); if (a.MicGain != 0) on.Add((a.MicGain > 0 ? "+" : "") + Num.F(a.MicGain, 1) + " dB volume"); if (a.MicNoise || a.MicGate) on.Add("less noise"); if (a.MicCut > 0) on.Add("no rumble"); if (a.MicClear != 0) on.Add(a.MicClear > 0 ? "more clarity" : "less clarity"); if (Podcast.Any(a)) on.Add("podcast voice"); row.Children.Add(Ui.Btn("Remove the mic settings", () => { MicCheck.Clear(w.S.Audio); Commit(); Redraw(); })); st.Text = "On now: " + string.Join(", ", on) + "."; }
            return Ui.Card("Mic check", "Talk for " + MicCheck.Seconds + " seconds and get the right volume, noise and clarity settings. Nothing is saved, and it only changes your mic.", Ui.V(row, m.Margin(0, 10, 0, 0), st.Margin(0, 8, 0, 0), said.Margin(0, 8, 0, 0)));
        }
    }
}
