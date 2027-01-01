using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using System.Threading;

namespace ApoStudio
{
    /// Listens to a microphone, or to everything one output plays, and hands over 48 kHz stereo in small pieces.
    /// With --config (tests) it makes a quiet tone instead, so a test never listens to anyone.
    public class Grab : IDisposable
    {
        public static bool Real; // tests set this to use a real device
        readonly Thread thread; volatile bool stop; volatile string error = ""; public string Error { get { return error; } } public bool Running { get { return thread.IsAlive; } } public readonly string Id;
        public Grab(string id, bool output, Action<float[], int> got)
        {
            Id = id; thread = new Thread(() => { try { if (Env.TestConfig && !Real) Tone(got); else Run(id, output, got); } catch (Exception ex) { if (!stop) error = ex.Message; } }); thread.IsBackground = true; thread.SetApartmentState(ApartmentState.MTA); thread.Start();
        }
        public void Dispose() { stop = true; if (Thread.CurrentThread != thread) thread.Join(3000); }
        void Tone(Action<float[], int> got)
        {
            float[] b = new float[960]; long at = 0; System.Diagnostics.Stopwatch t = System.Diagnostics.Stopwatch.StartNew();
            while (!stop) { while (at < t.ElapsedMilliseconds * 48) { for (int i = 0; i < 480; i++) b[i * 2] = b[i * 2 + 1] = (float)(0.1 * Math.Sin(2 * Math.PI * 440 * (at + i) / 48000)); at += 480; got(b, 960); } Thread.Sleep(10); }
        }
        void Run(string id, bool output, Action<float[], int> got)
        {
            const string no = "Windows could not listen to this device"; object x; Guid g = typeof(Tap.IClient).GUID; Tap.Check(Audio.Get(id).Activate(ref g, 23, IntPtr.Zero, out x), no); Tap.IClient c = (Tap.IClient)x; Tap.ICapture cap = null; Tap.Fmt f = Tap.Float;
            try
            {
                Tap.Check(c.Initialize(0, Tap.Convert | (output ? Tap.Loopback : 0), 2000000, 0, ref f, IntPtr.Zero), no); g = typeof(Tap.ICapture).GUID; object s; Tap.Check(c.GetService(ref g, out s), no); cap = (Tap.ICapture)s; Tap.Check(c.Start(), no); float[] b = new float[0];
                while (!stop)
                {
                    Thread.Sleep(10); int n, hr; while (!stop && (hr = cap.GetNextPacketSize(out n)) >= 0) { if (n == 0) break; IntPtr p; int frames, flags; long a, q; Tap.Check(cap.GetBuffer(out p, out frames, out flags, out a, out q), "The sound device stopped"); int len = frames * 2; if (b.Length < len) b = new float[len]; if ((flags & 2) != 0) Array.Clear(b, 0, len); else Marshal.Copy(p, b, 0, len); cap.ReleaseBuffer(frames); if (len > 0) got(b, len); }
                    int pad; Tap.Check(c.GetCurrentPadding(out pad), "The sound device stopped");
                }
                c.Stop();
            }
            finally { if (cap != null) Marshal.ReleaseComObject(cap); Marshal.ReleaseComObject(c); }
        }
    }

