using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace ApoStudio
{
    /// Counts the frames each program shows, using the events Windows' graphics system reports (the same source as PresentMon). It never touches the game itself.
    public class Frames : IDisposable
    {
        public static readonly Guid Dxgi = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9"), D3D9 = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9");
        delegate void OnEvent(IntPtr rec);
        [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern int StartTraceW(out ulong h, string name, IntPtr p); [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern int ControlTraceW(ulong h, string name, IntPtr p, int code);
        [DllImport("advapi32")] static extern int EnableTraceEx2(ulong h, ref Guid g, int code, byte level, ulong any, ulong all, int timeout, IntPtr p); [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)] static extern ulong OpenTraceW(IntPtr f); [DllImport("advapi32")] static extern int ProcessTrace(ulong[] h, int n, IntPtr a, IntPtr b); [DllImport("advapi32")] static extern int CloseTrace(ulong h);
        ulong session, reader; readonly string name; readonly string file; OnEvent keep; Thread thread; readonly Dictionary<string, List<long>> seen = new Dictionary<string, List<long>>(); public int Total;

        static IntPtr Props(string file) // EVENT_TRACE_PROPERTIES, then room for both names
        {
            const int head = 120, room = 1024; int size = head + room * 2; IntPtr p = Marshal.AllocHGlobal(size); for (int i = 0; i < size; i += 4) Marshal.WriteInt32(p, i, 0); Marshal.WriteInt32(p, 0, size); Marshal.WriteInt32(p, 40, 1); Marshal.WriteInt32(p, 44, 0x20000); Marshal.WriteInt32(p, 48, 64); Marshal.WriteInt32(p, 52, 8); Marshal.WriteInt32(p, 56, 32); Marshal.WriteInt32(p, 68, 1); Marshal.WriteInt32(p, 116, head);
            if (file == null) Marshal.WriteInt32(p, 64, 0x100); // real time
            else { byte[] g = Guid.NewGuid().ToByteArray(); Marshal.Copy(g, 0, new IntPtr(p.ToInt64() + 24), 16); Marshal.WriteInt32(p, 64, 0x20800 | 1); Marshal.WriteInt32(p, 112, head + room); byte[] f = System.Text.Encoding.Unicode.GetBytes(file); Marshal.Copy(f, 0, new IntPtr(p.ToInt64() + head + room), f.Length); } // own process only, into a file: used by the tests because it needs no permission
            return p;
        }
        public Frames(string name, string file = null)
        {
            this.name = name; this.file = file; IntPtr p = Props(file); if (file == null) { ControlTraceW(0, name, p, 1); Marshal.FreeHGlobal(p); p = Props(null); } int e = StartTraceW(out session, name, p); Marshal.FreeHGlobal(p); if (e != 0) throw new System.ComponentModel.Win32Exception(e);
            foreach (Guid g in new[] { Dxgi, D3D9 }) { Guid x = g; EnableTraceEx2(session, ref x, 1, 5, x == Dxgi ? 2UL : 0, 0, 0, IntPtr.Zero); } if (file == null) { thread = new Thread(() => Read()); thread.IsBackground = true; thread.Priority = ThreadPriority.AboveNormal; thread.Start(); }
        }
        public void EndSession() { if (session == 0) return; IntPtr p = Props(file); ControlTraceW(session, null, p, 1); Marshal.FreeHGlobal(p); session = 0; }
        /// Reads events until the session ends.
        public void Read()
        {
            IntPtr f = Marshal.AllocHGlobal(448), n = Marshal.StringToHGlobalUni(file ?? name); for (int i = 0; i < 448; i += 4) Marshal.WriteInt32(f, i, 0); Marshal.WriteIntPtr(f, file != null ? 0 : 8, n); Marshal.WriteInt32(f, 28, 0x10000000 | (file == null ? 0x100 : 0)); keep = Got; Marshal.WriteIntPtr(f, 424, Marshal.GetFunctionPointerForDelegate(keep));
            reader = OpenTraceW(f); if (reader != ulong.MaxValue) ProcessTrace(new[] { reader }, 1, IntPtr.Zero, IntPtr.Zero); if (reader != ulong.MaxValue) CloseTrace(reader); Marshal.FreeHGlobal(f); Marshal.FreeHGlobal(n);
        }
        void Got(IntPtr r)
        {
            int id = (ushort)Marshal.ReadInt16(r, 40), a = Marshal.ReadInt32(r, 24); bool dx = a == unchecked((int)0xCA11C036), d9 = a == 0x783ACA0A; if (!(dx && (id == 42 || id == 55)) && !(d9 && id == 1)) return; int pid = Marshal.ReadInt32(r, 12), len = (ushort)Marshal.ReadInt16(r, 86); IntPtr u = Marshal.ReadIntPtr(r, 96); long chain = 0; if (len >= 12) { chain = Marshal.ReadInt64(u); if (dx && (Marshal.ReadInt32(u, 8) & 1) != 0) return; } // a test, not a shown frame
            string k = pid + ":" + chain; lock (seen) { List<long> l; if (!seen.TryGetValue(k, out l)) seen[k] = l = new List<long>(); l.Add(Stopwatch.GetTimestamp()); Total++; }
        }
        /// Frames in the last second for each process; a program with several surfaces counts its busiest one.
        public Dictionary<int, int> PerSecond() { long from = Stopwatch.GetTimestamp() - Stopwatch.Frequency; Dictionary<int, int> r = new Dictionary<int, int>(); lock (seen) foreach (string k in seen.Keys.ToList()) { List<long> l = seen[k]; l.RemoveAll(x => x < from); if (l.Count == 0) { seen.Remove(k); continue; } int pid = int.Parse(k.Split(':')[0]), old; r.TryGetValue(pid, out old); r[pid] = Math.Max(old, l.Count); } return r; }
        public void Dispose() { EndSession(); if (thread != null) thread.Join(2000); }

        // ---- helper process: runs with permission, shares only a small table of numbers ----
        const int Max = 128; static string Table(int owner) { return @"Local\ApoStudioFps" + owner; }
        public static MemoryMappedFile Share() { return MemoryMappedFile.CreateOrOpen(Table(Process.GetCurrentProcess().Id), 16 + Max * 8); }
        public static void Write(MemoryMappedViewAccessor v, Dictionary<int, int> f) { int i = 0; foreach (KeyValuePair<int, int> x in f.OrderByDescending(q => q.Value).Take(Max)) { v.Write(16 + i * 8, x.Key); v.Write(20 + i * 8, x.Value); i++; } v.Write(0, i); v.Write(8, v.ReadInt32(8) + 1); }
        public static Dictionary<int, int> Load(MemoryMappedViewAccessor v) { Dictionary<int, int> r = new Dictionary<int, int>(); int n = Math.Min(Max, Math.Max(0, v.ReadInt32(0))); for (int i = 0; i < n; i++) r[v.ReadInt32(16 + i * 8)] = v.ReadInt32(20 + i * 8); return r; }
        public static int Helper(int owner)
        {
            try { using (Process p = Process.GetProcessById(owner)) using (MemoryMappedFile m = MemoryMappedFile.OpenExisting(Table(owner))) using (MemoryMappedViewAccessor v = m.CreateViewAccessor()) using (Frames f = new Frames("APO Studio FPS")) { while (v.ReadInt32(4) == 0 && !p.WaitForExit(500)) Write(v, f.PerSecond()); } return 0; }
            catch (System.ComponentModel.Win32Exception ex) { return ex.NativeErrorCode == 5 ? 5 : 1; } catch (Exception) { return 1; }
        }
    }

    /// The number in the corner of the screen.
    public class FpsCounter : IDisposable
    {
        [DllImport("user32")] static extern IntPtr GetForegroundWindow(); [DllImport("user32")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid); [DllImport("user32")] static extern int GetWindowLong(IntPtr h, int i); [DllImport("user32")] static extern int SetWindowLong(IntPtr h, int i, int v); [DllImport("user32")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, int f);
        public static readonly string[] Corners = { "Top left", "Top right", "Bottom left", "Bottom right" }; readonly MainWindow w; readonly DispatcherTimer t = new DispatcherTimer(); Window win; TextBlock text; MemoryMappedFile share; MemoryMappedViewAccessor view; Process helper; public bool On { get; private set; } public event Action Changed;
        public FpsCounter(MainWindow w) { this.w = w; t.Interval = TimeSpan.FromMilliseconds(500); t.Tick += delegate { Tick(); }; }
        public void Toggle()
        {
            if (On) { Stop(); return; } if (!Env.TestConfig && (DateTime.UtcNow - off).TotalSeconds < 1) { w.Say("One moment, the FPS counter is still closing."); return; } if (!Env.TestConfig)
            {
                share = Frames.Share(); view = share.CreateViewAccessor(); view.Write(4, 0); view.Write(0, 0); try { helper = Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--fps " + Process.GetCurrentProcess().Id) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }); }
                catch (System.ComponentModel.Win32Exception) { Free(); w.Say("The FPS counter needs your permission to read frame rates.", true); return; }
            }
            On = true; Look(); t.Start(); if (Changed != null) Changed();
        }
        void Free() { if (view != null) { view.Write(4, 1); view.Dispose(); view = null; } if (share != null) { share.Dispose(); share = null; } if (helper != null) { helper.Dispose(); helper = null; } }
        DateTime off; public void Stop() { off = DateTime.UtcNow; t.Stop(); Free(); On = false; if (win != null) { win.Close(); win = null; } if (Changed != null) Changed(); }
        public void Dispose() { Stop(); }
        public void Look()
        {
            if (!On || Env.TestConfig) return; if (win == null)
            {
                win = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = System.Windows.Media.Brushes.Transparent, ShowActivated = false, ShowInTaskbar = false, Topmost = true, Focusable = false, IsHitTestVisible = false, SizeToContent = SizeToContent.WidthAndHeight, Title = "APO Studio FPS", WindowStartupLocation = WindowStartupLocation.Manual }; text = Ui.Text("– FPS", "Accent", 18, true); Border b = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(9, 4, 9, 4), Child = text, Opacity = 0.88 }; b.Res(Border.BackgroundProperty, "Solid"); win.Content = b;
                win.SourceInitialized += delegate { IntPtr h = new WindowInteropHelper(win).Handle; SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x20 | 0x80 | 0x08000000); }; win.SizeChanged += delegate { Place(); }; win.Show();
            }
            text.FontSize = w.S.FpsSize; Place();
        }
        void Place() { if (win == null) return; string c = w.S.FpsCorner; double sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight; win.Left = c.EndsWith("right") ? sw - win.ActualWidth - 12 : 12; win.Top = c.StartsWith("Bottom") ? sh - win.ActualHeight - 12 : 12; }
        void Tick()
        {
            if (view == null || win == null) return; bool gone = false; int code = 0; try { gone = helper != null && helper.HasExited; if (gone) code = helper.ExitCode; } catch (System.ComponentModel.Win32Exception) { } catch (InvalidOperationException) { }
            if (gone) { Stop(); w.Say(code == 5 ? "Windows did not allow reading frame rates." : "The FPS counter stopped. Turn it on again to restart it.", true); return; }
            int pid, n; GetWindowThreadProcessId(GetForegroundWindow(), out pid); text.Text = Frames.Load(view).TryGetValue(pid, out n) ? n + " FPS" : "– FPS"; SetWindowPos(new WindowInteropHelper(win).Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13); // stay above a game that made itself topmost
        }
    }
}
