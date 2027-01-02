using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace ApoStudio
{
    /// Music and sounds straight into a real microphone, without a virtual device. Equalizer APO loads native\mic.c on the mic, and this side writes sound into a file both have in memory.
    /// Equalizer APO runs as another Windows user, so the file sits in ProgramData. It holds one second of sound and is overwritten all the time.
    public static class Line
    {
        public const string Id = "apo-line"; public const int Rate = 48000; const int Head = 56, Magic = 0x4D535041; public static readonly AudioDevice Device = new AudioDevice { Id = Id, Guid = Id, Connection = "Straight into my mic", Adapter = "no Voicemeeter needed" };
        public static string Folder { get { return Env.TestConfig ? Path.Combine(Env.DataDir, "Mic") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "APO-Studio"); } }
        public static string Ring { get { return Path.Combine(Folder, "mic.ring"); } }
        static readonly Dictionary<string, byte[]> parts = new Dictionary<string, byte[]>();
        static byte[] Part(string name) { lock (parts) { byte[] b; if (!parts.TryGetValue(name, out b)) using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name + ".dll")) using (MemoryStream m = new MemoryStream()) { s.CopyTo(m); parts[name] = b = m.ToArray(); } return b; } }
        /// Named after its content: a newer version sits next to the old one, which Windows may still be using.
        static string Where(string name) { using (SHA256 h = SHA256.Create()) return Path.Combine(Folder, name + "-" + BitConverter.ToString(h.ComputeHash(Part(name)), 0, 4).Replace("-", "").ToLowerInvariant() + ".dll"); }
        static string Place(string name) { Directory.CreateDirectory(Folder); string p = Where(name); byte[] d = Part(name); if (!File.Exists(p) || !File.ReadAllBytes(p).SequenceEqual(d)) File.WriteAllBytes(p, d); foreach (string f in Directory.GetFiles(Folder, name + "-*.dll").Where(x => x != p)) try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { } return p; } // old ones may still be in use
        public static string Plugin { get { return Where("mic"); } }
        /// The noise slider's plugin (native\blend.c), or null when it cannot be put in place.
        public static string Blend() { try { return Place("blend"); } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; } }
        /// The plugin of the too loud light (native\level.c).
        public static string Level() { return Place("level"); }
        public static string[] Rows { get { VstSpec v = new VstSpec(); v.Library = Plugin; return new[] { "# Music and sounds from APO Studio, straight into the mic. Your voice is not changed while the app is closed.", "Stage: capture", "Channel: all", "VSTPlugin: " + v }; } }
        /// Puts the plugin and the shared file in place.
        public static void Prepare()
        {
            Place("mic");
            lock (gate) Map();
        }

        // ---------- the writer ----------
        static readonly object gate = new object(); static readonly List<Feed> feeds = new List<Feed>(); static MemoryMappedFile file; static MemoryMappedViewAccessor view; static IntPtr at; static Thread pump; static volatile bool only, ducking; static volatile int voice; static double duckTo = 1, duckOver = 1; static long wrote; public static volatile string Error = "";
        class Feed { public Action<float[], int> Fill; public bool Music; }
        /// Only: friends hear the music without my voice, as long as music plays into the mic.
        public static bool Only { get { return only; } set { only = value; } }
        public static void Duck(bool on, double db, double depth) { duckTo = 1 - Num.Clamp(depth, 0, 100) / 100; duckOver = Math.Pow(10, db / 20) * 2.5; ducking = on; } // the plugin compares peaks, which sit above the average
        /// The plugin is needed for music in the mic, for the voice changer, or for both.
        public static bool Used(Settings s) { return s.BoardSend == Id || s.VoxOn; }
        public static int Voice { get { return voice; } }
        /// Changes the voice in the mic: 0 is my own voice, the other numbers are in native\mic.c. It lasts only while this app runs.
        public static void SetVoice(int kind)
        {
            lock (gate) { if (kind != 0 && view == null) { if (!File.Exists(Ring)) throw new IOException("Your mic is not connected yet."); Map(); } voice = kind; if (at != IntPtr.Zero) Marshal.WriteInt32(at, 40, kind); if (kind != 0) Wake(); }
        }
        static void Wake() { if (pump == null) { pump = new Thread(Pump); pump.IsBackground = true; pump.Priority = ThreadPriority.Highest; pump.Start(); } }
        static void Map()
        {
            if (view != null) return; long size = Head + Rate * 4; FileStream f = new FileStream(Ring, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete); try { if (f.Length < size) f.SetLength(size); file = MemoryMappedFile.CreateFromFile(f, null, size, MemoryMappedFileAccess.ReadWrite, null, HandleInheritability.None, false); } catch (Exception) { f.Dispose(); throw; }
            view = file.CreateViewAccessor(0, size); at = view.SafeMemoryMappedViewHandle.DangerousGetHandle(); Marshal.WriteInt32(at, 36, 0); Marshal.WriteInt32(at, 40, 0); wrote = Math.Max(0, Marshal.ReadInt64(at, 8)); Marshal.WriteInt32(at, 4, 1); Marshal.WriteInt32(at, 0, Magic);
        }
        /// Tests use a fresh folder.
        public static void Forget() { Thread t; lock (gate) { feeds.Clear(); voice = 0; t = pump; } if (t != null) t.Join(3000); lock (gate) { if (view != null) { view.Dispose(); file.Dispose(); } view = null; file = null; at = IntPtr.Zero; } }
        /// Mixes one source in until stop() is true or done() says it has ended. The source adds to the buffer; it is called every few milliseconds.
        public static void Play(Action<float[], int> fill, bool music, Func<bool> stop)
        {
            Feed f = new Feed { Fill = fill, Music = music }; lock (gate) { if (view == null) { if (!File.Exists(Ring)) throw new Exception("Your mic is not connected yet. Press “Play straight into my mic” first."); Map(); } feeds.Add(f); Wake(); }
            try { while (!stop()) { Thread.Sleep(20); if (Error != "") throw new Exception(Error); } } finally { lock (gate) feeds.Remove(f); }
        }
        static void F(int off, double v) { Marshal.WriteInt32(at, off, BitConverter.ToInt32(BitConverter.GetBytes((float)v), 0)); }
        [DllImport("kernel32")] static extern long GetTickCount64();
        static void Pump()
        {
            Error = ""; try
            {
                Stopwatch clock = Stopwatch.StartNew(); long from = wrote, idle = 0; float[] b = new float[4800]; while (true)
                {
                    int n = 0; lock (gate)
                    {
                        if (feeds.Count > 0 || voice != 0) idle = clock.ElapsedMilliseconds; else if (clock.ElapsedMilliseconds - idle > 300) { Marshal.WriteInt32(at, 36, 0); pump = null; return; }
                        long due = from + clock.ElapsedTicks * Rate / Stopwatch.Frequency - wrote; if (due > Rate / 2) { from -= due - 480; due = 480; } // the PC slept: go on from here
                        while (due > 0) { n = (int)Math.Min(due, b.Length); Array.Clear(b, 0, n); foreach (Feed f in feeds) f.Fill(b, n); for (int i = 0; i < n; i++) b[i] = Tap.Soft(b[i]); int k = (int)(wrote % Rate), one = Math.Min(n, Rate - k); Marshal.Copy(b, 0, at + Head + k * 4, one); if (n > one) Marshal.Copy(b, one, at + Head, n - one); wrote += n; due -= n; Thread.MemoryBarrier(); Marshal.WriteInt64(at, 8, wrote); }
                        F(24, only && feeds.Any(f => f.Music) ? 0 : 1); F(28, ducking ? duckTo : 1); F(32, duckOver); Marshal.WriteInt64(at, 16, GetTickCount64()); Marshal.WriteInt32(at, 36, 1);
                    }
                    Thread.Sleep(5);
                }
            }
            catch (Exception ex) { Error = ex.Message; lock (gate) { if (at != IntPtr.Zero) Marshal.WriteInt32(at, 36, 0); pump = null; } }
        }
        /// A whole decoded sound, at any speed, mono or stereo.
        public static void Play(Pcm d, Func<double> gain, Func<bool> stop, bool loop)
        {
            int f = d.Ch * 2, total = d.Data.Length / f; double pos = 0, step = d.Rate / (double)Rate; bool end = total < 2; Func<int, double> v = i => { double s = 0; for (int c = 0; c < d.Ch; c++) s += BitConverter.ToInt16(d.Data, i * f + c * 2); return s / d.Ch / 32768; };
            Play((b, n) => { double g = gain(); for (int i = 0; i < n && !end; i++) { int k = (int)pos; if (k >= total - 1) { if (loop) { pos -= total - 1; k = (int)pos; } else { end = true; break; } } double t = pos - k; b[i] += (float)((v(k) * (1 - t) + v(k + 1) * t) * g); pos += step; } }, d.Music, () => end || stop());
        }

        /// The mic this can work with: a real one that has Equalizer APO on it.
        public static AudioDevice Mic(MainWindow w) { List<AudioDevice> all = w.Devices.Where(d => d.Input && !Board.Virtual(d)).ToList(); return all.FirstOrDefault(d => d.Default && d.ApoInstalled) ?? all.FirstOrDefault(d => d.Guid == w.S.BoardMic && d.ApoInstalled) ?? all.FirstOrDefault(d => d.ApoInstalled); }
    }

    public partial class BoardPage
    {
        public bool Straight { get { return w.S.BoardSend == Line.Id; } }
        /// Sends music and sounds into the real mic. Returns false when no mic has Equalizer APO on it.
        public bool UseLine()
        {
            AudioDevice m = Line.Mic(w); if (m == null) { w.Say("Set up your mic first: press “Set up my mic” on the Audio page.", true); return false; }
            try { Line.Prepare(); } catch (IOException ex) { w.Say(ex.Message, true); return false; } catch (UnauthorizedAccessException ex) { w.Say(ex.Message, true); return false; }
            w.S.BoardMic = m.Guid; w.S.BoardSend = Line.Id; Line.Only = w.S.MusicOnly; w.AudioTab().Commit(); w.MixChanged(); found = ""; return true;
        }
        async void GoStraight()
        {
            if (busy) return; if (Straight) { w.S.BoardSend = ""; w.AudioTab().Commit(); w.MixChanged(); found = ""; Build(); return; } if (!UseLine()) return; AudioDevice m = Mic; if (Env.TestConfig) { Build(); return; }
            busy = true; Build(); status.Text = "Checking with one short, quiet beep…"; status.Res(TextBlock.ForegroundProperty, "Muted"); bool ok = false; string bad = ""; try { if (!m.Default) Audio.SetDefault(m); await Task.Delay(1000); ok = await Task.Run(() => Board.Find(m, new[] { Line.Device }) != null); } catch (Exception ex) { bad = ex.Message; }
            busy = false; w.ReloadDevices(); foundOk = ok; found = ok ? "Working. Choose “" + m.Connection + "” as the input device in Discord." : bad != "" ? bad : "Connected, but the test beep did not come back. Press “Check that it works” under My mic on the Audio page."; Build();
        }
        CheckBox OnlyBox() { CheckBox c = Ui.Check("Music only (mute my voice while music plays)", w.S.MusicOnly, v => { w.S.MusicOnly = Line.Only = v; w.SaveSettings(); }); c.ToolTip = "Works with “Play straight into my mic”. Your voice comes back when you turn this or the music off, or close APO Studio."; c.IsEnabled = Straight; return c; }
    }
}