    /// Plain 16-bit WAV files.
    public static class Wav
    {
        public static void Write(string file, Pcm p)
        {
            string part = file + ".part"; try { using (BinaryWriter w = new BinaryWriter(File.Create(part))) { int n = p.Data.Length; w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + n); w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' }); w.Write(16); w.Write((short)1); w.Write((short)p.Ch); w.Write(p.Rate); w.Write(p.Rate * p.Ch * 2); w.Write((short)(p.Ch * 2)); w.Write((short)16); w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(n); w.Write(p.Data); } if (File.Exists(file)) File.Delete(file); File.Move(part, file); } catch (Exception) { try { File.Delete(part); } catch (IOException) { } catch (UnauthorizedAccessException) { } throw; } // a full disk never ruins the file that was there
        }
        public static short Short(float v) { return (short)Math.Max(-32768, Math.Min(32767, Math.Round(v * 32767))); }
        /// Cuts a sound to the wanted part and adds the fades. Works on a copy; the file is never changed.
        public static Pcm Cut(Pcm p, double start, double end, double fadeIn, double fadeOut)
        {
            int f = p.Ch * 2, all = p.Data.Length / f, a = (int)Math.Min(all - 1, Math.Max(0, start * p.Rate)), b = end <= 0 ? all : (int)Math.Min(all, end * p.Rate); if (b <= a) b = Math.Min(all, a + Math.Max(1, p.Rate / 20)); int n = b - a; byte[] d = new byte[n * f]; Buffer.BlockCopy(p.Data, a * f, d, 0, d.Length);
            int i = (int)Math.Min(n, fadeIn * p.Rate), o = (int)Math.Min(n, fadeOut * p.Rate); for (int k = 0; k < n; k++) { if (k >= i && k < n - o) { k = Math.Max(k, n - o - 1); continue; } double g = (k < i ? (double)k / i : 1) * (k >= n - o ? (double)(n - 1 - k) / o : 1); for (int c = 0; c < p.Ch; c++) { int at = k * f + c * 2; short v = (short)(BitConverter.ToInt16(d, at) * g); d[at] = (byte)v; d[at + 1] = (byte)(v >> 8); } }
            Pcm r = new Pcm { Data = d, Rate = p.Rate, Ch = p.Ch }; r.Even = Decoder.Evenness(r); return r;
        }
        /// Loudest value in each of n equal pieces, 0 to 1.
        public static float[] Peaks(Pcm p, int n) { float[] r = new float[n]; int s = p.Data.Length / 2; for (int k = 0; k < n; k++) { int m = 0, to = (int)((long)s * (k + 1) / n), from = (int)((long)s * k / n), step = Math.Max(1, (to - from) / 2000); for (int i = from; i < to; i += step) m = Math.Max(m, Math.Abs((int)BitConverter.ToInt16(p.Data, i * 2))); r[k] = m / 32768f; } return r; }
    }

    /// Records a mic in memory, up to five minutes.
    public class Recorder
    {
        public const int Max = 300; readonly object gate = new object(); MemoryStream m; Grab g; volatile float peak; public float Peak { get { float p = peak; peak = p * 0.7f; return p; } } public bool On { get { return g != null; } } public string Error { get { return g == null ? "" : g.Error; } } public double Seconds { get { lock (gate) return m == null ? 0 : m.Length / 192000.0; } }
        public void Start(string mic) { Stop(); lock (gate) m = new MemoryStream(); g = new Grab(mic, false, (d, n) => { byte[] b = new byte[n * 2]; float top = 0; for (int i = 0; i < n; i++) { top = Math.Max(top, Math.Abs(d[i])); short v = Wav.Short(d[i]); b[i * 2] = (byte)v; b[i * 2 + 1] = (byte)(v >> 8); } peak = Math.Max(peak, top); lock (gate) if (m.Length < Max * 192000L) m.Write(b, 0, b.Length); }); }
        /// Ends the recording. Null when nothing came in.
        public Pcm Stop() { if (g != null) g.Dispose(); g = null; lock (gate) { if (m == null || m.Length == 0) { m = null; return null; } Pcm p = new Pcm { Data = m.ToArray(), Rate = 48000, Ch = 2 }; m = null; p.Even = Decoder.Evenness(p); return p; } }
    }

