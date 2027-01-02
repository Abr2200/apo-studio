using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace ApoStudio
{
    /// How loud the mic is before any effect. Equalizer APO loads native\level.c as the first effect, and that writes three numbers into a file both have in memory. Never any sound.
    public static class MicLight
    {
        const int Size = 64, Magic = 0x4C535041; static readonly object gate = new object(); static MemoryMappedFile file; static MemoryMappedViewAccessor view; static string at = "";
        static string Ring { get { return System.IO.Path.Combine(Line.Folder, "level.ring"); } }
        /// The row that listens, or null when it cannot be put in place. The mic works the same without it.
        public static string Row() { try { string p = Line.Level(); Map(); return "VSTPlugin: " + new VstSpec { Library = p }; } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; } catch (SystemException) { return null; } }
        static void Map()
        {
            lock (gate)
            {
                if (view != null && at == Ring) return; Close(); FileStream f = new FileStream(Ring, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete); try { if (f.Length < Size) f.SetLength(Size); Allow(); file = MemoryMappedFile.CreateFromFile(f, null, Size, MemoryMappedFileAccess.ReadWrite, null, HandleInheritability.None, false); } catch (Exception) { f.Dispose(); throw; }
                view = file.CreateViewAccessor(0, Size); at = Ring; view.Write(4, 1); view.Write(0, Magic);
            }
        }
        /// Windows' sound service runs as another user, which may only read here unless it is allowed to write this one file.
        static void Allow()
        {
            SecurityIdentifier sound = new SecurityIdentifier(WellKnownSidType.LocalServiceSid, null); FileSecurity s = File.GetAccessControl(Ring); if (s.GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Any(r => r.IdentityReference == sound && r.AccessControlType == AccessControlType.Allow && (r.FileSystemRights & FileSystemRights.WriteData) != 0)) return;
            s.AddAccessRule(new FileSystemAccessRule(sound, FileSystemRights.Read | FileSystemRights.Write, AccessControlType.Allow)); File.SetAccessControl(Ring, s);
        }
        static void Close() { if (view != null) { view.Dispose(); file.Dispose(); } view = null; file = null; at = ""; }
        /// Tests use a fresh folder.
        public static void Forget() { lock (gate) Close(); }
        [System.Runtime.InteropServices.DllImport("kernel32")] static extern long GetTickCount64();
        /// False when no app uses the mic right now. Top counts words cut off at the highest value, flat those cut off inside the mic, where Windows' volume cannot help.
        public static bool Read(out double peak, out int top, out int flat)
        {
            peak = 0; top = flat = -1; lock (gate) { if (view == null) return false; long t = GetTickCount64() - view.ReadInt64(8); peak = view.ReadSingle(16); top = view.ReadInt32(20); flat = view.ReadInt32(24); if (!(peak >= 0 && peak <= 16)) peak = 0; return t >= -50 && t < 600; }
        }
        /// Robots and tests write what the plugin would.
        public static void Pretend(float peak, int top, int flat) { lock (gate) { if (view == null) return; view.Write(16, peak); view.Write(20, view.ReadInt32(20) + top); view.Write(24, view.ReadInt32(24) + flat); view.Write(8, GetTickCount64()); } }
    }

    /// Plays a recording through the mic's own effect rows, so plain and changed can be compared. Plugins run in a second copy of the app: one that crashes only costs the preview. The recording goes there through a pipe and is never saved.
    public static class Hear
    {
        const int Rate = 48000, Block = 480;
        /// Left and right at 48 kHz. Knows exactly the kinds of rows MicCheck.Rows writes.
        public static float[][] Run(IEnumerable<string> rows, float[] left, float[] right)
        {
            int n = left.Length; Dictionary<string, float[]> ch = new Dictionary<string, float[]> { { "1", (float[])left.Clone() }, { "2", (float[])right.Clone() } }; List<string> on = new List<string> { "1", "2" }; bool skip = false; Func<string, float[]> of = k => { float[] x; if (!ch.TryGetValue(k, out x)) ch[k] = x = new float[n]; return x; };
            foreach (string raw in rows)
            {
                string r = raw.Trim(); int c = r.IndexOf(':'); if (r == "" || r[0] == '#' || c < 0) continue; string key = r.Substring(0, c).Trim().ToLowerInvariant(), v = r.Substring(c + 1).Trim();
                if (key == "if") { skip = v != "outputChannelCount >= 2"; continue; } if (key == "else") { skip = !skip; continue; } if (key == "endif") { skip = false; continue; } if (skip || key == "stage") continue;
                if (key == "channel") on = v.ToLowerInvariant() == "all" ? new List<string> { "1", "2" } : v.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                else if (key == "copy")
                {
                    Dictionary<string, float[]> made = new Dictionary<string, float[]>(); foreach (string one in v.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) { int e = one.IndexOf('='); float[] y = new float[n]; foreach (string part in one.Substring(e + 1).Split('+')) { int m = part.IndexOf('*'); float g = m < 0 ? 1 : float.Parse(part.Substring(0, m), Num.C); float[] x = of(m < 0 ? part : part.Substring(m + 1)); for (int i = 0; i < n; i++) y[i] += g * x[i]; } made[one.Substring(0, e)] = y; } foreach (KeyValuePair<string, float[]> x in made) ch[x.Key] = x.Value;
                }
                else if (key == "preamp") { float g = (float)Math.Pow(10, double.Parse(v.Split(' ')[0], Num.C) / 20); foreach (string k in on) { float[] x = of(k); for (int i = 0; i < n; i++) x[i] *= g; } }
                else if (key == "filter") { Biquad b = Biquad.From(FilterSpec.TryParse(v), Rate); foreach (string k in on) { float[] x = of(k); double s1 = 0, s2 = 0; for (int i = 0; i < n; i++) { double a = x[i], o = b.b0 * a + s1; s1 = b.b1 * a - b.a1 * o + s2; s2 = b.b2 * a - b.a2 * o; x[i] = (float)o; } } }
                else if (key == "vstplugin") { VstSpec p = VstSpec.Parse(v); float[] a = of(on[0]), b = of(on[on.Count > 1 ? 1 : 0]); using (VstEffect fx = new VstEffect(p.FullPath)) { if (p.Rest != "") fx.Load(p.Rest); fx.Play(a, b, Block); } }
                else throw new InvalidDataException("Unknown row: " + r);
            }
            return new[] { ch["1"], ch["2"] };
        }
        /// The same for a recording. It runs through twice and the second time counts, because the noise canceler needs a few seconds to settle.
        public static byte[] Run(IEnumerable<string> rows, byte[] stereo)
        {
            int n = stereo.Length / 4; float[] l = new float[n * 2], r = new float[n * 2]; for (int i = 0; i < n * 2; i++) { int at = i % n * 4; l[i] = BitConverter.ToInt16(stereo, at) / 32768f; r[i] = BitConverter.ToInt16(stereo, at + 2) / 32768f; }
            float[][] o = Run(rows, l, r); byte[] b = new byte[n * 4]; for (int i = 0; i < n; i++) { short x = Wav.Short(o[0][n + i]), y = Wav.Short(o[1][n + i]); b[i * 4] = (byte)x; b[i * 4 + 1] = (byte)(x >> 8); b[i * 4 + 2] = (byte)y; b[i * 4 + 3] = (byte)(y >> 8); } return b;
        }
        const int Start = 0x52414548, Most = 48000 * 4 * 30;
        static byte[] Take(BinaryReader i) { int n = i.ReadInt32(); if (n < 0 || n > Most) throw new InvalidDataException(); byte[] b = i.ReadBytes(n); if (b.Length != n) throw new EndOfStreamException(); return b; }
        /// Started as: --hear. Rows and recording come in, the changed recording goes out.
        public static int Helper()
        {
            Env.Detect(); try { BinaryReader i = new BinaryReader(Console.OpenStandardInput()); int got = 0; for (int k = 0; got != Start; k++) { if (k > 16) return 1; got = (int)((uint)got >> 8) | i.ReadByte() << 24; } string[] rows = Encoding.UTF8.GetString(Take(i)).Split('\n'); byte[] d = Take(i), r = Run(rows, d); using (BinaryWriter o = new BinaryWriter(Console.OpenStandardOutput())) { o.Write(r.Length); o.Write(r); } return 0; } catch (Exception) { return 1; }
        }
        public static byte[] Ask(string exe, IEnumerable<string> rows, byte[] stereo)
        {
            const string no = "A plugin did not work with this recording."; using (Process p = Process.Start(new ProcessStartInfo(exe, "--hear") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true })) using (Timer late = new Timer(x => { try { p.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }, null, 25000, Timeout.Infinite))
            {
                try { byte[] t = Encoding.UTF8.GetBytes(string.Join("\n", rows)); BinaryWriter w = new BinaryWriter(p.StandardInput.BaseStream); w.Write(Start); w.Write(t.Length); w.Write(t); w.Write(stereo.Length); w.Write(stereo); w.Flush(); BinaryReader r = new BinaryReader(p.StandardOutput.BaseStream); int n = r.ReadInt32(); byte[] b = n == stereo.Length ? r.ReadBytes(n) : new byte[0]; if (b.Length != stereo.Length) throw new IOException(no); return b; } catch (EndOfStreamException) { throw new IOException(no); } catch (IOException) { throw new IOException(no); }
            }
        }
        public static byte[] Change(IEnumerable<string> rows, byte[] stereo) { return Env.TestConfig ? Run(rows, stereo) : Ask(System.Reflection.Assembly.GetExecutingAssembly().Location, rows, stereo); }
    }

    /// The mic faders under a name of your own.
    public class MicVoice
    {
        public const int Most = 12; public string Id = "", Name = ""; public double Bass, Close, Clear, Gain, Cut;
        public static MicVoice Of(AudioTools a, string name) { return new MicVoice { Id = Guid.NewGuid().ToString("N").Substring(0, 8), Name = name, Bass = a.MicBass, Close = a.MicClose, Clear = a.MicClear, Gain = a.MicGain, Cut = a.MicCut }; }
        public void Use(AudioTools a) { a.MicBass = Bass; a.MicClose = Close; a.MicClear = Clear; a.MicGain = Gain; a.MicCut = Cut; }
        public bool Is(AudioTools a) { return a.MicBass == Bass && a.MicClose == Close && a.MicClear == Clear && a.MicGain == Gain && a.MicCut == Cut; }
        public string Key { get { return "mine:" + Id; } }
        /// Same name: the old one is replaced and keeps its key. Null when there are too many.
        public static MicVoice Save(Settings s, string name)
        {
            MicVoice v = Of(s.Audio, name), old = s.Voices.FirstOrDefault(x => x.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)); if (old != null) { v.Id = old.Id; s.Voices[s.Voices.IndexOf(old)] = v; return v; } if (s.Voices.Count >= Most) return null; s.Voices.Add(v); return v;
        }
        public static List<MicVoice> Repair(List<MicVoice> l)
        {
            List<MicVoice> r = l.Where(x => x != null && Regex.IsMatch(x.Id ?? "", "^[0-9a-f]{8}$") && !string.IsNullOrWhiteSpace(x.Name)).GroupBy(x => x.Id).Select(x => x.First()).Take(Most).ToList(); Func<double, double, double, double> n = (v, a, b) => double.IsNaN(v) ? 0 : Num.Clamp(v, a, b);
            foreach (MicVoice v in r) { v.Name = v.Name.Trim(); if (v.Name.Length > 40) v.Name = v.Name.Substring(0, 40); v.Bass = n(v.Bass, 0, 15); v.Close = n(v.Close, 0, 100); v.Clear = n(v.Clear, -10, 10); v.Gain = n(v.Gain, -20, 20); v.Cut = n(v.Cut, 0, 200); } return r;
        }
    }

    public partial class AudioPage
    {
        // ---------- the light ----------
        int topWas = -1, flatWas; DateTime loudAt; bool loudTop, loudFlat;
        /// Less Windows volume, and half of it back behind the limiter, like the Yeti button.
        void MicDown()
        {
            double lo, hi, now; AudioDevice d = Yeti.Pretend ?? Line.Mic(w); const string knob = "Windows cannot turn this mic down any further. Turn its own gain knob down, or move a little away from it."; if (!MicLevel.Read(d, out lo, out hi, out now) || now <= lo + 0.5) { w.Say(knob, true); return; }
            double to = Math.Max(lo, Math.Min(now - 6, MicLevel.Safe(lo, hi))); AudioTools a = w.S.Audio; MicLevel.Set(d, to); a.MicGain = Math.Min(20, Math.Round(a.MicGain + (now - to) / 2)); loudTop = loudFlat = false; loudAt = DateTime.MinValue; topWas = -1; Commit(); w.SaveSettings(); Redraw(); w.Say("The mic volume in Windows went from " + Num.F(now, 0) + " to " + Num.F(to, 0) + " dB. Talk loud once more to check.");
        }
        FrameworkElement LightRow()
        {
            Ellipse dot = new Ellipse { Width = 14, Height = 14, VerticalAlignment = VerticalAlignment.Center }; TextBlock t = Ui.Wrap(""); t.MaxWidth = 560; t.Named("Too loud light"); System.Windows.Automation.AutomationProperties.SetLiveSetting(t, System.Windows.Automation.AutomationLiveSetting.Polite); Meter m = new Meter { Width = 150, VerticalAlignment = VerticalAlignment.Center }; Button fix = Ui.Btn("Turn my mic down", () => Try(MicDown), "Primary"); string was = null;
            Action look = () =>
            {
                double peak; int top, flat; bool live = MicLight.Read(out peak, out top, out flat); if (topWas < 0) { topWas = top; flatWas = flat; } if (top >= 0 && (top != topWas || flat != flatWas)) { if (top != topWas) loudTop = true; else loudFlat = true; loudAt = DateTime.UtcNow; topWas = top; flatWas = flat; } double ago = (DateTime.UtcNow - loudAt).TotalSeconds; if (ago > 60) loudTop = loudFlat = false; bool red = ago < 4, before = loudTop || loudFlat; m.Push(live ? peak : 0);
                string s = !w.S.Audio.Fixed() ? "Press Podcast or move a fader. Then a light here shows when you are too loud." : red && !loudTop ? "Too loud inside the mic itself. Turn its own gain knob down, or move a little away." : red ? "Too loud! Your voice is being cut off." : before ? (loudTop ? "You were too loud a moment ago." : "You were too loud for the mic itself. Turn its own gain knob down a little.") : live ? "Good, loud words fit." : "This light works while an app uses your mic, for example Discord or the Mic test below.";
                string color = red ? "Warn" : before ? "Muted" : live && w.S.Audio.Fixed() ? "Good" : "Line", key = s + color; if (key == was) return; was = key; t.Text = s; t.Res(TextBlock.ForegroundProperty, red || before ? "Warn" : "Muted"); dot.Res(Shape.FillProperty, color); fix.Visibility = loudTop ? Visibility.Visible : Visibility.Collapsed;
            }; look(); ticks.Add(look); return Ui.W(dot.Margin(0, 0, 9, 6), m.Margin(0, 0, 11, 6), t.Margin(0, 0, 11, 6), fix.Margin(0, 0, 0, 6));
        }

        // ---------- before and after ----------
        Pcm plain; byte[] changed; string changedFor = ""; bool making, hearing, hearAfter = true; volatile bool hearStop; volatile Pcm playing; string hearSaid = "";
        static string RowsKey(AudioTools a) { return string.Join("\n", MicCheck.Rows(a)); }
        void HearEnd() { hearStop = true; hearing = false; playing = null; }
        void HearPick() { Pcm p = playing; if (p != null) p.Data = hearAfter && changed != null ? changed : plain.Data; } // same length, so it goes on at the same word
        void HearPlay(bool after)
        {
            hearAfter = after; if (plain == null) return; if (hearing) { HearPick(); return; } mic.Stop(); AudioDevice o = w.Devices.FirstOrDefault(d => d.Id == hearId) ?? w.Devices.FirstOrDefault(d => !d.Input && d.Default) ?? w.Devices.FirstOrDefault(d => !d.Input); if (o == null) { hearSaid = "Connect headphones or speakers to hear yourself."; return; }
            Pcm p = playing = new Pcm { Rate = plain.Rate, Ch = plain.Ch }; HearPick(); bool quiet = Env.TestConfig; hearStop = false; hearing = true; hearSaid = ""; Thread t = new Thread(() => { string bad = ""; try { if (quiet) while (!hearStop && playing == p) Thread.Sleep(20); else MicTest.Out(o.Id, p, () => micVol / 100, () => hearStop || playing != p, true); } catch (Exception ex) { bad = ex.Message; } Dispatcher.BeginInvoke((Action)(() => { if (playing != p) return; HearEnd(); hearSaid = bad; })); }); t.IsBackground = true; t.Start();
        }
        /// Makes the changed version again when a fader moved. The newest settings always win.
        async void HearMake()
        {
            if (plain == null || making) return; making = true; try { while (plain != null) { string key = RowsKey(w.S.Audio); if (key == changedFor) break; Pcm p = plain; byte[] b = await Task.Run(() => Hear.Change(key.Split('\n'), p.Data)); if (p != plain) continue; changed = b; changedFor = key; if (checkT == null) hearSaid = ""; HearPick(); } } catch (Exception ex) { hearSaid = ex.Message; changedFor = RowsKey(w.S.Audio); changed = null; } finally { making = false; }
        }
        /// Records without any effect. Friends hear the plain voice for that moment too.
        async void HearRecord(AudioDevice d)
        {
            if (checkT != null || d == null) return; HearEnd(); mic.Stop(); plain = null; changed = null; changedFor = ""; hearSaid = "Get ready…"; Vox.Set(w, ""); MicCheck.Busy = true; Recorder rec = checkRec = new Recorder(); DispatcherTimer t = checkT = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) }; try { ToolsFile.WriteMic(w.S.Audio); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            await Task.Delay(Env.TestConfig ? 50 : 900); if (checkT != t) return; rec.Start(d.Id); DateTime end = DateTime.UtcNow.AddSeconds(MicTest.RecordSeconds + 5); t.Tick += delegate
            {
                double sec = rec.Seconds; string err = rec.Error; if (err == "" && sec < MicTest.RecordSeconds && DateTime.UtcNow > end) err = "No sound is coming from this microphone. Check that it is not muted."; hearSaid = "Say something… " + Num.F(Math.Max(0, MicTest.RecordSeconds - sec), 0); if (sec < MicTest.RecordSeconds && err == "") return; t.Stop(); Pcm p = rec.Stop(); EndCheck(); hearSaid = err; if (err != "" || p == null) return; plain = p; HearPlay(true); HearMake(); Redraw();
            }; t.Start();
        }
        FrameworkElement HearRow()
        {
            AudioDevice d = Yeti.Pretend ?? Line.Mic(w) ?? w.Devices.FirstOrDefault(x => x.Input && x.Default) ?? w.Devices.FirstOrDefault(x => x.Input); Button rec = null, a = null, b = null, stop = null; TextBlock st = Ui.Wrap(""); rec = Ui.Btn("Record 5 seconds", () => HearRecord(d)).Named("Record for before and after"); rec.ToolTip = "Friends hear your plain voice while it records"; a = Ui.Btn("Before", () => HearPlay(false)).Named("Hear my plain voice"); b = Ui.Btn("After", () => HearPlay(true)).Named("Hear my changed voice"); stop = Ui.Btn("Stop", HearEnd).Named("Stop before and after"); foreach (Button x in new[] { rec, a, b, stop }) { x.Height = 32; x.MinWidth = 76; } string was = null;
            Action show = () =>
            {
                bool busy = checkT != null, have = plain != null && !busy; string s = hearSaid != "" ? hearSaid : making ? "Working it out…" : hearing ? "Playing in a loop. Move a fader and hear the change." : have ? "Press Before or After to hear it again." : "Record once, then switch between your plain voice and this one. The recording is never saved.", key = s + busy + have + hearing + hearAfter + (changed != null); if (key == was) return; was = key; st.Text = s; rec.IsEnabled = !busy && d != null; rec.Content = have ? "Record again" : "Record 5 seconds"; a.IsEnabled = have; b.IsEnabled = have && changed != null; stop.Visibility = hearing ? Visibility.Visible : Visibility.Collapsed;
                a.Style = (Style)Application.Current.FindResource(hearing && !hearAfter ? (object)"Primary" : typeof(Button)); b.Style = (Style)Application.Current.FindResource(hearing && hearAfter ? (object)"Primary" : typeof(Button));
            }; show(); ticks.Add(show); return Ui.V(Ui.Text("Before and after", "Text", 13, true).Margin(0, 10, 0, 7), Ui.W(rec.Margin(0, 0, 8, 6), a.Margin(0, 0, 8, 6), b.Margin(0, 0, 8, 6), stop.Margin(0, 0, 8, 6)), st);
        }

        // ---------- my voices ----------
        FrameworkElement VoicesRow()
        {
            WrapPanel p = new WrapPanel(); Settings s = w.S; foreach (MicVoice x in s.Voices.ToList())
            {
                MicVoice v = x; string id = v.Key; bool has = s.Hot.ContainsKey(id), bad = w.Hot.Failed.Contains(id); Button k = null, b = Ui.Btn(v.Name, () => w.Hot.UseMine(v.Id), v.Is(s.Audio) ? "Primary" : null).Named("My voice " + v.Name), del = Ui.Icon("\uE711", "Remove my voice " + v.Name, () => { s.Voices.Remove(v); w.Hot.Set(id, null); Redraw(); }, 10); b.MinWidth = 76; b.Height = 34;
                k = Ui.Btn(!has ? "Key" : bad ? "Key in use" : w.Hot.Label(id), () => { if (s.Hot.ContainsKey(id)) { w.Hot.Set(id, null); Redraw(); } else w.Hot.Pick(k, id, Redraw); }).Named("Key for my voice " + v.Name); k.ToolTip = has ? "Click to remove this key" : "Set a key for this voice"; k.Keys(w, id, Redraw); k.Height = 34; p.Children.Add(Ui.H(b, k.Margin(4, 0, 0, 0), del.Margin(2, 0, 0, 0)).Margin(0, 0, 14, 8));
            }
            Button add = Ui.Btn("Save this voice", () => w.Ask("Name this voice", "", "Save", n => { MicVoice v = MicVoice.Save(s, n); if (v == null) { w.Say("You have " + MicVoice.Most + " voices. Remove one first.", true); return; } w.SaveSettings(); Redraw(); w.Say("Saved as “" + v.Name + "”."); })); add.ToolTip = "Keeps the faders as they are now under a name"; Action can = () => add.IsEnabled = s.Audio.MicBass != 0 || s.Audio.MicClose != 0 || s.Audio.MicClear != 0 || s.Audio.MicGain != 0; can(); ticks.Add(can); add.Height = 34; p.Children.Add(add.Margin(0, 0, 0, 8));
            return Ui.V(Ui.Text("My voices", "Text", 13, true).Margin(0, 12, 0, 7), p);
        }
    }
}
