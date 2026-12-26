using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace ApoStudio
{
    public static class Env
    {
        public static string InstallDir = "", ConfigDir = "", DataDir;
        public static bool Installed { get { return InstallDir != "" && File.Exists(Path.Combine(InstallDir, "EqualizerAPO.dll")); } }
        public static bool TestConfig;   // --config was given: do not measure the live config
        public static string PluginDir { get { return PluginDirOverride ?? Path.Combine(InstallDir, "VSTPlugins"); } }
        public static string PluginDirOverride;
        public static string MainConfig { get { return Path.Combine(ConfigDir, "config.txt"); } }
        public static void Detect()
        {
            DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "APO Studio");
            using (RegistryKey hk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (RegistryKey k = hk.OpenSubKey(@"SOFTWARE\EqualizerAPO"))
                if (k != null) { InstallDir = (k.GetValue("InstallPath") as string) ?? ""; ConfigDir = (k.GetValue("ConfigPath") as string) ?? Path.Combine(InstallDir, "config"); }
        }
    }

    public class ThemeData
    {
        public string Name = "Classic dark", Bg = "#202020", Panel = "#2A2A2A", RowTop = "#454545", RowBottom = "#323232", Text = "#F2F2F2", Muted = "#A0A0A0", Accent = "#4CC2FF",
            Border = "#5A5A5A", Button = "#484848", Input = "#1C1C1C", CurveHigh = "#FF2020", CurveLow = "#3E9BFF", CurveLine = "#FFFFFF", GridLine = "#555555", Font = "Segoe UI";
        public double Corner = 4, Opacity = 1, Scale = 1;
        public string Image = "", Fit = "Fill"; public double ImageOpacity = 0.6, Blur = 0, GifSpeed = 1; public bool PauseUnfocused = true; public string Live = "None", Glass = "Off"; public double Tint = 40; public static readonly string[] Glasses = { "Off", "Clear", "Frosted" }; // Glass: the desktop shows through the window; Tint is how much color lies over it
        public double LiveStrength = 70; public bool LiveSound = true;
        public ThemeData Clone() { return (ThemeData)MemberwiseClone(); }

        static ThemeData T(string n, string bg, string panel, string r1, string r2, string text, string muted, string acc, string border, string btn, string input, string hi, string lo, string line, string grid)
        {
            ThemeData t = new ThemeData(); t.Name = n; t.Bg = bg; t.Panel = panel; t.RowTop = r1; t.RowBottom = r2; t.Text = text; t.Muted = muted; t.Accent = acc; t.Border = border; t.Button = btn; t.Input = input;
            t.CurveHigh = hi; t.CurveLow = lo; t.CurveLine = line; t.GridLine = grid; return t;
        }
        public static readonly ThemeData[] Presets = { new ThemeData(),
            T("Classic light","#F0F0F0","#FAFAFA","#FFFFFF","#E6E6E6","#1A1A1A","#626262","#0067C0","#BDBDBD","#FDFDFD","#FFFFFF","#E03030","#3A86E0","#202020","#CFCFCF"),
            T("OLED black","#000000","#0A0A0A","#161616","#0E0E0E","#F5F5F5","#8E8E8E","#FFFFFF","#2C2C2C","#1C1C1C","#050505","#FF3B3B","#6A6A6A","#FFFFFF","#262626"),
            T("Midnight","#0D1424","#131C30","#1F2C4A","#17213A","#E6EDFF","#8FA0C4","#6EA8FF","#2F4068","#243357","#0B1120","#FF5C7A","#4C86F0","#DCE8FF","#26345A"),
            T("Crimson","#170A0D","#211014","#3A1A21","#2A1218","#FFE9EC","#C3949C","#FF4D67","#5C2A34","#4A212A","#120709","#FF2E4C","#B04A8A","#FFE1E6","#43202A"),
            T("Forest","#0E1712","#14201A","#22362B","#1A2A21","#E8F5EC","#93B3A0","#5BD68A","#345241","#294436","#0B120E","#FF7A4D","#3FAF74","#E3F7EA","#284034"),
            T("Grape","#150F22","#1D1530","#33254F","#271C3D","#F1EAFF","#A998CC","#B78CFF","#4A3870","#3D2D5E","#100B1A","#FF5FA2","#7C5CE0","#F0E6FF","#3A2C5A"),
            T("Sunset","#1D1410","#291B15","#472D21","#352118","#FFF0E4","#CBA48E","#FF9248","#66402D","#573725","#160F0B","#FF5A36","#D9A23C","#FFEBDA","#4A3022"),
            See("Clear glass","Clear",38,0.42,T("","#0E141C","#10161F","#2A3645","#1A2430","#FFFFFF","#D3DCE6","#7FD4FF","#C8DCEE","#3C4D60","#0A0F15","#FF5A6E","#58AEFF","#FFFFFF","#8FA3B5")),
            See("Frosted glass","Frosted",45,0.45,T("","#141A24","#161D28","#303C4E","#1F2937","#FFFFFF","#C9D3DF","#8AB8FF","#B9CBE0","#42526A","#0C1119","#FF6078","#6BA6FF","#FFFFFF","#7F92A8")),
            See("Ice glass","Frosted",55,0.6,T("","#EAF2FA","#F7FBFF","#FFFFFF","#E4EEF8","#0E1A26","#3F5164","#0A63B0","#8CA6BE","#FFFFFF","#FFFFFF","#D42A3A","#2E7FD6","#14212E","#A9BED2")),
            See("Smoke glass","Clear",62,0.55,T("","#000000","#0B0B0B","#1E1E1E","#121212","#FFFFFF","#C4C4C4","#FFFFFF","#8A8A8A","#343434","#050505","#FF4B4B","#9A9A9A","#FFFFFF","#6A6A6A")),
            T("Ocean","#071A20","#0B242C","#14404C","#0E303A","#E3FAFF","#8DBAC4","#35D0E0","#24606E","#1A4C59","#05141A","#FF7D5C","#2BA5C8","#DDF8FF","#1C4A56"),
            T("Neon","#0B0714","#130C21","#23153D","#190F2D","#F6EEFF","#A897C9","#FF3DCB","#3E2670","#2C1A50","#070410","#FF3DCB","#27E1FF","#FFFFFF","#33205C"),
            T("Arctic","#262D3A","#2E3644","#3F4A5C","#353F4F","#ECF1F8","#A9B6C8","#8CC8DA","#55637A","#46536A","#212733","#D8707C","#7FA6CE","#ECF1F8","#4A576C"),
            T("Mocha","#1C1613","#261E1A","#403129","#30251F","#F7EDE4","#BCA595","#D9A877","#5A463A","#4A392F","#15100D","#E8705A","#B98D5E","#F7EDE4","#443429"),
            T("Gold","#12100A","#1B180F","#332C19","#252012","#FFF8E3","#BDB08A","#F2C14E","#574A26","#433920","#0D0B06","#FF6B3D","#C9A03C","#FFF8E3","#3C341D"),
            T("Matrix","#030A05","#071209","#0F2716","#0A1B0F","#CFFFDB","#74B587","#2BFF6A","#1C5230","#143A22","#020603","#B6FF3D","#1FB856","#CFFFDB","#164026"),
            T("Rose","#FFF3F5","#FFFAFB","#FFFFFF","#FBE3E8","#33141C","#80515E","#C22255","#E2B5C0","#FFFFFF","#FFFFFF","#D8264A","#A4568C","#33141C","#EBC8D0"),
            T("Lavender","#F4F1FC","#FBFAFF","#FFFFFF","#E8E2F8","#211A38","#655C85","#6A3FD0","#C5BBE2","#FFFFFF","#FFFFFF","#D43B72","#6F6BD8","#211A38","#D5CDEC") };
        static ThemeData See(string name, string glass, double tint, double panel, ThemeData t) { t.Name = name; t.Glass = glass; t.Tint = tint; t.Opacity = panel; t.Corner = 10; return t; }
    }

    public class AudioTools
    {
        public bool On, Mono, Swap, AutoHeadroom = true;
        public string Device = "";  // guid, "" = every device
        public List<double> Eq = new List<double>(); public string EqName = "Flat", Voice = "None", Reverb = "Off";
        public double ReverbAmount = 30, EchoTime = 300, EchoAmount = 35, EchoRepeat = 35, GateDb = -45, Push = 0, Chorus, PackPower = 100, PackOff = 0, MicGain, MicCut, MicClear, MicGateDb = -50, EqPower = 100, SubBass, Punch, Warmth, Air, Harsh, Metal, NoiseAt = 100, MicNoiseAt = 100; public bool MicNoise, MicGate; // PackOff: seconds until packing turns itself off, 0 = never
        /// The mic check chose something for the mic.
        public bool Fixed() { return MicGain != 0 || MicCut > 0 || MicClear != 0 || MicNoise || MicGate; }
        /// What belongs to the mic and stays when a game, a pack or Reset changes the other sound settings.
        public AudioTools KeepMic(AudioTools o) { Packing = o.Packing; PackKeys = o.PackKeys; MicGain = o.MicGain; MicCut = o.MicCut; MicClear = o.MicClear; MicGateDb = o.MicGateDb; MicNoise = o.MicNoise; MicNoiseAt = o.MicNoiseAt; MicGate = o.MicGate; return this; }
        public AudioTools Copy() { AudioTools c = (AudioTools)MemberwiseClone(); c.Eq = new List<double>(Eq); return c; }
        public bool Echo, Karaoke, Crossfeed, Noise, Gate, Limiter, AfterRows, Packing, PackKeys; // PackKeys: a packing hotkey is set, so the mic file stays linked
        public double Preamp, Bass, Mid, Treble, Clarity, LowCut, HighCut, Balance, Width = 100, DelayL, DelayR;
    }

    public class Settings
    {
        public bool VoxOn, VoxHold = true, BoardQueue, SongShuffle, SongPop; public List<string> Songs = new List<string>(); public double SongVol = 150, SongAt; public int Strong; public Dictionary<string, List<string>> Order = new Dictionary<string, List<string>>(); // Order: page, then the names of its cards // voice changer, sound queue and my songs
        public bool Simple = true, InstallAsked, MusicOnly, PhoneKeep; public List<string> PhoneKeys = new List<string>(); public List<string> Unfolded = new List<string>(); // simple view, and the cards opened in it
        public ThemeData Theme = new ThemeData(); public AudioTools Audio = new AudioTools();
        public bool Instant = true, VstLive = true, Measure = true, ShowAnalysis = true, StartFromCurrent, Maximized, Tray, TrayMin, TrayTold, Osd = true, AutoUpdate = true; public Dictionary<string, string> Hot = new Dictionary<string, string>();
        public List<string> Open = new List<string>(); public string Active = "", Device = "", Channel = "L", Layout = "Stereo";
        public List<Clip> Clips = new List<Clip>(); public string BoardMic = "", BoardSend = "", BoardHear = ""; public bool BoardHearOn = true, BoardEven = true; public double BoardVol = 100, BoardHearVol = 40;
        public List<string> Folders = new List<string>(); public string Folder = "", SayText = "", SayVoice = "", DuckMic = "", Seen = "", ClipDir = ""; public bool ClipOn, DuckOn; public double SayRate, ClipSec = 30, DuckDepth = 70, DuckAt = -40, GateAmt = 3, MiniX = -100000, MiniY; public List<Profile> Games = new List<Profile>(); public Profile Before; public string InGame = "";
        public double W = 1100, H = 820, AnalysisH = 280, FpsSize = 18; public string FpsCorner = "Top left"; public Dictionary<string, AppMix> Apps = new Dictionary<string, AppMix>();
        static string FilePath { get { return Path.Combine(Env.DataDir, "settings.json"); } }
        public static Settings Load()
        {
            for (int i = 0; ; i++) try { if (!File.Exists(FilePath)) return new Settings(); return Repair(new JavaScriptSerializer { MaxJsonLength = 50000000 }.Deserialize<Settings>(File.ReadAllText(FilePath))); }
                catch (Exception ex) // a damaged file must never stop the app from starting; the serializer throws many kinds
                {
                    if (ex is IOException && i < 5) { System.Threading.Thread.Sleep(50); continue; } // busy, not damaged
                    try { File.Copy(FilePath, FilePath + ".bad", true); } catch (IOException) { } catch (UnauthorizedAccessException) { } return new Settings();
                }
        }
        /// Replaces empty or impossible values with the normal ones.
        static T Fill<T>(T o) where T : class, new()
        {
            T d = new T(); if (o == null) return d; foreach (FieldInfo f in typeof(T).GetFields(BindingFlags.Public | BindingFlags.Instance)) { object v = f.GetValue(o); if (v == null || (v is double && (double.IsNaN((double)v) || Math.Abs((double)v) > 1e6))) f.SetValue(o, f.GetValue(d)); } return o;
        }
        static double In(double v, double a, double b) { return Num.Clamp(v, a, b); }
        public static ThemeData Repair(ThemeData t) { t = Fill(t); t.Corner = In(t.Corner, 0, 16); t.Blur = In(t.Blur, 0, 40); t.Opacity = In(t.Opacity, 0.15, 1); t.Scale = In(t.Scale, 0.8, 1.6); t.LiveStrength = In(t.LiveStrength, 5, 100); t.Tint = In(t.Tint, 0, 100); if (!ThemeData.Glasses.Contains(t.Glass)) t.Glass = "Off"; return t; }
        static Dictionary<string, AppMix> Repair(Dictionary<string, AppMix> d)
        {
            // Mic is cleared: never start sending an app to friends by itself.
            d = d.Where(x => x.Value != null).ToDictionary(x => x.Key, x => Fill(x.Value)); foreach (AppMix m in d.Values) { m.Mic = false; m.Bass = In(m.Bass, -30, 30); m.Mid = In(m.Mid, -30, 30); m.Clear = In(m.Clear, -30, 30); m.Treble = In(m.Treble, -30, 30); m.Vol = In(m.Vol, -30, 40); m.MicVol = In(m.MicVol, 0, 300); } return d;
        }
        static Dictionary<string, string> Repair(Dictionary<string, string> d) { return d.Where(x => Combo.Parse(x.Value) != null).ToDictionary(x => x.Key, x => x.Value); }
        static Profile Repair(Profile p) { p = Fill(p); p.Exe = p.Exe.ToLowerInvariant(); p.Audio = Repair(p.Audio); p.Audio.Packing = false; p.Apps = Repair(p.Apps); p.Hot = Repair(p.Hot); p.Vol = p.Vol.ToDictionary(x => x.Key, x => double.IsNaN(x.Value) ? 1 : In(x.Value, 0, 1)); return p; }
        public static AudioTools Repair(AudioTools a)
        {
            a = Fill(a); a.Eq = a.Eq.Select(x => double.IsNaN(x) ? 0 : In(x, -60, 60)).ToList(); a.Preamp = In(a.Preamp, -30, 40); a.EqPower = In(a.EqPower, 0, 500); a.SubBass = In(a.SubBass, -30, 30); a.Punch = In(a.Punch, -30, 30); a.Warmth = In(a.Warmth, -30, 30); a.Air = In(a.Air, -30, 30); a.Harsh = In(a.Harsh, 0, 30); a.Metal = In(a.Metal, 0, 100); a.Bass = In(a.Bass, -30, 30); a.Mid = In(a.Mid, -30, 30); a.Clarity = In(a.Clarity, -30, 30); a.Treble = In(a.Treble, -30, 30); a.LowCut = In(a.LowCut, 0, 300); a.HighCut = In(a.HighCut, 0, 20000); a.Balance = In(a.Balance, -100, 100); a.Width = In(a.Width, 0, 200); a.DelayL = In(a.DelayL, 0, 100); a.DelayR = In(a.DelayR, 0, 100); a.ReverbAmount = In(a.ReverbAmount, 0, 100); a.EchoTime = In(a.EchoTime, 40, 1000); a.EchoAmount = In(a.EchoAmount, 0, 100); a.EchoRepeat = In(a.EchoRepeat, 0, 85); a.GateDb = In(a.GateDb, -80, -10); a.NoiseAt = In(a.NoiseAt, 0, 100); a.MicNoiseAt = In(a.MicNoiseAt, 0, 100); a.Push = In(a.Push, 0, 24); a.Chorus = In(a.Chorus, 0, 100); a.PackPower = In(a.PackPower, 0, 100); a.PackOff = In(a.PackOff, 0, 3600); a.MicGain = In(a.MicGain, -20, 20); a.MicCut = In(a.MicCut, 0, 200); a.MicClear = In(a.MicClear, -10, 10); a.MicGateDb = In(a.MicGateDb, -80, -10); return a;
        }
        /// Once, when 1.6.0 first starts: presets and volumes nobody changed get their stronger values.
        static void Louder(Settings s)
        {
            if (s.Strong >= 1) return; s.Strong = 1; if (s.BoardVol == 70) s.BoardVol = 100; if (s.SongVol == 70) s.SongVol = 150;
            foreach (AudioTools a in s.Games.Select(x => x.Audio).Concat(new[] { s.Audio, s.Before == null ? null : s.Before.Audio }).Where(x => x != null)) { double[] v = Easy.Newer(a.Bass, a.Mid, a.Clarity, a.Treble, a.Preamp); a.Bass = v[0]; a.Mid = v[1]; a.Clarity = v[2]; a.Treble = v[3]; a.Preamp = v[4]; if (a.PackPower == 70) a.PackPower = 100; }
            foreach (AppMix m in s.Games.SelectMany(x => x.Apps.Values).Concat(s.Apps.Values).Concat(s.Before == null ? new AppMix[0] : s.Before.Apps.Values.ToArray()).Where(x => x != null)) { if (m.MicVol == 70) m.MicVol = 150; if (m.Preset != "Custom" && m.Preset != "Normal") MixPage.Preset(m, m.Preset); }
        }
        public static Settings Repair(Settings s)
        {
            s = Fill(s); s.Theme = Repair(s.Theme); s.Audio = Repair(s.Audio); s.Games = s.Games.Where(x => x != null).Select(Repair).Where(x => x.Exe != "").GroupBy(x => x.Exe).Select(x => x.First()).ToList(); if (s.Before != null) s.Before = Repair(s.Before); s.W = In(s.W, 760, 20000); s.H = In(s.H, 520, 20000); s.AnalysisH = In(s.AnalysisH, 150, 4000); Louder(s); s.Order = s.Order.Where(x => x.Value != null).Take(40).ToDictionary(x => x.Key, x => x.Value.Where(q => !string.IsNullOrEmpty(q)).Distinct().Take(200).ToList()); s.BoardVol = In(s.BoardVol, 0, 300); s.BoardHearVol = In(s.BoardHearVol, 0, 200);
            s.PhoneKeys = s.PhoneKeys.Where(x => x != null && x.Length == 64).Distinct().Take(20).ToList(); s.Unfolded = s.Unfolded.Where(x => x != null).Distinct().Take(100).ToList(); s.Open = s.Open.Where(x => x != null).ToList(); s.Clips = s.Clips.Where(x => x != null).Select(x => Fill(x)).Where(x => x.Id != "" && x.File != "" && x.File.IndexOfAny(Path.GetInvalidFileNameChars()) < 0).ToList(); foreach (Clip c in s.Clips) { c.Volume = In(c.Volume, 0, 500); c.Start = In(c.Start, 0, 3600); c.End = In(c.End, 0, 3600); c.FadeIn = In(c.FadeIn, 0, 60); c.FadeOut = In(c.FadeOut, 0, 60); if (!Looks.IsColor(c.Color)) c.Color = ""; if (!Looks.IsPicture(c.Picture)) c.Picture = ""; } s.Songs = s.Songs.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).Take(BoardPage.MaxSongs).ToList(); s.SongVol = In(s.SongVol, 0, 300); s.SongAt = Math.Floor(In(s.SongAt, 0, Math.Max(0, s.Songs.Count - 1))); s.Folders = s.Folders.Where(x => !string.IsNullOrWhiteSpace(x)).Concat(s.Clips.Select(x => x.Folder).Where(x => x != "")).Distinct().ToList(); if (!s.Folders.Contains(s.Folder)) s.Folder = ""; s.SayRate = In(s.SayRate, -10, 10); s.ClipSec = s.ClipSec < 23 ? 15 : s.ClipSec > 45 ? 60 : 30; s.DuckDepth = In(s.DuckDepth, 10, 100); s.DuckAt = In(s.DuckAt, -70, -10); s.GateAmt = In(s.GateAmt, 0, 10); s.FpsSize = In(s.FpsSize, 10, 48);
            s.Apps = Repair(s.Apps); s.Hot = Repair(s.Hot); return s;
        }
        /// Written beside the old file and then swapped in, so a crash or power cut cannot leave half a file.
        public void Save()
        {
            Directory.CreateDirectory(Env.DataDir); string tmp = FilePath + ".new"; File.WriteAllText(tmp, new JavaScriptSerializer { MaxJsonLength = 50000000 }.Serialize(this)); if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
        }
    }

    public static class Theming
    {
        public static Color Col(string hex, Color fallback) { try { return (Color)ColorConverter.ConvertFromString(hex); } catch (FormatException) { return fallback; } catch (NullReferenceException) { return fallback; } catch (ArgumentException) { return fallback; } }
        public static string Hex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }
        static SolidColorBrush B(Color c, double a) { SolidColorBrush b = new SolidColorBrush(Color.FromArgb((byte)(255 * a), c.R, c.G, c.B)); b.Freeze(); return b; }
        public static Color Mix(Color a, Color b, double t) { return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t)); }
        public static double Lum(Color c) { return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255; }

        public static void Apply(ThemeData t)
        {
            ResourceDictionary r = Application.Current.Resources; double o = Num.Clamp(t.Opacity, 0.15, 1); bool glass = t.Glass != "Off" && GlassWorks; double thin = glass ? 0.55 : 1;
            Color text = Col(t.Text, Colors.White), btn = Col(t.Button, Colors.Gray), acc = Col(t.Accent, Colors.DodgerBlue), r1 = Col(t.RowTop, Colors.Gray), r2 = Col(t.RowBottom, Colors.Gray), inp = Col(t.Input, Colors.Black), panel = Col(t.Panel, Colors.Black);
            r["Bg"] = B(Col(t.Bg, Colors.Black), 1); r["Window"] = B(Col(t.Bg, Colors.Black), glass ? Math.Max(0.01, Num.Clamp(t.Tint, 0, 100) / 100) : 1); r["Panel"] = B(panel, o); r["Solid"] = B(panel, 1); r["Text"] = B(text, 1); r["Muted"] = B(Col(t.Muted, Colors.Gray), 1); r["Accent"] = B(acc, 1);
            r["AccentText"] = B(Lum(acc) > 0.55 ? Colors.Black : Colors.White, 1); r["AccentSoft"] = B(acc, 0.22); r["Line"] = B(Col(t.Border, Colors.Gray), glass ? 0.45 : 1); r["Btn"] = B(btn, thin); r["BtnHover"] = B(Mix(btn, text, 0.14), glass ? 0.75 : 1); r["BtnDown"] = B(Mix(btn, text, 0.26), glass ? 0.85 : 1);
            r["Input"] = B(inp, Math.Min(1, o + 0.25)); r["InputSolid"] = B(inp, 1); r["CurveHigh"] = B(Col(t.CurveHigh, Colors.Red), 0.85); r["CurveLow"] = B(Col(t.CurveLow, Colors.Blue), 0.6); r["CurveLine"] = B(Col(t.CurveLine, Colors.White), 1); r["GridLine"] = B(Col(t.GridLine, Colors.Gray), 1);
            r["Warn"] = B(Lum(panel) > 0.5 ? Color.FromRgb(196, 43, 28) : Color.FromRgb(255, 122, 110), 1); r["Good"] = B(Lum(panel) > 0.5 ? Color.FromRgb(15, 123, 15) : Color.FromRgb(108, 203, 95), 1);
            LinearGradientBrush g = new LinearGradientBrush(Color.FromArgb((byte)(255 * o), r1.R, r1.G, r1.B), Color.FromArgb((byte)(255 * o), r2.R, r2.G, r2.B), 90); g.Freeze(); r["Row"] = g;
            r["Corner"] = new CornerRadius(t.Corner); r["CornerSmall"] = new CornerRadius(Math.Min(t.Corner, 8)); r["Font"] = new FontFamily(t.Font + ", Segoe UI");
        }

        /// Windows 10 and later can show the desktop through a window. High contrast needs solid colors.
        public static bool GlassWorks { get { return !SystemParameters.HighContrast && Environment.OSVersion.Version >= new Version(6, 2); } }
        [StructLayout(LayoutKind.Sequential)] struct Edges { public int l, r, t, b; } [StructLayout(LayoutKind.Sequential)] struct Behind { public int flags; public bool on; public IntPtr region; public bool max; }
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref Edges e); [DllImport("dwmapi.dll")] static extern int DwmEnableBlurBehindWindow(IntPtr h, ref Behind b); [DllImport("gdi32")] static extern IntPtr CreateRectRgn(int a, int b, int c, int d); [DllImport("gdi32")] static extern bool DeleteObject(IntPtr h);
        static string glassNow = "Off";
        /// Lets the desktop show through the main window. Clear keeps it sharp; Frosted blurs it, which needs Windows 11 22H2 and looks clear on older versions.
        public static void Glass(Window w, ThemeData t)
        {
            HwndSource src = PresentationSource.FromVisual(w) as HwndSource; if (src == null || src.CompositionTarget == null) return; string want = GlassWorks ? t.Glass : "Off"; if (want == glassNow) return; glassNow = want; bool on = want != "Off"; src.CompositionTarget.BackgroundColor = on ? Colors.Transparent : Colors.Black;
            Edges e = new Edges(); if (want == "Frosted") e.l = e.r = e.t = e.b = -1; int kind = want == "Frosted" ? 3 : 1; bool blur = DwmSetWindowAttribute(src.Handle, 38, ref kind, 4) == 0; DwmExtendFrameIntoClientArea(src.Handle, ref e);
            // An empty region means: use the transparency of every pixel, without blur.
            Behind b = new Behind { flags = 1 | 2, on = on && (want == "Clear" || !blur), region = CreateRectRgn(0, 0, -1, -1) }; DwmEnableBlurBehindWindow(src.Handle, ref b); DeleteObject(b.region); w.InvalidateVisual();
        }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);
        public static void TitleBar(Window w, ThemeData t)
        {
            IntPtr h = new WindowInteropHelper(w).Handle; if (h == IntPtr.Zero) return;
            Color bg = Col(t.Bg, Colors.Black), tx = Col(t.Text, Colors.White); int dark = Lum(bg) < 0.5 ? 1 : 0, c = bg.R | bg.G << 8 | bg.B << 16, x = tx.R | tx.G << 8 | tx.B << 16;
            DwmSetWindowAttribute(h, 20, ref dark, 4); DwmSetWindowAttribute(h, 35, ref c, 4); DwmSetWindowAttribute(h, 36, ref x, 4); // caption colours: Windows 11; ignored on 10
        }
    }

    /// Picture or GIF behind the UI. Frames are decoded one at a time, so long GIFs stay light on memory.
    public class Backdrop : Grid
    {
        readonly Image img = new Image(); readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background);
        public readonly LiveView Live = new LiveView(); BitmapDecoder dec; Stream src; WriteableBitmap canvas; byte[] back, saved; int w, h, frame; double speed = 1; string loaded = "";
        public string Error = ""; public int FrameCount { get { return dec == null ? 0 : dec.Frames.Count; } } public int FramesShown;

        public Backdrop() { IsHitTestVisible = false; ClipToBounds = true; Children.Add(img); Children.Add(Live); timer.Tick += delegate { Next(); }; }

        public void Set(ThemeData t)
        {
            Live.Set(t); speed = Num.Clamp(t.GifSpeed, 0.1, 4); img.Opacity = Num.Clamp(t.ImageOpacity, 0, 1);
            img.Stretch = t.Fit == "Fit" ? Stretch.Uniform : t.Fit == "Stretch" ? Stretch.Fill : t.Fit == "Center" ? Stretch.None : Stretch.UniformToFill;
            img.HorizontalAlignment = HorizontalAlignment.Center; img.VerticalAlignment = VerticalAlignment.Center;
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.Linear);
            if (t.Blur > 0) { BlurEffect b = new BlurEffect(); b.Radius = t.Blur; b.RenderingBias = RenderingBias.Performance; img.Effect = b; img.Margin = new Thickness(-t.Blur); } else { img.Effect = null; img.Margin = new Thickness(0); }
            if (t.Image != loaded) Load(t.Image);
        }
        void Load(string path)
        {
            timer.Stop(); loaded = path; Error = ""; img.Source = null; dec = null; canvas = null; if (src != null) { src.Dispose(); src = null; }
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                src = new MemoryStream(File.ReadAllBytes(path));
                dec = BitmapDecoder.Create(src, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                if (dec.Frames.Count < 2)
                {
                    // Large photos are decoded near screen size to save memory.
                    BitmapImage bi = new BitmapImage(); src.Position = 0; int pw = dec.Frames[0].PixelWidth; dec = null; bi.BeginInit(); bi.StreamSource = src; bi.CacheOption = BitmapCacheOption.OnLoad; if (pw > 2560) bi.DecodePixelWidth = 2560; bi.EndInit(); bi.Freeze(); img.Source = bi; src.Dispose(); src = null; return;
                }
                w = Meta(dec.Metadata, "/logscrdesc/Width", dec.Frames[0].PixelWidth); h = Meta(dec.Metadata, "/logscrdesc/Height", dec.Frames[0].PixelHeight);
                if ((long)w * h > 40000000) throw new InvalidDataException("it is too large."); back = new byte[w * h * 4]; saved = null; canvas = new WriteableBitmap(w, h, 96, 96, PixelFormats.Pbgra32, null); img.Source = canvas; frame = 0; FramesShown = 0; Next();
            }
            catch (Exception ex) { canvas = null; back = null; Error = "Could not open that picture: " + ex.Message; dec = null; }
        }
        static int Meta(ImageMetadata m, string q, int def) { try { object o = ((BitmapMetadata)m).GetQuery(q); return o == null ? def : Convert.ToInt32(o); } catch (Exception) { return def; } } // any metadata failure means "absent"

        int disposal, fx, fy, fw, fh;
        void Next()
        {
            if (dec == null) return;
            try
            {
                if (frame == 0) { Array.Clear(back, 0, back.Length); disposal = 0; }
                else if (disposal == 2) for (int y = 0; y < fh; y++) Array.Clear(back, ((fy + y) * w + fx) * 4, fw * 4);
                else if (disposal == 3 && saved != null) Buffer.BlockCopy(saved, 0, back, 0, back.Length);
                BitmapFrame f = dec.Frames[frame]; ImageMetadata m = f.Metadata;
                int delay = Meta(m, "/grctlext/Delay", 10) * 10; disposal = Meta(m, "/grctlext/Disposal", 0); fx = Meta(m, "/imgdesc/Left", 0); fy = Meta(m, "/imgdesc/Top", 0);
                int sw = f.PixelWidth, sh = f.PixelHeight; fw = Math.Max(0, Math.Min(sw, w - fx)); fh = Math.Max(0, Math.Min(sh, h - fy));
                if (disposal == 3) { if (saved == null) saved = new byte[back.Length]; Buffer.BlockCopy(back, 0, saved, 0, back.Length); }
                byte[] px = new byte[sw * sh * 4]; new FormatConvertedBitmap(f, PixelFormats.Pbgra32, null, 0).CopyPixels(px, sw * 4, 0);
                for (int y = 0; y < fh; y++) for (int x = 0; x < fw; x++) { int s = (y * sw + x) * 4; if (px[s + 3] != 0) { int d = ((fy + y) * w + fx + x) * 4; back[d] = px[s]; back[d + 1] = px[s + 1]; back[d + 2] = px[s + 2]; back[d + 3] = px[s + 3]; } }
                canvas.WritePixels(new Int32Rect(0, 0, w, h), back, w * 4, 0); FramesShown++;
                frame = (frame + 1) % dec.Frames.Count;
                timer.Interval = TimeSpan.FromMilliseconds(Math.Max(16, (delay < 20 ? 100 : delay) / speed)); if (!paused) timer.Start();
            }
            catch (Exception) { timer.Stop(); dec = null; Error = "This GIF has a damaged frame, so it stopped there."; }
        }
        bool paused;
        public void Pause(bool p) { paused = p; Live.Pause(p); if (dec == null) return; if (p) timer.Stop(); else timer.Start(); }
    }
}
