using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace ApoStudio
{
    public class Clip { public string Id = "", Name = "", File = ""; public double Volume = 100, Start, End, FadeIn, FadeOut; public bool Loop; public string Folder = "", Color = "", Picture = ""; /* seconds; End 0 = to the end */ public bool Trimmed() { return Start > 0 || End > 0 || FadeIn > 0 || FadeOut > 0; } }

    /// Decoded 16-bit sound.
    public class Pcm { public byte[] Data; public int Rate, Ch; public float Even = 1, Want = 1; public bool Music; internal Pcm Limited; public double Seconds { get { return Data.Length / (double)(Rate * Ch * 2); } } }

    /// Reads any sound file Windows can play (mp3, wav, m4a, wma, flac and more) through Media Foundation.
    public static class Decoder
    {
        // Only the methods used here are real; the rest keep the COM method order.
        [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IType { void a0(); void a1(); void a2(); void a3(); [PreserveSig] int GetUINT32([In] ref Guid k, out int v); void b0(); void b1(); void b2(); void b3(); void b4(); void b5(); void b6(); void b7(); void b8(); void b9(); void b10(); void b11(); void b12(); [PreserveSig] int SetUINT32([In] ref Guid k, int v); void c0(); void c1(); [PreserveSig] int SetGUID([In] ref Guid k, [In] ref Guid v); }
        [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IReader { void a0(); [PreserveSig] int Select(int s, bool on); void a1(); [PreserveSig] int GetType(int s, out IType t); [PreserveSig] int SetType(int s, IntPtr r, IType t); void a2(); [PreserveSig] int Read(int s, int ctl, out int actual, out int flags, out long time, out ISample sample); }
        [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ISample { void s0(); void s1(); void s2(); void s3(); void s4(); void s5(); void s6(); void s7(); void s8(); void s9(); void s10(); void s11(); void s12(); void s13(); void s14(); void s15(); void s16(); void s17(); void s18(); void s19(); void s20(); void s21(); void s22(); void s23(); void s24(); void s25(); void s26(); void s27(); void s28(); void s29(); void s30(); void s31(); void s32(); void s33(); void s34(); void s35(); void s36(); void s37(); [PreserveSig] int Contiguous(out IBuffer b); }
        [ComImport, Guid("045FA593-8799-42b8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IBuffer { [PreserveSig] int Lock(out IntPtr p, out int max, out int len); [PreserveSig] int Unlock(); }
        [DllImport("mfplat")] static extern int MFStartup(int v, int f); [DllImport("mfplat")] static extern int MFCreateMediaType(out IType t); [DllImport("mfreadwrite", CharSet = CharSet.Unicode)] static extern int MFCreateSourceReaderFromURL(string url, IntPtr attr, out IReader r);
        static Guid major = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), sub = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), audio = new Guid("73647561-0000-0010-8000-00AA00389B71"), pcm = new Guid("00000001-0000-0010-8000-00aa00389b71"), bits = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"), chans = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a"), rate = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
        static bool started; const int First = -3; public const int MaxSeconds = 600;
        static void Check(int hr, string file) { if (hr < 0) throw new InvalidDataException("Windows could not play " + Path.GetFileName(file) + "."); }

        /// Surround to stereo. Voices are usually in the center, so just keeping the front left and right would lose them.
        internal static void Fold(byte[] d, int len, int ch, Stream to)
        {
            int side = ch == 4 ? 2 : ch == 5 ? 3 : 4; byte[] o = new byte[len / (ch * 2) * 4]; int at = 0; for (int i = 0; i + ch * 2 <= len; i += ch * 2) for (int k = 0; k < 2; k++)
                {
                    double v = BitConverter.ToInt16(d, i + k * 2); if (ch != 4) v += 0.707 * BitConverter.ToInt16(d, i + 4); for (int q = side + k; q < ch; q += 2) v += 0.5 * BitConverter.ToInt16(d, i + q * 2); short r = (short)Math.Max(-32768, Math.Min(32767, v * 0.6)); o[at++] = (byte)r; o[at++] = (byte)(r >> 8);
                }
            to.Write(o, 0, at);
        }
        public static Pcm Read(string file)
        {
            if (!File.Exists(file)) throw new FileNotFoundException("This sound file is missing: " + Path.GetFileName(file)); lock (typeof(Decoder)) if (!started) { Check(MFStartup(0x20070, 0), file); started = true; }
            IReader r = null; IType t = null, got = null; try
            {
                Check(MFCreateSourceReaderFromURL(file, IntPtr.Zero, out r), file); r.Select(-2, false); Check(r.Select(First, true), file); Check(MFCreateMediaType(out t), file); t.SetGUID(ref major, ref audio); t.SetGUID(ref sub, ref pcm); t.SetUINT32(ref bits, 16); Check(r.SetType(First, IntPtr.Zero, t), file); Check(r.GetType(First, out got), file);
                int ch, hz; Check(got.GetUINT32(ref chans, out ch), file); Check(got.GetUINT32(ref rate, out hz), file); if (ch < 1 || hz < 1000) throw new InvalidDataException(Path.GetFileName(file) + " has no sound Windows can play."); int keep = Math.Min(2, ch); MemoryStream m = new MemoryStream(); long max = (long)MaxSeconds * hz * keep * 2;
                while (m.Length < max)
                {
                    int act, fl; long time; ISample s; Check(r.Read(First, 0, out act, out fl, out time, out s), file); if ((fl & 0x20) != 0 && m.Length == 0) { Marshal.ReleaseComObject(got); got = null; Check(r.GetType(First, out got), file); Check(got.GetUINT32(ref chans, out ch), file); Check(got.GetUINT32(ref rate, out hz), file); keep = Math.Min(2, ch); max = (long)MaxSeconds * hz * keep * 2; } if (s != null) // some AAC files reveal their real speed only now
                    { IBuffer b; Check(s.Contiguous(out b), file); IntPtr p; int cap, len; Check(b.Lock(out p, out cap, out len), file); byte[] d = new byte[len]; Marshal.Copy(p, d, 0, len); b.Unlock(); Marshal.ReleaseComObject(b); Marshal.ReleaseComObject(s); if (ch == keep) m.Write(d, 0, len); else Fold(d, len, ch, m); }
                    if ((fl & 3) != 0) break; // end or error
                }
                Pcm o = new Pcm { Data = m.ToArray(), Rate = hz, Ch = keep }; if (o.Data.Length == 0) throw new InvalidDataException(Path.GetFileName(file) + " has no sound in it."); o.Even = Evenness(o); return o;
            }
            finally { foreach (object x in new object[] { r, t, got }) if (x != null) Marshal.ReleaseComObject(x); }
        }
        /// Gain that brings the loud parts of any clip to the same level (-12 dB) without clipping. Loudness is weighted the way ears hear it, so a deep sound and a bright one match too.
        /// Want is the gain without looking at the peaks: a clip with short spikes needs more than fits, and Even() below makes room for it.
        public static float Evenness(Pcm p)
        {
            int f = p.Ch * 2, all = p.Data.Length / f, block = Math.Max(1, p.Rate / 5); double peak = 1; double[] c = Weight(p.Rate), z = new double[8]; List<double> e = new List<double>(); byte[] d = p.Data; double sum = 0; int count = 0;
            for (int i = 0; i < all; i++)
            {
                for (int k = 0; k < p.Ch; k++)
                {
                    int at = i * f + k * 2; double x = (short)(d[at] | d[at + 1] << 8); if (x > peak) peak = x; else if (-x > peak) peak = -x; int s = (k & 1) * 4;
                    double y = c[0] * x + z[s]; z[s] = c[1] * x - c[3] * y + z[s + 1]; z[s + 1] = c[2] * x - c[4] * y; double v = y + z[s + 2]; z[s + 2] = -2 * y - c[5] * v + z[s + 3]; z[s + 3] = y - c[6] * v; sum += v * v;
                }
                if (++count == block || i == all - 1) { e.Add(sum / count / p.Ch); sum = 0; count = 0; }
            }
            p.Want = 1; if (e.Count == 0) return 1; double top = e.Max(); if (top < 100) return 1; double rms = Math.Sqrt(e.Where(x => x > top / 10).Average()); p.Want = (float)Math.Min(12, 32768 * 0.251 / rms); return (float)Math.Min(p.Want, 32100 / peak);
        }
        /// The two filters from the broadcast loudness standard (ITU-R BS.1770) for any sample rate, with 1 kHz left as it is.
        static double[] Weight(double rate)
        {
            double k = Math.Tan(Math.PI * Math.Min(1681.974450955533, rate * 0.45) / rate), q = 0.7071752369554196, vh = Math.Pow(10, 3.999843853973347 / 20), vb = Math.Pow(vh, 0.4996667741545416), a0 = 1 + k / q + k * k, g = Math.Pow(10, -0.691 / 20);
            double b0 = (vh + vb * k / q + k * k) / a0, b1 = 2 * (k * k - vh) / a0, b2 = (vh - vb * k / q + k * k) / a0, a1 = 2 * (k * k - 1) / a0, a2 = (1 - k / q + k * k) / a0; k = Math.Tan(Math.PI * 38.13547087602444 / rate); q = 0.5003270373238773; double h = 1 + k / q + k * k; return new[] { b0 * g, b1 * g, b2 * g, a1, a2, 2 * (k * k - 1) / h, (1 - k / q + k * k) / h };
        }
        /// A sound ready to play at the common loudness, and the gain it still needs. Spikes that would clip are turned down for a moment instead of holding the whole sound back.
        public static Pcm Level(Pcm p, out float gain)
        {
            gain = p.Even; if (p.Music || p.Seconds > 60 || p.Want < p.Even * 1.06f) return p; gain = 1; if (p.Limited == null) p.Limited = Limit(p, Math.Min(p.Want, p.Even * 2.8f)); return p.Limited;
        }
        public static Pcm Limit(Pcm p, float gain)
        {
            int f = p.Ch * 2, n = p.Data.Length / f; float[] g = new float[n]; byte[] o = new byte[n * f]; const float top = 32100; for (int i = 0; i < n; i++) { int m = 1; for (int c = 0; c < p.Ch; c++) m = Math.Max(m, Math.Abs((int)BitConverter.ToInt16(p.Data, i * f + c * 2))); g[i] = Math.Min(1, top / (m * gain)); }
            float up = 1f / Math.Max(1, p.Rate / 200), down = 1f / Math.Max(1, p.Rate / 8); for (int i = n - 2; i >= 0; i--) g[i] = Math.Min(g[i], g[i + 1] + up); for (int i = 1; i < n; i++) g[i] = Math.Min(g[i], g[i - 1] + down); // 5 ms before a spike, 125 ms after it
            for (int i = 0; i < n; i++) for (int c = 0; c < p.Ch; c++) { int at = i * f + c * 2; short v = (short)(BitConverter.ToInt16(p.Data, at) * gain * g[i]); o[at] = (byte)v; o[at + 1] = (byte)(v >> 8); } return new Pcm { Data = o, Rate = p.Rate, Ch = p.Ch };
        }
    }

    /// Plays clips to one or two devices at once. Windows mixes overlapping clips.
    public static class Board
    {
        class Play { public volatile bool Stop; public int Left; }
        static readonly Dictionary<string, Play> now = new Dictionary<string, Play>(); static readonly Dictionary<string, Pcm> cache = new Dictionary<string, Pcm>();
        public static event Action Changed, Halted; public static event Action<string> Failed; // Halted: everything was told to stop, so nothing may follow
        static void Ping() { Action c = Changed; if (c != null) c(); } static void Fail(string s) { Action<string> f = Failed; if (f != null) f(s); }
        public static bool Playing(string id) { lock (now) return now.ContainsKey(id); } public static bool Any { get { lock (now) return now.Count > 0; } }
        public static void Stop(string id = null) { lock (now) foreach (string k in now.Keys.ToList()) if (id == null || k == id) { now[k].Stop = true; now.Remove(k); } if (id == null) { Action h = Halted; if (h != null) h(); } Ping(); }
        public static Pcm Load(string f) { Pcm p; lock (cache) if (cache.TryGetValue(f, out p)) return p; p = Decoder.Read(f); if (p.Seconds <= 60) lock (cache) { if (cache.Values.Sum(x => (long)x.Data.Length) > 80000000) cache.Clear(); cache[f] = p; } return p; }
        static readonly Dictionary<string, Pcm> cuts = new Dictionary<string, Pcm>();
        /// The part of a clip that should play. The last few cuts are kept, so a key press starts at once.
        public static Pcm Part(string file, Clip c)
        {
            Pcm p = Load(file); if (!c.Trimmed()) return p; string k = file + "|" + c.Start + "|" + c.End + "|" + c.FadeIn + "|" + c.FadeOut; Pcm r; lock (cuts) if (cuts.TryGetValue(k, out r)) return r; r = Wav.Cut(p, c.Start, c.End, c.FadeIn, c.FadeOut); if (r.Seconds <= 60) lock (cuts) { if (cuts.Count > 40 || cuts.Values.Sum(x => (long)x.Data.Length) > 60000000) cuts.Clear(); cuts[k] = r; } return r;
        }
        public static void Forget(string f) { lock (cache) cache.Remove(f); }
        /// Volumes are read while playing, so sliders work on a clip that is already running.
        public static Task Start(string id, string file, bool even, bool loop, params KeyValuePair<string, Func<double>>[] to) { return Start(id, () => Load(file), even, loop, to); }
        public static Task Start(string id, Func<Pcm> load, bool even, bool loop, params KeyValuePair<string, Func<double>>[] to)
        {
            Stop(id); Play p = new Play { Left = to.Length }; lock (now) now[id] = p; Ping();
            return Task.Factory.StartNew(() => // its own thread: it waits until the sound ends
            {
                try
                {
                    Pcm d = load(); float e = 1; if (even) d = Decoder.Level(d, out e); List<Thread> all = new List<Thread>(); foreach (KeyValuePair<string, Func<double>> t in to) { KeyValuePair<string, Func<double>> x = t; Thread th = new Thread(() => { try { MicTest.Out(x.Key, d, () => x.Value() * e, () => p.Stop, loop); } catch (Exception ex) { if (!p.Stop) Fail(ex.Message); } }); th.IsBackground = true; th.Priority = ThreadPriority.AboveNormal; th.Start(); all.Add(th); }
                    foreach (Thread th in all) th.Join();
                }
                catch (Exception ex) { Fail(ex.Message); }
                lock (now) { Play q; if (now.TryGetValue(id, out q) && q == p) now.Remove(id); } Ping();
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }

        public static bool Virtual(AudioDevice d) { string n = d.Name.ToLowerInvariant(); return n.Contains("voicemeeter") || n.Contains("cable") || n.Contains("virtual"); }
        public static bool NeedsVoicemeeter(AudioDevice d) { return d != null && d.Name.IndexOf("voicemeeter", StringComparison.OrdinalIgnoreCase) >= 0; }
        public static bool VoicemeeterRunning { get { System.Diagnostics.Process[] a = System.Diagnostics.Process.GetProcesses(); try { return a.Any(p => p.ProcessName.StartsWith("voicemeeter", StringComparison.OrdinalIgnoreCase)); } finally { foreach (System.Diagnostics.Process p in a) p.Dispose(); } } }
        const double Hz = 1379;
        public static Pcm Tone(double sec, double amp) { byte[] b = new byte[(int)(48000 * sec) * 4]; for (int i = 0; i < b.Length / 4; i++) { double fade = Math.Min(1, Math.Min(i, b.Length / 4 - i) / 480.0); short v = (short)(32767 * amp * fade * Math.Sin(2 * Math.PI * Hz * i / 48000)); b[i * 4] = b[i * 4 + 2] = (byte)v; b[i * 4 + 1] = b[i * 4 + 3] = (byte)(v >> 8); } return new Pcm { Data = b, Rate = 48000, Ch = 2 }; }
        /// Is the test tone in this recording (left channel)? Compares it with nearby pitches, so talking or noise does not count.
        public static bool Heard(Pcm r)
        {
            int f = r.Ch * 2, len = r.Rate / 10; for (int at = 0; at + len * f <= r.Data.Length; at += len * f / 2 / f * f) { Func<double, double> g = hz => { double re = 0, im = 0; for (int i = 0; i < len; i++) { double v = BitConverter.ToInt16(r.Data, at + i * f) * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / len)), a = 2 * Math.PI * hz * i / r.Rate; re += v * Math.Cos(a); im += v * Math.Sin(a); } return Math.Sqrt(re * re + im * im) / len; }; if (g(Hz) > 1.5 && g(Hz) > 8 * Math.Max(Math.Max(g(Hz - 130), g(Hz + 130)), Math.Max(g(Hz - 270), g(Hz + 270)))) return true; } return false;
        }
        /// Plays a short quiet beep into each virtual output and listens on the mic. Returns the first output that arrives.
        public static AudioDevice Find(AudioDevice mic, IEnumerable<AudioDevice> outs, double amp = 0.05)
        {
            foreach (AudioDevice o in outs) { bool done = false; AudioDevice x = o; Thread t = new Thread(() => { try { Thread.Sleep(80); MicTest.Out(x.Id, Tone(0.5, amp), () => 1, () => done); } catch (Exception) { } }); t.IsBackground = true; t.Start(); Pcm r = MicTest.Listen(mic.Id, 0.75); done = true; t.Join(4000); if (Heard(r)) return o; } return null;
        }
    }

    public partial class BoardPage : ScrollViewer
    {
        readonly MainWindow w; readonly StackPanel body = new StackPanel(); TextBlock status; Button finder; Dictionary<string, Button> pads = new Dictionary<string, Button>(); string found = ""; bool busy;
        static string Dir { get { return Path.Combine(Env.DataDir, "Sounds"); } } const string Types = "*.mp3;*.wav;*.m4a;*.aac;*.wma;*.flac;*.ogg;*.opus;*.mp4";
        public static bool IsSound(string f) { return Types.Contains("*" + Path.GetExtension(f).ToLowerInvariant() + ";") || f.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase); }
        public BoardPage(MainWindow w)
        {
            this.w = w; VerticalScrollBarVisibility = ScrollBarVisibility.Auto; Focusable = false; body.Margin = new Thickness(8, 0, 8, 8); body.MaxWidth = 1100; Content = body; listen.Interval = TimeSpan.FromSeconds(1.5); listen.Tick += delegate { Ask(); }; StartMore();
            Board.Changed += () => Dispatcher.BeginInvoke((Action)Lights); Board.Failed += s => Dispatcher.BeginInvoke((Action)(() => { w.Say(s, true); if (status != null) { status.Text = s; status.Res(TextBlock.ForegroundProperty, "Warn"); } }));
            Board.Halted += () => { Action a = () => { ClearQueue(); PauseSong(); }; if (Dispatcher.CheckAccess()) a(); else Dispatcher.BeginInvoke(a); };
        }
        /// Where friends hear things from, or "" when that is not set up.
        public string SendId { get { AudioDevice d = Send; return d == null ? "" : d.Id; } }
        SliderRow musicVol; TextBlock song, songBy; Button songPlay, songMic; Song now = new Song(); bool asking; readonly System.Windows.Threading.DispatcherTimer listen = new System.Windows.Threading.DispatcherTimer();
        public void Active(bool on) { listen.Stop(); if (on) { listen.Start(); Ask(); } }
        async void Ask() { if (asking || !w.IsVisible) return; asking = true; try { now = await Task.Run(() => Music.Now()); MusicShow(); } finally { asking = false; } }
        async void MusicPress(string b) { await Task.Run(() => Music.Press(b)); await Task.Delay(300); Ask(); }
        bool MicOn(string key) { AppMix m; return w.S.Apps.TryGetValue(key, out m) && m.Mic; } string MusicKey { get { return now.None ? "spotify" : now.Key; } }
        /// Turns the music app's sound in your mic on or off.
        public async void MusicMic(Action<string> say) { if (SendId == "" && Line.Mic(w) != null && UseLine()) Build(); try { now = await Task.Run(() => Music.Now()); } catch (Exception) { } string r = MixPage.Flip(w, MusicKey, "mic"); if (MicOn(MusicKey) && !w.Mix.Apps.Any(a => a.Key == MusicKey)) r = now.None ? "Your music plays in your mic when you start Spotify" : r + " once it plays sound"; w.MixRedraw(); say(r); }
        public void MusicShow()
        {
            if (song == null) return; AppMix cur; musicVol.Show(w.S.Apps.TryGetValue(MusicKey, out cur) ? cur.MicVol : 150); song.Text = now.None ? "Nothing is playing" : now.Title == "" ? MixPage.Label(now.Key) : now.Title; songBy.Text = now.None ? "Open Spotify and start a song. No login is needed here." : (now.Artist == "" ? "" : now.Artist + "  ·  ") + MixPage.Label(now.Key); songPlay.Content = Ui.Glyph(now.Playing ? "\uE769" : "\uE768", 15); songPlay.Tip(now.Playing ? "Pause" : "Play"); bool on = MicOn(MusicKey); songMic.Content = on ? "Friends hear your music - stop" : "Play music in my mic"; songMic.SetResourceReference(StyleProperty, on ? (object)"Primary" : typeof(Button));
        }
        CheckBox PopBox() { CheckBox c = Ui.Check("Show the song name on screen when it changes", w.S.SongPop, v => { w.S.SongPop = v; w.SaveSettings(); }); c.ToolTip = "On top of windowed and borderless games. Exclusive full screen hides it."; return c; }
        FrameworkElement MusicCard()
        {
            song = Ui.Text("", "Text", 15, true); song.TextTrimming = TextTrimming.CharacterEllipsis; songBy = Ui.Text("", "Muted"); songPlay = Ui.Icon("\uE768", "Play", () => MusicPress("play"), 15); songMic = Ui.Btn("", () => MusicMic(m => { if (SendId != "") w.Say(m); }));
            DockPanel d = new DockPanel(); StackPanel b = Ui.H(Ui.Icon("\uE892", "Previous song", () => MusicPress("prev"), 15), songPlay, Ui.Icon("\uE893", "Next song", () => MusicPress("next"), 15)); DockPanel.SetDock(b, Dock.Right); d.Children.Add(b); d.Children.Add(Ui.V(song, songBy.Margin(0, 2, 0, 0))); AppMix mx; double vol = w.S.Apps.TryGetValue(MusicKey, out mx) ? mx.MicVol : 150; musicVol = new SliderRow("Music for friends", "%", 0, 300, vol, 150, 1, v => { MixPage.Of(w, MusicKey).MicVol = v; w.MixChanged(); }, 170); MusicShow();
            return Ui.Card("Music player", "Controls Spotify, or any other player that is running, and can play it into your mic.", Ui.V(d, Ui.W(songMic.Margin(0, 0, 8, 0), Ui.Btn("Open Spotify", () => MainWindow.Shell("spotify:")).Margin(0, 0, 8, 0), Ui.Btn("Music EQ and volume", () => w.Go(4))).Margin(0, 12, 0, 6), musicVol, OnlyBox().Margin(0, 10, 0, 0), PopBox().Margin(0, 10, 0, 0), DuckPart()));
        }
        /// One button: starts Voicemeeter, turns the right route on, picks the matching mic and checks it.
        async void Connect(Button b) { b.IsEnabled = false; await ConnectNow(); }
        public string Told { get { return status == null ? "" : status.Text; } } public AudioDevice FriendsMic { get { return Mic; } } public void Hear(string id, Pcm p) { OnlyMe(id, () => p); }
        /// True when sounds reach the mic and a real voice goes along.
        public async Task<bool> ConnectNow()
        {
            if (status == null) Build(); if (busy) return false; busy = true; status.Text = "Setting up… Voicemeeter may open."; status.Res(TextBlock.ForegroundProperty, "Muted"); string mic = Mic == null ? "" : Mic.Connection, send = Send == null ? "" : Send.Connection, bad = null; Vm.Plan p = null; AudioDevice hit = null, m = null, o = null;
            try
            {
                p = await Task.Run(() => Vm.Connect(mic, send)); w.ReloadDevices(); m = w.Devices.FirstOrDefault(d => d.Input && Vm.Same(d.Connection, p.Mic)); o = Outs.FirstOrDefault(d => d.Connection.Equals(p.Send, StringComparison.OrdinalIgnoreCase)); if (m == null || o == null) throw new Exception("Windows does not show “" + (m == null ? p.Mic : p.Send) + "”. Restart Windows, or reinstall Voicemeeter.");
                bool was = Straight; w.S.BoardMic = m.Guid; w.S.BoardSend = o.Guid; if (was) w.AudioTab().Commit(); w.SaveSettings(); if (!Env.TestConfig) { if (!m.Default) Audio.SetDefault(m); hit = await Task.Run(() => Board.Find(m, new[] { o })); w.ReloadDevices(); } else hit = o;
            }
            catch (Exception ex) { bad = ex.Message; }
            busy = false; w.MixChanged(); if (bad != null) found = ""; else found = (hit != null ? "Working. Choose “" + m.Connection + "” as the input device in Discord." : "Connected, but the test beep did not come back. Check that “" + p.Send + "” is not turned down in Voicemeeter.") + (p.Voice ? "" : " Also choose your microphone under Hardware Input 1 in Voicemeeter, or friends hear only the sounds."); foundOk = hit != null && p != null && p.Voice; Build(); if (bad != null) { status.Text = bad; status.Res(TextBlock.ForegroundProperty, "Warn"); } return bad == null && foundOk;
        }
        bool foundOk = true;
        List<AudioDevice> Outs { get { return w.Devices.Where(d => !d.Input).ToList(); } }
        AudioDevice Mic { get { return w.Devices.FirstOrDefault(d => d.Input && d.Guid == w.S.BoardMic) ?? w.Devices.FirstOrDefault(d => d.Input && d.Default); } }
        AudioDevice Send { get { return Straight ? Line.Device : Outs.FirstOrDefault(d => d.Guid == w.S.BoardSend); } }
        AudioDevice Me { get { return Outs.FirstOrDefault(d => d.Guid == w.S.BoardHear) ?? Outs.FirstOrDefault(d => d.Default); } }
        public void PlayClip(string id)
        {
            Clip c = w.S.Clips.FirstOrDefault(x => x.Id == id); if (c == null) return; if (w.S.BoardQueue) Enqueue(id); else StartClip(c, c.Loop);
        }
        Task StartClip(Clip c, bool loop) { KeyValuePair<string, Func<double>>[] to = Targets(() => c.Volume / 100); string f = Path.Combine(Dir, c.File); return to.Length == 0 ? null : Board.Start(c.Id, () => Board.Part(f, c), w.S.BoardEven, loop, to); }
        /// From a key: a repeating sound stops on the second press, any other starts over.
        public void Press(string id) { Clip c = w.S.Clips.FirstOrDefault(x => x.Id == id); if (c != null && c.Loop && Board.Playing(id)) Board.Stop(id); else PlayClip(id); }
        string before = "";
        public void PlayRandom() { List<Clip> c = w.S.Clips.Where(Shown).ToList(); if (c.Count == 0) c = w.S.Clips.ToList(); if (c.Count > 1) c.RemoveAll(x => x.Id == before); if (c.Count == 0) { w.Say("Add some sounds first.", true); return; } before = c[rnd.Next(c.Count)].Id; PlayClip(before); }
        readonly Random rnd = new Random(); string filter = "";
        /// Lets another page start a sound and pick files.
        public void Toggle(string id) { if (Board.Playing(id)) Board.Stop(id); else PlayClip(id); }
        public void Browse() { OpenFileDialog f = new OpenFileDialog(); f.Filter = "Sounds|" + Types; f.Multiselect = true; if (f.ShowDialog(w) == true) { w.Go(3); AddFiles(f.FileNames); } }
        void Lights() { foreach (Clip c in w.S.Clips) { Button b; if (pads.TryGetValue(c.Id, out b)) Paint(b, c, Board.Playing(c.Id)); } }
        public async void AddFiles(IEnumerable<string> files)
        {
            int n = 0; string err = ""; w.Say("Adding sounds…"); foreach (string x in files.ToList())
            {
                string f = x; Clip c = new Clip { Id = Guid.NewGuid().ToString("N").Substring(0, 8), Name = Path.GetFileNameWithoutExtension(f), Folder = w.S.Folder }; c.File = c.Id + Path.GetExtension(f).ToLowerInvariant();
                try { bool cut = await Task.Run(() => { Pcm p = Decoder.Read(f); Directory.CreateDirectory(Dir); File.Copy(f, Path.Combine(Dir, c.File)); File.SetAttributes(Path.Combine(Dir, c.File), FileAttributes.Normal); return p.Seconds >= Decoder.MaxSeconds; }); w.S.Clips.Add(c); n++; if (cut) err = c.Name + " is longer than " + Decoder.MaxSeconds / 60 + " minutes, so only that much will play."; }
                catch (Exception ex) { err = ex.Message; } // one bad file must not stop the others
            }
            w.SaveSettings(); if (err != "") w.Say(err, true); else if (n > 0) w.Say("Added " + n + (n == 1 ? " sound." : " sounds.")); Build();
        }
        void Remove(Clip c)
        {
            Board.Stop(c.Id); string f = Path.Combine(Dir, c.File); Board.Forget(f); Looks.Drop(Dir, c); w.S.Clips.Remove(c); w.Hot.Set("clip:" + c.Id, null); w.SaveSettings();
            try { if (File.Exists(f)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); } catch (IOException) { } catch (OperationCanceledException) { } catch (UnauthorizedAccessException) { }
            Build();
        }
        FrameworkElement Pad(Clip c)
        {
            Button play = Ui.Btn("", () => { if (Board.Playing(c.Id)) Board.Stop(c.Id); else PlayClip(c.Id); }); play.Content = Face(c); play.Height = 58; play.HorizontalAlignment = HorizontalAlignment.Stretch; play.Named("Play " + c.Name); play.ToolTip = c.Name; pads[c.Id] = play;
            string id = "clip:" + c.Id; bool bad = w.Hot.Failed.Contains(id); Button key = null; key = Ui.Btn(w.S.Hot.ContainsKey(id) ? (bad ? "Key in use" : w.Hot.Label(id)) : "Set key", () => w.Hot.Pick(key, id, Build)); key.Named("Key for " + c.Name); if (bad) key.ToolTip = "Another app already uses this key. Pick a different one.";
            key.Keys(w, id, Build); Action<ContextMenu> options = m =>
            {
                m.Add(Board.Playing(c.Id) ? "Stop" : "Play", () => { if (Board.Playing(c.Id)) Board.Stop(c.Id); else PlayClip(c.Id); }); MenuItem vol = Ui.Item("Volume", null); foreach (int v in new[] { 25, 50, 75, 100, 150, 200, 300, 500 }) { int x = v; MenuItem i = Ui.Item(x + "%", () => { c.Volume = x; w.SaveSettings(); }); i.IsChecked = Math.Abs(c.Volume - x) < 1; vol.Items.Add(i); }
                m.Items.Add(Ui.Item("Add to queue", () => Enqueue(c.Id))); m.Items.Add(vol); m.Items.Add(ColorMenu(c)); m.Items.Add(PictureMenu(c)); MenuItem lp = Ui.Item("Repeat until stopped", () => { c.Loop = !c.Loop; w.SaveSettings(); }); lp.IsChecked = c.Loop; m.Items.Add(lp); MenuItem tr = Ui.Item("Trim and fade", () => Trim(c)); tr.IsChecked = c.Trimmed(); m.Items.Add(tr); m.Items.Add(FolderMenu(c)); m.Items.Add(Ui.Item("Rename", () => { TextBox t = Ui.Box(c.Name, s => { if (s.Trim() != "") c.Name = s.Trim(); w.SaveSettings(); }); t.Named("New name"); bool closed = false; Action close = () => { if (!closed) { closed = true; Dispatcher.BeginInvoke((Action)Build); } }; t.LostKeyboardFocus += delegate { close(); }; t.PreviewKeyDown += (o, e) => { if (e.Key == System.Windows.Input.Key.Enter || e.Key == System.Windows.Input.Key.Escape) close(); }; StackPanel box = (StackPanel)play.Parent; box.Children.Remove(play); t.Height = 58; box.Children.Insert(0, t); t.Focus(); t.SelectAll(); })); MenuItem clear = Ui.Item("Clear key", () => { w.Hot.Set(id, null); Build(); }); clear.IsEnabled = w.S.Hot.ContainsKey(id); m.Items.Add(clear);
                List<Clip> row = w.S.Clips.Where(Shown).ToList(); int at = row.IndexOf(c); MenuItem up = Ui.Item("Move left", () => Shift(c, -1)), dn = Ui.Item("Move right", () => Shift(c, 1)); up.IsEnabled = at > 0; dn.IsEnabled = at >= 0 && at < row.Count - 1; m.Items.Add(up); m.Items.Add(dn); m.Items.Add(new Separator()); m.Items.Add(Ui.Item("Remove", () => Remove(c)));
            };
            Button more = null; more = Ui.Btn("…", () => { ContextMenu m = new ContextMenu(); options(m); Ui.Popup(more, m); }).Named("Options for " + c.Name);
            DockPanel d = new DockPanel(); DockPanel.SetDock(more, Dock.Right); more.Margin(4, 0, 0, 0); d.Children.Add(more); d.Children.Add(key); StackPanel s2 = Ui.V(play, d.Margin(0, 4, 0, 0)); s2.Width = 164; s2.Menu(options); return s2.Margin(0, 0, 10, 12);
        }
        void Shift(Clip c, int by) { List<Clip> row = w.S.Clips.Where(Shown).ToList(); int k = row.IndexOf(c) + by; if (k < 0 || k >= row.Count) return; Clip o = row[k]; w.S.Clips.Remove(c); w.S.Clips.Insert(w.S.Clips.IndexOf(o) + (by > 0 ? 1 : 0), c); w.SaveSettings(); Build(); }
        public void Build()
        {
            w.ReloadDevices(); body.Children.Clear(); pads.Clear(); Settings s = w.S; WrapPanel all = new WrapPanel(); Dictionary<Clip, FrameworkElement> cells = new Dictionary<Clip, FrameworkElement>(); foreach (Clip c in s.Clips) all.Children.Add(cells[c] = Pad(c));
            Action sift = () => { string[] q = Search.Split(filter); foreach (KeyValuePair<Clip, FrameworkElement> x in cells) x.Value.Visibility = (q.Length > 0 ? q.All(x.Key.Name.ToLowerInvariant().Contains) : Shown(x.Key)) ? Visibility.Visible : Visibility.Collapsed; }; if (s.Clips.Count == 0) filter = ""; FrameworkElement look = Ui.Finder("Search your sounds", filter, v => { filter = v; sift(); }, null); look.Width = 210; sift(); Button stopKey = null; stopKey = Ui.Btn(s.Hot.ContainsKey("stopclips") ? "Stop key: " + w.Hot.Label("stopclips") : "Set a stop key", () => w.Hot.Pick(stopKey, "stopclips", Build));
            WrapPanel top = Ui.W(Ui.Btn("Add sounds…", Browse, "Primary").Margin(0, 0, 8, 0), Ui.Btn("Stop all", () => Board.Stop()).Margin(0, 0, 8, 0), Ui.Btn("Random", PlayRandom).Tip("Play a random sound").Margin(0, 0, 8, 0), stopKey.Margin(0, 0, 8, 0), Ui.Btn("Panic", () => w.Hot.Panic()).Tip("Panic: stop everything, packing off, normal voice").Margin(0, 0, 8, 0)); if (s.Clips.Count > 0) top.Children.Add(look);
            body.Children.Add(Ui.Card("Soundboard", s.Clips.Count == 0 ? "Add sounds with the button, or drop sound files here. Then give each one a key." : "Click to play, click again to stop. Keys work in games and other apps while APO Studio is running.", Ui.V(top.Margin(0, 0, 0, 10), QueuePart().Margin(0, 0, 0, 12), s.Clips.Count == 0 && s.Folders.Count == 0 ? new Border() : FolderRow().Margin(0, 0, 0, 8), all)));
            KeyMap keys = new KeyMap(w); keys.Rebuild = Build; double at = VerticalOffset; body.Children.Add(Ui.Card("Keyboard", "Click any key to choose what it does: play a sound, mute an app, change a preset and more. F keys, the number pad and combinations always work.", keys).Fold(s)); if (at > 0) Dispatcher.BeginInvoke((Action)(() => ScrollToVerticalOffset(at)), System.Windows.Threading.DispatcherPriority.Loaded);
            List<AudioDevice> outs = Outs, mics = w.Devices.Where(d => d.Input).ToList(); List<object> to = new List<object> { "Nowhere (only me)" }; to.Add(Line.Device); to.AddRange(outs); AudioDevice send = Send, mic = Mic, me = Me; status = Ui.Wrap("");
            ComboBox cm = Ui.Combo(mics, mic, o => { s.BoardMic = ((AudioDevice)o).Guid; found = ""; w.SaveSettings(); Tell(); }), cs = Ui.Combo(to, send == null ? to[0] : send, o => { found = ""; if (o == Line.Device) { UseLine(); Dispatcher.BeginInvoke((Action)Build); return; } bool was = Straight; s.BoardSend = o is AudioDevice ? ((AudioDevice)o).Guid : ""; if (was) w.AudioTab().Commit(); w.MixChanged(); Tell(); }), ch = Ui.Combo(outs, me, o => { s.BoardHear = ((AudioDevice)o).Guid; w.SaveSettings(); }); cm.Named("Mic your friends hear"); cs.Named("Send sounds to"); ch.Named("Play sounds to me through");
            Button find = null; finder = find = Ui.Btn("Find it for me", () => FindSend(find)); find.ToolTip = "Plays a short quiet beep into each virtual device and checks which one reaches your mic. People in a call may hear it."; find.IsEnabled = !busy;
            Func<string, FrameworkElement, FrameworkElement> row = (t, e) => { DockPanel d = new DockPanel(); TextBlock l = Ui.Text(t); l.Width = 170; DockPanel.SetDock(l, Dock.Left); d.Children.Add(l); d.Children.Add(e); return d.Margin(0, 4, 0, 4); }; DockPanel sd = new DockPanel(); DockPanel.SetDock(find, Dock.Right); find.Margin(8, 0, 0, 0); sd.Children.Add(find); sd.Children.Add(cs);
            Button straight = Ui.Btn(Straight ? "Connected to my mic - stop" : "Play straight into my mic", GoStraight, "Primary"); straight.IsEnabled = !busy; straight.Padding = new Thickness(18, 8, 18, 8); Button go = null; go = Ui.Btn("Use Voicemeeter instead", () => Connect(go)); go.IsEnabled = !busy && Vm.Installed; WrapPanel set = Ui.W(straight.Margin(0, 0, 8, 0), go); if (!Vm.Installed) set.Children.Add(Ui.Btn("Get Voicemeeter (free)", () => MainWindow.Shell("https://vb-audio.com/Voicemeeter/")).Margin(8, 0, 0, 0));
            body.Children.Insert(1, ClipCard().Fold(s)); body.Children.Insert(1, RecordCard().Fold(s)); body.Children.Insert(1, SpeechCard().Fold(s)); body.Children.Insert(1, SongsCard()); body.Children.Insert(1, MusicCard()); body.Children.Insert(1, Ui.Card("Let friends hear it", "One click puts your music and sounds into your normal mic. No Voicemeeter needed. It checks itself with one short, quiet beep.", Ui.V(set, status.Margin(0, 10, 0, 0), Ui.Wrap("Discord tip: its own noise suppression cuts music out and its gain control turns it down. In Discord's Voice settings, turn off Noise Suppression, Echo Cancellation and Automatic Gain Control.").Margin(0, 6, 0, 0))));
            body.Children.Add(Ui.Card("Mic details", "Only needed if you want to choose the devices yourself.", Ui.V(row("Mic your friends hear", cm), row("Send sounds to", sd), new SliderRow("Volume for friends", "%", 0, 300, s.BoardVol, 100, 1, v => { s.BoardVol = v; w.SaveSettings(); }, 170), new Border())).Fold(s));
            body.Children.Add(Ui.Card("What I hear", null, Ui.V(Ui.Check("Play sounds to me too", s.BoardHearOn, v => { s.BoardHearOn = v; w.SaveSettings(); }).Margin(0, 0, 0, 6), row("Through", ch), new SliderRow("My volume", "%", 0, 200, s.BoardHearVol, 40, 1, v => { s.BoardHearVol = v; w.SaveSettings(); }, 170))).Fold(s)); Tell(); Lights(); Places.Apply(s, "Soundboard", body);
        }
        void Tell()
        {
            AudioDevice send = Send, mic = Mic; string t; string c = "Warn"; if (Straight) { AudioDevice lm = Line.Mic(w); if (lm == null) t = "Equalizer APO is not on your mic yet. Press “Set up my mic” on the Audio page."; else if (!ToolsFile.MusicLinked) t = "The row “Include: " + ToolsFile.MusicName + "” is off, so nothing reaches your mic. Press the button twice to put it back."; else if (AudioPage.Tail()) t = "Your own rows end inside a Device or If section, so music may not reach your mic. Add a “Device: all” or “EndIf:” row at the end."; else if (found != "") { t = found; c = foundOk ? "Good" : "Warn"; } else { t = "Music and sounds go into “" + lm.Connection + "”. Choose that mic in Discord."; c = "Good"; } status.Text = t; status.Res(TextBlock.ForegroundProperty, c); return; } bool vm = Board.NeedsVoicemeeter(send) || Board.NeedsVoicemeeter(mic);
            if (mic == null) t = "No microphone is connected."; else if (Vm.Dead(mic.Connection)) t = "Your mic is set to “" + mic.Connection + "”, but " + Vm.Edition(Vm.OnDisk) + " never sends sound there, so nobody can hear you or your sounds. Press the button to fix it."; else if (!Board.Virtual(mic) || send == null) { t = "Not connected yet. Press the button."; c = "Muted"; } else if (vm && !Board.VoicemeeterRunning) t = "Voicemeeter is not running, so nothing reaches your mic. The button starts it."; else if (found != "") { t = found; c = foundOk ? "Good" : "Warn"; } else { t = "Friends will hear sounds if “" + send.Connection + "” is sent to your mic. Press “Find it for me” to check."; c = "Muted"; }
            status.Text = t; status.Res(TextBlock.ForegroundProperty, c);
        }
        async void FindSend(Button b)
        {
            AudioDevice mic = Mic; if (busy) return; if (mic == null || !Board.Virtual(mic) || (Board.NeedsVoicemeeter(mic) && !Board.VoicemeeterRunning)) { Tell(); return; } busy = true; b.IsEnabled = false; status.Text = "Checking… this takes a few seconds."; status.Res(TextBlock.ForegroundProperty, "Muted"); TextBlock mine = status;
            List<AudioDevice> outs = Outs.Where(Board.Virtual).OrderByDescending(d => d.Guid == w.S.BoardSend).ThenByDescending(d => d.Connection.Contains("AUX") || d.Connection.Contains("VAIO3")).ToList(); AudioDevice hit = null; string err = null; try { hit = await Task.Run(() => Board.Find(mic, outs)); } catch (Exception ex) { err = ex.Message; } busy = false;
            if (hit != null) { w.S.BoardSend = hit.Guid; foundOk = true; found = "Working: sounds sent to “" + hit.Connection + "” reach “" + mic.Connection + "”."; w.SaveSettings(); Build(); return; } bool here = mine == status; Build(); if (!here) return;
            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(mic.Connection, @"\bB\d\b"); status.Text = err ?? "None of your virtual devices reach “" + mic.Connection + "”. In Voicemeeter, turn on the " + (m.Success ? m.Value : "B1") + " button under one of the virtual inputs (for example AUX), then press this again."; status.Res(TextBlock.ForegroundProperty, "Warn");
        }
    }
}
