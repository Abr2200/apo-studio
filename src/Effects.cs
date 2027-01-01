using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace ApoStudio
{
    /// EQ presets, voice styles and plugin-based effects for the Audio tab.
    public static class Fx
    {
        public static readonly double[] Bands10 = { 31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };
        /// Equalizer presets by group, in the order the lists show them.
        public static readonly KeyValuePair<string, string[]>[] EqGroups = {
            new KeyValuePair<string, string[]>("Boosts", new[] { "Bass boost", "Deep bass", "Treble boost", "Loudness (V shape)" }),
            new KeyValuePair<string, string[]>("Music", new[] { "Pop", "Rock", "Hip-hop", "Trap", "R&B", "Electronic", "Dance", "Metal", "Acoustic", "Jazz", "Piano", "Classical", "Lo-fi" }),
            new KeyValuePair<string, string[]>("Voices", new[] { "Vocals", "Podcast", "Clear speech", "Radio host", "Less sharp S" }),
            new KeyValuePair<string, string[]>("Games and movies", new[] { "Gaming footsteps", "Shooter", "Open world", "Horror", "Movies", "TV shows" }),
            new KeyValuePair<string, string[]>("Speakers", new[] { "Small speakers", "Laptop speakers", "Headphones", "Car", "Late night" }) };
        public static readonly Dictionary<string, double[]> Eq = new Dictionary<string, double[]> {
            { "Flat", new double[10] },
            { "Bass boost", new double[] { 12, 10, 7.5, 3.5, 0, 0, 0, 0, 0, 0 } }, { "Deep bass", new double[] { 14, 13, 9, 3, 0, 0, 0, 0, 0, 0 } }, { "Treble boost", new double[] { 0, 0, 0, 0, 0, 1.5, 4, 7, 9.5, 10 } }, { "Loudness (V shape)", new double[] { 10, 8.5, 4, 0, -3.5, -3.5, 0, 4, 7.5, 9.5 } },
            { "Pop", new double[] { -1.5, 1, 3.5, 5, 2.5, 0, -1, 1, 2.5, 3.5 } }, { "Rock", new double[] { 7.5, 6, 3.5, 1, -2.5, -1.5, 1.5, 4, 6, 7 } }, { "Hip-hop", new double[] { 10, 9.5, 5, 1.5, -1.5, -1.5, 1, 1, 3.5, 5 } }, { "Trap", new double[] { 14, 12, 5, 0, -3, -1, 2, 4, 6, 6 } }, { "R&B", new double[] { 8, 11, 7, 1, -3, -2, 2, 3, 4, 5 } }, { "Electronic", new double[] { 9.5, 8.5, 2.5, 0, -3.5, 1.5, 1, 2.5, 7, 8.5 } }, { "Dance", new double[] { 10, 11, 6, 0, -3, -2, 1, 4, 7, 8 } }, { "Metal", new double[] { 7, 6, 0, -3, -5, -1, 4, 7, 8, 7 } }, { "Acoustic", new double[] { 3.5, 5, 4, 1.5, 2.5, 1.5, 3.5, 4, 3.5, 2.5 } }, { "Jazz", new double[] { 5, 4, 2, 3, -2, -2, 0, 3, 5, 6 } }, { "Piano", new double[] { 4, 3, 0, 3, 4, 2, 4, 5, 4, 3 } }, { "Classical", new double[] { 5, 4, 2.5, 1, -1, -1, 0, 2.5, 4, 5 } }, { "Lo-fi", new double[] { 4, 6, 5, 3, 1, 0, -3, -8, -14, -20 } },
            { "Vocals", new double[] { -5, -4, -2.5, 0, 2.5, 5, 7, 5, 1.5, 0 } }, { "Podcast", new double[] { -13.5, -8.5, 0, -3.5, -1.5, 1.5, 5, 6, 2.5, 0 } }, { "Clear speech", new double[] { -14, -10, -5, -2, 1, 5, 8, 8, 4, 0 } }, { "Radio host", new double[] { -6, 5, 6, 1, -3, 0, 4, 6, 5, 3 } }, { "Less sharp S", new double[] { 0, 0, 0, 0, 0, 0, 0, -4, -9, -5 } },
            { "Gaming footsteps", new double[] { -10, -8.5, -3.5, 1.5, 1.5, 2.5, 7, 9.5, 7, 1.5 } }, { "Shooter", new double[] { -10, -7, -3, 2, 3, 3, 8, 11, 8, 3 } }, { "Open world", new double[] { 7, 6, 3, 0, 0, 1, 3, 4, 5, 5 } }, { "Horror", new double[] { 11, 8, 3, 0, -2, 0, 3, 6, 7, 6 } }, { "Movies", new double[] { 8.5, 7, 2.5, 0, 0, 2.5, 4, 4, 3.5, 3.5 } }, { "TV shows", new double[] { -4, -2, 1, 2, 3, 5, 6, 5, 2, 0 } },
            { "Small speakers", new double[] { -13.5, -5, 7, 7, 2.5, 0, 1, 2.5, 5, 5 } }, { "Laptop speakers", new double[] { -20, -8, 7, 8, 4, 1, 1, 3, 5, 6 } }, { "Headphones", new double[] { 6, 5, 2, 0, -1, 0, 2, -1, 3, 5 } }, { "Car", new double[] { 8, 7, 2, -2, -3, 0, 3, 4, 5, 5 } }, { "Late night", new double[] { -10, -7, -1.5, 1, 2.5, 3.5, 3.5, 1.5, -1.5, -3.5 } } };
        public static readonly Dictionary<string, string[]> Voices = new Dictionary<string, string[]> {
            { "None", new string[0] },
            { "Warm and deep", new[] { "HPQ Fc 60 Hz Q 0.7071", "LSC Fc 150 Hz Gain 9 dB Q 0.7071", "PK Fc 400 Hz Gain -3 dB Q 1", "HSC Fc 7000 Hz Gain -2 dB Q 0.7071" } }, { "Clean broadcast", new[] { "HPQ Fc 80 Hz Q 0.7071", "PK Fc 120 Hz Gain 5 dB Q 1", "PK Fc 300 Hz Gain -3 dB Q 1.2", "PK Fc 3500 Hz Gain 7 dB Q 0.9", "HSC Fc 10000 Hz Gain 5 dB Q 0.7071" } },
            { "Telephone", new[] { "HPQ Fc 300 Hz Q 0.7071", "HPQ Fc 300 Hz Q 0.7071", "PK Fc 1800 Hz Gain 5 dB Q 1", "LPQ Fc 3400 Hz Q 0.7071", "LPQ Fc 3400 Hz Q 0.7071" } }, { "Old radio", new[] { "HPQ Fc 350 Hz Q 1", "PK Fc 1500 Hz Gain 8 dB Q 0.8", "LPQ Fc 4500 Hz Q 1", "LPQ Fc 5500 Hz Q 0.7071" } },
            { "Megaphone", new[] { "HPQ Fc 500 Hz Q 1.2", "HPQ Fc 500 Hz Q 0.7071", "PK Fc 2000 Hz Gain 12 dB Q 2", "LPQ Fc 4000 Hz Q 1", "LPQ Fc 4500 Hz Q 0.7071" } }, { "Underwater", new[] { "LSC Fc 120 Hz Gain 4 dB Q 0.7071", "LPQ Fc 450 Hz Q 1.5", "LPQ Fc 700 Hz Q 0.7071" } }, { "Next room", new[] { "PK Fc 220 Hz Gain 3 dB Q 0.8", "LPQ Fc 700 Hz Q 0.6" } },
            { "Movie trailer", new[] { "HPQ Fc 45 Hz Q 0.7071", "LSC Fc 160 Hz Gain 11 dB Q 0.7071", "PK Fc 450 Hz Gain -5 dB Q 1", "PK Fc 3200 Hz Gain 5 dB Q 0.9" } }, { "Bright and crisp", new[] { "HPQ Fc 120 Hz Q 0.7071", "PK Fc 350 Hz Gain -5 dB Q 1", "PK Fc 4000 Hz Gain 7 dB Q 0.8", "HSC Fc 9000 Hz Gain 7 dB Q 0.7071" } },
            { "Walkie-talkie", new[] { "HPQ Fc 600 Hz Q 1.5", "HPQ Fc 500 Hz Q 0.7071", "PK Fc 1600 Hz Gain 14 dB Q 1.5", "LPQ Fc 2600 Hz Q 1.5", "LPQ Fc 2800 Hz Q 0.7071" } }, { "Tiny speaker", new[] { "HPQ Fc 800 Hz Q 0.7071", "HPQ Fc 800 Hz Q 0.7071", "PK Fc 3000 Hz Gain 9 dB Q 2", "LPQ Fc 7000 Hz Q 0.7071" } }, { "Tin can", new[] { "HPQ Fc 400 Hz Q 1", "PK Fc 1100 Hz Gain 16 dB Q 5", "PK Fc 2300 Hz Gain 14 dB Q 6", "LPQ Fc 5000 Hz Q 0.7071" } } };

        public const string NoiseDll = "rnnoise_stereo.dll", GateDll = "GGate.dll", LimitDll = "GMax.dll", ChorusDll = "GChorus.dll";
        public static bool Has(string dll) { return File.Exists(Path.Combine(Env.PluginDir, dll)); }
        // GVST stores each knob as 0..1; these are the inverse of what its panels display.
        public static string Gate(double db) { return "VSTPlugin: Library " + GateDll + " Thresh " + Num.F(Num.Clamp(-Math.Log10(-Math.Min(-1, db) / 100) / 2, 0, 1), 5) + " Fade 0.2 Attack 0.0666667"; }
        /// Rows for the noise canceler. Below 100 % some of the original comes back, evenly in decibels: 50 % makes the noise 15 dB quieter. The channel numbers work for mono and stereo mics.
        public static List<string> Noise(double amount)
        {
            string row = "VSTPlugin: Library " + NoiseDll, p = amount >= 99.5 ? null : Line.Blend(); if (p == null) return new List<string> { row }; string mix = "VSTPlugin: " + new VstSpec { Library = p, Rest = "Keep " + Num.F(Math.Pow(10, -30 * Num.Clamp(amount, 0, 100) / 100 / 20), 4) };
            return new List<string> { "Copy: NR1=1", "If: outputChannelCount >= 2", "    Copy: NR2=2", "    Channel: 1 2", "    " + row, "    Channel: 2 NR2", "    " + mix, "Else:", "    Channel: 1", "    " + row, "EndIf:", "Channel: 1 NR1", mix, "Channel: all" };
        }
        public static string Limit(double push) { return "VSTPlugin: Library " + LimitDll + " Gain " + Num.F(Num.Clamp(push / 24, 0, 1), 5) + " Ceiling 0.833333 Release 0.1"; } // ceiling -1 dB
        /// Very loud microphone: clean up, add bite where ears are most sensitive, then plain gain with no limiter. Whatever goes past the digital maximum is cut off flat, which is what makes it so loud. "Stage: capture" keeps it off speakers and headphones.
        public static List<string> Pack(double power)
        {
            double p = Num.Clamp(power, 0, 100) / 100; List<string> r = new List<string> { "# Packing mode, written by APO Studio's Audio tab. Only affects microphones.", "Stage: capture", "Channel: all" };
            if (Has(GateDll)) r.Add(Gate(-50)); r.AddRange(new[] { "Filter: ON HPQ Fc " + Num.F(90 + 60 * p, 0) + " Hz Q 0.7071", "Filter: ON PK Fc 300 Hz Gain -2 dB Q 1", "Filter: ON PK Fc 2500 Hz Gain " + Num.F(5 + 10 * p, 1) + " dB Q 0.7", "Preamp: " + Num.F(24 + 56 * p, 1) + " dB" }); return r;
        }
        public static string Chorus(double mix) { return "VSTPlugin: Library " + ChorusDll + " Depth 0.15 Freq 0.4 \"R Phase\" 0.5 Mix " + Num.F(mix / 100, 4); }
    }

    /// Reverb and echo, rendered to impulse response files that Equalizer APO convolves with.
    public static class Space
    {
        public const string Prefix = "APO Studio space ";
        class Room { public double Decay, Pre, Damp; public Room(double decay, double preMs, double damp) { Decay = decay; Pre = preMs; Damp = damp; } }
        static readonly Dictionary<string, Room> rooms = new Dictionary<string, Room> { { "Studio", new Room(0.35, 2, 7000) }, { "Bathroom", new Room(0.9, 3, 9500) }, { "Room", new Room(0.7, 8, 6000) }, { "Plate", new Room(1.6, 0, 9500) }, { "Hall", new Room(2.2, 22, 5500) }, { "Cathedral", new Room(4.5, 40, 3800) }, { "Garage", new Room(1.2, 5, 4500) }, { "Tunnel", new Room(2.8, 14, 2600) }, { "Cave", new Room(3.6, 30, 3000) }, { "Stadium", new Room(3.2, 75, 4800) } };
        public static IEnumerable<string> Names { get { return new[] { "Off" }.Concat(rooms.Keys); } }
        static bool Verb(AudioTools a) { return rooms.ContainsKey(a.Reverb ?? "") && a.ReverbAmount > 0; } static bool Echo(AudioTools a) { return a.Echo && a.EchoAmount > 0; }
        public static bool Used(AudioTools a) { return Verb(a) || Echo(a); }
        public static string FileName(AudioTools a, int rate)
        {
            string k = "1|" + (Verb(a) ? a.Reverb + "|" + Num.F(a.ReverbAmount) : "") + "|" + (Echo(a) ? Num.F(a.EchoTime) + "|" + Num.F(a.EchoAmount) + "|" + Num.F(a.EchoRepeat) : "");
            using (MD5 h = MD5.Create()) return Prefix + BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(k)), 0, 4).Replace("-", "").ToLowerInvariant() + "-" + rate + ".wav";
        }
        public static float[][] Render(AudioTools a, int rate)
        {
            Room r = Verb(a) ? rooms[a.Reverb] : null; int d = Echo(a) ? Math.Max(1, (int)(a.EchoTime / 1000 * rate)) : 0; double fb = Num.Clamp(a.EchoRepeat / 100, 0, 0.85), ea = a.EchoAmount / 100;
            int body = r == null ? 1 : (int)((r.Pre / 1000 + r.Decay * 1.1) * rate) + 1, taps = d == 0 ? 0 : fb <= 0.01 ? 1 : (int)Math.Ceiling(Math.Log(0.01) / Math.Log(fb)) + 1, len = Math.Min(rate * 10, body + taps * d); float[][] o = new float[2][];
            for (int c = 0; c < 2; c++)
            {
                double[] x = new double[len]; if (r != null)
                {
                    Random rnd = new Random(7919 + c); int pre = (int)(r.Pre / 1000 * rate) + 1; double lp = 0, hp = 0, sum = 0;
                    for (int i = pre; i < body && i < len; i++) { double t = (i - pre) / (double)rate, env = Math.Pow(10, -3 * t / r.Decay) * Math.Min(1, t / 0.004 + 0.2), cut = r.Damp * (0.35 + 0.65 * Math.Exp(-2 * t / r.Decay)); lp += (1 - Math.Exp(-2 * Math.PI * cut / rate)) * ((rnd.NextDouble() * 2 - 1) - lp); hp += (1 - Math.Exp(-2 * Math.PI * 150 / rate)) * (lp - hp); x[i] = (lp - hp) * env; sum += x[i] * x[i]; }
                    double g = a.ReverbAmount / 100 / Math.Sqrt(Math.Max(sum, 1e-12)); for (int i = pre; i < len; i++) x[i] *= g;
                }
                x[0] = 1; if (d > 0) { double[] e = new double[len]; for (int i = d; i < len; i++) e[i] = ea * x[i - d] + fb * e[i - d]; for (int i = 0; i < len; i++) x[i] += e[i]; }
                double en = 0; for (int i = 0; i < len; i++) en += x[i] * x[i]; double k = 1 / Math.Sqrt(en); o[c] = x.Select(v => (float)(v * k)).ToArray(); // same overall loudness as without the effect
            }
            return o;
        }
        /// Writes any missing files, one per sample rate. Must finish before the config mentions them.
        public static void Ensure(AudioTools a, int[] rates)
        {
            if (!Used(a)) return; foreach (int rate in rates)
            {
                string f = Path.Combine(Env.ConfigDir, FileName(a, rate)); if (File.Exists(f)) continue; float[][] x = Render(a, rate); int n = x[0].Length, bytes = n * 8; MemoryStream m = new MemoryStream(bytes + 44); BinaryWriter w = new BinaryWriter(m);
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)3); w.Write((short)2); w.Write(rate); w.Write(rate * 8); w.Write((short)8); w.Write((short)32); w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes); for (int i = 0; i < n; i++) { w.Write(x[0][i]); w.Write(x[1][i]); }
                string tmp = f + "." + Guid.NewGuid().ToString("N") + ".tmp"; try { File.WriteAllBytes(tmp, m.ToArray()); File.Move(tmp, f); } catch (IOException) { if (!File.Exists(f)) throw; } finally { File.Delete(tmp); } // two changes at once may make the same file
            }
        }
        /// Removes this app's own older reverb files once nothing refers to them.
        public static void Clean(AudioTools a, int[] rates)
        {
            HashSet<string> keep = new HashSet<string>(Used(a) ? rates.Select(r => FileName(a, r)) : new string[0], StringComparer.OrdinalIgnoreCase);
            foreach (string f in Directory.GetFiles(Env.ConfigDir, Prefix + "*.wav")) if (System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f), "^" + Prefix + @"[0-9a-f]{8}-\d+\.wav$") && !keep.Contains(Path.GetFileName(f))) try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
