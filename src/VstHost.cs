using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ApoStudio
{
    /// Minimal VST2 host. Runs in its own process (--vst), so a crashing plugin cannot take the editor down.
    public class VstEffect : IDisposable
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr HostCb(IntPtr e, int op, int idx, IntPtr val, IntPtr ptr, float opt);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Entry(HostCb cb);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Dispatch(IntPtr e, int op, int idx, IntPtr val, IntPtr ptr, float opt);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void SetP(IntPtr e, int i, float v);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate float GetP(IntPtr e, int i);
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryEx(string f, IntPtr z, uint flags);
        [DllImport("kernel32", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr h, string n);

        readonly IntPtr e; readonly Dispatch disp; readonly SetP setP; readonly GetP getP; readonly HostCb cb; readonly IntPtr dirPtr;
        public readonly int NumParams; public readonly bool Chunks, HasEditor;
        public Action<int, int> Resize; bool open;

        public VstEffect(string path)
        {
            IntPtr h = LoadLibraryEx(path, IntPtr.Zero, 8);
            if (h == IntPtr.Zero) throw new Exception("Windows could not load this plugin (error " + Marshal.GetLastWin32Error() + "). It may be 32-bit or missing a file it needs.");
            IntPtr f = GetProcAddress(h, "VSTPluginMain"); if (f == IntPtr.Zero) f = GetProcAddress(h, "main");
            if (f == IntPtr.Zero) throw new Exception("This file is not a VST2 plugin. Equalizer APO only supports 64-bit VST2.");
            dirPtr = Marshal.StringToHGlobalAnsi(Path.GetDirectoryName(path)); cb = Host;
            e = ((Entry)Marshal.GetDelegateForFunctionPointer(f, typeof(Entry)))(cb);
            if (e == IntPtr.Zero || Marshal.ReadInt32(e) != 0x56737450) throw new Exception("The plugin refused to start.");
            disp = (Dispatch)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(e, 8), typeof(Dispatch));
            setP = (SetP)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(e, 24), typeof(SetP));
            getP = (GetP)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(e, 32), typeof(GetP));
            NumParams = Marshal.ReadInt32(e, 44); int flags = Marshal.ReadInt32(e, 56); HasEditor = (flags & 1) != 0; Chunks = (flags & 32) != 0;
            D(0); D(10, 0, 0, 0, 48000f); D(11, 0, 512); D(12, 0, 1);
        }
        IntPtr D(int op, int idx = 0, long val = 0, long ptr = 0, float opt = 0) { return disp(e, op, idx, new IntPtr(val), new IntPtr(ptr), opt); }

        IntPtr Host(IntPtr eff, int op, int idx, IntPtr val, IntPtr ptr, float opt)
        {
            switch (op)
            {
                case 1: return new IntPtr(2400);
                case 15: if (Resize != null) Resize(idx, val.ToInt32()); return new IntPtr(1);
                case 16: return new IntPtr(48000);
                case 17: return new IntPtr(512);
                case 23: return new IntPtr(1);
                case 32: Put(ptr, "APO Studio"); return new IntPtr(1);
                case 33: Put(ptr, "APO Studio"); return new IntPtr(1);
                case 34: return new IntPtr(1000);
                case 37: string s = Marshal.PtrToStringAnsi(ptr); return new IntPtr(s == "sizeWindow" ? 1 : 0);
                case 38: return new IntPtr(1);
                case 41: return dirPtr;
                default: return IntPtr.Zero;
            }
        }
        static void Put(IntPtr p, string s) { byte[] b = Encoding.ASCII.GetBytes(s + "\0"); Marshal.Copy(b, 0, p, b.Length); }
        string S(int op, int idx = 0)
        {
            IntPtr p = Marshal.AllocHGlobal(1024);
            try { Marshal.Copy(new byte[1024], 0, p, 1024); D(op, idx, 0, p.ToInt64()); return (Marshal.PtrToStringAnsi(p) ?? "").Trim(); } finally { Marshal.FreeHGlobal(p); }
        }
        public string Name { get { string v = S(47), n = S(45); return (v + " " + n).Trim(); } }
        public string ParamName(int i) { return S(8, i); }
        public string ParamText(int i) { return (S(7, i) + " " + S(6, i)).Trim(); }
        public float this[int i] { get { return getP(e, i); } set { setP(e, i, value); } }

        /// The text APO stores after "Library x": ChunkData, or name/value pairs.
        public string Save()
        {
            if (Chunks)
            {
                IntPtr pp = Marshal.AllocHGlobal(8);
                try
                {
                    Marshal.WriteInt64(pp, 0); int n = D(23, 1, 0, pp.ToInt64()).ToInt32(); IntPtr data = Marshal.ReadIntPtr(pp);
                    if (n <= 0 || data == IntPtr.Zero) return "";
                    byte[] b = new byte[n]; Marshal.Copy(data, b, 0, n); return "ChunkData \"" + Convert.ToBase64String(b) + "\"";
                }
                finally { Marshal.FreeHGlobal(pp); }
            }
            return string.Join(" ", Enumerable.Range(0, NumParams).Select(i => VstSpec.Quote(ParamName(i)) + " " + this[i].ToString("G6", Num.C)));
        }
        public void Load(string rest)
        {
            Match m = Regex.Match(rest, "^ChunkData\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                byte[] b = Convert.FromBase64String(m.Groups[1].Value); if (b.Length == 0) return;
                IntPtr p = Marshal.AllocHGlobal(b.Length); Marshal.Copy(b, 0, p, b.Length);
                D(24, 1, b.Length, p.ToInt64()); Marshal.FreeHGlobal(p); return;
            }
            Dictionary<string, int> names = new Dictionary<string, int>(); for (int i = NumParams - 1; i >= 0; i--) names[ParamName(i)] = i;
            foreach (Match x in Regex.Matches(rest, "(?:\"([^\"]*)\"|(\\S+))\\s+([-+0-9.eE]+)"))
            {
                int i; float v; string n = x.Groups[1].Success ? x.Groups[1].Value : x.Groups[2].Value;
                if (names.TryGetValue(n, out i) && float.TryParse(x.Groups[3].Value, System.Globalization.NumberStyles.Float, Num.C, out v)) this[i] = v;
            }
        }
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Process(IntPtr e, IntPtr[] i, IntPtr[] o, int n);
        /// Sends sound through, in place. Only for plugins with up to two inputs and outputs.
        public void Play(float[] a, float[] b, int block)
        {
            IntPtr f = Marshal.ReadIntPtr(e, 120); if (f == IntPtr.Zero || Marshal.ReadInt32(e, 48) > 2 || Marshal.ReadInt32(e, 52) > 2) throw new InvalidDataException("This plugin cannot be used here."); Process go = (Process)Marshal.GetDelegateForFunctionPointer(f, typeof(Process)); IntPtr m = Marshal.AllocHGlobal(block * 16); IntPtr[] x = { m, m + block * 4 }, y = { m + block * 8, m + block * 12 };
            try { for (int at = 0; at < a.Length; at += block) { int n = Math.Min(block, a.Length - at); Marshal.Copy(a, at, x[0], n); Marshal.Copy(b, at, x[1], n); go(e, x, y, n); Marshal.Copy(y[0], a, at, n); Marshal.Copy(y[1], b, at, n); } } finally { Marshal.FreeHGlobal(m); }
        }
        public Size EditorSize()
        {
            IntPtr pp = Marshal.AllocHGlobal(8);
            try { Marshal.WriteInt64(pp, 0); D(13, 0, 0, pp.ToInt64()); IntPtr r = Marshal.ReadIntPtr(pp); if (r == IntPtr.Zero) return Size.Empty; return new Size(Marshal.ReadInt16(r, 6) - Marshal.ReadInt16(r, 2), Marshal.ReadInt16(r, 4) - Marshal.ReadInt16(r, 0)); }
            finally { Marshal.FreeHGlobal(pp); }
        }
        public void OpenEditor(IntPtr hwnd) { D(14, 0, 0, hwnd.ToInt64()); open = true; }
        public void Idle() { D(19); }
        public void Dispose() { if (open) { open = false; D(15); } D(12, 0, 0); D(1); }
    }

    /// Plugin window. Protocol: settings arrive on stdin; "SET <settings>" lines go to stdout.
    public class VstForm : Form
    {
        readonly VstEffect fx; readonly string original; string sent; readonly CheckBox live; readonly Panel host, stage = new Panel(); readonly Timer timer = new Timer(); int ticks;
        readonly TextWriter outp;

        public VstForm(string path, string settings, bool auto, TextWriter outp)
        {
            this.outp = outp; Color bg = Color.FromArgb(32, 32, 32), fg = Color.FromArgb(235, 235, 235);
            BackColor = bg; ForeColor = fg; Font = new Font("Segoe UI", 9f); StartPosition = FormStartPosition.CenterScreen; MaximizeBox = false; FormBorderStyle = FormBorderStyle.FixedSingle;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (ArgumentException) { }
            fx = new VstEffect(path); if (settings != "") fx.Load(settings);
            original = settings; sent = fx.Save();
            string n = fx.Name; Text = n == "" ? Path.GetFileNameWithoutExtension(path) : n;
            FlowLayoutPanel bar = new FlowLayoutPanel(); bar.Dock = DockStyle.Bottom; bar.Height = 42; bar.FlowDirection = FlowDirection.RightToLeft; bar.WrapContents = false; bar.Padding = new Padding(4);
            bar.Controls.Add(Btn("Cancel", delegate { Send(original); sent = null; done = true; Close(); }));
            bar.Controls.Add(Btn("OK", delegate { Close(); }));
            live = new CheckBox(); live.Text = "Apply while I tweak"; live.Checked = auto; live.AutoSize = true; live.Margin = new Padding(6, 9, 12, 0); bar.Controls.Add(live);
            host = new Panel(); host.Dock = DockStyle.Fill; stage.Dock = DockStyle.Fill; Controls.Add(stage); Controls.Add(bar); stage.Controls.Add(host);
            HandleCreated += delegate { int on = 1; DwmSetWindowAttribute(Handle, 20, ref on, 4); };
            if (!fx.HasEditor) Sliders();
            Shown += delegate
            {
                if (fx.HasEditor)
                {
                    Fit(fx.EditorSize()); fx.Resize = delegate(int w, int h) { Fit(new Size(w, h)); };
                    fx.OpenEditor(host.Handle); Fit(fx.EditorSize()); CenterToScreen();
                }
                Activate(); timer.Interval = 30; timer.Start();
            };
            timer.Tick += delegate { if (fx.HasEditor) fx.Idle(); if (++ticks % 12 == 0 && live.Checked) Push(); };
            FormClosing += delegate { timer.Stop(); if (!done) Push(); fx.Dispose(); };
        }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);
        bool done;
        Button Btn(string t, EventHandler h) { Button b = new Button(); b.Text = t; b.Width = 84; b.Height = 28; b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderColor = Color.FromArgb(90, 90, 90); b.Click += h; return b; }
        void Fit(Size s) { if (s.Width <= 0 || s.Height <= 0) return; ClientSize = new Size(Math.Max(s.Width, 300), s.Height + 42); host.Dock = DockStyle.None; host.SetBounds((ClientSize.Width - s.Width) / 2, 0, s.Width, s.Height); }
        void Push() { string s = fx.Save(); if (s != sent) { sent = s; Send(s); } }
        void Send(string s) { try { outp.WriteLine("SET " + s); outp.Flush(); } catch (System.IO.IOException) { } } // the main window is gone
        void Sliders()
        {
            host.AutoScroll = true; TableLayoutPanel t = new TableLayoutPanel(); t.AutoSize = true; t.ColumnCount = 3; host.Controls.Add(t);
            for (int i = 0; i < fx.NumParams; i++)
            {
                int k = i; Label a = new Label(), v = new Label(); a.Text = fx.ParamName(i); a.Width = 130; a.Margin = v.Margin = new Padding(8, 8, 4, 0); v.Text = fx.ParamText(i); v.Width = 90;
                TrackBar s = new TrackBar(); s.Maximum = 1000; s.TickStyle = TickStyle.None; s.Width = 240; s.Height = 30; s.Value = (int)(Math.Max(0, Math.Min(1, fx[i])) * 1000);
                s.Scroll += delegate { fx[k] = s.Value / 1000f; v.Text = fx.ParamText(k); };
                t.Controls.Add(a, 0, i); t.Controls.Add(s, 1, i); t.Controls.Add(v, 2, i);
            }
            ClientSize = new Size(520, Math.Min(600, 34 * Math.Max(3, fx.NumParams) + 60));
        }

        public static int Run(string path, bool auto)
        {
            TextWriter o = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)); string rest = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false)).ReadToEnd().Trim();
            Application.EnableVisualStyles();
            try { Application.Run(new VstForm(path, rest, auto, o)); return 0; }
            catch (Exception ex) { o.WriteLine("ERR " + ex.Message.Replace("\r", "").Replace("\n", " ")); o.Flush(); return 1; }
        }
    }
}
