using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;

namespace ApoStudio
{
    /// What the user chose for one app. Kept by program name.
    public class AppMix { public bool Eq, Mic, Mute; public string Preset = "Normal", Out = ""; /* Out: guid of the speakers it should use, "" = where Windows sends it */ public double Bass, Mid, Clear, Treble, Vol, MicVol = 150; public AppMix Copy() { return (AppMix)MemberwiseClone(); } }

    /// Simple sound sets that need no plugins: bass, mids, clear, treble and volume in dB.
    public static class Easy
    {
        public static readonly string[] Names; static readonly Dictionary<string, double[]> sets = new Dictionary<string, double[]>(); public static readonly Dictionary<string, string> What = new Dictionary<string, string>();
        static void Add(string n, string what, double b, double m, double c, double t, double v) { sets[n] = new[] { b, m, c, t, v }; What[n] = what; }
        static Easy()
        {
            Add("Normal", "No changes", 0, 0, 0, 0, 0); Add("Bass", "Deeper lows", 12, 0, 0, 0, 0); Add("Big bass", "As much bass as possible", 22, -3, 0, 2, 0); Add("Clear", "Voices and details stand out", -4, 0, 9, 6, 0); Add("Bass + Clear", "Deep lows and crisp highs", 11, -3, 7, 6, 0); Add("Loud", "Fuller and much louder", 8, 2, 6, 6, 12);
            Add("Gaming", "Hear footsteps better", -8, 2, 11, 6, 0); Add("Music", "Lively and balanced", 8, -2, 3, 6, 0); Add("Movies", "Big sound, clear speech", 9, 0, 6, 2, 0); Add("Voice chat", "Easier to understand people", -10, 4, 9, 0, 0); Add("Night", "Less boom for late hours", -13, 2, 4, -4, 0); Add("Soft", "Less sharp highs", 2, 0, -5, -9, 0); Names = sets.Keys.ToArray();
        }
        /// How the presets sounded before 1.6.0. Settings that still use one move to the stronger version once.
        static readonly Dictionary<string, double[]> old = new Dictionary<string, double[]> { { "Bass", new double[] { 7, 0, 0, 0, 0 } }, { "Big bass", new double[] { 13, -2, 0, 1, 0 } }, { "Clear", new double[] { -2, 0, 5, 3, 0 } }, { "Bass + Clear", new double[] { 6, -2, 4, 3, 0 } }, { "Loud", new double[] { 4, 1, 3, 3, 6 } }, { "Gaming", new double[] { -4, 1, 6, 3, 0 } }, { "Music", new double[] { 4, -1, 1.5, 3, 0 } }, { "Movies", new double[] { 5, 0, 3.5, 1, 0 } }, { "Voice chat", new double[] { -6, 2, 5, 0, 0 } }, { "Night", new double[] { -8, 1, 2, -2, 0 } }, { "Soft", new double[] { 1, 0, -3, -5, 0 } } };
        public static double[] Newer(double b, double m, double c, double t, double v) { double[] now = { b, m, c, t, v }; string n = old.Where(x => x.Value.Zip(now, (p, q) => Math.Abs(p - q)).Max() < 0.01).Select(x => x.Key).FirstOrDefault(); return n == null ? now : sets[n]; }
        public static double[] Get(string n) { double[] v; return sets.TryGetValue(n ?? "", out v) ? v : sets["Normal"]; }
        public static bool Has(string n) { return sets.ContainsKey(n ?? ""); }
        /// Which set matches these sliders, or "Custom".
        public static string Match(double b, double m, double c, double t, double? vol = null) { return Names.FirstOrDefault(n => { double[] v = sets[n]; return Math.Abs(v[0] - b) < 0.01 && Math.Abs(v[1] - m) < 0.01 && Math.Abs(v[2] - c) < 0.01 && Math.Abs(v[3] - t) < 0.01 && (vol == null || Math.Abs(v[4] - vol.Value) < 0.01); }) ?? "Custom"; }
        /// Same filters as the Audio tab's tone sliders.
        public static List<Biquad> Filters(AppMix a)
        {
            List<string> f = new List<string>(); Func<double, string> n = v => Num.F(v, 3); if (a.Bass != 0) f.Add("ON LSC Fc 105 Hz Gain " + n(a.Bass) + " dB Q 0.7071"); if (a.Mid != 0) f.Add("ON PK Fc 1000 Hz Gain " + n(a.Mid) + " dB Q 0.6"); if (a.Clear != 0) f.Add("ON PK Fc 3500 Hz Gain " + n(a.Clear) + " dB Q 0.9"); if (a.Treble != 0) f.Add("ON HSC Fc 8000 Hz Gain " + n(a.Treble) + " dB Q 0.7071");
            return f.Select(x => Biquad.From(FilterSpec.TryParse(x), Tap.Rate)).ToList();
        }
        public static double Boost(AppMix a) { double v = a.Vol; return Math.Pow(10, v / 20); }
    }

