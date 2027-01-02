using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace ApoStudio
{
    /// One shortcut: Windows modifier flags (1 Alt, 2 Ctrl, 4 Shift, 8 Win) and a virtual key. Saved as "mods,key".
    public class Combo
    {
        // Windows' own names for these are unclear ("6" for ], "Next" for Page Down).
        static readonly Dictionary<int, string> names = new Dictionary<int, string> { { 8, "Backspace" }, { 13, "Enter" }, { 33, "Page Up" }, { 34, "Page Down" }, { 44, "Print Screen" }, { 93, "Menu" }, { 106, "Num *" }, { 107, "Num +" }, { 109, "Num -" }, { 110, "Num ." }, { 111, "Num /" }, { 145, "Scroll Lock" }, { 186, ";" }, { 187, "=" }, { 188, "," }, { 189, "-" }, { 190, "." }, { 191, "/" }, { 192, "`" }, { 219, "[" }, { 220, "\\" }, { 221, "]" }, { 222, "'" } };
        public int Mods, Vk; public override string ToString() { return Mods + "," + Vk; }
        public static Combo Parse(string s) { int m, v; string[] p = (s ?? "").Split(','); return p.Length == 2 && int.TryParse(p[0], out m) && int.TryParse(p[1], out v) && v > 0 && v < 255 ? new Combo { Mods = m & 15, Vk = v } : null; }
        public string Label { get { string n; if (Vk >= 0x30 && Vk <= 0x39) n = ((char)Vk).ToString(); else if (Vk >= 0x60 && Vk <= 0x69) n = "Num " + (Vk - 0x60); else if (!names.TryGetValue(Vk, out n)) n = KeyInterop.KeyFromVirtualKey(Vk).ToString(); return ((Mods & 2) != 0 ? "Ctrl + " : "") + ((Mods & 1) != 0 ? "Alt + " : "") + ((Mods & 4) != 0 ? "Shift + " : "") + ((Mods & 8) != 0 ? "Win + " : "") + n; } }
        /// Keys people type with need Ctrl, Alt or Win, or typing anywhere would trigger them.
        public bool Safe { get { return (Mods & 11) != 0 || (Vk >= 0x70 && Vk <= 0x87) || (Vk >= 0x60 && Vk <= 0x6F) || Vk == 0x13 || Vk == 0x91 || Vk == 0x2D || Vk == 0x21 || Vk == 0x22 || Vk == 0x23 || Vk == 0x24 || (Vk >= 0xA6 && Vk <= 0xB7); } }
    }

    /// Global hotkeys, hold to pack, on-screen message and tray icon.
    public class Quick : IDisposable
    {
        public static readonly string[][] Actions = { new[] { "panic", "Panic", "Stops every sound and song, turns packing off and brings your normal voice back" }, new[] { "hold", "Hold to pack", "Super loud only while you hold the key" }, new[] { "pack", "Packing on or off", "" }, new[] { "mute", "Mute or unmute my mic", "Uses your default mic" }, new[] { "vox:Deep", "Voice changer: Deep", "Hold the key, let go for your normal voice. You can change that on the Audio page" }, new[] { "vox:Monster", "Voice changer: Monster", "" }, new[] { "vox:High", "Voice changer: High", "" }, new[] { "vox:Robot", "Voice changer: Robot", "" }, new[] { "vox:Radio", "Voice changer: Radio", "" }, new[] { "voice", "Next voice style", "Turns sound effects on if they are off" }, new[] { "fx", "Sound effects on or off", "" }, new[] { "preset", "Next of my presets", "Switches between the files your config.txt includes" }, new[] { "random", "Play a random sound", "From your soundboard" }, new[] { "folder", "Next sound folder", "The same key can play a different sound in each folder" }, new[] { "clipthat", "Clip that", "Saves the last seconds you heard as a sound. Turn it on at the Soundboard page first" }, new[] { "say", "Say the text again", "What you typed under Text to speech" }, new[] { "mini", "Mini mixer", "A small window with app volumes on top of your game" }, new[] { "easy", "Next simple preset", "Bass, Clear, Gaming and more" }, new[] { "music:play", "Play or pause music", "Spotify or another player" }, new[] { "music:next", "Next song", "" }, new[] { "music:prev", "Previous song", "" }, new[] { "song:play", "Play or pause my songs", "Your own files on the Soundboard page" }, new[] { "song:next", "Next of my songs", "" }, new[] { "song:prev", "Previous of my songs", "" }, new[] { "skip", "Skip in the queue", "Ends this sound and starts the next one" }, new[] { "music:mic", "Music in my mic", "Friends hear your music too" }, new[] { "keys", "Sound mode on or off", "Lets single letters and numbers on the Soundboard keyboard work" }, new[] { "fps", "FPS counter on or off", "Windows asks for permission each time you turn it on" } };
        public bool Single { get; private set; } public void SetSingle(bool on) { Single = on; Register(); }
        /// Short name of anything a key can do.
        public string Describe(string id)
        {
            string[] a = Actions.FirstOrDefault(x => x[0] == id); if (a != null) return a[1]; if (id == "stopclips") return "Stop all sounds"; if (id.StartsWith("clip:")) { Clip c = w.S.Clips.FirstOrDefault(x => x.Id == id.Substring(5)); return c == null ? "Removed sound" : c.Name; } if (id.StartsWith("set:")) return ToolsFile.Label(id.Substring(4)); if (id.StartsWith("easy:")) return id.Substring(5); if (id.StartsWith("mine:")) { MicVoice v = w.S.Voices.FirstOrDefault(x => x.Key == id); return v == null ? "Removed voice" : "My voice: " + v.Name; }
            string[] p = id.Split(':'); return p.Length == 3 && p[0] == "app" ? MixPage.Label(p[1]) + (p[2] == "mute" ? ": mute" : p[2] == "eq" ? ": EQ" : ": in my mic") : id;
        }
        [DllImport("user32")] static extern bool RegisterHotKey(IntPtr h, int id, int mods, int vk); [DllImport("user32")] static extern bool UnregisterHotKey(IntPtr h, int id); [DllImport("user32")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32")] static extern int GetWindowLong(IntPtr h, int i); [DllImport("user32")] static extern int SetWindowLong(IntPtr h, int i, int v);
        public static Action<KeyEventArgs> Capture; public static bool Held;
        readonly MainWindow w; readonly HwndSource src; readonly Dictionary<int, string> ids = new Dictionary<int, string>(); readonly DispatcherTimer hold = new DispatcherTimer(DispatcherPriority.Send), voxT = new DispatcherTimer(DispatcherPriority.Send), popT = new DispatcherTimer(), osdT = new DispatcherTimer(), packT = new DispatcherTimer(); int holdVk, voxVk; bool dirty; WF.NotifyIcon tray; Window osd; TextBlock osdText;
        public readonly HashSet<string> Failed = new HashSet<string>();

        public Quick(MainWindow w)
        {
            this.w = w; HwndSourceParameters p = new HwndSourceParameters("APO Studio keys"); p.ParentWindow = new IntPtr(-3); p.WindowStyle = 0; src = new HwndSource(p); src.AddHook(Hook);
            hold.Interval = TimeSpan.FromMilliseconds(15); hold.Tick += delegate { if (Held && (GetAsyncKeyState(holdVk) & 0x8000) == 0) { Held = false; dirty = true; } if (dirty) Push(); if (!Held && !dirty) { hold.Stop(); Osd(w.S.Audio.Packing ? "Packing still on" : "Packing off", false); } };
            voxT.Interval = TimeSpan.FromMilliseconds(15); voxT.Tick += delegate { if ((GetAsyncKeyState(voxVk) & 0x8000) != 0) return; voxT.Stop(); Vox.Set(w, ""); VoiceSaid(); }; popT.Interval = TimeSpan.FromSeconds(2); popT.Tick += delegate { SongLook(); }; popT.Start();
            osdT.Interval = TimeSpan.FromSeconds(1.3); osdT.Tick += delegate { osdT.Stop(); if (osd != null) osd.Hide(); }; packT.Tick += delegate { packT.Stop(); if (w.S.Audio.Packing) Do("pack"); }; PackTimer(); Register(); Tray();
        }
        /// (Re)starts the countdown that turns packing off by itself.
        public void PackTimer() { packT.Stop(); AudioTools t = w.S.Audio; if (t.Packing && t.PackOff > 0) { packT.Interval = TimeSpan.FromSeconds(t.PackOff); packT.Start(); } }
        Combo Key(string a) { string s; return w.S.Hot.TryGetValue(a, out s) ? Combo.Parse(s) : null; }
        public string Label(string a) { Combo c = Key(a); return c == null ? "Not set" : c.Label; }
        public void Set(string a, Combo c) { foreach (string k in w.S.Hot.Where(x => c != null && x.Value == c.ToString() && !Share(x.Key, a)).Select(x => x.Key).ToList()) w.S.Hot.Remove(k); if (c == null) w.S.Hot.Remove(a); else w.S.Hot[a] = c.ToString(); Register(); w.SaveSettings(); }
        /// Two sounds in different folders may use the same key; the open folder decides which one plays.
        public bool Share(string a, string b) { if (a == b || !a.StartsWith("clip:") || !b.StartsWith("clip:")) return false; Clip x = w.S.Clips.FirstOrDefault(c => "clip:" + c.Id == a), y = w.S.Clips.FirstOrDefault(c => "clip:" + c.Id == b); return x != null && y != null && x.Folder != y.Folder; }
        /// What a key does right now.
        public string Who(string combo)
        {
            List<string> all = w.S.Hot.Where(x => x.Value == combo).Select(x => x.Key).ToList(); if (all.Count < 2) return all.FirstOrDefault(); Func<string, string> at = id => { Clip c = w.S.Clips.FirstOrDefault(x => "clip:" + x.Id == id); return c == null ? null : c.Folder; }; return all.FirstOrDefault(x => at(x) == w.S.Folder) ?? all.FirstOrDefault(x => at(x) == "") ?? all[0];
        }
        public void Unregister() { foreach (int i in ids.Keys) UnregisterHotKey(src.Handle, i); ids.Clear(); }
        public void Register()
        {
            Unregister(); Failed.Clear(); int id = 1; const int NoRepeat = 0x4000; List<KeyValuePair<string, Combo>> all = w.S.Hot.Values.Distinct().Select(a => new KeyValuePair<string, Combo>(a, Combo.Parse(a))).Where(x => x.Value != null && (Single || x.Value.Safe)).ToList(); HashSet<string> taken = new HashSet<string>();
            foreach (KeyValuePair<string, Combo> k in all) { if (RegisterHotKey(src.Handle, id, k.Value.Mods | NoRepeat, k.Value.Vk)) ids[id] = k.Key; else { taken.Add(k.Key); foreach (string a in w.S.Hot.Where(x => x.Value == k.Key).Select(x => x.Key)) Failed.Add(a); } id++; }
            // A plain key should still work while Shift (sprint) or Ctrl (crouch) is held in a game.
            foreach (KeyValuePair<string, Combo> k in all) if (k.Value.Mods == 0 && k.Value.Safe && !taken.Contains(k.Key)) foreach (int m in new[] { 4, 2, 6 }) { if (RegisterHotKey(src.Handle, id, m | NoRepeat, k.Value.Vk)) ids[id] = k.Key; id++; }
            bool keys = Key("hold") != null || Key("pack") != null; if (keys != w.S.Audio.PackKeys) { w.S.Audio.PackKeys = keys; w.Dispatcher.BeginInvoke((Action)(() => w.AudioTab().Commit())); }
        }
        IntPtr Hook(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled) { string a; if (msg == 0x312 && ids.TryGetValue(wp.ToInt32(), out a)) { handled = true; Combo k = Combo.Parse(a); a = Who(a); if (a != null && a.StartsWith("vox:") && w.S.VoxHold && k != null) HoldVoice(a.Substring(4), k.Vk); else if (a != null) Do(a); } return IntPtr.Zero; }
        /// The voice changes while the key is down.
        public void HoldVoice(string name, int vk) { if (!Vox.Set(w, name)) return; voxVk = vk; VoiceSaid(); voxT.Start(); }
        void VoiceSaid() { string n = Vox.Now; w.AudioTab().Redraw(); Osd(n == "" ? "Normal voice" : "Voice: " + n, voxT.IsEnabled && n != ""); }
        /// Everything quiet and normal again, from one key.
        public void Panic()
        {
            Board.Stop(); voxT.Stop(); hold.Stop(); try { Line.SetVoice(0); } catch (IOException) { } AudioTools t = w.S.Audio; Held = false; t.Packing = false; packT.Stop(); t.Voice = "None"; t.Reverb = "Off"; t.Echo = false; t.Chorus = 0; foreach (AppMix m in w.S.Apps.Values) m.Mic = false;
            if (Directory.Exists(Env.ConfigDir)) { if (File.Exists(Path.Combine(Env.ConfigDir, ToolsFile.MicName))) { dirty = true; Push(); } w.AudioTab().Commit(); } w.MixChanged(); w.AudioTab().Redraw(); w.MixRedraw(); w.BoardRedraw(); Osd("Everything is off", false);
        }
        string songWas; bool songLooks;
        /// Shows the song when it changes. The first one after the start is not news.
        async void SongLook()
        {
            if (!w.S.SongPop || songLooks) { if (!w.S.SongPop) songWas = null; return; } songLooks = true; try { Song s = await System.Threading.Tasks.Task.Run(() => Music.Now()); if (!s.Playing || s.Title == "") return; string t = s.Title + "\n" + s.Artist; if (songWas != null && songWas != t) SongTitle(s.Title, s.Artist); songWas = t; } finally { songLooks = false; }
        }
        public void SongTitle(string title, string artist) { if (w.S.SongPop) Osd("♪  " + (title.Length > 60 ? title.Substring(0, 60) + "…" : title) + (artist == "" ? "" : "\n     " + (artist.Length > 60 ? artist.Substring(0, 60) + "…" : artist)), false, true); }
        /// Writes only the small mic file; the main config already points at it.
        void Push() { try { ToolsFile.WriteMic(w.S.Audio); dirty = false; } catch (IOException) { hold.Start(); } catch (UnauthorizedAccessException ex) { dirty = false; w.Say(ex.Message, true); } } // file busy: the timer tries again
        public void Do(string a)
        {
            if (a == "panic") { Panic(); return; } if (a == "stopclips") { Board.Stop(); return; } if (a == "skip") { w.BoardTab().SkipQueue(); return; } if (a.StartsWith("song:")) { w.BoardTab().SongPress(a.Substring(5)); return; } if (a.StartsWith("vox:")) { string n = a.Substring(4); voxT.Stop(); if (Vox.Set(w, Vox.Now == n ? "" : n)) VoiceSaid(); return; } if (a.StartsWith("clip:")) { w.BoardTab().Press(a.Substring(5)); return; } if (a.StartsWith("mine:")) { UseMine(a.Substring(5)); return; } if (a == "random") { w.BoardTab().PlayRandom(); return; } if (a == "folder") { Osd("Sounds: " + w.BoardTab().NextFolder(), false); return; } if (a == "say") { w.BoardTab().Speak(); return; } if (a == "clipthat") { Clipped(); return; } if (a == "mini") { w.MiniToggle(); return; }
            if (a.StartsWith("app:")) { string[] p = a.Split(':'); if (p.Length == 3) { Osd(MixPage.Flip(w, p[1], p[2]), false); w.MixRedraw(); } return; } if (a == "keys") { SetSingle(!Single); w.BoardRedraw(); Osd(Single ? "Sound mode on: typing is blocked" : "Sound mode off", false); return; } if (a == "fps") { w.Fps.Toggle(); return; }
            if (a == "music:mic") { w.BoardTab().MusicMic(m => Osd(m, false)); return; } if (a.StartsWith("music:")) { string b = a.Substring(6); System.Threading.Tasks.Task.Run(() => Music.Press(b)); return; }
            if (a == "preset" || a.StartsWith("set:")) { string n = ToolsFile.UseSet(w, a == "preset" ? null : a.Substring(4)); w.AudioTab().Redraw(); Osd(n == null ? "No preset found" : "Preset: " + n, false); return; }
            if (a == "mute") { ToggleMic(); return; } // works without Equalizer APO
            AudioTools t = w.S.Audio; if (!Directory.Exists(Env.ConfigDir)) { w.Say("This needs Equalizer APO. See Settings, Setup and general.", true); return; } w.AudioTab().Sync(); if ((a == "hold" || a == "pack") && t.PackKeys && !ToolsFile.MicLinked) w.AudioTab().Commit(); // its row was removed by hand: put it back
            if (a == "easy" || a.StartsWith("easy:")) { string cur = Easy.Match(t.Bass, t.Mid, t.Clarity, t.Treble, t.Preamp); SetEasy(a == "easy" ? Easy.Names[(Array.IndexOf(Easy.Names, t.On ? cur : "Normal") + 1) % Easy.Names.Length] : a.Substring(5)); return; }
            switch (a)
            {
                case "hold": if (Held) return; Combo c = Key("hold"); if (c == null) return; holdVk = c.Vk; Held = true; dirty = true; Push(); hold.Start(); Osd("PACKING", true); break;
                case "pack": t.Packing = !t.Packing; PackTimer(); w.AudioTab().PackChanged(); if (t.PackKeys) { dirty = true; Push(); w.SaveSettings(); } else w.AudioTab().Commit(); Osd(t.Packing ? "Packing on" : "Packing off", false); break;
                case "voice": List<string> v = Fx.Voices.Keys.ToList(); SetVoice(v[(v.IndexOf(t.Voice ?? "None") + 1) % v.Count]); break;
                case "fx": t.On = !t.On; w.AudioTab().Commit(); w.AudioTab().Redraw(); Osd(t.On ? "Sound effects on" : "Sound effects off", false); break;
            }
        }
        async void Clipped() { string s = await w.BoardTab().ClipThat(); Osd(s, false); w.Say(s); }
        static bool fakeMute;
        /// Mute of the default mic; null when there is none. Tests never touch the real one.
        public static bool? MicMute { get { if (Env.TestConfig) return fakeMute; try { AudioDevice d = Audio.Devices().FirstOrDefault(x => x.Input && x.Default); return d == null ? (bool?)null : Audio.Open(d).Mute; } catch (COMException) { return null; } } }
        void ToggleMic() { if (Env.TestConfig) { fakeMute = !fakeMute; Osd(fakeMute ? "Mic muted" : "Mic on", false); return; } try { AudioDevice d = Audio.Devices().FirstOrDefault(x => x.Input && x.Default); if (d == null) { Osd("No mic found", false); return; } Endpoint e = Audio.Open(d); bool m = !e.Mute; e.Mute = m; Osd(m ? "Mic muted" : "Mic on", false); } catch (COMException ex) { w.Say(ex.Message, true); } }
        public void SetEasy(string n) { if (!Easy.Has(n)) return; double[] v = Easy.Get(n); AudioTools t = w.S.Audio; t.Bass = v[0]; t.Mid = v[1]; t.Clarity = v[2]; t.Treble = v[3]; t.Preamp = v[4]; t.EqName = "Flat"; t.Eq = new double[10].ToList(); t.On = true; w.AudioTab().Commit(); w.AudioTab().Redraw(); Osd("Preset: " + n, false); }
        public void SetVoice(string v) { w.S.Audio.Voice = v; if (v != "None") w.S.Audio.On = true; w.AudioTab().Commit(); w.AudioTab().Redraw(); Osd("Voice: " + v, false); }
        /// Moves the mic faders to a saved voice.
        public void UseMine(string id)
        {
            MicVoice v = w.S.Voices.FirstOrDefault(x => x.Id == id); if (v == null) { Osd("That voice was removed", false); return; } if (!Directory.Exists(Env.ConfigDir)) { w.Say("This needs Equalizer APO. See Settings, Setup and general.", true); return; } v.Use(w.S.Audio); w.AudioTab().Commit(); w.SaveSettings(); w.AudioTab().Redraw(); Osd("My voice: " + v.Name, false);
        }
        public void SetReverb(string n) { w.S.Audio.Reverb = n; if (w.S.Audio.ReverbAmount <= 0) w.S.Audio.ReverbAmount = 30; w.S.Audio.On = true; w.AudioTab().Commit(); w.AudioTab().Redraw(); Osd("Reverb: " + n, false); }
        public void SetEq(string n) { AudioTools t = w.S.Audio; t.EqName = n; t.Eq = Fx.Eq[n].ToList(); t.On = true; w.AudioTab().Commit(); w.AudioTab().Redraw(); Osd("Equalizer: " + n, false); }

        public void Show(string s) { Osd(s, false); }
        /// Small message at the top of the screen. Never takes focus or clicks.
        void Osd(string s, bool stay, bool always = false)
        {
            if (!w.S.Osd && !always) return; if (osd == null)
            {
                osd = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = System.Windows.Media.Brushes.Transparent, ShowActivated = false, ShowInTaskbar = false, Topmost = true, Focusable = false, IsHitTestVisible = false, SizeToContent = SizeToContent.WidthAndHeight, Title = "APO Studio message", WindowStartupLocation = WindowStartupLocation.Manual };
                osdText = Ui.Text("", "Text", 18, true); Border b = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(20, 10, 20, 10), BorderThickness = new Thickness(1), Child = osdText, Opacity = 0.93 }; b.Res(Border.BackgroundProperty, "Solid").Res(Border.BorderBrushProperty, "Accent"); osd.Content = b;
                osd.SourceInitialized += delegate { IntPtr h = new WindowInteropHelper(osd).Handle; SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x20 | 0x80 | 0x08000000); }; osd.SizeChanged += delegate { osd.Left = SystemParameters.WorkArea.Left + (SystemParameters.WorkArea.Width - osd.ActualWidth) / 2; osd.Top = SystemParameters.WorkArea.Top + 24; };
            }
            osdText.Text = s; osd.Show(); osdT.Stop(); osdT.Interval = TimeSpan.FromSeconds(always ? 4 : 1.3); if (!stay) osdT.Start();
        }

        void Tray()
        {
            tray = new WF.NotifyIcon(); try { tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location); } catch (ArgumentException) { tray.Icon = System.Drawing.SystemIcons.Application; }
            tray.Text = "APO Studio"; WF.ContextMenuStrip m = new WF.ContextMenuStrip(); m.Items.Add("-"); m.Opening += (o, e) => { e.Cancel = false; Menu(m); }; tray.ContextMenuStrip = m; tray.MouseClick += (o, e) => { if (e.Button == WF.MouseButtons.Left) w.Reveal(); }; tray.Visible = true;
        }
        static WF.ToolStripMenuItem It(string s, bool on, Action a) { WF.ToolStripMenuItem i = new WF.ToolStripMenuItem(s); i.Checked = on; if (a != null) i.Click += delegate { a(); }; return i; }
        void Menu(WF.ContextMenuStrip m)
        {
            w.AudioTab().Sync(); AudioTools t = w.S.Audio; bool muted = MicMute == true; WF.ToolStripMenuItem c = It("Voice changer", false, null); c.DropDownItems.Add(It("Normal voice", Vox.Now == "", () => { if (Vox.Now != "") Do("vox:" + Vox.Now); })); foreach (string n in Vox.Names) { string x = n; c.DropDownItems.Add(It(x, Vox.Now == x, () => Do("vox:" + x))); }
            WF.ToolStripMenuItem v = It("Voice style", false, null), q = It("Equalizer preset", false, null); foreach (string n in Fx.Voices.Keys) { string x = n; v.DropDownItems.Add(It(x, t.On && (t.Voice ?? "None") == x, () => SetVoice(x))); } q.DropDownItems.Add(It("Flat", t.On && t.EqName == "Flat", () => SetEq("Flat"))); foreach (KeyValuePair<string, string[]> h in Fx.EqGroups) { WF.ToolStripMenuItem g = It(h.Key, false, null); foreach (string n in h.Value) { string x = n; g.DropDownItems.Add(It(x, t.On && t.EqName == x, () => SetEq(x))); } q.DropDownItems.Add(g); }
            m.Items.Clear(); m.Items.AddRange(new WF.ToolStripItem[] { It("Open APO Studio", false, w.Reveal), new WF.ToolStripSeparator(), It("Panic: everything off", false, Panic), It("Packing mode", t.Packing, () => Do("pack")), It("Mute my mic", muted, () => Do("mute")), It("Stop all sounds", false, () => Do("stopclips")), It("Sound effects", t.On, () => Do("fx")), c, v, q, new WF.ToolStripSeparator(), It("Exit", false, w.Exit) });
        }
        public void Hidden() { if (w.S.TrayTold) return; w.S.TrayTold = true; tray.ShowBalloonTip(4000, "APO Studio is still running", "Your hotkeys keep working. Right-click this icon to exit.", WF.ToolTipIcon.Info); }
        public void Dispose()
        {
            Board.Stop(); Unregister(); packT.Stop(); hold.Stop(); voxT.Stop(); popT.Stop(); try { Line.SetVoice(0); } catch (IOException) { } if (w.S.Audio.Packing && w.S.Audio.PackOff > 0) { w.S.Audio.Packing = false; dirty = true; } if (Held || dirty) { Held = false; dirty = true; for (int i = 0; i < 20; i++) { Push(); if (!dirty) break; System.Threading.Thread.Sleep(25); } hold.Stop(); }
            tray.Visible = false; tray.Dispose(); src.Dispose(); if (osd != null) osd.Close();
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run"; static string RunCmd { get { return "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\" --tray"; } }
        public static bool AutoStart
        {
            get { using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && string.Equals(k.GetValue("APO Studio") as string, RunCmd, StringComparison.OrdinalIgnoreCase); }
            set { using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey)) if (value) k.SetValue("APO Studio", RunCmd); else k.DeleteValue("APO Studio", false); }
        }

        /// Turns a button into "press a key" until one is chosen.
        public void Pick(Button b, string id, Action rebuild)
        {
                if (Capture != null) return; Unregister(); b.Content = "Press a key… (Esc to cancel)"; b.Focus(); Action done = () => { Capture = null; Register(); rebuild(); };
                b.LostKeyboardFocus += delegate { if (Capture != null) done(); };
                Capture = e =>
                {
                    Key k = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key; if (k == System.Windows.Input.Key.Escape) { done(); return; } if (k == System.Windows.Input.Key.LeftCtrl || k == System.Windows.Input.Key.RightCtrl || k == System.Windows.Input.Key.LeftShift || k == System.Windows.Input.Key.RightShift || k == System.Windows.Input.Key.LeftAlt || k == System.Windows.Input.Key.RightAlt || k == System.Windows.Input.Key.LWin || k == System.Windows.Input.Key.RWin || e.IsRepeat) return;
                    Combo c = new Combo { Mods = (int)Keyboard.Modifiers & 15, Vk = KeyInterop.VirtualKeyFromKey(k) }; if (c.Vk == 0) return; if (!c.Safe) { b.Content = "Add Ctrl or Alt, or use an F key"; return; }
                    if (w.S.Hot.Count == 0) w.S.Tray = true; Capture = null; Set(id, c); rebuild();
                };
        }
        public void Page(StackPanel p, Action rebuild)
        {
            StackPanel s = new StackPanel(); foreach (string[] a in Actions)
            {
                string id = a[0]; DockPanel d = new DockPanel(); d.Margin(0, 4, 0, 4); Button b = null, x = Ui.Btn("Clear", () => { Set(id, null); rebuild(); }); x.IsEnabled = Key(id) != null; x.Named("Clear " + a[1]);
                b = Ui.Btn(Label(id), () => Pick(b, id, rebuild)).Named("Key for " + a[1]); b.MinWidth = 190; DockPanel.SetDock(x, Dock.Right); DockPanel.SetDock(b, Dock.Right); x.Margin(6, 0, 0, 0); d.Children.Add(x); d.Children.Add(b);
                StackPanel l = Ui.V(Ui.Text(a[1])); string note = Failed.Contains(id) ? "Another app already uses this key. Pick a different one." : a[2]; if (note != "") l.Children.Add(Ui.Wrap(note, Failed.Contains(id) ? "Warn" : "Muted")); d.Children.Add(l); s.Children.Add(d);
            }
            p.Children.Add(Ui.Card("Hotkeys", "These work in games and other apps while APO Studio is running. Click a box, then press the key you want.", s));
            p.Children.Add(Ui.Card("On screen", null, Ui.Check("Show a small message on screen when a hotkey is used", w.S.Osd, v => { w.S.Osd = v; w.SaveSettings(); })));
        }
        /// Settings, Setup and general: what the icon next to the clock does.
        public FrameworkElement TrayCard()
        {
            CheckBox start = Ui.Check("Start with Windows, hidden in the tray", AutoStart, v => { try { AutoStart = v; } catch (UnauthorizedAccessException ex) { w.Say(ex.Message, true); } });
            return Ui.Card("System tray", "The tray is the row of small icons next to the clock. While APO Studio is there, your hotkeys, sounds and music keep working. Click its icon to open it, right-click it to exit.", Ui.V(Ui.Check("Keep running in the tray when I close the window", w.S.Tray, v => { w.S.Tray = v; w.SaveSettings(); }), Ui.Check("Hide in the tray when I minimize the window", w.S.TrayMin, v => { w.S.TrayMin = v; w.SaveSettings(); }).Margin(0, 8, 0, 0), start.Margin(0, 8, 0, 0), Ui.Wrap("If you move the app after turning this on, turn it off and on again.").Margin(24, 2, 0, 0)));
        }
    }
}
