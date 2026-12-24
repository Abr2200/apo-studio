using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace ApoStudio
{
    /// Talks to Voicemeeter through the remote library it installs. With --config (tests) a pretend one is used, so nothing real changes.
    public static class Vm
    {
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryW(string f); [DllImport("kernel32", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr h, string n);
        delegate int F0(); delegate int F1(int a); delegate int FOut(out int a); [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)] delegate int FGet(string n, out float v); [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)] delegate int FSet(string n, float v); [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)] delegate int FStr(string n, StringBuilder s);
        static readonly object gate = new object(); static IntPtr lib; static bool logged; static F0 login, logout, dirty; static F1 run; static FOut type; static FGet get; static FSet set; static FStr str;
        /// Pretend Voicemeeter for tests: values by name, and which edition (0 = not running).
        public static Dictionary<string, float> Fake; public static int FakeKind; public static string FakeMic = "Test mic";
        static bool Pretend { get { if (Env.TestConfig && Fake == null) Fake = new Dictionary<string, float>(); return Fake != null; } }

        public static string Dir
        {
            get
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\VB:Voicemeeter {17359A74-1236-5467}")) { string s = k == null ? null : k.GetValue("UninstallString") as string; if (string.IsNullOrEmpty(s)) return null; try { string d = Path.GetDirectoryName(s.Trim('"')); return File.Exists(Path.Combine(d, "VoicemeeterRemote64.dll")) ? d : null; } catch (ArgumentException) { return null; } }
            }
        }
        public static bool Installed { get { return Pretend || Dir != null; } }
        static T Fn<T>(string n) where T : class { IntPtr p = GetProcAddress(lib, "VBVMR_" + n); if (p == IntPtr.Zero) throw new Exception("This version of Voicemeeter is too old. Update it from vb-audio.com."); return (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T)); }
        static void Load()
        {
            if (logged) return; string d = Dir; if (d == null) throw new Exception("Voicemeeter is not installed."); if (lib == IntPtr.Zero) lib = LoadLibraryW(Path.Combine(d, "VoicemeeterRemote64.dll")); if (lib == IntPtr.Zero) throw new Exception("Voicemeeter's remote control could not be loaded.");
            login = Fn<F0>("Login"); logout = Fn<F0>("Logout"); dirty = Fn<F0>("IsParametersDirty"); run = Fn<F1>("RunVoicemeeter"); type = Fn<FOut>("GetVoicemeeterType"); get = Fn<FGet>("GetParameterFloat"); set = Fn<FSet>("SetParameterFloat"); str = Fn<FStr>("GetParameterStringA"); if (login() < 0) throw new Exception("Voicemeeter did not accept the connection."); logged = true;
        }
        public static void Close() { lock (gate) { if (logged) logout(); logged = false; } }
        /// 0 not running, 1 standard, 2 Banana, 3 Potato.
        public static int Kind { get { lock (gate) { if (Pretend) return FakeKind; Load(); int k; dirty(); return type(out k) == 0 ? k : 0; } } }
        public static float Get(string n) { lock (gate) { float v; if (Pretend) return Fake.TryGetValue(n, out v) ? v : 0; Load(); dirty(); return get(n, out v) == 0 ? v : 0; } }
        public static void Set(string n, float v) { lock (gate) { if (Pretend) { Fake[n] = v; return; } Load(); if (set(n, v) != 0) throw new Exception("Voicemeeter refused to change " + n + "."); } }
        static string Text(string n) { lock (gate) { if (Pretend) return FakeMic; Load(); dirty(); StringBuilder s = new StringBuilder(512); return str(n, s) == 0 ? s.ToString() : ""; } }
        /// Right after connecting, Voicemeeter still reports every setting as 0. Wait until its values have arrived.
        static void Settle() { for (int i = 0, calm = 0; i < 40 && calm < 6; i++) { Thread.Sleep(50); lock (gate) calm = dirty() == 0 ? calm + 1 : 0; } }
        /// Opens the edition that is installed and waits until it answers.
        public static int Launch()
        {
            bool fresh = !logged; int k = Kind; if (k > 0) { if (fresh && !Pretend) Settle(); return k; } if (Pretend) return FakeKind = 2; int want = OnDisk; lock (gate) if (run(want) != 0) throw new Exception("Voicemeeter could not be started. Open it yourself, then press this again.");
            for (int i = 0; i < 60; i++) { Thread.Sleep(200); if ((k = Kind) > 0) { Thread.Sleep(1200); Settle(); return k; } } throw new Exception("Voicemeeter is taking too long to start. Try again when its window is open.");
        }
        /// The noise gate setting of every hardware input that has a microphone.
        public static List<string> Gates(int k) { return Enumerable.Range(0, Hard(k)).Where(i => Text("Strip[" + i + "].device.name") != "").Select(i => "Strip[" + i + "]." + (k == 1 ? "Audibility" : "Gate")).ToList(); }
        public static string Edition(int k) { return k == 1 ? "Voicemeeter" : k == 2 ? "Voicemeeter Banana" : k == 3 ? "Voicemeeter Potato" : "Voicemeeter"; }

        public class Plan { public int Strip, Bus; public string Send, Mic; public bool Voice; }
        /// Older drivers used other names for the same devices.
        public static bool Same(string device, string wanted)
        {
            string d = (device ?? "").ToUpperInvariant(), x = wanted.ToUpperInvariant(); return d == x || (x.EndsWith("OUT B1") && d == "VOICEMEETER OUTPUT") || (x.EndsWith("OUT B2") && d == "VOICEMEETER AUX OUTPUT") || (x.EndsWith("OUT B3") && d == "VOICEMEETER VAIO3 OUTPUT");
        }
        /// Which edition is on disk, for when it is not running.
        public static int OnDisk { get { if (Pretend) return 2; string d = Dir; return d == null ? 0 : File.Exists(Path.Combine(d, "voicemeeter8x64.exe")) || File.Exists(Path.Combine(d, "voicemeeter8.exe")) ? 3 : File.Exists(Path.Combine(d, "voicemeeterpro.exe")) ? 2 : 1; } }
        /// A B output that this edition does not have, so a mic set to it is always silent.
        public static bool Dead(string mic) { Match m = Regex.Match(mic ?? "", @"Voicemeeter Out B(\d)", RegexOptions.IgnoreCase); int k = OnDisk; return m.Success && k > 0 && int.Parse(m.Groups[1].Value) > Buses(k); }
        static int Hard(int k) { return k == 1 ? 2 : k == 2 ? 3 : 5; }
        /// Microphone outputs (B1…) this edition really has. The driver always lists B1 to B3, but the extra ones stay silent.
        public static int Buses(int k) { return k; }
        static string B(int kind, int strip, int bus) { return "Strip[" + strip + "].B" + bus; }
        /// Chooses which virtual input to play into and which B output carries it. An output that already carries a real mic wins, so your voice and the sounds arrive together.
        public static Plan Choose(int kind, string mic, string send, Func<string, float> read)
        {
            int hard = Hard(kind), buses = Buses(kind), bus = 0; Match m = Regex.Match(mic ?? "", @"\bB(\d)\b"); int asked = m.Success ? int.Parse(m.Groups[1].Value) : 0; if (asked > buses) asked = 0; Func<int, bool> voice = b => Enumerable.Range(0, hard).Any(i => read(B(kind, i, b)) != 0 && read("Strip[" + i + "].Mute") == 0);
            if (asked > 0 && voice(asked)) bus = asked; for (int b = 1; b <= buses && bus == 0; b++) if (voice(b)) bus = b; if (bus == 0) bus = asked > 0 ? asked : 1;
            string s = (send ?? "").ToUpperInvariant(); int strip = kind == 1 ? hard : hard + 1; if (s.Contains("VAIO3") && kind == 3) strip = hard + 2; else if (s.Contains("VOICEMEETER INPUT")) strip = hard; else if (s.Contains("AUX") && kind > 1) strip = hard + 1;
            return new Plan { Strip = strip, Bus = bus, Voice = voice(bus), Mic = "Voicemeeter Out B" + bus, Send = strip == hard ? "Voicemeeter Input" : strip == hard + 1 ? "Voicemeeter AUX Input" : "Voicemeeter VAIO3 Input" };
        }
        /// Turns the route on. Volumes are only touched when they are so low that nothing would be heard.
        public static Plan Connect(string mic, string send)
        {
            int k = Launch(); Plan p = Choose(k, mic, send, Get); string s = "Strip[" + p.Strip + "].", b = "Bus[" + ((k == 1 ? 1 : k == 2 ? 3 : 5) + p.Bus - 1) + "].";
            Set(B(k, p.Strip, p.Bus), 1); if (Get(s + "Mute") != 0) Set(s + "Mute", 0); if (Get(s + "Gain") < -20) Set(s + "Gain", 0); if (Get(b + "Mute") != 0) Set(b + "Mute", 0); if (Get(b + "Gain") < -40) Set(b + "Gain", 0);
            if (!p.Voice) for (int i = 0; i < Hard(k); i++) if (Text("Strip[" + i + "].device.name") != "") { Set(B(k, i, p.Bus), 1); if (Get("Strip[" + i + "].Mute") != 0) Set("Strip[" + i + "].Mute", 0); p.Voice = true; break; }
            if (!Pretend) Thread.Sleep(400); return p;
        }
    }
}