    /// One program that is using sound right now.
    public class MixApp { public string Key, Name, Error = ""; public double Volume = 1; public bool Mute, Held; public float Peak; internal string Device; internal List<AppSession> S = new List<AppSession>(); internal HashSet<int> Roots = new HashSet<int>(); }

    /// Volume, mute, EQ and "friends hear it" for each app.
    /// For EQ the app itself is turned down so far that it cannot be heard, and a changed copy is played at the normal volume instead.
    /// The real volume is written to a file first, so it can be put back even after a crash.
    public class Mixer : IDisposable
    {
        const double Quiet = 0.001; public static bool Real; // tests set this to run the real engine on their own process
        readonly bool fake = Env.TestConfig && !Real; readonly Thread thread; readonly AutoResetEvent wake = new AutoResetEvent(false); readonly ConcurrentQueue<Action> todo = new ConcurrentQueue<Action>(); volatile bool quit; public string Only;
        volatile Dictionary<string, AppMix> cfg = new Dictionary<string, AppMix>(); volatile string send = ""; volatile List<MixApp> apps = new List<MixApp>(); public List<MixApp> Apps { get { return apps; } } public volatile bool Page, Mini; public bool Watching { get { return Page || Mini; } } public readonly Duck Duck = new Duck(); public event Action Changed; string shape = "";
        class Flow { public Tap T = new Tap(); public string Sig = "", Key; public double Me, Mic; double last = 1; public volatile List<AppSession> S; public DateTime Retry; public double Lift() { List<AppSession> all = S; if (all != null) Try(() => { double v = 0; foreach (AppSession s in all) v = Math.Max(v, s.Volume); last = v > 0.0005 ? 1 / v : 0; }); return last; /* the loudest one decides, so no part is ever raised too far */ } }
        readonly Dictionary<int, Flow> flows = new Dictionary<int, Flow>(); Dictionary<string, double> held = new Dictionary<string, double>(); readonly Dictionary<string, double> last = new Dictionary<string, double>(); // last: what each app was put back to
        static string HeldFile { get { return Path.Combine(Env.DataDir, "app volumes.json"); } }

        public Mixer()
        {
            try { if (!fake && File.Exists(HeldFile)) held = new JavaScriptSerializer().Deserialize<Dictionary<string, double>>(File.ReadAllText(HeldFile)) ?? held; } catch (Exception) { } // unreadable: nothing to put back
            if (fake) { apps = new[] { "Spotify", "Discord", "Game" }.Select(n => new MixApp { Name = n, Key = n.ToLowerInvariant(), Volume = 0.8 }).ToList(); }
            thread = new Thread(Loop); thread.IsBackground = true; thread.SetApartmentState(ApartmentState.MTA); thread.Start();
        }
        /// Takes a private copy, so the worker never sees a half-made change.
        public void Set(Dictionary<string, AppMix> c, string sendId) { cfg = c.ToDictionary(x => x.Key, x => x.Value.Copy()); send = sendId ?? ""; wake.Set(); }
        public void Refresh() { wake.Set(); }
        MixApp Find(string key) { return apps.FirstOrDefault(a => a.Key == key); }
        void Post(Action a) { todo.Enqueue(a); wake.Set(); }
        public void Volume(string key, double v) { v = Num.Clamp(v, 0, 1); MixApp a = Find(key); if (a == null) return; a.Volume = v; if (fake) return; Post(() => { if (held.ContainsKey(key)) { held[key] = v; Keep(); } else foreach (AppSession s in a.S) Try(() => s.Volume = (float)v); }); }
        public void Mute(string key, bool m) { MixApp a = Find(key); if (a == null) return; a.Mute = m; if (fake) return; Post(() => { if (!held.ContainsKey(key)) foreach (AppSession s in a.S) Try(() => s.Mute = m); }); }
        static bool Try(Action a) { try { a(); return true; } catch (Exception) { return false; } } // also a busy file: one failure must not stop the rest from being put back
        void Keep() { Directory.CreateDirectory(Env.DataDir); string t = HeldFile + ".new"; File.WriteAllText(t, new JavaScriptSerializer().Serialize(held)); if (File.Exists(HeldFile)) File.Replace(t, HeldFile, null); else File.Move(t, HeldFile); }

