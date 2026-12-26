using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
namespace ApoStudio
{
    /// Checks the maths and the Audio tab's effects against Equalizer APO's own engine.
    /// Needs a Benchmark.exe that reads a throwaway config folder: Engine <folder with Benchmark.exe> <config folder>
    static class Engine
    {
        static int bad, good; static string dir; static void Ok(bool c, string n) { if (c) good++; else { bad++; Console.WriteLine("FAIL " + n); } }
        static void Put(IEnumerable<string> l) { File.WriteAllLines(Env.MainConfig, l); }
        static void Match(string name, params string[] lines)
        {
            Put(lines); double worst = 0; string at = ""; foreach (int c in new[] { 0, 1 }) { Curve m = Measure.Run(null, 2, c), a = new Analyzer(48000, new[] { "L", "R" }, "", File.ReadAllLines).Run(Env.MainConfig, c == 0 ? "L" : "R"); for (int i = 0; i < a.F.Length; i++) if (a.F[i] > 25 && a.F[i] < 18000 && a.Db[i] > a.Peak - 40) { double lo = a.Db[i], hi = lo; if (lines[0].Contains(" NO ")) for (int j = -1; j <= 1; j++) { lo = Math.Min(lo, a.Db[i + j]); hi = Math.Max(hi, a.Db[i + j]); } /* a notch is narrower than one measured band */ double e = Math.Max(0, Math.Max(lo - m.Db[i], m.Db[i] - hi)); if (e > worst) { worst = e; at = Ui.Hz(a.F[i]) + " calc " + Num.F(a.Db[i]) + " engine " + Num.F(m.Db[i]); } } }
            Ok(worst < 0.6, name + ": off by " + Num.F(worst) + " dB at " + at);
        }
        static float[][] Play(Func<int, double> sig, int n)
        {
            string i = Path.Combine(dir, "i.wav"), o = Path.Combine(dir, "o.wav"); using (BinaryWriter w = new BinaryWriter(File.Create(i))) { int b = n * 8; w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + b); w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)3); w.Write((short)2); w.Write(48000); w.Write(384000); w.Write((short)8); w.Write((short)32); w.Write(Encoding.ASCII.GetBytes("data")); w.Write(b); for (int k = 0; k < n; k++) { float v = (float)sig(k); w.Write(v); w.Write(v); } }
            string log = Measure.RunBench(i, o, null); foreach (string l in log.Split('\n')) if (l.Contains("ERROR") || l.Contains("rror ")) Ok(false, l.Trim()); byte[] d = File.ReadAllBytes(o); int p = 12; while (Encoding.ASCII.GetString(d, p, 4) != "data") p += 8 + BitConverter.ToInt32(d, p + 4); p += 8; float[][] r = { new float[n], new float[n] }; for (int k = 0; k < n; k++) for (int c = 0; c < 2; c++) r[c][k] = BitConverter.ToInt16(d, p + (k * 2 + c) * 2) / 32768f; return r;
        }
        static double Rms(float[] x, int from) { return 20 * Math.Log10(Math.Sqrt(x.Skip(from).Average(v => (double)v * v)) + 1e-9); }
        [STAThread] static int Main(string[] a)
        {
            Env.Detect(); Env.PluginDirOverride = Path.Combine(Env.InstallDir, "VSTPlugins"); Env.InstallDir = a[0]; Env.ConfigDir = dir = a[1];
            foreach (string s in new[] { "PK Fc 1000 Hz Gain 6 dB Q 1", "PEQ Fc 200 Hz Gain -6 dB BW Oct 1", "LP Fc 3000 Hz", "LPQ Fc 3000 Hz Q 2", "HP Fc 200 Hz", "HPQ Fc 200 Hz Q 0.5", "BP Fc 1000 Hz Q 0.5", "NO Fc 1000 Hz Q 2", "AP Fc 900 Hz Q 0.7", "LSC Fc 300 Hz Gain 6 dB Q 0.7071", "HSC Fc 3000 Hz Gain -6 dB Q 0.7071", "LSC 10.8 dB Fc 300 Hz Gain 5 dB", "HSC 6 dB Fc 3000 Hz Gain -6 dB", "LS Fc 300 Hz Gain 5 dB", "HS Fc 3000 Hz Gain 5 dB", "LS 6dB Fc 100 Hz Gain 7 dB", "LS 12dB Fc 2000 Hz Gain -5 dB", "HS 6dB Fc 5000 Hz Gain 8 dB", "HS 12dB Fc 500 Hz Gain 5 dB", "LSC Fc 300 Hz Gain 6 dB", "BP Fc 1000 Hz", "NO Fc 1000 Hz" }) Match(s, "Filter: ON " + s);
            foreach (KeyValuePair<string, double[]> e in Fx.Eq) if (e.Key != "Flat") Match("EQ " + e.Key, ToolsFile.Build(new AudioTools { Eq = e.Value.ToList() }, "").ToArray()); foreach (string v in Fx.Voices.Keys) if (v != "None") Match("voice " + v, ToolsFile.Build(new AudioTools { Voice = v }, "").ToArray());
            Match("tone", ToolsFile.Build(new AudioTools { Bass = 6, Mid = -3, Clarity = 4, Treble = 3, LowCut = 60, HighCut = 14000, Preamp = -2 }, "").ToArray()); Match("stereo", ToolsFile.Build(new AudioTools { Balance = 40, Swap = true }, "").ToArray()); Match("crossfeed", ToolsFile.Build(new AudioTools { Crossfeed = true }, "").ToArray()); Match("copy", "Preamp: -3 dB", "Channel: R", "Preamp: -12 dB", "Copy: L=R R=L"); Match("other device", "Device: Nothing here", "Preamp: -20 dB");
            foreach (AudioTools t in Space.Names.Skip(1).Select(n => new AudioTools { On = true, Reverb = n, ReverbAmount = 60 }).Concat(new[] { new AudioTools { On = true, Echo = true, EchoTime = 200, EchoAmount = 50, EchoRepeat = 50 }, new AudioTools { On = true, Reverb = "Plate", Echo = true } }))
            {
                Space.Ensure(t, new[] { 48000 }); Put(ToolsFile.Build(t, "", new[] { 44100, 48000 })); float[][] want = Space.Render(t, 48000), got = Play(k => k == 0 ? 0.9 : 0, 96000); double err = 0, sum = 0; int shift = Enumerable.Range(0, 4000).OrderByDescending(k => Math.Abs(got[0][k])).First(); for (int c = 0; c < 2; c++) for (int k = 0; k + shift < 96000 && k < want[c].Length; k++) { double w = want[c][k] * 0.9, q = got[c][k + shift]; err += (w - q) * (w - q); sum += w * w; } Ok(err / sum < 0.01, "space " + t.Reverb + " echo=" + t.Echo + " error " + Num.F(10 * Math.Log10(err / sum), 1) + " dB, delay " + shift);
            }
            Space.Clean(new AudioTools(), new[] { 48000 }); Ok(Directory.GetFiles(dir, "*.wav").All(f => Path.GetFileName(f).Length < 8), "old reverb files removed");
            Func<int, double> tone = k => 0.8 * Math.Sin(k * 0.1), quiet = k => 0.001 * Math.Sin(k * 0.1); AudioTools lim = new AudioTools { Limiter = true, Push = 12 }; Put(ToolsFile.Build(lim, "")); float[][] y = Play(tone, 96000); double pk = 20 * Math.Log10(y[0].Skip(4800).Max(v => Math.Abs(v))); Ok(pk < -0.9 && pk > -3, "limiter peak " + Num.F(pk));
            Put(ToolsFile.Build(new AudioTools { Gate = true, GateDb = -45 }, "")); double g1 = Rms(Play(quiet, 96000)[0], 48000), g2 = Rms(Play(tone, 96000)[0], 48000); Ok(g1 < -85 && Math.Abs(g2 + 4.95) < 0.5, "gate quiet " + Num.F(g1) + " loud " + Num.F(g2));
            Random r = new Random(1); Put(ToolsFile.Build(new AudioTools { Noise = true }, "")); float[] nx = Play(k => 0.05 * (r.NextDouble() - .5), 480000)[0]; Console.WriteLine("noise removal, dB per second: " + string.Join(" ", Enumerable.Range(0, 10).Select(q => Num.F(Rms(nx.Skip(q * 48000).Take(48000).ToArray(), 0), 1)).ToArray())); double nz = Rms(nx, 96000); Ok(nz < -50, "noise removal leaves " + Num.F(nz) + " dB from -36.8"); Put(ToolsFile.Build(new AudioTools { Chorus = 50 }, "")); double c1 = Rms(Play(tone, 96000)[0], 9600); Ok(c1 > -14 && c1 < -1, "chorus level " + Num.F(c1));
            // speech-like bursts: 300 ms of tone mix, 200 ms pause, quiet talking level
            Func<int, double> talk = k => k % 24000 < 14400 ? 0.03 * (Math.Sin(k * 0.026) + 0.6 * Math.Sin(k * 0.09) + 0.3 * Math.Sin(k * 0.31)) * Math.Sin(Math.PI * (k % 24000) / 14400.0) : 0; Put(new[] { "Preamp: 0 dB" }); double b0 = Rms(Play(talk, 192000)[0], 48000), prev = b0;
            foreach (double p in new double[] { 0, 40, 70, 100 }) { string[] k = Fx.Pack(p).Where(l => !l.StartsWith("Stage")).ToArray(); double g = Math.Pow(10, double.Parse(k.Last().Split(' ')[1], Num.C) / 20); Put(k.Take(k.Length - 1)); float[] raw = Play(talk, 192000)[0], o = raw.Select(v => (float)Math.Max(-1, Math.Min(1, v * g))).ToArray(); Put(k.Concat(new[] { "Preamp: -" + k.Last().Split(' ')[1] + " dB" })); Ok(Math.Abs(Rms(Play(talk, 192000)[0], 48000) - Rms(raw, 48000)) < 0.1, "nothing holds packing back at " + p); /* gain down again must give the same sound */ double rm = Rms(o, 48000), top = 20 * Math.Log10(o.Skip(4800).Max(v => Math.Abs(v))); Console.WriteLine("packing " + p + "%: " + Num.F(b0, 1) + " -> " + Num.F(rm, 1) + " dB average, peak " + Num.F(top, 1)); Ok(rm > prev + 0.1 && rm <= 0 && (p < 70 || rm > -2.7), "packing " + p); prev = rm; }
            Ok(prev > b0 + 22, "packing is much louder"); Put(Fx.Pack(100)); Ok(Math.Abs(Rms(Play(talk, 192000)[0], 48000) - b0) < 0.05, "packing leaves speakers alone");
            Put(ApoSetup.Marker.Where(l => !l.StartsWith("Stage"))); float[][] mk = Play(quiet, 48000); Ok(mk.All(c => Math.Abs(c.Skip(4800).Average() - ApoSetup.Mark) < 0.0005) && Math.Abs(Rms(mk[0].Select(v => v - (float)ApoSetup.Mark).ToArray(), 4800) + 63) < 1, "mic check adds only its tiny offset: " + mk[0].Skip(4800).Average().ToString("0.0000")); Put(ApoSetup.Marker); Ok(Math.Abs(Play(quiet, 48000)[0].Skip(4800).Average()) < 0.0002, "mic check leaves speakers alone");
            Console.WriteLine("engine: " + good + " passed, " + bad + " failed"); return bad;
        }
    }
}
