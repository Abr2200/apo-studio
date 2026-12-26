using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace ApoStudio
{
    /// Plays a microphone back to the user, live or after a short recording. Audio stays in memory only.
    /// Uses normal shared-mode capture, so Equalizer APO's processing is included.
    public class MicTest
    {
        public enum Mode { Off, Live, Recording, Playing }
        public const int RecordSeconds = 5; const int Rate = 48000, Chunk = 480; // 10 ms
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Fmt { public short tag, ch; public int rate, bytes; public short align, bits, extra; }
        [StructLayout(LayoutKind.Sequential)] struct Hdr { public IntPtr data; public int len, recorded; public IntPtr user; public int flags, loops; public IntPtr next, res; }
        [DllImport("winmm")] static extern int waveInGetNumDevs(); [DllImport("winmm")] static extern int waveOutGetNumDevs();
        [DllImport("winmm")] static extern int waveInMessage(IntPtr h, int m, ref int a, IntPtr b); [DllImport("winmm")] static extern int waveOutMessage(IntPtr h, int m, ref int a, IntPtr b);
        [DllImport("winmm")] static extern int waveInMessage(IntPtr h, int m, IntPtr a, IntPtr b); [DllImport("winmm")] static extern int waveOutMessage(IntPtr h, int m, IntPtr a, IntPtr b);
        [DllImport("winmm")] static extern int waveInOpen(out IntPtr h, int id, ref Fmt f, IntPtr cb, IntPtr u, int fl); [DllImport("winmm")] static extern int waveOutOpen(out IntPtr h, int id, ref Fmt f, IntPtr cb, IntPtr u, int fl);
        [DllImport("winmm")] static extern int waveInPrepareHeader(IntPtr h, IntPtr p, int n); [DllImport("winmm")] static extern int waveInUnprepareHeader(IntPtr h, IntPtr p, int n); [DllImport("winmm")] static extern int waveInAddBuffer(IntPtr h, IntPtr p, int n);
        [DllImport("winmm")] static extern int waveInStart(IntPtr h); [DllImport("winmm")] static extern int waveInReset(IntPtr h); [DllImport("winmm")] static extern int waveInClose(IntPtr h);
        [DllImport("winmm")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr p, int n); [DllImport("winmm")] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr p, int n); [DllImport("winmm")] static extern int waveOutWrite(IntPtr h, IntPtr p, int n);
        [DllImport("winmm")] static extern int waveOutReset(IntPtr h); [DllImport("winmm")] static extern int waveOutClose(IntPtr h); [DllImport("winmm", CharSet = CharSet.Unicode)] static extern int waveInGetErrorTextW(int e, StringBuilder s, int n);
        static readonly int HS = Marshal.SizeOf(typeof(Hdr)), FlagAt = (int)Marshal.OffsetOf(typeof(Hdr), "flags"), LenAt = (int)Marshal.OffsetOf(typeof(Hdr), "len"), RecAt = (int)Marshal.OffsetOf(typeof(Hdr), "recorded");

        class Buf { public IntPtr H, Data; public int Size; public bool Done { get { return (Marshal.ReadInt32(H, FlagAt) & 1) != 0; } } public bool Queued { get { return (Marshal.ReadInt32(H, FlagAt) & 16) != 0; } } }
        static Buf New(int size) { Buf b = new Buf(); b.Size = size; b.Data = Marshal.AllocHGlobal(size); b.H = Marshal.AllocHGlobal(HS); Hdr h = new Hdr(); h.data = b.Data; h.len = size; Marshal.StructureToPtr(h, b.H, false); return b; }
        static void Free(Buf b) { Marshal.FreeHGlobal(b.H); Marshal.FreeHGlobal(b.Data); }
        static void Check(int e, string what) { if (e == 0) return; StringBuilder s = new StringBuilder(256); waveInGetErrorTextW(e, s, 256); throw new Exception(what + ": " + s); }

        /// Windows' old wave API numbers devices; ask each number for its endpoint ID to find the exact one.
        static int Find(string id, bool input)
        {
            int n = input ? waveInGetNumDevs() : waveOutGetNumDevs();
            for (int i = 0; i < n; i++)
            {
                IntPtr dev = new IntPtr(i); int size = 0; if ((input ? waveInMessage(dev, 0x812, ref size, IntPtr.Zero) : waveOutMessage(dev, 0x812, ref size, IntPtr.Zero)) != 0 || size <= 0) continue;
                IntPtr p = Marshal.AllocHGlobal(size); try { if ((input ? waveInMessage(dev, 0x811, p, new IntPtr(size)) : waveOutMessage(dev, 0x811, p, new IntPtr(size))) == 0 && string.Equals(Marshal.PtrToStringUni(p), id, StringComparison.OrdinalIgnoreCase)) return i; } finally { Marshal.FreeHGlobal(p); }
            }
            throw new Exception("That device is no longer connected.");
        }

        Thread thread; volatile bool stop; volatile float level, volume = 0.5f; volatile string error = ""; volatile int state, silentMs; int recorded; long played;
        public Mode State { get { return (Mode)state; } } public float Peak { get { return level; } } public string Error { get { return error; } }
        public float Volume { set { volume = value; } }
        public bool Silent { get { return silentMs > 2000; } } public double Recorded { get { return Thread.VolatileRead(ref recorded) / (double)Rate; } } public long PlayedFrames { get { return Interlocked.Read(ref played); } }

        public void Start(AudioDevice mic, AudioDevice output, bool live)
        {
            Stop(); stop = false; error = ""; level = 0; silentMs = 0; recorded = 0; played = 0; state = (int)(live ? Mode.Live : Mode.Recording); string i = mic.Id, o = output.Id;
            thread = new Thread(() => { try { Run(i, o, live); } catch (Exception ex) { error = ex.Message; } finally { level = 0; state = (int)Mode.Off; } }); thread.IsBackground = true; thread.Priority = ThreadPriority.AboveNormal; thread.Start();
        }
        public void Stop() { stop = true; if (thread != null) thread.Join(3000); thread = null; }

        void Run(string inId, string outId, bool live)
        {
            IntPtr hin = IntPtr.Zero, hout = IntPtr.Zero; List<Buf> ins = new List<Buf>(), outs = new List<Buf>();
            using (AutoResetEvent ev = new AutoResetEvent(false))
                try
                {
                    int inDev = Find(inId, true), outDev = Find(outId, false), err = 0; IntPtr cb = ev.SafeWaitHandle.DangerousGetHandle(); Fmt f = new Fmt();
                    foreach (short ch in new short[] { 2, 1 }) { f.tag = 1; f.ch = ch; f.rate = Rate; f.bits = 16; f.align = (short)(ch * 2); f.bytes = Rate * f.align; err = waveInOpen(out hin, inDev, ref f, cb, IntPtr.Zero, 0x50000); if (err == 0) break; hin = IntPtr.Zero; }
                    Check(err, "The microphone could not be opened"); Check(waveOutOpen(out hout, outDev, ref f, cb, IntPtr.Zero, 0x50000), "The output could not be opened");
                    int size = Chunk * f.align; for (int i = 0; i < 10; i++) { Buf b = New(size); ins.Add(b); Check(waveInPrepareHeader(hin, b.H, HS), "Microphone"); Check(waveInAddBuffer(hin, b.H, HS), "Microphone"); }
                    if (live) for (int i = 0; i < 12; i++) { Buf b = New(size); outs.Add(b); Check(waveOutPrepareHeader(hout, b.H, HS), "Output"); }
                    MemoryStream rec = new MemoryStream(); int max = RecordSeconds * f.bytes, next = 0; byte[] data = new byte[size]; Check(waveInStart(hin), "Microphone"); int quietWaits = 0;
                    while (!stop && (live || rec.Length < max))
                    {
                        if (!ev.WaitOne(200) && ++quietWaits > 15) throw new Exception("The microphone stopped responding."); 
                        while (ins[next].Done && !stop)
                        {
                            quietWaits = 0; Buf b = ins[next]; next = (next + 1) % ins.Count; int n = Marshal.ReadInt32(b.H, RecAt); Marshal.Copy(b.Data, data, 0, n); Check(waveInAddBuffer(hin, b.H, HS), "Microphone"); Level(data, n); if (n == 0) continue;
                            if (!live) { rec.Write(data, 0, n); Thread.VolatileWrite(ref recorded, (int)(rec.Length / f.align)); continue; }
                            int waiting = outs.Count(x => x.Queued); if (waiting > 7) continue; // falling behind: skip 10 ms rather than let the delay grow
                            if (waiting == 0) for (int k = 0; k < 2; k++) Send(hout, outs, new byte[size], size); // small cushion against clicks
                            Scale(data, n, volume); Send(hout, outs, data, n);
                        }
                    }
                    if (live || rec.Length == 0) return;
                    waveInReset(hin); state = (int)Mode.Playing; byte[] all = rec.ToArray(); outs.AddRange(Enumerable.Range(0, 12).Select(x => New(size))); foreach (Buf b in outs) Check(waveOutPrepareHeader(hout, b.H, HS), "Output");
                    for (int at = 0; !stop && at < all.Length;) { if (outs.All(x => x.Queued)) { ev.WaitOne(50); continue; } int n = Math.Min(size, all.Length - at); Buffer.BlockCopy(all, at, data, 0, n); Level(data, n); Scale(data, n, volume); Send(hout, outs, data, n); at += n; }
                    while (!stop && outs.Any(x => x.Queued)) ev.WaitOne(50);
                }
                finally
                {
                    if (hin != IntPtr.Zero) { waveInReset(hin); foreach (Buf b in ins) waveInUnprepareHeader(hin, b.H, HS); waveInClose(hin); }
                    if (hout != IntPtr.Zero) { waveOutReset(hout); foreach (Buf b in outs) waveOutUnprepareHeader(hout, b.H, HS); waveOutClose(hout); }
                    foreach (Buf b in ins.Concat(outs)) Free(b);
                }
        }
        /// Plays a decoded sound to one device until it ends or stop() is true.
        public static void Out(string id, Pcm d, Func<double> gain, Func<bool> stop, bool loop = false)
        {
            if (id == Line.Id) { Line.Play(d, gain, stop, loop); return; } IntPtr h = IntPtr.Zero; List<Buf> bufs = new List<Buf>(); using (AutoResetEvent ev = new AutoResetEvent(false)) try
            {
                Fmt f = new Fmt(); f.tag = 1; f.ch = (short)d.Ch; f.rate = d.Rate; f.bits = 16; f.align = (short)(d.Ch * 2); f.bytes = d.Rate * f.align; Check(waveOutOpen(out h, Find(id, false), ref f, ev.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x50000), "The sound could not be played");
                int size = d.Rate / 50 * f.align, idle = 0; for (int i = 0; i < 4; i++) { Buf b = New(size); bufs.Add(b); Check(waveOutPrepareHeader(h, b.H, HS), "Output"); } byte[] x = new byte[size]; int at = 0;
                while (!stop())
                {
                    Buf b = bufs.FirstOrDefault(q => !q.Queued); if (at >= d.Data.Length && bufs.All(q => !q.Queued)) return;
                    if (b == null || at >= d.Data.Length) { if (ev.WaitOne(100)) idle = 0; else if (++idle > 25) throw new Exception("The sound device is not responding. If it belongs to Voicemeeter, check that Voicemeeter is running."); continue; }
                    int n = Math.Min(size, d.Data.Length - at); double g = gain(); for (int i = 0; i + 1 < n; i += 2) { double z = BitConverter.ToInt16(d.Data, at + i) * g; if (g > 1) z = Tap.Soft((float)(z / 32768)) * 32767; int v = (int)Math.Max(-32768, Math.Min(32767, z)); x[i] = (byte)v; x[i + 1] = (byte)(v >> 8); } Marshal.Copy(x, 0, b.Data, n); Marshal.WriteInt32(b.H, LenAt, n); Check(waveOutWrite(h, b.H, HS), "The sound device stopped"); at += n; if (loop && at >= d.Data.Length) at = 0;
                }
            }
            finally { if (h != IntPtr.Zero) { waveOutReset(h); foreach (Buf b in bufs) waveOutUnprepareHeader(h, b.H, HS); waveOutClose(h); } foreach (Buf b in bufs) Free(b); }
        }
        /// Records a mic for a moment, in memory.
        public static Pcm Listen(string id, double seconds)
        {
            IntPtr h = IntPtr.Zero; Buf b = null; using (AutoResetEvent ev = new AutoResetEvent(false)) try
            {
                Fmt f = new Fmt(); int e = 0, dev = Find(id, true); foreach (short ch in new short[] { 2, 1 }) { f.tag = 1; f.ch = ch; f.rate = Rate; f.bits = 16; f.align = (short)(ch * 2); f.bytes = Rate * f.align; e = waveInOpen(out h, dev, ref f, ev.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x50000); if (e == 0) break; h = IntPtr.Zero; } Check(e, "The microphone could not be opened");
                b = New((int)(Rate * seconds) * f.align); Check(waveInPrepareHeader(h, b.H, HS), "Microphone"); Check(waveInAddBuffer(h, b.H, HS), "Microphone"); Check(waveInStart(h), "Microphone"); DateTime end = DateTime.UtcNow.AddSeconds(seconds + 1.5); while (!b.Done && DateTime.UtcNow < end) ev.WaitOne(50); waveInReset(h); byte[] d = new byte[Marshal.ReadInt32(b.H, RecAt)]; Marshal.Copy(b.Data, d, 0, d.Length); return new Pcm { Data = d, Rate = Rate, Ch = f.ch };
            }
            finally { if (h != IntPtr.Zero) { waveInReset(h); if (b != null) waveInUnprepareHeader(h, b.H, HS); waveInClose(h); } if (b != null) Free(b); }
        }
        void Send(IntPtr h, List<Buf> outs, byte[] d, int n) { Buf b = outs.FirstOrDefault(x => !x.Queued); if (b == null) return; Marshal.Copy(d, 0, b.Data, n); Marshal.WriteInt32(b.H, LenAt, n); Check(waveOutWrite(h, b.H, HS), "The output stopped"); Interlocked.Add(ref played, n / 4); }
        void Level(byte[] d, int n) { int m = 0; for (int i = 0; i + 1 < n; i += 2) m = Math.Max(m, Math.Abs((int)BitConverter.ToInt16(d, i))); level = m / 32768f; silentMs = m == 0 ? Math.Min(100000, silentMs + 10) : 0; }
        public static void Scale(byte[] d, int n, float v) { for (int i = 0; i + 1 < n; i += 2) { short s = (short)(BitConverter.ToInt16(d, i) * v); d[i] = (byte)s; d[i + 1] = (byte)(s >> 8); } }
    }
}