        void Loop()
        {
            DateTime next = DateTime.MinValue; while (!quit)
            {
                Dictionary<string, AppMix> c = cfg; bool busy = flows.Count > 0 || held.Count > 0 || c.Values.Any(x => x.Eq || x.Mic || x.Out != ""), kicked = wake.WaitOne(fake ? 200 : Watching || flows.Count > 0 ? 50 : busy ? 1000 : 3000); if (quit) break;
                try { Action a; while (todo.TryDequeue(out a)) a(); if (fake) { kicked = false; continue; } if (kicked || DateTime.UtcNow >= next) { Sync(); next = DateTime.UtcNow.AddSeconds(1); } Fast(); }
                catch (Exception ex) { foreach (MixApp a in apps) a.Error = ex.Message; next = DateTime.UtcNow.AddSeconds(2); } // devices come and go; look again shortly
            }
            Action last; while (todo.TryDequeue(out last)) Try(last); // a volume that was set right before closing
            foreach (Flow f in flows.Values) f.Me = 0; foreach (MixApp a in apps) Try(() => Release(a)); foreach (Flow f in flows.Values) f.T.Stop(); flows.Clear();
        }
        public void Dispose() { quit = true; wake.Set(); thread.Join(5000); Duck.Stop(); }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Entry { public int size, usage, pid; public IntPtr heap; public int module, threads, parent, pri, flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string exe; }
        [DllImport("kernel32")] static extern IntPtr CreateToolhelp32Snapshot(int f, int pid); [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr h, ref Entry e); [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr h, ref Entry e); [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
        static Dictionary<int, Entry> Processes() { Dictionary<int, Entry> r = new Dictionary<int, Entry>(); IntPtr h = CreateToolhelp32Snapshot(2, 0); if (h == new IntPtr(-1)) return r; Entry e = new Entry(); e.size = Marshal.SizeOf(typeof(Entry)); for (bool ok = Process32FirstW(h, ref e); ok; ok = Process32NextW(h, ref e)) r[e.pid] = e; CloseHandle(h); return r; }
        /// Names of everything that is running, without ".exe", in lower case.
        public static HashSet<string> Programs() { return new HashSet<string>(Processes().Values.Select(e => (e.exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? e.exe.Substring(0, e.exe.Length - 4) : e.exe).ToLowerInvariant())); }
        /// The first process of the same program. Capturing it covers all its helpers, once.
        static int Root(Dictionary<int, Entry> all, int pid) { Entry e, p; for (int i = 0; i < 20 && all.TryGetValue(pid, out e) && all.TryGetValue(e.parent, out p) && p.pid != pid && string.Equals(p.exe, e.exe, StringComparison.OrdinalIgnoreCase); i++) pid = p.pid; return pid; }
        List<string> outs = new List<string>();
        List<MixApp> Look()
        {
            Dictionary<string, MixApp> r = new Dictionary<string, MixApp>(); Dictionary<int, Entry> all = Processes(); int me = Process.GetCurrentProcess().Id; outs = Audio.OutputIds(); foreach (string id in outs) foreach (AppSession s in Audio.Sessions(new AudioDevice { Id = id }))
                {
                    Entry e; int pid = (int)s.Pid; if (pid == 0 || pid == me || !all.TryGetValue(pid, out e)) continue; string n = Path.GetFileNameWithoutExtension(e.exe), key = n.ToLowerInvariant(); if (Only != null && key != Only) continue;
                    MixApp a; if (!r.TryGetValue(key, out a)) r[key] = a = new MixApp { Key = key, Name = n.Length > 1 ? char.ToUpper(n[0]) + n.Substring(1) : n, Device = id }; else if (s.Active && !a.S.Any(x => x.Active)) a.Device = id; a.S.Add(s); a.Roots.Add(Root(all, pid));
                }
            return r.Values.OrderBy(a => a.Name).ToList();
        }
        void Sync()
        {
            Dictionary<string, AppMix> c = cfg; string to = send; List<MixApp> now = Look(); HashSet<int> alive = new HashSet<int>(); foreach (MixApp x in now)
            {
                MixApp a = x; AppMix m; c.TryGetValue(a.Key, out m); double real = a.S[0].Volume; bool mute = a.S[0].Mute; double old; bool was = held.TryGetValue(a.Key, out old); if (was && Math.Abs(real - Quiet) > Quiet / 2 && real > 0) { held[a.Key] = old = real; Keep(); } // moved in Windows' own mixer
                // Windows keeps a volume per device. Speakers that were unplugged while the app was turned down still have it that quiet when they return.
                if (!was) { double back; if (!last.TryGetValue(a.Key, out back)) back = 1; foreach (AppSession q in a.S) if (Math.Abs(q.Volume - Quiet) < 1e-5) { q.Volume = (float)back; if (q == a.S[0]) real = back; } }
                bool mic = m != null && m.Mic && to != "" && to != a.Device, eq = m != null && m.Eq; string other = m == null || m.Out == "" ? null : outs.FirstOrDefault(q => q.EndsWith(m.Out, StringComparison.OrdinalIgnoreCase)); bool move = other != null && other != a.Device, muted = was ? m != null && m.Mute : mute, quiet = eq || move || (mic && m.Mute), ok = eq || mic || move; a.Volume = was ? old : real; a.Mute = muted; string sig = eq + "|" + (mic ? to : "") + "|" + (move ? other : a.Device);
                if (ok) foreach (int pid in a.Roots)
                    {
                        alive.Add(pid); Flow f; if (!flows.TryGetValue(pid, out f)) flows[pid] = f = new Flow { Key = a.Key }; Flow g = f; f.S = a.S; if (f.Sig != sig || ((!f.T.Running || f.T.Error != "") && DateTime.UtcNow > f.Retry))
                        {
                            bool failed = f.T.Error != ""; f.T.Stop(); f.Sig = sig; f.Me = 0; f.Retry = DateTime.UtcNow.AddSeconds(failed ? 30 : 10); List<Tap.Out> o = new List<Tap.Out>(); if (eq || move) o.Add(new Tap.Out { Id = move ? other : a.Device, Eq = eq, Gain = () => g.Me }); if (mic) o.Add(new Tap.Out { Id = to, Eq = eq, Gain = () => g.Mic * Duck.Now }); f.T.Lift = g.Lift; f.T.Start(pid, o); for (int i = 0; i < 10 && f.T.Running && !f.T.Heard; i++) Thread.Sleep(20);
                        }
                        f.T.SetEq(eq ? Easy.Filters(m) : new List<Biquad>()); f.T.Boost = eq ? Easy.Boost(m) : 1; f.Mic = m.MicVol / 100; if (f.T.Error != "" || !f.T.Running) { a.Error = f.T.Error; ok = false; }
                    }
                if (quiet && ok) { if (!was) { held[a.Key] = real; Keep(); a.Volume = real; a.Mute = m.Mute; } foreach (AppSession s in a.S) { if (Math.Abs(s.Volume - Quiet) > 1e-5) s.Volume = (float)Quiet; if (s.Mute) s.Mute = false; } a.Held = true; }
                else if (was) { a.Mute = muted; Release(a); }
            }
            // An app that was closed while turned down: put its volume back, in case Windows remembers it for next time.
            foreach (MixApp a in apps.Where(x => x.Held && !now.Any(n => n.Key == x.Key))) { double v; if (held.TryGetValue(a.Key, out v)) foreach (AppSession s in a.S) Try(() => s.Volume = (float)v); }
            foreach (int pid in flows.Keys.Where(k => !alive.Contains(k)).ToList()) { flows[pid].T.Stop(); flows.Remove(pid); }
            apps = now; string sh = string.Join("|", now.Select(a => a.Key + a.Error)); if (sh != shape) { shape = sh; Action h = Changed; if (h != null) h(); }
        }
        /// Puts the app's own volume back.
        void Release(MixApp a) { double v; if (!held.TryGetValue(a.Key, out v)) return; last[a.Key] = v; foreach (AppSession s in a.S) { AppSession q = s; Try(() => { q.Volume = (float)v; q.Mute = a.Mute; }); } a.Held = false; held.Remove(a.Key); Keep(); }
        void Fast()
        {
            foreach (MixApp a in apps)
            {
                Try(() => a.Peak = a.S.Max(s => s.Peak) * (float)a.Volume);
                foreach (Flow f in flows.Values.Where(x => x.Key == a.Key)) { f.Me = a.Held && !a.Mute ? a.Volume : 0; }
            }
        }
    }
}