    /// Keeps the last seconds of what you hear in memory. Older sound is overwritten all the time; nothing is saved until you ask.
    public class Replay
    {
        readonly object gate = new object(); short[] ring = new short[0]; long wrote; System.Diagnostics.Stopwatch clock; Grab g; public string Id { get { return g == null ? "" : g.Id; } } public bool On { get { return g != null && g.Running; } } public string Error { get { return g == null ? "" : g.Error; } }
        public void Start(string output, int seconds) { Stop(); lock (gate) { ring = new short[seconds * 96000]; wrote = 0; clock = System.Diagnostics.Stopwatch.StartNew(); } g = new Grab(output, true, Add); }
        public void Stop() { if (g != null) g.Dispose(); g = null; lock (gate) { ring = new short[0]; wrote = 0; } }
        /// Windows sends nothing while no app plays, so silent stretches are filled in by the clock.
        void Fill() { long due = clock.ElapsedMilliseconds * 96 / 2 * 2; if (due - wrote > 96000 / 4) { long from = Math.Max(wrote, due - ring.Length); for (long i = from; i < due; i++) ring[i % ring.Length] = 0; wrote = due; } }
        void Add(float[] d, int n) { lock (gate) { if (ring.Length == 0) return; Fill(); for (int i = 0; i < n; i++) ring[(wrote + i) % ring.Length] = Wav.Short(d[i]); wrote += n; } }
        /// The last seconds, without the silence before the first sound. Null when it was silent.
        public Pcm Take()
        {
            lock (gate)
            {
                if (ring.Length == 0) return null; Fill(); int n = (int)Math.Min(ring.Length, wrote); long at = wrote - n; int first = -1, last = 0; for (int i = 0; i < n; i++) if (Math.Abs((int)ring[(at + i) % ring.Length]) > 60) { if (first < 0) first = i; last = i; } if (first < 0) return null; first = Math.Max(0, first - 9600) / 2 * 2; last = Math.Min(n, last + 9600) / 2 * 2;
                byte[] b = new byte[(last - first) * 2]; for (int i = first; i < last; i++) { short v = ring[(at + i) % ring.Length]; b[(i - first) * 2] = (byte)v; b[(i - first) * 2 + 1] = (byte)(v >> 8); } return new Pcm { Data = b, Rate = 48000, Ch = 2 };
            }
        }
    }

    /// Turns music down while you talk. Listens to the real mic, never to Voicemeeter's output, because that already has the music in it.
    public class Duck
    {
        double hold, sum; int count; volatile float now = 1, level = -90; public double Threshold = -40, Depth = 70; Grab g; public double Now { get { return now; } } public bool Talking { get { return hold > 0; } } public double Level { get { return level; } } public string Id { get { return g == null ? "" : g.Id; } } public string Error { get { return g == null ? "" : g.Error; } } public bool Running { get { return g != null && g.Running; } }
        public void Start(string mic) { Stop(); g = new Grab(mic, false, (d, n) => Feed(d, n)); }
        public void Stop() { if (g != null) g.Dispose(); g = null; hold = sum = 0; count = 0; now = 1; level = -90; }
        public void Feed(float[] d, int n) { for (int i = 0; i < n; i++) { sum += d[i] * d[i]; if (++count == 960) { Step(Math.Sqrt(sum / count), 0.01); sum = 0; count = 0; } } }
        /// Down in about a tenth of a second, held through short pauses, back up over half a second.
        public void Step(double rms, double sec) { level = (float)(20 * Math.Log10(Math.Max(rms, 1e-5))); if (level > Threshold) hold = 0.7; else hold = Math.Max(0, hold - sec); double to = hold > 0 ? 1 - Depth / 100 : 1; now = (float)(now + (to - now) * (1 - Math.Exp(-sec / (to < now ? 0.04 : 0.18)))); if (Math.Abs(now - to) < 0.002) now = (float)to; }
    }

    /// Windows' own voices, spoken into memory.
    public static class Speech
    {
        public const int MaxLength = 500;
        public static List<string> Voices() { try { using (SpeechSynthesizer s = new SpeechSynthesizer()) return s.GetInstalledVoices().Where(v => v.Enabled).Select(v => v.VoiceInfo.Name).ToList(); } catch (Exception) { return new List<string>(); } } // Windows without its speech parts
        /// Speed is -10 to 10. Plain text only, so typed tags are read out, not obeyed.
        public static Pcm Say(string text, string voice, int speed)
        {
            using (SpeechSynthesizer s = new SpeechSynthesizer()) using (MemoryStream m = new MemoryStream()) { try { if (!string.IsNullOrEmpty(voice)) s.SelectVoice(voice); } catch (ArgumentException) { } s.Rate = Math.Max(-10, Math.Min(10, speed)); s.SetOutputToAudioStream(m, new SpeechAudioFormatInfo(44100, AudioBitsPerSample.Sixteen, AudioChannel.Mono)); s.Speak(text.Length > MaxLength ? text.Substring(0, MaxLength) : text); s.SetOutputToNull(); Pcm p = new Pcm { Data = m.ToArray(), Rate = 44100, Ch = 1 }; if (p.Data.Length < 2) throw new InvalidDataException("There is nothing to say."); p.Even = Decoder.Evenness(p); return p; }
        }
    }
}
