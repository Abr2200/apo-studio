using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace ApoStudio
{
    /// Turns the Audio tab's effects into an ordinary config file that config.txt includes.
    public static class ToolsFile
    {
        public const string Name = "APO Studio audio.txt"; public const string Inc = "Include: " + Name, MicName = "APO Studio mic.txt", MusicName = "APO Studio music.txt";
        public static List<string> Build(AudioTools a, string devicePattern, int[] rates = null)
        {
            List<string> r = new List<string> { "# Written by APO Studio's Audio tab. Changes made here by hand are replaced." }; if (devicePattern != "") r.Add("Device: " + devicePattern); r.Add("Channel: all");
            List<string> clean = new List<string>(); if (a.Noise && Fx.Has(Fx.NoiseDll)) clean.AddRange(Fx.Noise(a.NoiseAt)); if (a.Gate && Fx.Has(Fx.GateDll)) clean.Add(Fx.Gate(a.GateDb));
            if (clean.Count > 0 && devicePattern == "") { clean.Insert(0, "Stage: capture"); clean.Add("Stage: post-mix capture"); } r.AddRange(clean); // for every device means every mic: on speakers it would take the music away
            List<string> f = new List<string>(); Func<double, string> n = v => Num.F(v, 3); double k = a.EqPower / 100; Func<double, double> up = v => Num.Clamp(v * k, -60, 60); double bass = Num.Clamp(a.Bass * k, -60, 60), mid = Num.Clamp(a.Mid * k, -60, 60), clarity = Num.Clamp(a.Clarity * k, -60, 60), treble = Num.Clamp(a.Treble * k, -60, 60);
            if (a.LowCut > 0) f.Add("ON HPQ Fc " + n(a.LowCut) + " Hz Q 0.7071"); if (a.HighCut > 0 && a.HighCut < 20000) f.Add("ON LPQ Fc " + n(a.HighCut) + " Hz Q 0.7071");
            foreach (KeyValuePair<double, string> t in new[] { new KeyValuePair<double, string>(up(a.SubBass), "PK Fc 45 Hz Gain {0} dB Q 0.8"), new KeyValuePair<double, string>(up(a.Punch), "PK Fc 120 Hz Gain {0} dB Q 1.4"), new KeyValuePair<double, string>(up(a.Warmth), "PK Fc 280 Hz Gain {0} dB Q 0.8"), new KeyValuePair<double, string>(-a.Harsh, "PK Fc 6500 Hz Gain {0} dB Q 2"), new KeyValuePair<double, string>(up(a.Air), "HSC Fc 12000 Hz Gain {0} dB Q 0.7071") }) if (t.Key != 0) f.Add("ON " + string.Format(t.Value, n(t.Key)));
            if (bass != 0) f.Add("ON LSC Fc 105 Hz Gain " + n(bass) + " dB Q 0.7071"); if (mid != 0) f.Add("ON PK Fc 1000 Hz Gain " + n(mid) + " dB Q 0.6"); if (clarity != 0) f.Add("ON PK Fc 3500 Hz Gain " + n(clarity) + " dB Q 0.9"); if (treble != 0) f.Add("ON HSC Fc 8000 Hz Gain " + n(treble) + " dB Q 0.7071");
            string[] voice; if (Fx.Voices.TryGetValue(a.Voice ?? "", out voice)) f.AddRange(voice.Select(x => "ON " + x)); f = f.Select(x => "Filter: " + x).ToList();
            if (k > 0 && a.Eq.Count == 10 && a.Eq.Any(x => x != 0)) f.Insert(0, "GraphicEQ: " + ApoStudio.Bands.Format(Fx.Bands10.Select((x, i) => new[] { x, Num.Clamp(a.Eq[i] * k, -90, 90) })));
            double pre = a.Preamp - (a.AutoHeadroom ? Math.Min(Room, Headroom(f)) : 0); if (Math.Abs(pre) > 0.004) r.Add("Preamp: " + Num.F(pre) + " dB"); r.AddRange(f);
            List<string> st = new List<string>(); if (a.Swap) st.Add("Copy: L=R R=L"); if (a.Karaoke) st.AddRange(new[] { "Copy: KB=0.5*L+0.5*R", "Channel: KB", "Filter: ON LPQ Fc 150 Hz Q 0.7071", "Channel: all", "Copy: L=0.7*L+-0.7*R+KB R=0.7*L+-0.7*R+KB" }); double w = a.Mono ? 0 : a.Width / 100;
            if (w != 1) { string p = n((1 + w) / 2), q = n((1 - w) / 2); st.Add("Copy: L=" + p + "*L+" + q + "*R R=" + p + "*R+" + q + "*L"); }
            if (a.Balance != 0) { st.Add("Channel: " + (a.Balance > 0 ? "L" : "R")); double g = 1 - Math.Abs(a.Balance) / 100; st.Add("Preamp: " + (g <= 0.001 ? "-100" : Num.F(20 * Math.Log10(g))) + " dB"); }
            if (a.DelayL > 0) { st.Add("Channel: L"); st.Add("Delay: " + n(a.DelayL) + " ms"); } if (a.DelayR > 0) { st.Add("Channel: R"); st.Add("Delay: " + n(a.DelayR) + " ms"); }
            if (a.Crossfeed) st.AddRange(new[] { "Copy: XL=L XR=R", "Channel: XL XR", "Filter: ON LPQ Fc 700 Hz Q 0.5", "Delay: 0.3 ms", "Channel: all", "Copy: L=0.8*L+0.4*XR R=0.8*R+0.4*XL" });
            if (st.Count > 0) { r.Add("If: outputChannelCount >= 2"); r.AddRange(st.Select(x => "    " + x)); r.Add("    Channel: all"); r.Add("EndIf:"); }
            if (a.Metal > 0)
            {
                double g = a.Metal / 100 * 0.9; string dry = n(1 / (1 + g)), wet = n(g / (1 + g)); r.AddRange(new[] { "If: outputChannelCount >= 2", "    Copy: M1=L M2=R", "    Channel: M1 M2", "    Delay: 6 ms", "    Channel: all", "    Copy: L=" + dry + "*L+" + wet + "*M1 R=" + dry + "*R+" + wet + "*M2", "EndIf:" });
            }
            if (a.Chorus > 0 && Fx.Has(Fx.ChorusDll)) r.Add(Fx.Chorus(a.Chorus));
            if (Space.Used(a)) foreach (int rate in rates ?? new[] { 44100, 48000 }) { r.Add("If: sampleRate == " + rate); r.Add("    Convolution: " + Space.FileName(a, rate)); r.Add("EndIf:"); }
            if (a.Limiter && Fx.Has(Fx.LimitDll)) r.Add(Fx.Limit(a.Push)); if (devicePattern != "") r.Add("Device: all"); return r;
        }
        /// "Prevent clipping" turns the sound down by no more than this, or a strong bass boost would make everything else quiet.
        public const double Room = 6;
        /// Highest boost the tone controls add, in dB.
        public static double Headroom(List<string> filters)
        {
            if (filters.Count == 0) return 0; Curve c = new Analyzer(48000, new[] { "L" }, "", p => filters).Run("x", "L"); return Math.Max(0, Math.Round(c.Peak, 2));
        }
        /// Writes the tools file and keeps exactly one Include line for it at the top (or bottom) of config.txt.
        public static int[] Rates(MainWindow w) { return new[] { 44100, 48000 }.Concat(w.Devices.Select(d => d.Rate).Where(x => x > 0)).Distinct().OrderBy(x => x).ToArray(); }
        static ConfigLine Find(ConfigDoc d, string name) { return d.Lines.FirstOrDefault(x => x.Kind == Kind.Include && x.Args.Equals(name, StringComparison.OrdinalIgnoreCase)); }
        /// Keeps one Include line for a file at the top or bottom of the config. Packing mode always stays last.
        public static bool Place(ConfigDoc doc, string name, bool on, bool top)
        {
            ConfigLine l = Find(doc, name), last = (name == Name ? Find(doc, MicName) : null) ?? (name == MusicName ? null : Find(doc, MusicName)); if (l == null && !on) return false; int end = last != null ? doc.Lines.IndexOf(last) : doc.Lines.Count;
            if (l == null) { doc.Insert(top ? 0 : end, new[] { "Include: " + name }); return true; } bool c = false;
            if (l.Enabled != on) { doc.Edit(l, l.Compose(on, l.Args), null); c = true; } if (on && doc.Lines.IndexOf(l) != (top ? 0 : end - 1)) { doc.Move(new[] { l }, top ? 0 : end); c = true; } return c;
        }
        static ConfigDoc MainDoc(MainWindow w, out ConfigDoc open) { open = w.Docs.FirstOrDefault(x => x.Path != null && x.Path.Equals(Env.MainConfig, StringComparison.OrdinalIgnoreCase)); return open ?? (File.Exists(Env.MainConfig) ? ConfigDoc.Load(Env.MainConfig) : new ConfigDoc()); }
        /// The user's own Include rows that apply to everything; rows inside a Device or If section are left alone.
        static List<ConfigLine> Sets(ConfigDoc d)
        {
            List<ConfigLine> r = new List<ConfigLine>(); bool all = true; int depth = 0; foreach (ConfigLine l in d.Lines)
            {
                if (l.Enabled && l.Kind == Kind.Device) all = l.Args.Equals("all", StringComparison.OrdinalIgnoreCase); else if (l.Enabled && l.Kind == Kind.Expression) { string k = l.Key.ToLowerInvariant(); if (k == "if") depth++; else if (k == "endif") depth = Math.Max(0, depth - 1); }
                else if (l.Kind == Kind.Include && all && depth == 0 && l.Args != "" && !l.Args.Equals(Name, StringComparison.OrdinalIgnoreCase) && !l.Args.Equals(MicName, StringComparison.OrdinalIgnoreCase) && !l.Args.Equals(MusicName, StringComparison.OrdinalIgnoreCase)) r.Add(l);
            }
            return r;
        }
        public static List<ConfigLine> Sets(MainWindow w) { ConfigDoc open; try { return Sets(MainDoc(w, out open)); } catch (IOException) { } catch (UnauthorizedAccessException) { } return new List<ConfigLine>(); }
        public static string Label(string file) { string n = Num.FileName(file); return n.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ? n.Substring(0, n.Length - 4) : n; }
        /// Turns one of those rows on and the others off (null = the next one). Returns its name, or null if it is not there.
        public static string UseSet(MainWindow w, string file)
        {
            try
            {
                w.CheckDisk(); ConfigDoc open, d = MainDoc(w, out open); List<ConfigLine> all = Sets(d); if (all.Count == 0) return null; ConfigLine pick = file == null ? all[(all.FindIndex(l => l.Enabled) + 1) % all.Count] : all.FirstOrDefault(l => l.Args.Equals(file, StringComparison.OrdinalIgnoreCase)); if (pick == null) return null;
                foreach (ConfigLine l in all) if (l.Enabled != (l == pick)) d.Edit(l, l.Compose(l == pick, l.Args), null); if (d.Dirty) { if (open != null) w.Save(d); else d.Save(Env.MainConfig); } w.Recalc(); w.Remeasure(); return Label(pick.Args);
            }
            catch (IOException ex) { w.Say(ex.Message, true); } catch (UnauthorizedAccessException ex) { w.Say(ex.Message, true); } return null;
        }
        /// True when the given config lines end inside a Device or If section, which would also limit an Include added after them.
        public static bool EndsInSection(IEnumerable<string> lines)
        {
            string dev = "all"; int depth = 0; foreach (string x in lines) { string t = x.Trim(); if (t.StartsWith("Device:", StringComparison.OrdinalIgnoreCase)) dev = t.Substring(7).Trim(); else if (t.StartsWith("If:", StringComparison.OrdinalIgnoreCase)) depth++; else if (t.StartsWith("EndIf:", StringComparison.OrdinalIgnoreCase)) depth = Math.Max(0, depth - 1); }
            return depth > 0 || !dev.Equals("all", StringComparison.OrdinalIgnoreCase);
        }
        /// The mic file: packing when it is on or its key is held, otherwise empty.
        public static bool Checking; // the mic check is running
        /// Removes a check that was cut off, for example by a crash.
        public static void Unmark(AudioTools a) { try { string f = Path.Combine(Env.ConfigDir, MicName); if (File.Exists(f) && File.ReadAllText(f).Contains(ApoSetup.Marker[0])) WriteMic(a); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        public static void WriteMic(AudioTools a)
        {
            bool loud = (a.Packing || Quick.Held) && !MicCheck.Busy; string f = Path.Combine(Env.ConfigDir, MicName), t = loud ? string.Join("\r\n", Fx.Pack(a.PackPower)) + "\r\n" : "# Packing mode is off.\r\n"; bool better = a.Fixed() && !MicCheck.Busy; if (better) t = string.Join("\r\n", MicCheck.Rows(a)) + "\r\n" + t; if (Checking) t += string.Join("\r\n", ApoSetup.Marker) + "\r\n"; bool has = File.Exists(f);
            if (loud || better || a.PackKeys || has) Put(f, t);
        }
        /// Equalizer APO may be reading the file at that moment, so try a few times.
        static void Put(string file, string text) { for (int i = 0; ; i++) try { if (!File.Exists(file) || File.ReadAllText(file) != text) File.WriteAllText(file, text); return; } catch (IOException) { if (i >= 5) throw; System.Threading.Thread.Sleep(30); } }
        /// At the start: the plugin of this version, and the row that loads it.
        public static void FreshMusic(Settings s) { if (!Line.Used(s) || !Directory.Exists(Env.ConfigDir)) return; try { Line.Prepare(); Put(Path.Combine(Env.ConfigDir, MusicName), string.Join("\r\n", Line.Rows) + "\r\n"); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        public static bool Ours(string path) { return new[] { Name, MicName, MusicName }.Any(n => path.Equals(Path.Combine(Env.ConfigDir, n), StringComparison.OrdinalIgnoreCase)); }
        static bool Linked(string name) { Encoding e; return File.Exists(Env.MainConfig) && ConfigDoc.ReadText(Env.MainConfig, out e).Split('\n').Select(x => new ConfigLine(x.TrimEnd('\r'))).Any(x => x.Enabled && x.Kind == Kind.Include && x.Args.Equals(name, StringComparison.OrdinalIgnoreCase)); }
        public static bool MusicLinked { get { try { return Linked(MusicName); } catch (IOException) { return true; } catch (UnauthorizedAccessException) { return true; } } }
        public static bool MicLinked { get { try { return Linked(MicName); } catch (IOException) { return true; } catch (UnauthorizedAccessException) { return true; } } }
        /// Follows the config when the app's own rows were removed or turned off by hand.
        public static void Sync(AudioTools a)
        {
            if (!Directory.Exists(Env.ConfigDir)) return; try { if (a.On && !Linked(Name)) a.On = false; if (a.Packing && !a.PackKeys && !Linked(MicName)) a.Packing = false; } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        public static void Apply(MainWindow w)
        {
            w.CheckDisk(); // pick up changes from other programs first
            AudioTools a = w.S.Audio; if (!Directory.Exists(Env.ConfigDir)) return; AudioDevice d = w.Devices.FirstOrDefault(x => x.Guid == a.Device); string pat = a.Device == "" ? "" : d != null ? d.Pattern.Replace(";", "") : a.Device, file = Path.Combine(Env.ConfigDir, Name);
            WriteMic(a);
            if (a.On) { Put(file, string.Join("\r\n", Build(a, pat, Rates(w))) + "\r\n"); }
            ConfigDoc open = w.Docs.FirstOrDefault(x => x.Path != null && x.Path.Equals(Env.MainConfig, StringComparison.OrdinalIgnoreCase));
            if (open != null && open.Dirty) w.Save(open); // never mix half-edited rows into this change
            ConfigDoc doc = open ?? (File.Exists(Env.MainConfig) ? ConfigDoc.Load(Env.MainConfig) : new ConfigDoc { FinalNewLine = true });
            bool changed = Place(doc, MicName, a.Packing || a.PackKeys || a.Fixed(), false); changed |= Place(doc, Name, a.On, !a.AfterRows); bool line = Line.Used(w.S); if (line) Put(Path.Combine(Env.ConfigDir, MusicName), string.Join("\r\n", Line.Rows) + "\r\n"); changed |= Place(doc, MusicName, line, false); if (!changed) { w.Recalc(); w.Remeasure(); return; }
            if (open != null) w.Save(doc); else doc.Save(Env.MainConfig); w.Recalc(); w.Remeasure();
        }
    }

    public partial class AudioPage : ScrollViewer
    {
        readonly MainWindow w; readonly DispatcherTimer meter = new DispatcherTimer(DispatcherPriority.Background), write = new DispatcherTimer(); readonly StackPanel body = new StackPanel(); readonly List<Action> ticks = new List<Action>(); int n; StackPanel tools; bool active; public StackPanel EffectsPart { get { return tools; } }
        public AudioPage(MainWindow w)
        {
            this.w = w; VerticalScrollBarVisibility = ScrollBarVisibility.Auto; Focusable = false; body.Margin = new Thickness(8, 0, 8, 8); body.MaxWidth = 1100; Content = body;
            meter.Interval = TimeSpan.FromMilliseconds(40); meter.Tick += delegate { if (!w.IsActive && ++n % 5 != 0) return; try { foreach (Action a in ticks) a(); } catch (COMException) { Active(true); } catch (InvalidCastException) { Active(true); } };
            write.Interval = TimeSpan.FromMilliseconds(150); write.Tick += delegate { write.Stop(); Write(); };
        }
        bool writing; TextBlock sectFx, sectMic; SliderRow micSlider;
        void Sections()
        {
            bool cut = false; try { cut = File.Exists(Env.MainConfig) && ToolsFile.EndsInSection(File.ReadAllLines(Env.MainConfig)); } catch (IOException) { } AudioTools a = w.S.Audio;
            if (sectFx != null) sectFx.Visibility = cut && a.On && a.AfterRows ? Visibility.Visible : Visibility.Collapsed; if (sectMic != null) sectMic.Visibility = cut && (a.Packing || a.PackKeys) ? Visibility.Visible : Visibility.Collapsed;
        }
        Action packShow; public void PackChanged() { if (active && packShow != null) packShow(); }
        public void Commit() { write.Stop(); Write(); }
        /// Finishes a change that is still waiting, before the app closes.
        public void Flush()
        {
            if (!write.IsEnabled && !writing) return; write.Stop(); Try(() => { if (w.S.Audio.On && Directory.Exists(Env.ConfigDir)) Space.Ensure(w.S.Audio, ToolsFile.Rates(w)); ToolsFile.Apply(w); });
        }
        /// Rereads the switches from the config unless a change of ours is still on its way there.
        public void Sync() { if (!write.IsEnabled && !writing) ToolsFile.Sync(w.S.Audio); }
        public void Redraw() { if (active) Build(); }
        FrameworkElement PackCard()
        {
            AudioTools a = w.S.Audio; Action ch = () => { if (!write.IsEnabled) write.Start(); }; TextBlock st = Ui.Wrap(""); Button b = null; bool ready = w.Devices.Any(d => d.Input && d.ApoInstalled);
            Action show = () => { b.Content = a.Packing ? "Packing mode is ON - turn off" : "Turn on packing mode"; b.Style = (Style)Application.Current.FindResource(a.Packing ? (object)"Primary" : typeof(Button)); st.Text = !ready ? "Equalizer APO is not set up for any connected mic, so nothing will change yet. Press “Set up my mic”." : a.Packing ? "Your mic is now extremely loud and distorted for everyone who hears it." : "Off. Your mic sounds normal."; st.Res(TextBlock.ForegroundProperty, !ready || a.Packing ? "Warn" : "Muted"); };
            b = Ui.Btn("", () => { a.Packing = !a.Packing; if (a.Packing && micVol > 15) { mic.Volume = 0.15f; micVol = 15; if (micSlider != null) micSlider.Show(15); } show(); w.Hot.PackTimer(); ch(); }); b.IsEnabled = Env.Installed || Env.TestConfig; b.Padding = new Thickness(22, 9, 22, 9); show(); packShow = show;
            sectMic = Ui.Wrap("Your own rows end inside a Device or If section, so packing mode only works there. Add a “Device: all” or “EndIf:” row at the end."); sectMic.Res(TextBlock.ForegroundProperty, "Warn");
            WrapPanel row = Ui.W(b.Margin(0, 0, 8, 0)); if (!ready) row.Children.Add(Ui.Btn("Set up my mic", () => Search.Reveal(this, "My mic")).Named("Show my mic").Margin(0, 0, 8, 0)); row.Children.Add(Ui.Btn(w.S.Hot.ContainsKey("hold") ? "Hold to pack: " + w.Hot.Label("hold") : "Set a hold to pack key", () => { w.Go(2); w.SettingsP.Show("Hotkeys"); }));
            return Ui.Card("Packing mode", "One click makes your mic super loud, with no limiter. It only changes microphones, never your speakers or headphones.", Ui.V(row, new SliderRow("Power", "%", 0, 100, a.PackPower, 100, 1, v => { a.PackPower = v; if (a.Packing) ch(); else w.SaveSettings(); }, 104).Margin(0, 10, 0, 6), PackOff(a).Margin(0, 0, 0, 8), st, sectMic, Ui.Wrap("Discord tip: turn off Automatic Gain Control and noise suppression in its Voice settings, or Discord turns you back down.").Margin(0, 6, 0, 0), Fx.Has(Fx.GateDll) ? (UIElement)new Border() : Ui.Wrap("Tip: install the GVST bundle from Get plugins so background noise stays quiet between words.")));
        }
        FrameworkElement PackOff(AudioTools a)
        {
            int[] sec = { 0, 10, 30, 60, 300 }; object[] n = { "Never", "After 10 seconds", "After 30 seconds", "After 1 minute", "After 5 minutes" }; ComboBox c = Ui.Combo(n, n[Math.Max(0, Array.IndexOf(sec, (int)a.PackOff))], o => { a.PackOff = sec[Array.IndexOf(n, o)]; w.Hot.PackTimer(); w.SaveSettings(); }); c.Width = 170; c.Named("Turn packing off by itself"); TextBlock l = Ui.Text("Turn off by itself"); l.Width = 104; return Ui.H(l, c);
        }
        async void Write()
        {
            if (writing) { write.Start(); return; } writing = true;
            try
            {
                AudioTools a = w.S.Audio, snap = a.Copy(); int[] rates = ToolsFile.Rates(w); if (a.On && Directory.Exists(Env.ConfigDir)) await Task.Run(() => Space.Ensure(snap, rates));
                if (Space.FileName(snap, 1) != Space.FileName(w.S.Audio, 1)) { write.Start(); return; } // settings moved on while rendering
                Try(() => ToolsFile.Apply(w)); HearMake(); Sections(); if (Directory.Exists(Env.ConfigDir)) Space.Clean(w.S.Audio, rates); w.SaveSettings();
            }
            catch (IOException ex) { w.Say(ex.Message, true); } catch (UnauthorizedAccessException ex) { w.Say(ex.Message, true); } finally { writing = false; }
        }
        void Try(Action a) { try { a(); } catch (COMException ex) { w.Say(ex.Message, true); } catch (IOException ex) { w.Say(ex.Message, true); } catch (UnauthorizedAccessException ex) { w.Say(ex.Message, true); } catch (InvalidCastException ex) { w.Say(ex.Message, true); } }
        public void Active(bool on) { active = on; meter.Stop(); mic.Stop(); if (!on) HearEnd(); if (on) { Build(); meter.Start(); } }

        void Build()
        {
            Sync(); ticks.Clear(); body.Children.Clear(); w.ReloadDevices();
            UniformGrid two = new UniformGrid(); two.Uid = "Output and input"; two.Columns = 2; two.Children.Add(DeviceCard(false).Margin(0, 0, 5, 10)); two.Children.Add(DeviceCard(true).Margin(5, 0, 0, 10)); body.Children.Add(two); body.Children.Add(SetupCard()); if (Directory.Exists(Env.ConfigDir)) body.Children.Add(PodcastCard()); if (Directory.Exists(Env.ConfigDir)) body.Children.Add(EasyCard()); if (Directory.Exists(Env.ConfigDir)) { FrameworkElement sets = SetsCard(); if (sets != null) body.Children.Add(sets); } Settings v = w.S; if (v.Simple) body.Children.Add(PackCard()); body.Children.Add(VoxCard()); body.Children.Add(CheckCard()); body.Children.Add(NoiseCard()); body.Children.Add(MicCard().Fold(v)); body.Children.Add(GateCard().Fold(v)); if (!v.Simple) body.Children.Add(PackCard()); body.Children.Add(Tools().Fold(v)); Sections(); if (!v.Simple) body.Children.Add(Ui.Card("App volumes", "Each app has its own volume, EQ and mic switch on the Mixer page.", Ui.W(Ui.Btn("Open the mixer", () => w.Go(4)))));
            body.Children.Add(Ui.Card("More Windows audio settings", null, Ui.W(Ui.Btn("Choose equalizer devices", w.DeviceSelector).Margin(0, 0, 8, 0), Ui.Btn("Windows sound settings", () => MainWindow.Shell("ms-settings:sound")).Margin(0, 0, 8, 0), Ui.Btn("Classic sound control panel", () => MainWindow.Shell("mmsys.cpl")).Margin(0, 0, 8, 0), Ui.Btn("Refresh devices", () => Active(true)))).Fold(v)); Places.Apply(w.S, "Audio", body);
        }
        /// Big buttons for people who want good sound without plugins or graphs.
        FrameworkElement EasyCard()
        {
            AudioTools a = w.S.Audio; WrapPanel p = new WrapPanel(); string cur = a.On && a.Eq.All(x => x == 0) ? Easy.Match(a.Bass, a.Mid, a.Clarity, a.Treble, a.Preamp) : a.On ? "Custom" : "Normal"; foreach (string n in Easy.Names) { string q = n; Button b = Ui.Btn(q, () => w.Hot.Do("easy:" + q), q == cur ? "Primary" : null); b.ToolTip = Easy.What[q]; b.MinWidth = 92; b.Height = 36; b.IsEnabled = Env.Installed || Env.TestConfig; p.Children.Add(b.Margin(0, 0, 8, 8)); }
            AudioDevice hear = w.Devices.FirstOrDefault(d => !d.Input && d.Default); bool ready = hear != null ? hear.ApoInstalled : w.Devices.Any(d => !d.Input && d.ApoInstalled); StackPanel s = Ui.V(p); if (!ready) s.Children.Add(Ui.W(Ui.Wrap("Equalizer APO is not set up for your speakers or headphones yet, so these won't change what you hear. Setting them up stops sound for a few seconds. The EQ on the Mixer page works without it.", "Warn").Margin(0, 0, 0, 8), Ui.Btn("Set up my speakers", () => SetSpeakers(hear)).Margin(0, 0, 8, 0), Ui.Btn("Open the mixer", () => w.Go(4)))); s.Children.Add(Ui.Wrap("Fine-tune with the Bass, Mids, Clarity and Treble sliders under Sound effects.").Margin(0, 6, 0, 0)); return Ui.Card("Simple presets", "One click, no plugins needed.", s);
        }
        FrameworkElement SetsCard()
        {
            List<ConfigLine> all = ToolsFile.Sets(w); if (all.Count < 2) return null; WrapPanel p = new WrapPanel(); foreach (IGrouping<string, ConfigLine> x in all.GroupBy(l => l.Args, StringComparer.OrdinalIgnoreCase))
            {
                string file = x.Key, id = "set:" + file, name = ToolsFile.Label(file); bool on = x.Any(l => l.Enabled); Button b = Ui.Btn("", () => w.Hot.Do(id), on ? "Primary" : null), k = null; b.Content = new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis }; b.ToolTip = name; b.Named("Use " + name); b.Width = 176; b.Height = 34;
                k = Ui.Btn(!w.S.Hot.ContainsKey(id) ? "Key" : w.Hot.Failed.Contains(id) ? "Key in use" : w.Hot.Label(id), () => { if (w.S.Hot.ContainsKey(id)) { w.Hot.Set(id, null); Redraw(); } else w.Hot.Pick(k, id, Redraw); }); k.ToolTip = w.S.Hot.ContainsKey(id) ? "Click to remove this key" : "Set a key for this preset"; k.Named("Key for " + name); k.Keys(w, id, Redraw); k.Height = 34; p.Children.Add(Ui.H(b, k.Margin(4, 0, 0, 0)).Margin(0, 0, 14, 8));
            }
            return Ui.Card("My presets", "The files your config.txt includes. Click one to use it and turn the others off. Each can have its own key.", p);
        }
        FrameworkElement DeviceCard(bool input)
        {
            string title = input ? "Input" : "Output"; List<AudioDevice> all = w.Devices.Where(d => d.Input == input).ToList(); AudioDevice cur = all.FirstOrDefault(d => d.Default) ?? all.FirstOrDefault(); if (cur == null) return Ui.Card(title, input ? "No microphone or line-in is connected." : "No speakers or headphones are connected.", null);
            ComboBox c = Ui.Combo(all, cur, o => Try(() => { Audio.SetDefault((AudioDevice)o); w.Say("Default " + title.ToLower() + " is now " + ((AudioDevice)o).Connection + "."); Dispatcher.BeginInvoke((Action)(() => Active(active))); })); c.Named("Default " + title.ToLower() + " device"); StackPanel s = Ui.V(c);
            try
            {
                Endpoint e = Audio.Open(cur); SliderRow v = new SliderRow("Volume", "%", 0, 100, e.Volume * 100, 100, 1, x => Try(() => e.Volume = (float)(x / 100)), 62, false); CheckBox mu = Ui.Check("Mute", e.Mute, x => Try(() => e.Mute = x)); Meter m = new Meter(); int k = 0; ticks.Add(() => { m.Push(e.Peak); if (++k % 12 == 0) { v.Show(e.Volume * 100); mu.IsChecked = e.Mute; } }); s.Children.Add(v.Margin(0, 9, 0, 6)); s.Children.Add(m); s.Children.Add(mu.Margin(0, 9, 0, 0));
                if (input) m.ToolTip = "Moves while an app is using the microphone";
            }
            catch (COMException ex) { s.Children.Add(Ui.Wrap(ex.Message, "Warn")); }
            s.Children.Add(Ui.Wrap(cur.Format).Margin(0, 8, 0, 0)); s.Children.Add(Ui.Wrap(cur.ApoInstalled ? "Equalizer APO is on for this device" : "Equalizer APO is not set up for this device", cur.ApoInstalled ? "Good" : "Warn").Margin(0, 3, 0, 0)); return Ui.Card(title, null, s);
        }
        FrameworkElement EqPart(AudioTools a, Action ch)
        {
            if (a.Eq.Count != 10) a.Eq = new List<double>(new double[10]); GraphicEqView v = new GraphicEqView(); v.Height = 170; v.Least = 30; v.Pts = Fx.Bands10.Select((f, i) => new[] { f, a.Eq[i] }).ToList(); v.Range(); bool quiet = false; List<object> names = new List<object> { "Flat" }; foreach (KeyValuePair<string, string[]> h in Fx.EqGroups) { ComboBoxItem head = new ComboBoxItem { Content = h.Key, IsEnabled = false, FontWeight = FontWeights.Bold, Opacity = 0.7 }; TextSearch.SetText(head, " "); names.Add(head); names.AddRange(h.Value); } names.Add("Custom");
            Action store = () => { a.Eq = v.Pts.Select(p => p[1]).ToList(); ch(); };
            ComboBox c = Ui.Combo(names, names.Contains(a.EqName) ? a.EqName : "Custom", o => { if (!(o is string)) return; a.EqName = (string)o; double[] g; if (quiet || !Fx.Eq.TryGetValue(a.EqName, out g)) return; for (int i = 0; i < 10; i++) v.Pts[i][1] = g[i]; v.Range(); v.InvalidateVisual(); store(); }); c.Width = 170; c.Named("Equalizer preset");
            v.Edited += () => { quiet = true; c.SelectedItem = "Custom"; quiet = false; store(); };
            v.Menu(m => { m.Add("Make it flat", () => c.SelectedItem = "Flat"); MenuItem sets = m.Add("Presets", null); foreach (KeyValuePair<string, string[]> h in Fx.EqGroups) { MenuItem g = sets.Add(h.Key, null); foreach (string n in h.Value) { string q = n; g.Add(q, () => c.SelectedItem = q, a.EqName == q); } } });
            return Ui.V(Ui.W(Ui.Text("Equalizer", "Text", 13, true).Margin(0, 0, 14, 0), c, Ui.Text("Drag the points to make your own", "Muted").Margin(12, 0, 0, 0)), v.Margin(0, 8, 0, 0));
        }
        static FrameworkElement row(string t, FrameworkElement e) { DockPanel d = new DockPanel(); TextBlock l = Ui.Text(t); l.Width = 104; DockPanel.SetDock(l, Dock.Left); d.Children.Add(l); d.Children.Add(e); e.Named(t); return d.Margin(0, 3, 0, 3); }
        FrameworkElement need(string dll, string who, string t, FrameworkElement e) { return Fx.Has(dll) ? e : Ui.H(Ui.Text(t + " needs " + who, "Muted"), Ui.Btn("Get it", () => { w.Go(2); w.SettingsP.Show("Plugins"); }).Margin(10, 0, 0, 0)).Margin(0, 6, 0, 0); }
        static TextBlock head(string t) { TextBlock x = Ui.Text(t, "Text", 13, true); x.Margin = new Thickness(0, 0, 0, 4); return x; }
        static FrameworkElement two(UIElement l, UIElement r) { Grid g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) }); g.ColumnDefinitions.Add(new ColumnDefinition()); Grid.SetColumn(r, 2); g.Children.Add(l); g.Children.Add(r); return g; }
        int group; WrapPanel groupTabs; // outside the part that is greyed out, so you can look around while effects are off
        /// One row of tabs with one group of effects under it. The search opens the right one through Tag, like a folded card.
        FrameworkElement Groups(string[] names, params FrameworkElement[] parts)
        {
            StackPanel all = new StackPanel(); WrapPanel top = new WrapPanel(); groupTabs = top; Tgl[] tabs = new Tgl[names.Length]; Border[] b = new Border[names.Length]; Action<int> show = i => { group = i; for (int k = 0; k < b.Length; k++) { tabs[k].IsChecked = k == i; b[k].Visibility = k == i ? Visibility.Visible : Visibility.Collapsed; } };
            for (int i = 0; i < names.Length; i++) { int k = i; Tgl t = tabs[i] = new Tgl(); t.Content = names[i]; t.Named(names[i] + " effects"); t.SetResourceReference(StyleProperty, "PageTab"); t.Toggled += delegate { show(k); }; top.Children.Add(t); b[i] = new Border { Child = parts[i], Tag = (Action)(() => show(k)) }; all.Children.Add(b[i]); } show(group); return all;
        }
        FrameworkElement SpacePart(AudioTools a, Action ch, Func<string, string, double, double, double, double, double, Action<double>, SliderRow> S)
        {
            return two(Ui.V(head("Room"), row("Reverb", Ui.Combo(Space.Names, Space.Names.Contains(a.Reverb) ? a.Reverb : "Off", o => { a.Reverb = (string)o; ch(); })), S("Reverb amount", "%", 0, 100, a.ReverbAmount, 30, 1, v => a.ReverbAmount = v), S("Metallic", "%", 0, 100, a.Metal, 0, 1, v => a.Metal = v).Tip("A hollow, robotic ring"), need(Fx.ChorusDll, "the GVST bundle", "Chorus", S("Chorus", "%", 0, 100, a.Chorus, 0, 1, v => a.Chorus = v))), Ui.V(head("Echo"), Ui.Check("Echo", a.Echo, v => { a.Echo = v; ch(); }).Margin(0, 9, 0, 4), S("Echo time", "ms", 40, 1000, a.EchoTime, 300, 5, v => a.EchoTime = v), S("Echo amount", "%", 0, 100, a.EchoAmount, 35, 1, v => a.EchoAmount = v), S("Echo repeats", "%", 0, 85, a.EchoRepeat, 35, 1, v => a.EchoRepeat = v)));
        }
        FrameworkElement VoicePart(AudioTools a, Action ch, Func<string, string, double, double, double, double, double, Action<double>, SliderRow> S)
        {
            return two(Ui.V(head("Voice"), row("Voice style", Ui.Combo(Fx.Voices.Keys, Fx.Voices.ContainsKey(a.Voice ?? "") ? a.Voice : "None", o => { a.Voice = (string)o; ch(); })),
                need(Fx.LimitDll, "the GVST bundle", "Limiter", Ui.V(Ui.Check("Limiter (stops peaks at -1 dB)", a.Limiter, v => { a.Limiter = v; ch(); }).Margin(0, 5, 0, 2), S("Extra loudness", "dB", 0, 24, a.Push, 0, 0.5, v => a.Push = v)))), Ui.V(head("Noise"),
                need(Fx.NoiseDll, "RNNoise", "Noise removal", Ui.V(Ui.Check("Remove background noise from mics", a.Noise, v => { a.Noise = v; ch(); }).Margin(0, 9, 0, 2), NoiseRow(a.NoiseAt, v => { a.NoiseAt = v; ch(); }))),
                need(Fx.GateDll, "the GVST bundle", "Noise gate", Ui.V(Ui.Check("Noise gate (silence when you are not talking)", a.Gate, v => { a.Gate = v; ch(); }).Margin(0, 5, 0, 2), S("Opens above", "dB", -80, -10, a.GateDb, -45, 1, v => a.GateDb = v)))));
        }
        readonly MicTest mic = new MicTest(); string micId, hearId; double micVol = 50;
        FrameworkElement MicCard()
        {
            List<AudioDevice> ins = w.Devices.Where(d => d.Input).ToList(), outs = w.Devices.Where(d => !d.Input).ToList();
            if (ins.Count == 0 || outs.Count == 0) return Ui.Card("Mic test", ins.Count == 0 ? "Plug in a microphone to test it." : "Connect headphones or speakers to hear yourself.", null);
            AudioDevice i = ins.FirstOrDefault(d => d.Id == micId) ?? ins.FirstOrDefault(d => d.ApoInstalled) ?? ins.FirstOrDefault(d => d.Default) ?? ins[0], o = outs.FirstOrDefault(d => d.Id == hearId) ?? outs.FirstOrDefault(d => d.Default) ?? outs[0];
            TextBlock eq = Ui.Wrap(""), status = Ui.Wrap(""); System.Windows.Automation.AutomationProperties.SetLiveSetting(status, System.Windows.Automation.AutomationLiveSetting.Polite); Meter m = new Meter(); Button live = null, rec = null; mic.Volume = (float)(micVol / 100);
            Action info = () => { eq.Text = i.ApoInstalled ? "You will hear this mic with your equalizer and plugins." : "Equalizer APO is not set up for this mic, so you will hear it without your effects."; eq.Res(TextBlock.ForegroundProperty, i.ApoInstalled ? "Good" : "Warn"); }; info();
            Action<bool> go = lv => { HearEnd(); if (mic.State != MicTest.Mode.Off) mic.Stop(); else mic.Start(i, o, lv); };
            live = Ui.Btn("Hear myself live", () => go(true), "Primary"); rec = Ui.Btn("Record " + MicTest.RecordSeconds + " seconds and play back", () => go(false));
            ComboBox ci = Ui.Combo(ins, i, x => { mic.Stop(); i = (AudioDevice)x; micId = i.Id; info(); }), co = Ui.Combo(outs, o, x => { mic.Stop(); o = (AudioDevice)x; hearId = o.Id; }); ci.Named("Microphone to test"); co.Named("Play my voice through");
            Grid g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) }); g.ColumnDefinitions.Add(new ColumnDefinition()); StackPanel a = Ui.V(Ui.Text("Microphone", "Muted").Margin(0, 0, 0, 4), ci), b = Ui.V(Ui.Text("Play through", "Muted").Margin(0, 0, 0, 4), co); Grid.SetColumn(b, 2); g.Children.Add(a); g.Children.Add(b);
            ticks.Add(() =>
            {
                MicTest.Mode s = mic.State; m.Push(mic.Peak); bool off = s == MicTest.Mode.Off; live.Content = s == MicTest.Mode.Live ? "Stop" : "Hear myself live"; rec.Content = s == MicTest.Mode.Recording || s == MicTest.Mode.Playing ? "Stop" : "Record " + MicTest.RecordSeconds + " seconds and play back"; live.IsEnabled = off || s == MicTest.Mode.Live; rec.IsEnabled = off || s != MicTest.Mode.Live;
                bool warn = off ? mic.Error != "" : mic.Silent; string t = off ? (mic.Error != "" ? mic.Error : "Wear headphones for live mode, or the mic will pick up the speakers and squeal.") : mic.Silent ? "No sound is coming in. Check that the mic is not muted and that Windows lets desktop apps use it." : s == MicTest.Mode.Live ? "Listening. Say something." : s == MicTest.Mode.Recording ? "Recording… " + Num.F(Math.Max(0, MicTest.RecordSeconds - mic.Recorded), 0) + " s left" : "Playing it back";
                if (status.Text != t) { status.Text = t; status.Res(TextBlock.ForegroundProperty, warn ? "Warn" : "Muted"); }
            });
            return Ui.Card("Mic test", "Hear how you sound. Recordings stay in memory and are never saved.", Ui.V(g, eq.Margin(0, 8, 0, 8), micSlider = new SliderRow("Playback volume", "%", 0, 100, micVol, 50, 1, v => { micVol = v; mic.Volume = (float)(v / 100); }, 104), m.Margin(0, 6, 0, 10), Ui.W(live.Margin(0, 0, 8, 0), rec), status.Margin(0, 8, 0, 0)));
        }
        FrameworkElement Tools()
        {
            AudioTools a = w.S.Audio; Action ch = () => { if (!write.IsEnabled) write.Start(); }; tools = new StackPanel(); Func<string, string, double, double, double, double, double, Action<double>, SliderRow> S = (l, u, mn, mx, v, d, st, f) => new SliderRow(l, u, mn, mx, v, d, st, x => { f(x); ch(); }, 104);
            StackPanel eqx = Ui.V(EqPart(a, ch).Margin(0, 0, 0, 12), two(Ui.V(S("Volume", "dB", -30, 40, a.Preamp, 0, 0.5, v => a.Preamp = v), Ui.Check("Prevent clipping from boosts", a.AutoHeadroom, v => { a.AutoHeadroom = v; ch(); }).Tip("Turns the sound down by up to 6 dB to make room for boosts. Turn it off for the loudest sound.").Margin(0, 8, 0, 0)), S("EQ strength", "%", 0, 500, a.EqPower, 100, 5, v => a.EqPower = v).Tip("Makes the equalizer and the Tone sliders stronger or weaker")));
            FrameworkElement tone = two(Ui.V(head("Low sounds"), S("Sub bass", "dB", -30, 30, a.SubBass, 0, 0.5, v => a.SubBass = v).Tip("The deep rumble you feel more than hear"), S("Bass", "dB", -30, 30, a.Bass, 0, 0.5, v => a.Bass = v), S("Punch", "dB", -30, 30, a.Punch, 0, 0.5, v => a.Punch = v).Tip("The kick of drums"), S("Warmth", "dB", -30, 30, a.Warmth, 0, 0.5, v => a.Warmth = v).Tip("Fuller voices and guitars"), S("Cut rumble", "Hz", 0, 300, a.LowCut, 0, 5, v => a.LowCut = v)),
                Ui.V(head("High sounds"), S("Mids", "dB", -30, 30, a.Mid, 0, 0.5, v => a.Mid = v), S("Clarity", "dB", -30, 30, a.Clarity, 0, 0.5, v => a.Clarity = v), S("Treble", "dB", -30, 30, a.Treble, 0, 0.5, v => a.Treble = v), S("Air", "dB", -30, 30, a.Air, 0, 0.5, v => a.Air = v).Tip("Sparkle at the very top"), S("Less sharp S", "dB", 0, 30, a.Harsh, 0, 0.5, v => a.Harsh = v).Tip("Softens hissing S sounds"), S("Cut hiss", "Hz", 0, 20000, a.HighCut, 0, 250, v => a.HighCut = v)));
            FrameworkElement stereo = two(Ui.V(head("Left and right"), S("Balance", "", -100, 100, a.Balance, 0, 1, v => a.Balance = v), S("Width", "%", 0, 200, a.Width, 100, 1, v => a.Width = v), S("Delay left", "ms", 0, 100, a.DelayL, 0, 0.1, v => a.DelayL = v), S("Delay right", "ms", 0, 100, a.DelayR, 0, 0.1, v => a.DelayR = v)), Ui.V(head("Switches"), Ui.Check("Mono (same sound on both sides)", a.Mono, v => { a.Mono = v; ch(); }).Margin(0, 8, 0, 0), Ui.Check("Swap left and right", a.Swap, v => { a.Swap = v; ch(); }).Margin(0, 8, 0, 0), Ui.Check("Headphone crossfeed (feels more like speakers)", a.Crossfeed, v => { a.Crossfeed = v; ch(); }).Margin(0, 8, 0, 0), Ui.Check("Remove singing (karaoke)", a.Karaoke, v => { a.Karaoke = v; ch(); }).Tip("Works best on stereo songs with the singer in the middle").Margin(0, 8, 0, 0)));
            tools.Children.Add(Groups(new[] { "Equalizer", "Tone", "Space", "Stereo", "Voice" }, eqx, tone, SpacePart(a, ch, S), stereo, VoicePart(a, ch, S))); FrameworkElement all = tools; all.IsEnabled = a.On; all.Opacity = a.On ? 1 : 0.5;
            CheckBox on = Ui.Check("Use sound effects", a.On, v => { a.On = v; all.IsEnabled = v; all.Opacity = v ? 1 : 0.5; ch(); }); on.IsEnabled = Env.Installed || Env.TestConfig; List<object> devs = new List<object> { "Every device" }; devs.AddRange(w.Devices); object sel = w.Devices.FirstOrDefault(d => d.Guid == a.Device); if (sel == null && a.Device != "") { sel = "Disconnected device"; devs.Add(sel); }
            ComboBox dv = Ui.Combo(devs, sel ?? "Every device", o => { if (o is AudioDevice) a.Device = ((AudioDevice)o).Guid; else if ((string)o == "Every device") a.Device = ""; ch(); }); ComboBox order = Ui.Combo(new object[] { "Before my own rows", "After my own rows" }, a.AfterRows ? "After my own rows" : "Before my own rows", o => { a.AfterRows = ((string)o)[0] == 'A'; ch(); }); order.Named("When effects run"); dv.Named("Apply sound effects to"); WrapPanel top = Ui.W(on.Margin(0, 0, 22, 0), Ui.Text("Apply to:").Margin(0, 0, 7, 0), dv.Margin(0, 0, 14, 0), Ui.Text("Run:").Margin(0, 0, 7, 0), order.Margin(0, 0, 14, 0), Ui.Btn("Reset", () => { bool k = a.On; string d = a.Device; w.S.Audio = new AudioTools { On = k, Device = d, AfterRows = a.AfterRows, PackPower = a.PackPower, PackOff = a.PackOff }.KeepMic(a); ch(); Active(true); }));
            sectFx = Ui.Wrap("Your own rows end inside a Device or If section, so these effects only run there. Choose “Before my own rows” to run them everywhere."); sectFx.Res(TextBlock.ForegroundProperty, "Warn"); sectFx.Margin = new Thickness(0, 0, 0, 12);
            return Ui.Card("Sound effects", "Use these with or without your own rows. They live in “" + ToolsFile.Name + "”, so your configs stay as they are.", Ui.V(top.Margin(0, 0, 0, 14), sectFx, groupTabs.Margin(0, 0, 0, 12), tools));
        }
    }

    public partial class SettingsPage : DockPanel
    {
        readonly MainWindow w; string tab; readonly ContentControl host = new ContentControl(); readonly StackPanel nav = new StackPanel(); readonly DispatcherTimer save = new DispatcherTimer(); bool busy; readonly Grid bar; List<Hit> index; Action first; TextBox Find { get { return (TextBox)bar.Tag; } }
        public SettingsPage(MainWindow w)
        {
            this.w = w; Margin = new Thickness(8, 0, 8, 8); nav.Width = 170; nav.Margin(0, 0, 12, 0); bar = Ui.Finder("Search settings and your sounds (Ctrl+F)", "", v => Look(), First); bar.Margin(0, 0, 0, 10); DockPanel.SetDock(bar, Dock.Top); Children.Add(bar); DockPanel.SetDock(nav, Dock.Left); Children.Add(nav); Children.Add(host); save.Interval = TimeSpan.FromMilliseconds(500); save.Tick += delegate { save.Stop(); w.SaveSettings(); }; Board.Changed += () => Dispatcher.BeginInvoke((Action)Lights); Show(Env.Installed ? "Appearance" : "Setup");
        }
        public void Rebuild() { if (Find.Text.Trim() == "") Show(tab); }
        public void Refresh(string t) { if (tab == t) Rebuild(); }
        public void FocusSearch() { Find.Focus(); Find.SelectAll(); }
        void First() { if (first != null) first(); }
        /// Fills the page with whatever matches the search box.
        void Look()
        {
            string q = Find.Text.Trim(); if (q == "") { index = null; first = null; Show(tab); return; } if (index == null) index = Search.Index(w); foreach (Tgl t in nav.Children.OfType<Tgl>()) t.IsChecked = false;
            List<Clip> clips = Search.Sounds(w, q); List<Hit> hits = Search.Find(index, q); StackPanel p = new StackPanel(); p.MaxWidth = 900; first = null; sounds.Clear();
            Action cards = () => { if (hits.Count == 0) return; StackPanel l = new StackPanel(); foreach (Hit h in hits) { Hit x = h; Button b = Ui.Btn(x.Verb, () => Use(x)); b.MinWidth = 64; b.Named(x.Verb + " " + x.Title); DockPanel d = new DockPanel(); d.Margin(0, 4, 0, 4); DockPanel.SetDock(b, Dock.Right); d.Children.Add(b); d.Children.Add(Ui.V(Ui.Text(x.Title), Ui.Text(x.Where, "Muted", 11))); l.Children.Add(d); } p.Children.Add(Ui.Card("Settings", null, l)); if (first == null) first = () => Use(hits[0]); };
            bool named = clips.Any(c => c.Name.ToLowerInvariant().Contains(q.ToLowerInvariant())); if (!named) cards(); StackPanel s = new StackPanel(); foreach (Clip c in clips.Take(30)) { Clip x = c; Button b = Ui.Btn("Play", () => w.BoardTab().Toggle(x.Id)); b.MinWidth = 64; b.Named("Play " + x.Name); sounds[x.Id] = b; DockPanel d = new DockPanel(); d.Margin(0, 4, 0, 4); DockPanel.SetDock(b, Dock.Right); d.Children.Add(b); string key = "clip:" + x.Id; d.Children.Add(Ui.V(Ui.Text(x.Name), Ui.Text(w.S.Hot.ContainsKey(key) ? "Key: " + w.Hot.Label(key) : "No key set", "Muted", 11))); s.Children.Add(d); }
            if (named) first = () => w.BoardTab().Toggle(clips[0].Id); Button add = Ui.Btn("Add custom sounds…", () => w.BoardTab().Browse()); add.HorizontalAlignment = HorizontalAlignment.Left; s.Children.Add(add.Margin(0, clips.Count > 0 ? 8 : 0, 0, 0)); p.Children.Add(Ui.Card("Your sounds", clips.Count == 0 ? (w.S.Clips.Count == 0 ? "You have no sounds yet." : "None of your sounds match “" + q + "”.") : null, s)); if (named) cards();
            if (hits.Count == 0 && clips.Count == 0) p.Children.Insert(0, Ui.Card("Nothing found for “" + q + "”", "Try a shorter word, like bass, key or theme.", null)); ScrollViewer v = new ScrollViewer(); v.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; v.Focusable = false; v.Tag = "Search"; v.Content = p; host.Content = v; Lights();
        }
        readonly Dictionary<string, Button> sounds = new Dictionary<string, Button>();
        void Lights() { foreach (KeyValuePair<string, Button> x in sounds) x.Value.Content = Board.Playing(x.Key) ? "Stop" : "Play"; }
        void Use(Hit h) { if (h.Verb != "Use") Find.Text = ""; h.Go(); if (h.Verb == "Use") w.Say(h.Title + " is on."); }
        public void UseTheme(string name) { ThemeData t = w.S.Theme, n = ThemeData.Presets.First(x => x.Name == name).Clone(); n.Image = t.Image; n.Fit = t.Fit; n.ImageOpacity = t.ImageOpacity; n.Blur = t.Blur; n.GifSpeed = t.GifSpeed; n.PauseUnfocused = t.PauseUnfocused; if (n.Glass == "Off" && t.Glass == "Off") { n.Opacity = t.Opacity; n.Corner = t.Corner; } else if (n.Glass == "Off" && t.Image != "") n.Opacity = 0.7; n.Scale = t.Scale; n.Font = t.Font; n.Live = t.Live; n.LiveStrength = t.LiveStrength; n.LiveSound = t.LiveSound; w.S.Theme = n; Changed(); }
        public void Show(string t)
        {
            if (w.S.Simple && (t == "Phone" || t == "Share" || t == "Fps")) t = "Extras"; else if (!w.S.Simple && t == "Extras") t = "Phone"; tab = t; if (Find.Text != "") { Find.Text = ""; return; } nav.Children.Clear(); foreach (string x in w.S.Simple ? new[] { "Appearance", "Hotkeys", "Games", "Extras", "Plugins", "Setup" } : new[] { "Appearance", "Hotkeys", "Games", "Phone", "Share", "Fps", "Plugins", "Setup" }) { string q = x; Tgl b = new Tgl(); b.Content = q == "Plugins" ? "Get plugins" : q == "Setup" ? "Setup and general" : q == "Fps" ? "FPS counter" : q == "Games" ? "Game profiles" : q == "Phone" ? "Phone remote" : q == "Share" ? "Share packs" : q; b.Uid = (string)b.Content; b.IsChecked = q == t; b.HorizontalContentAlignment = HorizontalAlignment.Left; b.SetResourceReference(StyleProperty, "Ghost"); b.Padding = new Thickness(12, 8, 12, 8); b.Margin(0, 0, 0, 3); b.Toggled += delegate { Show(q); }; nav.Children.Add(b); } CheckBox sim = Ui.Check("Simple view", w.S.Simple, v => w.SimpleView(v)); sim.ToolTip = "Hides what you rarely need. Turn it off to see every option at once."; nav.Children.Add(sim.Margin(12, 16, 0, 0)); Places.Apply(w.S, "Settings", nav);
            ScrollViewer old = host.Content as ScrollViewer; double off = old != null && (string)old.Tag == t ? old.VerticalOffset : 0; ScrollViewer s = new ScrollViewer(); s.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; s.Focusable = false; s.Tag = t; StackPanel p = new StackPanel(); p.MaxWidth = 900; p.HorizontalAlignment = HorizontalAlignment.Stretch; if (t == "Appearance") Look(p); else if (t == "Hotkeys") w.Hot.Page(p, () => { if (tab == "Hotkeys") Show("Hotkeys"); }); else if (t == "Games") w.Play.Page(p, () => { if (tab == "Games") Show("Games"); }); else if (t == "Phone") w.PhonePage(p); else if (t == "Share") w.SharePage(p); else if (t == "Fps") FpsTab(p); else if (t == "Extras") { w.PhonePage(p); w.SharePage(p); FpsTab(p); } else if (t == "Plugins") Plug(p); else Setup(p); cards = p; Places.Apply(w.S, OrderKey, p); s.Content = p; host.Content = s; if (off > 0) Dispatcher.BeginInvoke((Action)(() => s.ScrollToVerticalOffset(off)), DispatcherPriority.Loaded);
        }
        void Changed() { w.ApplyTheme(); save.Stop(); save.Start(); }

        void Look(StackPanel p)
        {
            ThemeData t = w.S.Theme; WrapPanel pre = new WrapPanel();
            foreach (ThemeData x in ThemeData.Presets)
            {
                ThemeData q = x; Button b = Ui.Btn("", () => { UseTheme(q.Name); Rebuild(); });
                StackPanel sw = Ui.H(); foreach (string c in new[] { q.Bg, q.RowTop, q.Accent, q.CurveHigh }) { Border k = new Border(); k.Width = 28; k.Height = 26; k.Background = new SolidColorBrush(Theming.Col(c, Colors.Gray)); sw.Children.Add(k); } b.Content = Ui.V(sw, Ui.Text(q.Name).Margin(0, 6, 0, 0)); b.Padding = new Thickness(8); b.Margin(0, 0, 8, 8); b.Named("Theme " + q.Name); if (q.Name == t.Name) b.Res(Control.BorderBrushProperty, "Accent"); pre.Children.Add(b);
            }
            p.Children.Add(Ui.Card("Theme", "Classic dark matches the original editor.", pre));

            StackPanel bg = new StackPanel(); string file = t.Image == "" ? "No picture" : Path.GetFileName(t.Image) + (w.Back.FrameCount > 1 ? "  (" + w.Back.FrameCount + " frames)" : ""); Button rem = Ui.Btn("Remove", () => { t.Image = ""; if (t.Opacity == 0.7) t.Opacity = 1; Changed(); Rebuild(); }); rem.IsEnabled = t.Image != "";
            bg.Children.Add(Ui.W(Ui.Btn("Choose picture or GIF…", () => { OpenFileDialog f = new OpenFileDialog(); f.Filter = "Pictures and GIFs|*.gif;*.png;*.jpg;*.jpeg;*.bmp"; if (f.ShowDialog() != true) return; t.Image = f.FileName; if (t.Opacity > 0.85) t.Opacity = 0.7; Changed(); Rebuild(); }, "Primary"), rem.Margin(8, 0, 12, 0), Ui.Text(file, "Muted")));
            if (w.Back.Error != "") bg.Children.Add(Ui.Wrap(w.Back.Error, "Warn").Margin(0, 8, 0, 0)); ComboBox fit = Ui.Combo(new object[] { "Fill", "Fit", "Stretch", "Center" }, t.Fit, o => { t.Fit = (string)o; Changed(); }); fit.Width = 110; fit.Named("Picture size");
            StackPanel op = Ui.V(new SliderRow("Picture strength", "%", 5, 100, t.ImageOpacity * 100, 60, 1, v => { t.ImageOpacity = v / 100; Changed(); }), new SliderRow("Blur", "px", 0, 40, t.Blur, 0, 1, v => { t.Blur = v; Changed(); }), new SliderRow("GIF speed", "×", 0.25, 3, t.GifSpeed, 1, 0.05, v => { t.GifSpeed = v; Changed(); }), Ui.H(Ui.Text("Picture size").Margin(0, 0, 63, 0), fit).Margin(0, 5, 0, 0), Ui.Check("Pause the background when another window is in use", t.PauseUnfocused, v => { t.PauseUnfocused = v; Changed(); }).Margin(0, 10, 0, 0)); op.IsEnabled = t.Image != "" || t.Live != "None"; op.Margin(0, 10, 0, 0); if (!op.IsEnabled) op.Opacity = 0.5; bg.Children.Add(op);
            p.Children.Add(Ui.Card("Background", "You can also drop a picture or GIF anywhere on the window.", bg));

            WrapPanel gl = new WrapPanel(); foreach (string n in ThemeData.Glasses) { string q = n; gl.Children.Add(Ui.Btn(q, () => { t.Glass = q; if (q != "Off" && t.Opacity > 0.65) t.Opacity = 0.45; else if (q == "Off" && t.Image == "" && t.Live == "None") t.Opacity = 1; Changed(); Rebuild(); }, t.Glass == q ? "Primary" : null).Named("Glass " + q).Margin(0, 0, 8, 6)); } SliderRow tint = new SliderRow("Glass color", "%", 0, 100, t.Tint, 40, 1, v => { t.Tint = v; Changed(); }); tint.ToolTip = "Lower shows more of your desktop. Higher makes text easier to read."; tint.IsEnabled = t.Glass != "Off"; tint.Opacity = tint.IsEnabled ? 1 : 0.5;
            p.Children.Add(Ui.Card("Glass", "Your desktop shows through the window. Clear keeps it sharp, Frosted blurs it. Works with every theme.", Ui.V(gl, tint.Margin(0, 4, 0, 0), Ui.Wrap(!Theming.GlassWorks ? "Turn off Windows' high contrast to use glass." : "Frosted needs Windows 11 and “Transparency effects” turned on in Windows' color settings.").Margin(0, 6, 0, 0))));

            WrapPanel lv = new WrapPanel(); foreach (string n in LiveView.Names) { string q = n; lv.Children.Add(Ui.Btn(q, () => { t.Live = q; if (q != "None" && t.Opacity > 0.85) t.Opacity = 0.7; Changed(); Rebuild(); }, t.Live == q ? "Primary" : null).Named("Background " + q).Margin(0, 0, 8, 6)); } StackPanel lo = Ui.V(new SliderRow("Effect strength", "%", 5, 100, t.LiveStrength, 70, 1, v => { t.LiveStrength = v; Changed(); }), Ui.Check("Move with the sound", t.LiveSound, v => { t.LiveSound = v; Changed(); }).Margin(0, 6, 0, 0)); lo.IsEnabled = t.Live != "None"; lo.Opacity = lo.IsEnabled ? 1 : 0.5;
            p.Children.Add(Ui.Card("Interactive background", "Follows your mouse, your clicks and what is playing. It works on top of a picture too.", Ui.V(lv, lo.Margin(0, 4, 0, 0))).Fold(w.S));

            WrapPanel c1 = new WrapPanel(); Action<string, string, Action<string>> col = (n, v, f) => c1.Children.Add(new ColorButton(n, v, x => { f(x); t.Name = "Custom"; Changed(); }));
            col("Accent", t.Accent, x => t.Accent = x); col("Window", t.Bg, x => t.Bg = x); col("Panels", t.Panel, x => t.Panel = x); col("Row top", t.RowTop, x => t.RowTop = x); col("Row bottom", t.RowBottom, x => t.RowBottom = x); col("Text", t.Text, x => t.Text = x); col("Faint text", t.Muted, x => t.Muted = x); col("Buttons", t.Button, x => t.Button = x); col("Input boxes", t.Input, x => t.Input = x); col("Borders", t.Border, x => t.Border = x); col("Graph above 0 dB", t.CurveHigh, x => t.CurveHigh = x); col("Graph below 0 dB", t.CurveLow, x => t.CurveLow = x); col("Graph line", t.CurveLine, x => t.CurveLine = x); col("Graph grid", t.GridLine, x => t.GridLine = x); p.Children.Add(Ui.Card("Colors", null, c1).Fold(w.S));

            ComboBox font = Ui.Combo(Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(f => f), t.Font, o => { t.Font = (string)o; Changed(); }); font.Width = 200; font.Named("Font"); p.Children.Add(Ui.Card("Layout", null, Ui.V(new SliderRow("See-through rows", "%", 0, 85, (1 - t.Opacity) * 100, 0, 1, v => { t.Opacity = 1 - v / 100; Changed(); }), new SliderRow("Rounded corners", "px", 0, 16, t.Corner, 4, 1, v => { t.Corner = v; Changed(); }), new SliderRow("Interface size", "%", 80, 160, t.Scale * 100, 100, 5, v => { t.Scale = v / 100; Dispatcher.BeginInvoke((Action)Changed, DispatcherPriority.Background); }), Ui.H(Ui.Text("Font").Margin(0, 0, 105, 0), font).Margin(0, 5, 0, 0))).Fold(w.S));
            p.Children.Add(Ui.Card("Share your theme", null, Ui.W(Ui.Btn("Save theme…", () => { SaveFileDialog f = new SaveFileDialog(); f.Filter = "APO Studio theme|*.apotheme"; f.FileName = "My theme"; if (f.ShowDialog() == true) try { ThemeData x = t.Clone(); x.Image = ""; File.WriteAllText(f.FileName, new JavaScriptSerializer().Serialize(x)); // the picture path would reveal your Windows user name
                w.Say("Theme saved."); } catch (IOException ex) { w.Say(ex.Message, true); } catch (UnauthorizedAccessException ex) { w.Say(ex.Message, true); } }).Margin(0, 0, 8, 0), Ui.Btn("Load theme…", () => { OpenFileDialog f = new OpenFileDialog(); f.Filter = "APO Studio theme|*.apotheme"; if (f.ShowDialog() != true) return; try { ThemeData n = new JavaScriptSerializer().Deserialize<ThemeData>(File.ReadAllText(f.FileName)); if (n == null) throw new ArgumentException(); n = Pack.Safe(n); n.Image = t.Image; w.S.Theme = n; Changed(); Rebuild(); } catch (Exception) { w.Say("That file is not an APO Studio theme.", true); } }).Margin(0, 0, 8, 0), Ui.Btn("Reset everything", () => { w.S.Theme = new ThemeData(); Changed(); Rebuild(); }))).Fold(w.S));
        }

        void FpsTab(StackPanel p)
        {
            Button b = null; b = Ui.Btn(w.Fps.On ? "FPS counter is ON - turn off" : "Turn on FPS counter", () => { w.Fps.Toggle(); Rebuild(); }, w.Fps.On ? "Primary" : null); b.HorizontalAlignment = HorizontalAlignment.Left; b.Padding = new Thickness(18, 8, 18, 8); ComboBox c = Ui.Combo(FpsCounter.Corners, w.S.FpsCorner, o => { w.S.FpsCorner = (string)o; w.Fps.Look(); w.SaveSettings(); }); c.Width = 150; c.Named("Corner"); TextBlock l = Ui.Text("Corner"); l.Width = 130; Button k = null; k = Ui.Btn(w.Hot.Label("fps") == "Not set" ? "Set a key" : "Key: " + w.Hot.Label("fps"), () => w.Hot.Pick(k, "fps", Rebuild));
            p.Children.Add(Ui.Card("FPS counter", "Shows the frame rate of the game you are playing in a corner of your main screen.", Ui.V(b, Ui.H(l, c).Margin(0, 12, 0, 4), new SliderRow("Text size", "px", 10, 48, w.S.FpsSize, 18, 1, v => { w.S.FpsSize = v; w.Fps.Look(); w.SaveSettings(); }), Ui.H(k).Margin(0, 6, 0, 8), Ui.Wrap("Windows asks for permission each time you turn it on, because reading frame rates needs it. It only listens to Windows and never touches the game. It works with DirectX games in borderless or windowed mode. Games using Vulkan or OpenGL may show no number."))));
        }
        void Plug(StackPanel p)
        {
            if (!Env.Installed && Env.PluginDirOverride == null) { p.Children.Add(Ui.Card("Get plugins", "Install Equalizer APO first. The Setup page has the link.", null)); return; }
            int count = Directory.Exists(Env.PluginDir) ? Directory.GetFiles(Env.PluginDir, "*.dll", SearchOption.AllDirectories).Length : 0; List<CatalogItem> need = Plugins.Catalog.Where(c => c.OneClick && !c.Installed).ToList();
            Button all = Ui.Btn(need.Count == 0 ? "Free starter set installed" : "Install the free starter set (" + need.Count + ")", () => Get(need), "Primary"); all.IsEnabled = need.Count > 0 && !busy;
            Button file = Ui.Btn("Install from a file…", async () => { OpenFileDialog f = new OpenFileDialog(); f.Filter = "Plugins|*.dll;*.zip"; f.Multiselect = true; if (f.ShowDialog() == true) await w.InstallFrom(f.FileNames); }); Button scan = Ui.Btn("Import from other plugin folders", Import); file.IsEnabled = scan.IsEnabled = !busy; scan.ToolTip = "Copies 64-bit VST2 plugins that other installers put in the usual VST folders";
            p.Children.Add(Ui.Card("Get plugins", "You have " + count + " plugin files. New ones go straight into Equalizer APO's plugin folder, and nothing you already have is replaced. Windows asks for permission once.", Ui.V(Ui.W(all.Margin(0, 0, 8, 6), file.Margin(0, 0, 8, 6), scan.Margin(0, 0, 8, 6), Ui.Btn("Open plugin folder", () => MainWindow.Shell(Env.PluginDir)).Margin(0, 0, 0, 6)))));
            foreach (bool one in new[] { true, false })
            {
                StackPanel l = new StackPanel(); foreach (CatalogItem x in Plugins.Catalog.Where(c => c.OneClick == one))
                {
                    CatalogItem it = x; DockPanel r = new DockPanel(); r.Margin(0, 7, 0, 7); StackPanel b = Ui.H(); if (it.Installed) b.Children.Add(Ui.Text("Installed", "Good").Margin(0, 0, 10, 0)); else if (one) { Button g = Ui.Btn("Install", () => Get(new List<CatalogItem> { it })); g.IsEnabled = !busy; g.Named("Install " + it.Name); b.Children.Add(g.Margin(0, 0, 8, 0)); } b.Children.Add(Ui.Btn("Website", () => MainWindow.Shell(it.Page)).Named(it.Name + " website"));
                    DockPanel.SetDock(b, Dock.Right); r.Children.Add(b); r.Children.Add(Ui.V(Ui.H(Ui.Text(it.Name, "Text", 13, true), Ui.Text(it.By, "Muted").Margin(8, 0, 0, 0)), Ui.Wrap(it.What).Margin(0, 2, 12, 0))); l.Children.Add(r);
                }
                p.Children.Add(Ui.Card(one ? "One-click plugins" : "Get from the developer", one ? "Open source, downloaded from each developer's GitHub page." : "Download from the website, choosing 64-bit VST2 if it asks. Then drop the zip or dll on this window, or run its installer and use “Import from other plugin folders”.", l));
            }
        }
        async void Get(List<CatalogItem> items)
        {
            if (busy) return; busy = true; Rebuild(); string st = Plugins.NewStaging(); List<string> bad = new List<string>(); string res = "";
            try { foreach (CatalogItem it in items) try { if (await Plugins.Download(it, st, s => Dispatcher.BeginInvoke((Action)(() => w.Say(it.Name + ": " + s)))) == 0) bad.Add(it.Name + " (no 64-bit VST2 inside)"); } catch (Exception ex) { bad.Add(it.Name + " (" + ex.Message + ")"); } if (Directory.GetFiles(st).Length > 0) res = await Task.Run(() => Plugins.Install(st)); }
            catch (IOException ex) { res = ex.Message; } catch (UnauthorizedAccessException ex) { res = ex.Message; } finally { Plugins.Discard(st); busy = false; }
            w.Say((res + (bad.Count > 0 ? " Could not get: " + string.Join(", ", bad) : "")).Trim(), bad.Count > 0); if (tab == "Plugins") Rebuild();
        }
        async void Import()
        {
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles); List<string> dirs = new[] { @"VSTPlugins", @"Steinberg\VSTPlugins", @"Common Files\VST2", @"Common Files\Steinberg\VST2", @"VST" }.Select(d => Path.Combine(pf, d)).Where(Directory.Exists).ToList();
            if (dirs.Count == 0) { w.Say("No other VST folders found on this PC."); return; } await w.InstallFrom(dirs);
        }

        FrameworkElement Backups()
        {
            StackPanel s = new StackPanel(); try
            {
                foreach (Tuple<string, string, DateTime> x in Backup.List().Take(12)) { Tuple<string, string, DateTime> q = x; DockPanel d = new DockPanel(); d.Margin(0, 3, 0, 3); Button b = Ui.Btn("Restore", () => { try { string to = Backup.Restore(q.Item1, q.Item2); foreach (ConfigDoc o in w.Docs.Where(z => z.Path != null && z.Path.Equals(to, StringComparison.OrdinalIgnoreCase)).ToList()) o.Reload(); w.Recalc(); w.Remeasure(); Rebuild(); w.Say(q.Item2 + " is back to how it was at " + q.Item3.ToString("HH:mm") + "."); } catch (IOException ex) { w.Say(ex.Message, true); } catch (UnauthorizedAccessException ex) { w.Say(ex.Message, true); } }); b.Named("Restore " + q.Item2 + " from " + q.Item3.ToString("d MMM HH:mm:ss")); DockPanel.SetDock(b, Dock.Right); d.Children.Add(b); d.Children.Add(Ui.V(Ui.Text(q.Item2), Ui.Text(q.Item3.ToString("d MMM yyyy, HH:mm:ss"), "Muted", 11))); s.Children.Add(d); }
            }
            catch (IOException ex) { s.Children.Add(Ui.Wrap(ex.Message, "Warn")); } catch (UnauthorizedAccessException ex) { s.Children.Add(Ui.Wrap(ex.Message, "Warn")); }
            return Ui.Card("Backups", s.Children.Count == 0 ? "None yet. One is made the first time a file changes." : "Go back to an earlier version. The current one is backed up first, so you can always return to it.", s);
        }
        FrameworkElement Updates()
        {
            TextBlock s = Ui.Wrap(""); Button go = Ui.Btn("Restart now", () => w.Up.Restart(), "Primary"), look = Ui.Btn("Check now", () => w.Up.Check(true)); look.IsEnabled = Update.Ready; Action show = () => { s.Text = w.Up.Status; s.Visibility = s.Text == "" ? Visibility.Collapsed : Visibility.Visible; go.Visibility = w.Up.Found != null && Update.CanWrite() ? Visibility.Visible : Visibility.Collapsed; }; show(); s.Loaded += delegate { w.Up.Changed -= show; w.Up.Changed += show; show(); }; s.Unloaded += delegate { w.Up.Changed -= show; };
            return Ui.Card("Updates", "You have version " + Update.Show(Update.Mine) + ". New versions come from GitHub. Your settings and sounds stay as they are.", Ui.V(Ui.Check("Update automatically", w.S.AutoUpdate, v => { w.S.AutoUpdate = v; w.SaveSettings(); if (v) w.Up.Check(false); else w.Up.Forget(); }), s.Margin(0, 6, 0, 0), Ui.W(look.Margin(0, 0, 8, 0), go.Margin(0, 0, 8, 0), Ui.Btn("What's new", () => w.WhatsNew())).Margin(0, 10, 0, 0)));
        }
        void Setup(StackPanel p)
        {
            w.ReloadDevices(); StackPanel s = new StackPanel(); Action<bool, string, string, string, Action> row = (ok, a, b, btn, act) => { DockPanel r = new DockPanel(); r.Margin(0, 6, 0, 6); if (btn != null) { Button k = Ui.Btn(btn, act); DockPanel.SetDock(k, Dock.Right); r.Children.Add(k); } TextBlock g = Ui.Glyph(ok ? "\uE73E" : "\uE7BA", 16).Res(TextBlock.ForegroundProperty, ok ? "Good" : "Warn").Margin(0, 0, 12, 0); g.VerticalAlignment = VerticalAlignment.Center; r.Children.Add(g); r.Children.Add(Ui.V(Ui.Text(a), Ui.Wrap(b))); s.Children.Add(r); };
            row(Env.Installed, "Equalizer APO", Env.Installed ? "Installed in " + Env.InstallDir : "Not installed. APO Studio needs it to change your sound.", Env.Installed ? null : "Download page", () => MainWindow.Shell("https://sourceforge.net/projects/equalizerapo/"));
            if (Env.Installed) { bool wr = true; try { string f = Path.Combine(Env.ConfigDir, ".apostudio-" + Guid.NewGuid().ToString("N") + ".tmp"); using (File.Create(f, 1, FileOptions.DeleteOnClose)) { } } catch (UnauthorizedAccessException) { wr = false; } catch (IOException) { wr = false; } row(wr, "Config folder", wr ? "Ready to save changes" : "Windows blocks changes to " + Env.ConfigDir, "Open folder", () => MainWindow.Shell(Env.ConfigDir)); List<AudioDevice> on = w.Devices.Where(d => d.ApoInstalled).ToList(); row(on.Count > 0, "Devices", on.Count > 0 ? "Equalizer is on for " + string.Join(", ", on.Select(d => d.Name)) : "None of the devices connected right now use the equalizer. Tick yours in the device selector, then restart Windows.", "Choose devices", w.DeviceSelector); }
            p.Children.Add(Ui.Card("Setup check", null, s)); p.Children.Add(Ui.Card("General", "The first time a file changes each session, a copy goes into the backups folder. The latest 20 per file are kept.", Ui.W(Ui.Btn("Open backups", () => { Directory.CreateDirectory(Backup.Dir); MainWindow.Shell(Backup.Dir); }).Margin(0, 0, 8, 0), Ui.Btn("Open the original editor", w.OriginalEditor).Margin(0, 0, 8, 0), Ui.Btn("First-start guide", w.Guide))).Fold(w.S));
            p.Children.Add(w.Hot.TrayCard()); p.Children.Add(InstallCard()); p.Children.Add(Updates()); p.Children.Add(Backups().Fold(w.S));
            p.Children.Add(Ui.Card("About", "APO Studio is an unofficial editor for Equalizer APO by Jonas Dahlinger. It uses the same config files and does not modify the original program.", null).Fold(w.S));
        }
    }
}
