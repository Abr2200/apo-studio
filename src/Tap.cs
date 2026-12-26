using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace ApoStudio
{
    /// Copies the sound of one app (and its child processes) while it plays, changes it, and plays it to other devices.
    /// Uses Windows' own per-app capture (Windows 10 2004 and later). Nothing is saved.
    public class Tap
    {
        [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IClient
        {
            [PreserveSig] int Initialize(int mode, int flags, long buffer, long period, ref Fmt f, IntPtr session); [PreserveSig] int GetBufferSize(out int n); [PreserveSig] int GetStreamLatency(out long t); [PreserveSig] int GetCurrentPadding(out int n);
            [PreserveSig] int IsFormatSupported(int m, IntPtr f, IntPtr c); [PreserveSig] int GetMixFormat(out IntPtr f); [PreserveSig] int GetDevicePeriod(out long a, out long b); [PreserveSig] int Start(); [PreserveSig] int Stop(); [PreserveSig] int Reset(); [PreserveSig] int SetEventHandle(IntPtr h); [PreserveSig] int GetService(ref Guid g, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        }
        [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface ICapture { [PreserveSig] int GetBuffer(out IntPtr p, out int frames, out int flags, out long pos, out long time); [PreserveSig] int ReleaseBuffer(int n); [PreserveSig] int GetNextPacketSize(out int n); }
        [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IRender { [PreserveSig] int GetBuffer(int n, out IntPtr p); [PreserveSig] int ReleaseBuffer(int n, int flags); }
        [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IOperation { [PreserveSig] int GetActivateResult(out int hr, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDone { void ActivateCompleted(IOperation op); }
        [ComImport, Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IAgile { }
        class Done : IDone, IAgile { public readonly ManualResetEvent E = new ManualResetEvent(false); public void ActivateCompleted(IOperation op) { E.Set(); } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] internal struct Fmt { public short tag, ch; public int rate, bytes; public short align, bits, extra; }
        [DllImport("mmdevapi", ExactSpelling = true, CharSet = CharSet.Unicode)] static extern int ActivateAudioInterfaceAsync(string path, [In] ref Guid iid, IntPtr args, IDone done, out IOperation op);
        [DllImport("avrt", CharSet = CharSet.Unicode)] static extern IntPtr AvSetMmThreadCharacteristicsW(string task, ref int index); [DllImport("avrt")] static extern bool AvRevertMmThreadCharacteristics(IntPtr h);

        public const int Rate = 48000; internal const int Event = 0x40000, Loopback = 0x20000, Convert = unchecked((int)0x88000000);
        internal static Fmt Float { get { Fmt f = new Fmt(); f.tag = 3; f.ch = 2; f.rate = Rate; f.bits = 32; f.align = 8; f.bytes = Rate * 8; return f; } }
        internal static void Check(int hr, string what) { if (hr >= 0) return; if (hr == unchecked((int)0x88890004)) throw new Exception("The sound device was disconnected."); throw new Exception(what + " (0x" + hr.ToString("X8") + ")."); }
        public static bool Supported { get { using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")) { int b; return k != null && int.TryParse(k.GetValue("CurrentBuildNumber") as string, out b) && b >= 19041; } } }

        static IClient Open(int pid)
        {
            IntPtr args = Marshal.AllocHGlobal(12), v = Marshal.AllocHGlobal(24); try
            {
                Marshal.WriteInt32(args, 0, 1); Marshal.WriteInt32(args, 4, pid); Marshal.WriteInt32(args, 8, 0); for (int i = 0; i < 24; i += 4) Marshal.WriteInt32(v, i, 0); Marshal.WriteInt16(v, 0, 65); Marshal.WriteInt32(v, 8, 12); Marshal.WriteIntPtr(v, 16, args);
                Done d = new Done(); IOperation op; Guid g = typeof(IClient).GUID; const string no = "Windows could not listen to this app"; Check(ActivateAudioInterfaceAsync(@"VAD\Process_Loopback", ref g, v, d, out op), no); if (!d.E.WaitOne(5000)) throw new Exception("Windows took too long to open this app's sound."); int hr; object o; Check(op.GetActivateResult(out hr, out o), no); Check(hr, no); GC.KeepAlive(d); return (IClient)o;
            }
            finally { Marshal.FreeHGlobal(args); Marshal.FreeHGlobal(v); }
        }

        /// One place the sound goes. The queue is short, so the delay stays small.
        public class Out
        {
            public string Id; public Func<double> Gain; public bool Eq; internal readonly float[] Ring = new float[Rate * 2]; internal long Wrote, Read; internal Thread T; internal double Level = -1;
            internal int Waiting { get { return (int)(Interlocked.Read(ref Wrote) - Interlocked.Read(ref Read)); } }
        }
        Thread thread; volatile bool stop; volatile float peak; volatile string error = ""; readonly List<Out> outs = new List<Out>(); volatile Biquad[] eq = new Biquad[0];
        public int Pid { get; private set; } public float Peak { get { return peak; } } public string Error { get { return error; } } public bool Running { get { return thread != null && thread.IsAlive; } }
        /// How much quieter the app was made, so it can be brought back up (1 = untouched).
        public Func<double> Lift = () => 1; public double Boost = 1; public bool Heard { get; private set; } // Heard: sound data is arriving
        public void SetEq(IEnumerable<Biquad> f) { eq = f.ToArray(); }
        public void Start(int pid, IEnumerable<Out> to) { Stop(); Pid = pid; stop = false; error = ""; peak = 0; Heard = false; outs.Clear(); outs.AddRange(to); thread = new Thread(() => { try { Run(pid); } catch (Exception ex) { if (!stop) error = ex.Message; } finally { stop = true; peak = 0; } }); thread.IsBackground = true; thread.SetApartmentState(ApartmentState.MTA); thread.Start(); }
        public void Stop() { stop = true; if (thread != null) thread.Join(3000); thread = null; }

        void Run(int pid)
        {
            IClient c = Open(pid); Fmt f = Float; foreach (Out x in outs) { Out o = x; o.T = new Thread(() => { try { Play(o); } catch (Exception ex) { if (!stop) error = ex.Message; } }); o.T.IsBackground = true; o.T.SetApartmentState(ApartmentState.MTA); o.T.Start(); }
            int task = 0; IntPtr mm = AvSetMmThreadCharacteristicsW("Pro Audio", ref task); using (AutoResetEvent ev = new AutoResetEvent(false)) try
            {
                Check(c.Initialize(0, Loopback | Event | Convert, 200000, 0, ref f, IntPtr.Zero), "Windows could not listen to this app"); Check(c.SetEventHandle(ev.SafeWaitHandle.DangerousGetHandle()), "Windows could not listen to this app"); Guid g = typeof(ICapture).GUID; object s; Check(c.GetService(ref g, out s), "Windows could not listen to this app"); ICapture cap = (ICapture)s; Check(c.Start(), "Windows could not listen to this app");
                float was = -1; int hush = 0; float[] raw = new float[0], wet = raw; double[] st = new double[0]; Biquad[] last = null;
                while (!stop)
                {
                    ev.WaitOne(100); int n; while (!stop && cap.GetNextPacketSize(out n) >= 0 && n > 0)
                    {
                        IntPtr p; int frames, flags; long a, b; int hr = cap.GetBuffer(out p, out frames, out flags, out a, out b); if (hr < 0) { Check(hr, "The app's sound stopped"); break; } if (frames == 0) break; Heard = true; int len = frames * 2; if (raw.Length < len) { raw = new float[len]; wet = new float[len]; }
                        if ((flags & 2) != 0) Array.Clear(raw, 0, len); else Marshal.Copy(p, raw, 0, len); cap.ReleaseBuffer(frames);
                        float lift = (float)Lift(), top = 0; if (was > 0 && Math.Abs(lift - was) > was * 0.2f) hush = Rate * 12 / 100; was = lift; if (hush > 0) { hush -= frames; Array.Clear(raw, 0, len); } // the old and new volume overlap for a moment: stay silent instead of risking a blast
                        for (int i = 0; i < len; i++) { raw[i] *= lift; // a volume change can arrive before the sound it applies to; anything impossibly loud is dropped below
                            float v = Math.Abs(raw[i]); if (v > top) top = v; } if (top > 1.5f && lift > 2) { Array.Clear(raw, 0, len); top = 0; hush = Rate * 12 / 100; } peak = Math.Max(top, peak * 0.9f);
                        Biquad[] q = eq; if (q != last) { if (last == null || last.Length != q.Length) st = new double[q.Length * 4]; last = q; } Filter(raw, wet, len, q, st);
                        float up = (float)Boost; if (q.Length > 0 || up != 1) for (int i = 0; i < len; i++) wet[i] = Soft(wet[i] * up); foreach (Out o in outs) Push(o, o.Eq ? wet : raw, len);
                    }
                }
                c.Stop(); Marshal.ReleaseComObject(cap);
            }
            finally { stop = true; if (mm != IntPtr.Zero) AvRevertMmThreadCharacteristics(mm); foreach (Out o in outs) o.T.Join(2000); Marshal.ReleaseComObject(c); }
        }
        /// Runs the filters over interleaved stereo. State carries over, so moving a slider does not click.
        public static void Filter(float[] src, float[] dst, int len, Biquad[] q, double[] st)
        {
            for (int i = 0; i < len; i++) { double v = src[i]; int ch = i & 1; for (int k = 0; k < q.Length; k++) { Biquad f = q[k]; int s = k * 4 + ch * 2; double y = f.b0 * v + st[s]; st[s] = f.b1 * v - f.a1 * y + st[s + 1]; st[s + 1] = f.b2 * v - f.a2 * y; v = y; } dst[i] = (float)v; }
            for (int i = 0; i < q.Length * 4; i++) if (Math.Abs(st[i]) < 1e-20 || double.IsNaN(st[i])) st[i] = 0;
        }
        /// Rounds off peaks above -2 dB instead of cutting them, so boosts do not crackle.
        public static float Soft(float x) { float a = Math.Abs(x); return a <= 0.8f ? x : Math.Sign(x) * (0.8f + 0.2f * (float)Math.Tanh((a - 0.8f) / 0.2f)); }
        static void Push(Out o, float[] d, int len)
        {
            if (o.Waiting + len > o.Ring.Length) return; long w = o.Wrote; for (int i = 0; i < len; i++) o.Ring[(w + i) % o.Ring.Length] = d[i]; Interlocked.Exchange(ref o.Wrote, w + len);
        }
        void Play(Out o)
        {
            if (o.Id == Line.Id)
            {
                bool on = false; Line.Play((b, n) =>
                {
                    const int Lo = Rate / 50 * 2, Hi = Rate / 10 * 2; int have = o.Waiting; if (have > Hi) { Interlocked.Add(ref o.Read, (have - Lo) / 2 * 2); have = o.Waiting; } if (!on && have >= Lo) on = true; int take = on ? Math.Min(have / 2, n) : 0; if (on && have == 0) on = false;
                    double to = o.Gain(), from = o.Level < 0 ? to : o.Level; long at = o.Read; for (int i = 0; i < take; i++) b[i] += (o.Ring[(at + i * 2) % o.Ring.Length] + o.Ring[(at + i * 2 + 1) % o.Ring.Length]) * 0.5f * (float)(from + (to - from) * i / n); o.Level = to; Interlocked.Add(ref o.Read, take * 2);
                }, true, () => stop); return;
            }
            object x; Guid g = typeof(IClient).GUID; Check(Audio.Get(o.Id).Activate(ref g, 23, IntPtr.Zero, out x), "The output could not be opened"); IClient c = (IClient)x; Fmt f = Float; int task = 0; IntPtr mm = AvSetMmThreadCharacteristicsW("Pro Audio", ref task); using (AutoResetEvent ev = new AutoResetEvent(false)) try
            {
                Check(c.Initialize(0, Event | Convert, 200000, 0, ref f, IntPtr.Zero), "The output could not be opened"); int size; Check(c.GetBufferSize(out size), "Output"); Check(c.SetEventHandle(ev.SafeWaitHandle.DangerousGetHandle()), "Output"); g = typeof(IRender).GUID; object s; Check(c.GetService(ref g, out s), "Output"); IRender r = (IRender)s; Check(c.Start(), "The output could not be started"); float[] buf = new float[size * 2]; bool ready = false; int quiet = 0;
                const int Low = Rate / 50 * 2, High = Rate / 10 * 2; // start with 20 ms waiting, skip ahead when 100 ms has built up
                while (!stop)
                {
                    if (!ev.WaitOne(200)) { if (++quiet > 15) throw new Exception("The sound device is not responding. If it belongs to Voicemeeter, check that Voicemeeter is running."); continue; } quiet = 0; int pad; Check(c.GetCurrentPadding(out pad), "The output stopped"); int n = size - pad; if (n <= 0) continue;
                    int have = o.Waiting; if (have > High) { Interlocked.Add(ref o.Read, (have - Low) / 2 * 2); have = o.Waiting; } if (!ready && have >= Low) ready = true; int take = ready ? Math.Min(have, n * 2) : 0; if (ready && have == 0) ready = false;
                    double to = o.Gain(), from = o.Level < 0 ? to : o.Level; long at = o.Read; for (int i = 0; i < n * 2; i++) { double k = from + (to - from) * i / (n * 2); buf[i] = i < take ? (float)Math.Max(-1, Math.Min(1, o.Ring[(at + i) % o.Ring.Length] * k)) : 0; } o.Level = to; Interlocked.Add(ref o.Read, take);
                    IntPtr p; Check(r.GetBuffer(n, out p), "The output stopped"); Marshal.Copy(buf, 0, p, n * 2); r.ReleaseBuffer(n, 0);
                }
                c.Stop(); Marshal.ReleaseComObject(r);
            }
            finally { if (mm != IntPtr.Zero) AvRevertMmThreadCharacteristics(mm); Marshal.ReleaseComObject(c); }
        }
    }
}
