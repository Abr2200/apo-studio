using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace ApoStudio
{
    public class Biquad
    {
        public double b0, b1, b2, a1, a2;
        public static Biquad From(FilterSpec s, double rate)
        {
            string t = s.Base; double g = s.Gain ?? 0, A = Math.Pow(10, g / 40), f = s.Freq, q = 0, S = 0;
            if (s.IsShelf)
            {
                bool corner = !t.EndsWith("C");
                if (s.Slope != "") S = double.Parse(s.Slope, Num.C) / 12;
                else if (s.Q.HasValue && !s.Bw) S = 1 / ((1 / (s.Q.Value * s.Q.Value) - 2) / (A + 1 / A) + 1);
                else S = 0.9;
                if (corner && s.Slope != "") { double k = Math.Pow(10, Math.Abs(g) / 80 / S); f = t[0] == 'L' ? f * k : f / k; }
            }
            f = Math.Min(f, rate * 0.4999);
            double w = 2 * Math.PI * f / rate, c = Math.Cos(w), sn = Math.Sin(w), al;
            if (s.IsShelf) al = sn / 2 * Math.Sqrt(Math.Max(0, (A + 1 / A) * (1 / S - 1) + 2));
            else if (s.Bw && s.Q.HasValue) al = sn * Math.Sinh(Math.Log(2) / 2 * s.Q.Value * w / sn);
            else { q = s.Q ?? s.DefaultQ; al = sn / (2 * q); }
            double B0, B1, B2, A0, A1, A2, r = 2 * Math.Sqrt(A) * al;
            switch (t)
            {
                case "LPQ": B1 = 1 - c; B0 = B2 = B1 / 2; A0 = 1 + al; A1 = -2 * c; A2 = 1 - al; break;
                case "HPQ": B1 = -(1 + c); B0 = B2 = -B1 / 2; A0 = 1 + al; A1 = -2 * c; A2 = 1 - al; break;
                case "BP": B0 = al; B1 = 0; B2 = -al; A0 = 1 + al; A1 = -2 * c; A2 = 1 - al; break;
                case "NO": B0 = 1; B1 = -2 * c; B2 = 1; A0 = 1 + al; A1 = -2 * c; A2 = 1 - al; break;
                case "AP": B0 = 1 - al; B1 = -2 * c; B2 = 1 + al; A0 = 1 + al; A1 = -2 * c; A2 = 1 - al; break;
                case "LSC": case "LS":
                    B0 = A * ((A + 1) - (A - 1) * c + r); B1 = 2 * A * ((A - 1) - (A + 1) * c); B2 = A * ((A + 1) - (A - 1) * c - r);
                    A0 = (A + 1) + (A - 1) * c + r; A1 = -2 * ((A - 1) + (A + 1) * c); A2 = (A + 1) + (A - 1) * c - r; break;
                case "HSC": case "HS":
                    B0 = A * ((A + 1) + (A - 1) * c + r); B1 = -2 * A * ((A - 1) + (A + 1) * c); B2 = A * ((A + 1) + (A - 1) * c - r);
                    A0 = (A + 1) - (A - 1) * c + r; A1 = 2 * ((A - 1) - (A + 1) * c); A2 = (A + 1) - (A - 1) * c - r; break;
                default: B0 = 1 + al * A; B1 = -2 * c; B2 = 1 - al * A; A0 = 1 + al / A; A1 = -2 * c; A2 = 1 - al / A; break;
            }
            Biquad z = new Biquad(); z.b0 = B0 / A0; z.b1 = B1 / A0; z.b2 = B2 / A0; z.a1 = A1 / A0; z.a2 = A2 / A0; return z;
        }
        public Complex At(double w)
        {
            Complex z = Complex.FromPolarCoordinates(1, -w), z2 = z * z;
            return (b0 + b1 * z + b2 * z2) / (1 + a1 * z + a2 * z2);
        }
    }

    public class Curve
    {
        public double[] F, Db; public double Peak = double.NegativeInfinity; public string Note = "";
        public string Latency, Init, Cpu; public bool Measured;
        public void FindPeak() { Peak = Db.Length == 0 ? 0 : Db.Max(); }
    }

    /// Calculates the response of the built-in commands. Plugins and convolution are listed in Note, not guessed.
    public class Analyzer
    {
        public const int Points = 480;
        readonly double rate; readonly string[] chans; readonly string device;
        readonly Dictionary<string, Complex[]> state = new Dictionary<string, Complex[]>(StringComparer.OrdinalIgnoreCase);
        List<string> selected; bool match = true; readonly SortedSet<string> skipped = new SortedSet<string>();
        readonly double[] freqs; readonly Func<string, IEnumerable<string>> open;

        public Analyzer(double rate, string[] chans, string device, Func<string, IEnumerable<string>> open)
        {
            this.rate = rate; this.chans = chans; this.device = device; this.open = open; selected = chans.ToList();
            freqs = Freqs(rate);
            foreach (string c in chans) state[c] = Enumerable.Repeat(Complex.One, Points).ToArray();
        }
        public static double[] Freqs(double rate)
        {
            double hi = Math.Min(24000, rate / 2 * 0.999);
            return Enumerable.Range(0, Points).Select(i => 10 * Math.Pow(hi / 10, i / (Points - 1.0))).ToArray();
        }
        int files; public bool Input; // true when drawing for a microphone
        public Curve Run(string path, string channel)
        {
            Load(path, 0);
            Curve c = new Curve(); c.F = freqs; Complex[] s;
            if (!state.TryGetValue(channel, out s)) s = state[chans[0]];
            c.Db = s.Select(x => { double v = 20 * Math.Log10(x.Magnitude + 1e-12); return double.IsNaN(v) ? -120 : Num.Clamp(v, -120, 300); }).ToArray();
            c.Note = string.Join(", ", skipped); c.FindPeak(); return c;
        }
        string Chan(string s) { int n; return int.TryParse(s, out n) && n >= 1 && n <= chans.Length ? chans[n - 1] : s.ToUpperInvariant(); }

        void Load(string path, int depth)
        {
            if (depth > 12 || ++files > 300) return; // files that include each other would otherwise multiply forever
            IEnumerable<string> lines; try { lines = open(path); } catch (Exception) { skipped.Add("missing " + Num.FileName(path)); return; }
            bool stage = true; // per file, like Equalizer APO itself
            foreach (string raw in lines)
            {
                string t = raw.Trim(); if (t.StartsWith("Stage:", StringComparison.OrdinalIgnoreCase)) { if (match) { string[] on = t.Substring(6).ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); stage = Input ? on.Contains("capture") : on.Contains("post-mix") || on.Contains("pre-mix"); } continue; }
                ConfigLine l = new ConfigLine(raw);
                if (!l.Enabled || l.Kind == Kind.Text) continue;
                if (l.Kind == Kind.Device) { match = MatchDevice(l.Args, device); continue; }
                if (!match || !stage) continue;
                Apply(l, path, depth);
            }
        }
        public static bool MatchDevice(string pattern, string device)
        {
            string d = device.ToLowerInvariant();
            return pattern.Split(';').Select(p => p.Trim().ToLowerInvariant()).Where(p => p != "")
                .Any(p => p == "all" || p.Split(' ').Where(w => w != "").All(w => d.Contains(w)));
        }
        void Mul(Func<int, Complex> h)
        {
            Complex[] k = new Complex[Points]; for (int i = 0; i < Points; i++) k[i] = h(i);
            foreach (string c in selected) { Complex[] s; if (state.TryGetValue(c, out s)) for (int i = 0; i < Points; i++) s[i] *= k[i]; }
        }
        void Apply(ConfigLine l, string path, int depth)
        {
            Match m;
            switch (l.Kind)
            {
                case Kind.Include:
                    try { Load(Path.IsPathRooted(l.Args) ? l.Args : Path.Combine(Path.GetDirectoryName(path), l.Args), depth + 1); }
                    catch (ArgumentException) { }
                    break;
                case Kind.Preamp:
                    m = Regex.Match(l.Args, @"^([-+]?\d+(?:\.\d+)?)\s*dB", RegexOptions.IgnoreCase);
                    if (m.Success) { double g = Math.Pow(10, Num.Clamp(double.Parse(m.Groups[1].Value, Num.C), -1000, 1000) / 20); Mul(i => g); }
                    break;
                case Kind.Filter:
                    FilterSpec f = FilterSpec.TryParse(l.Args);
                    if (f != null) { Biquad b = Biquad.From(f, rate); Mul(i => b.At(2 * Math.PI * freqs[i] / rate)); }
                    else if (!l.Args.StartsWith("OFF", StringComparison.OrdinalIgnoreCase)) skipped.Add("custom filter");
                    break;
                case Kind.GraphicEQ:
                    List<double[]> bands = Bands.Parse(l.Args);
                    if (bands != null) Mul(i => Math.Pow(10, Num.Clamp(Bands.At(bands, freqs[i]), -1000, 1000) / 20));
                    break;
                case Kind.Delay:
                    m = Regex.Match(l.Args, @"^(\d+(?:\.\d+)?)\s*(ms|samples)", RegexOptions.IgnoreCase);
                    if (m.Success)
                    {
                        double t = double.Parse(m.Groups[1].Value, Num.C); t = m.Groups[2].Value.ToLower() == "ms" ? t / 1000 : t / rate;
                        Mul(i => Complex.FromPolarCoordinates(1, -2 * Math.PI * freqs[i] * t));
                    }
                    break;
                case Kind.Channel:
                    List<string> sel = l.Args.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                    selected = sel.Any(x => x.Equals("all", StringComparison.OrdinalIgnoreCase)) ? state.Keys.ToList() : sel.Select(Chan).ToList();
                    break;
                case Kind.Copy: Copy(l.Args); break;
                case Kind.Vst: VstSpec v = VstSpec.Parse(l.Args); skipped.Add(v == null ? "plugin" : Regex.Replace(Num.FileName(v.Library), @"\.dll$", "", RegexOptions.IgnoreCase)); break;
                case Kind.Convolution: skipped.Add("convolution"); break;
                case Kind.Loudness: skipped.Add("loudness correction"); break;
                case Kind.Expression: if (!l.Key.StartsWith("Eval", StringComparison.OrdinalIgnoreCase)) skipped.Add("If blocks"); break;
            }
        }
        void Copy(string args)
        {
            Dictionary<string, Complex[]> res = new Dictionary<string, Complex[]>();
            foreach (string a in args.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = a.IndexOf('='); if (eq < 1) continue;
                Complex[] sum = new Complex[Points];
                foreach (Match t in Regex.Matches(a.Substring(eq + 1), @"(?:([-+]?\d+(?:\.\d+)?)(dB)?\*)?([A-Za-z]\w*|\d+(?![\d.]))|[-+]?\d+\.\d+", RegexOptions.IgnoreCase))
                {
                    if (!t.Groups[3].Success) continue; // constant (DC only)
                    double k = 1; if (t.Groups[1].Success) { k = double.Parse(t.Groups[1].Value, Num.C); if (t.Groups[2].Success) k = Math.Pow(10, k / 20); }
                    Complex[] src; if (state.TryGetValue(Chan(t.Groups[3].Value), out src)) for (int i = 0; i < Points; i++) sum[i] += k * src[i];
                }
                res[Chan(a.Substring(0, eq))] = sum;
            }
            foreach (KeyValuePair<string, Complex[]> p in res) state[p.Key] = p.Value;
        }
    }

    /// Runs APO's own Benchmark.exe on the active config, so plugins are included in the curve.
    public static class Measure
    {
        const int N = 32768; public const int Rate = 48000;

        public static void Fft(Complex[] a, bool inv)
        {
            int n = a.Length;
            for (int i = 1, j = 0; i < n; i++) { int bit = n >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit; if (i < j) { Complex t = a[i]; a[i] = a[j]; a[j] = t; } }
            for (int len = 2; len <= n; len <<= 1)
            {
                int h = len / 2; Complex[] w = new Complex[h];
                for (int k = 0; k < h; k++) w[k] = Complex.FromPolarCoordinates(1, (inv ? 2 : -2) * Math.PI * k / len);
                for (int i = 0; i < n; i += len) for (int k = 0; k < h; k++) { Complex u = a[i + k], v = a[i + k + h] * w[k]; a[i + k] = u + v; a[i + k + h] = u - v; }
            }
            if (inv) for (int i = 0; i < n; i++) a[i] /= n;
        }

        // Flat spectrum, low crest factor (Schroeder phases); played twice so the second pass is steady state.
        static float[] Signal()
        {
            Complex[] s = new Complex[N];
            for (int k = 1; k < N / 2; k++) { Complex v = Complex.FromPolarCoordinates(1, -Math.PI * (double)k * k / (N / 2)); s[k] = v; s[N - k] = Complex.Conjugate(v); }
            Fft(s, true);
            double max = s.Max(x => Math.Abs(x.Real));
            return s.Select(x => (float)(x.Real / max)).ToArray();
        }

        internal static string RunBench(string wavIn, string wavOut, AudioDevice dev, int batch = 0)
        {
            string args = "-v --nopause -i \"" + wavIn + "\" -o \"" + wavOut + "\"" + (batch > 0 ? " --batchsize " + batch : "");
            if (dev != null) args += " --devicename \"" + dev.Adapter + "\" --connectionname \"" + dev.Connection + "\" --guid \"" + dev.Guid + "\"";
            ProcessStartInfo si = new ProcessStartInfo(Path.Combine(Env.InstallDir, "Benchmark.exe"), args);
            si.UseShellExecute = false; si.CreateNoWindow = true; si.RedirectStandardOutput = si.RedirectStandardError = true; si.WorkingDirectory = Env.InstallDir;
            using (Process p = Process.Start(si))
            {
                System.Threading.Tasks.Task<string> o = p.StandardOutput.ReadToEndAsync(), er = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(25000)) { p.Kill(); throw new Exception("A plugin took too long to respond."); }
                return o.Result + "\n" + er.Result;
            }
        }
        static void WriteWav(string path, float[] sig, int ch, double amp)
        {
            using (BinaryWriter w = new BinaryWriter(File.Create(path)))
            {
                int bytes = N * 2 * ch * 4;
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16);
                w.Write((short)3); w.Write((short)ch); w.Write(Rate); w.Write(Rate * ch * 4); w.Write((short)(ch * 4)); w.Write((short)32);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
                for (int i = 0; i < N * 2; i++) for (int c = 0; c < ch; c++) w.Write((float)(sig[i % N] * amp));
            }
        }
        static string Rx(string s, string p) { Match m = Regex.Match(s, p); return m.Success ? m.Groups[1].Value : null; }

        public static Curve Run(AudioDevice dev, int channels, int channelIndex)
        {
            string dir = Path.Combine(Path.GetTempPath(), "apostudio-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
            try
            {
                string i = Path.Combine(dir, "in.wav"), o = Path.Combine(dir, "out.wav");
                float[] sig = Signal(); double amp = 0.1; string log = "";
                // Benchmark writes 16-bit audio, so find the output level first and rescale to fit.
                for (int pass = 0; pass < 3; pass++)
                {
                    WriteWav(i, sig, channels, amp); log = RunBench(i, o, dev);
                    string lv = Rx(log, @"Max output level:\s*([\d.eE+-]+)"); double max;
                    if (lv == null || !Num.Try(lv, out max)) throw new Exception("Equalizer APO's benchmark tool gave no result.");
                    if (pass == 2 || (max <= 0.98 && (max > 0.05 || max == 0))) break; // the last recording was made with this level
                    amp *= 0.6 / Math.Max(max, 1e-6); if (amp > 1) { amp = 1; }
                }
                byte[] b = File.ReadAllBytes(o); int pos = 12, outCh = channels;
                while (pos + 8 <= b.Length && Encoding.ASCII.GetString(b, pos, 4) != "data") { if (Encoding.ASCII.GetString(b, pos, 4) == "fmt ") outCh = BitConverter.ToInt16(b, pos + 10); pos += 8 + BitConverter.ToInt32(b, pos + 4); }
                pos += 8; Complex[] y = new Complex[N], x = new Complex[N]; int ci = Math.Min(channelIndex, outCh - 1);
                for (int k = 0; k < N; k++) { y[k] = BitConverter.ToInt16(b, pos + ((N + k) * outCh + ci) * 2) / 32768.0; x[k] = sig[k] * amp; }
                Fft(y, false); Fft(x, false);
                Complex[] h = new Complex[N]; for (int k = 1; k < N / 2; k++) { h[k] = y[k] / x[k]; h[N - k] = Complex.Conjugate(h[k]); }
                Curve c = new Curve(); c.Measured = true; c.F = Analyzer.Freqs(Rate); c.Db = new double[c.F.Length];
                for (int k = 0; k < c.F.Length; k++)
                {
                    // Average power over a 1/24-octave window; interpolate at least one bin in the bass.
                    double lo = c.F[k] * 0.9857 * N / Rate, hi = c.F[k] * 1.0145 * N / Rate, p = 0; int cnt = 0;
                    for (int n = (int)Math.Ceiling(lo); n <= hi && n < N / 2; n++) { p += h[n].Magnitude * h[n].Magnitude; cnt++; }
                    if (cnt == 0) { double fx = c.F[k] * N / Rate; int n0 = Math.Min((int)fx, N / 2 - 2); double m = h[n0].Magnitude * (1 - fx + n0) + h[n0 + 1].Magnitude * (fx - n0); p = m * m; cnt = 1; }
                    c.Db[k] = Math.Max(-120, 10 * Math.Log10(p / cnt + 1e-12));
                }
                c.FindPeak();
                Fft(h, true); int best = 0; for (int k = 1; k < N; k++) if (Math.Abs(h[k].Real) > Math.Abs(h[best].Real)) best = k;
                c.Latency = Num.F(best * 1000.0 / Rate, 1) + " ms (" + best + " samples)";
                double ms; c.Init = Num.Try(Rx(log, @"after ([\d.]+) milliseconds"), out ms) ? Num.F(ms, 1) + " ms" : "–";
                c.Cpu = (Rx(log, @"equivalent to ([\d.]+)% CPU") ?? "–") + " % (one core)";
                return c;
            }
            finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
        }
    }
}
