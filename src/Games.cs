using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

namespace ApoStudio
{
    /// Sound, app settings and keys that belong together. Used for each game, and for what was there before a game started.
    public class Profile
    {
        public string Name = "", Exe = ""; public AudioTools Audio = new AudioTools(); public Dictionary<string, AppMix> Apps = new Dictionary<string, AppMix>(); public Dictionary<string, double> Vol = new Dictionary<string, double>(); public Dictionary<string, bool> Mutes = new Dictionary<string, bool>(); public Dictionary<string, string> Hot = new Dictionary<string, string>();
    }

    /// Switches to a game's profile while the game is open and back afterwards.
    public class Games
    {
        readonly MainWindow w; readonly DispatcherTimer t = new DispatcherTimer(); readonly Dictionary<string, double> vol = new Dictionary<string, double>(); readonly Dictionary<string, bool> mute = new Dictionary<string, bool>(); bool looking; public event Action Changed; public static Func<HashSet<string>> Fake; // tests say which programs are open
        public string Now { get { return w.S.InGame; } }
        public Games(MainWindow w)
        {
            this.w = w; if (w.S.Before != null) Back(); // the app was closed or crashed during a game
            w.S.InGame = ""; w.Mix.Changed += () => w.Dispatcher.BeginInvoke((Action)(() => { Late(); })); t.Interval = TimeSpan.FromSeconds(2); t.Tick += delegate { Look(); }; if (!Env.TestConfig) t.Start();
        }
        public async void Look()
        {
            Late(); if (looking || (w.S.Games.Count == 0 && Now == "")) return; looking = true; try { HashSet<string> on = Fake != null ? Fake() : await Task.Run(() => Mixer.Programs()); Update(on); } finally { looking = false; }
        }
        public void Update(HashSet<string> on)
        {
            if (Now != "" && on.Contains(Now) && w.S.Games.Any(x => x.Exe == Now)) return; if (Now != "") Leave(); Profile g = w.S.Games.FirstOrDefault(x => on.Contains(x.Exe)); if (g != null) Enter(g);
        }
        Profile Take(string name, string exe)
        {
            Settings s = w.S; Profile p = new Profile { Name = name, Exe = exe, Audio = s.Audio.Copy(), Hot = new Dictionary<string, string>(s.Hot) }; p.Audio.Packing = false; foreach (KeyValuePair<string, AppMix> x in s.Apps) { AppMix m = x.Value.Copy(); m.Mic = false; p.Apps[x.Key] = m; } foreach (MixApp a in w.Mix.Apps) { p.Vol[a.Key] = a.Volume; p.Mutes[a.Key] = a.Mute; } foreach (KeyValuePair<string, double> x in vol) p.Vol[x.Key] = x.Value; foreach (KeyValuePair<string, bool> x in mute) p.Mutes[x.Key] = x.Value; /* still waiting for its app to open */ return p;
        }
        /// Your mic choices stay as they are: a profile never starts sending an app to friends, and never turns packing on.
        void Use(Profile p)
        {
            Settings s = w.S; AudioTools a = p.Audio.Copy().KeepMic(s.Audio); s.Audio = a; Dictionary<string, AppMix> apps = p.Apps.ToDictionary(x => x.Key, x => x.Value.Copy()); foreach (KeyValuePair<string, AppMix> x in s.Apps.Where(x => x.Value.Mic)) { AppMix m; if (!apps.TryGetValue(x.Key, out m)) apps[x.Key] = m = new AppMix { MicVol = x.Value.MicVol }; m.Mic = true; } foreach (KeyValuePair<string, AppMix> x in apps) x.Value.Mic = s.Apps.ContainsKey(x.Key) && s.Apps[x.Key].Mic; s.Apps = apps;
            s.Hot = p.Hot.Where(x => !x.Key.StartsWith("clip:") || s.Clips.Any(c => "clip:" + c.Id == x.Key)).ToDictionary(x => x.Key, x => x.Value); vol.Clear(); mute.Clear(); foreach (KeyValuePair<string, double> x in p.Vol) vol[x.Key] = x.Value; foreach (KeyValuePair<string, bool> x in p.Mutes) mute[x.Key] = x.Value;
            if (Directory.Exists(Env.ConfigDir)) w.AudioTab().Commit(); w.AudioTab().Redraw(); if (w.Hot != null) w.Hot.Register(); w.MixChanged(); Late(); w.MixRedraw(); w.BoardRedraw();
        }
        /// Volumes of apps that open later are set when they appear.
        void Late() { if (vol.Count == 0 && mute.Count == 0) return; foreach (MixApp a in w.Mix.Apps) { double v; bool m; if (vol.TryGetValue(a.Key, out v)) { if (Math.Abs(a.Volume - v) > 0.005) w.Mix.Volume(a.Key, v); vol.Remove(a.Key); } if (mute.TryGetValue(a.Key, out m)) { if (a.Mute != m) w.Mix.Mute(a.Key, m); mute.Remove(a.Key); } } }
        void Enter(Profile g) { w.S.Before = Take("", ""); w.S.InGame = g.Exe; Use(g); w.FlushSettings(); Tell(g.Name + " profile on"); }
        /// What was changed while playing is kept for that game.
        void Leave() { int i = w.S.Games.FindIndex(x => x.Exe == Now); if (i >= 0) { Profile was = w.S.Games[i], now = Take(was.Name, was.Exe); foreach (KeyValuePair<string, double> x in was.Vol) if (!now.Vol.ContainsKey(x.Key)) now.Vol[x.Key] = x.Value; foreach (KeyValuePair<string, bool> x in was.Mutes) if (!now.Mutes.ContainsKey(x.Key)) now.Mutes[x.Key] = x.Value; w.S.Games[i] = now; } w.S.InGame = ""; Back(); w.FlushSettings(); Tell("Back to your normal sound"); }
        void Back() { Profile b = w.S.Before; w.S.Before = null; if (b != null) Use(b); }
        void Tell(string s) { if (w.Hot != null) w.Hot.Show(s); w.Say(s + "."); if (Changed != null) Changed(); if (w.SettingsP != null) w.SettingsP.Refresh("Games"); }
        /// Closing the app during a game puts the normal sound back first.
        public void End() { t.Stop(); if (Now != "") Leave(); }
        public string Add(string name, string exe) { exe = exe.ToLowerInvariant(); if (w.S.Games.Any(x => x.Exe == exe)) return name + " already has a profile."; Profile p = Take(name, exe); if (w.S.Before != null && Now != exe) { Profile b = w.S.Before; p.Audio = b.Audio.Copy(); p.Hot = new Dictionary<string, string>(b.Hot); p.Vol = new Dictionary<string, double>(b.Vol); p.Mutes = new Dictionary<string, bool>(b.Mutes); p.Apps = b.Apps.ToDictionary(x => x.Key, x => x.Value.Copy()); } w.S.Games.Add(p); w.SaveSettings(); Look(); return name + " added. It starts as a copy of your normal sound."; }
        public void Remove(Profile p) { if (Now == p.Exe) Leave(); w.S.Games.RemoveAll(x => x.Exe == p.Exe); w.SaveSettings(); }

        static readonly string[] skip = { "explorer", "applicationframehost", "systemsettings", "textinputhost", "searchhost", "shellexperiencehost", "startmenuexperiencehost", "apo studio" };
        public static List<Tuple<string, string>> Open()
        {
            List<Tuple<string, string>> r = new List<Tuple<string, string>>(); int me = Process.GetCurrentProcess().Id; foreach (Process p in Process.GetProcesses()) using (p) try { string t = p.MainWindowTitle, n = p.ProcessName; if (p.Id != me && t != "" && !skip.Contains(n.ToLowerInvariant()) && !r.Any(x => x.Item2 == n.ToLowerInvariant())) r.Add(Tuple.Create(t.Length > 40 ? t.Substring(0, 40).Trim() + "…" : t, n.ToLowerInvariant())); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } return r.OrderBy(x => x.Item1).ToList();
        }
        public void Page(StackPanel p, Action rebuild)
        {
            StackPanel s = new StackPanel(); foreach (Profile x in w.S.Games.ToList())
            {
                Profile g = x; bool on = Now == g.Exe; string cur = !g.Audio.On ? "Normal" : Easy.Match(g.Audio.Bass, g.Audio.Mid, g.Audio.Clarity, g.Audio.Treble, g.Audio.Preamp); DockPanel d = new DockPanel(); Button rm = Ui.Btn("Remove", () => { Remove(g); rebuild(); }).Named("Remove " + g.Name); DockPanel.SetDock(rm, Dock.Right); d.Children.Add(rm);
                List<object> names = Easy.Names.Cast<object>().ToList(); if (!names.Contains(cur)) names.Add(cur); Action<object> use = o => { string n = (string)o; if (!Easy.Has(n)) return; if (Now == g.Exe) { w.Hot.SetEasy(n); return; } double[] v = Easy.Get(n); AudioTools a = g.Audio; a.Bass = v[0]; a.Mid = v[1]; a.Clarity = v[2]; a.Treble = v[3]; a.Preamp = v[4]; a.EqName = "Flat"; a.Eq = new double[10].ToList(); a.On = n != "Normal"; w.SaveSettings(); }; ComboBox c = Ui.Combo(names, cur, use); c.Width = 130; c.Named("Sound for " + g.Name); DockPanel.SetDock(c, Dock.Right); c.Margin(0, 0, 8, 0); d.Children.Add(c); Button face = Faces.Pick(w, g.Exe, g.Name, 32, rebuild).Margin(-3, 0, 8, 0); DockPanel.SetDock(face, Dock.Left); d.Children.Add(face);
                d.Children.Add(Ui.V(Ui.Text(g.Name, "Text", 13, true), Ui.Text(on ? "Playing now" : g.Exe + ".exe", on ? "Good" : "Muted", 11))); d.Menu(m => { MenuItem snd = m.Add("Sound", null); foreach (string n in Easy.Names) { string q = n; snd.Add(q, () => { use(q); rebuild(); }, cur == q); } m.Line(); Faces.Items(m, w, g.Exe, rebuild); m.Line(); m.Add("Remove", () => { Remove(g); rebuild(); }); }); s.Children.Add(d.Margin(0, 5, 0, 5));
            }
            Action<string> say = m => { w.Say(m); rebuild(); }; Button add = null; add = Ui.Btn("Add an open game…", () => { ContextMenu m = new ContextMenu(); foreach (Tuple<string, string> o in Open()) { Tuple<string, string> q = o; m.Items.Add(Ui.Item(Ui.Esc(q.Item1), () => say(Add(q.Item1, q.Item2)))); } if (m.Items.Count == 0) m.Items.Add(Ui.Item("Open the game first", null)); Ui.Popup(add, m); }, "Primary");
            Button file = Ui.Btn("Choose a game file…", () => { OpenFileDialog f = new OpenFileDialog { Filter = "Programs|*.exe" }; if (f.ShowDialog(w) == true) { string n = Path.GetFileNameWithoutExtension(f.FileName); say(Add(MixPage.Label(n), n)); } }); if (w.S.Games.Count == 0) s.Children.Add(Ui.Wrap("No games yet."));
            p.Children.Add(Ui.Card("Game profiles", "When you open a game from this list, its own sound, app volumes and keys switch on by themselves. When you close it, everything goes back.", Ui.V(s, Ui.W(add.Margin(0, 0, 8, 0), file).Margin(0, 10, 0, 0), Ui.Wrap("What you change while playing is kept for that game. A profile never puts an app in your mic by itself.").Margin(0, 10, 0, 0))));
        }
    }

    /// Small window on top of a game: volume and mute for each app. It never takes the keyboard away from the game.
    public class Mini : Window
    {
        readonly MainWindow w; readonly StackPanel rows = new StackPanel(); readonly DispatcherTimer t = new DispatcherTimer(DispatcherPriority.Background); string shape = "-"; readonly List<Action> ticks = new List<Action>();
        [System.Runtime.InteropServices.DllImport("user32")] static extern int GetWindowLong(IntPtr h, int i); [System.Runtime.InteropServices.DllImport("user32")] static extern int SetWindowLong(IntPtr h, int i, int v);
        public Mini(MainWindow w)
        {
            this.w = w; Title = "APO Studio mini mixer"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = System.Windows.Media.Brushes.Transparent; ShowActivated = false; ShowInTaskbar = false; Topmost = true; SizeToContent = SizeToContent.WidthAndHeight; WindowStartupLocation = WindowStartupLocation.Manual; this.Res(FontFamilyProperty, "Font").Res(ForegroundProperty, "Text"); UseLayoutRounding = true;
            DockPanel top = new DockPanel(); Button x = Ui.Icon("\uE711", "Close mini mixer", () => w.MiniToggle(), 10); DockPanel.SetDock(x, Dock.Right); top.Children.Add(x); top.Children.Add(Ui.Text("Volumes", "Muted", 11).Margin(2, 0, 0, 0)); Border b = new Border { Child = Ui.V(top, rows), Width = 250, Padding = new Thickness(10, 6, 10, 8), BorderThickness = new Thickness(1), Opacity = 0.95 }; b.Res(Border.BackgroundProperty, "Solid").Res(Border.BorderBrushProperty, "Line").Res(Border.CornerRadiusProperty, "Corner"); Content = b;
            top.Background = System.Windows.Media.Brushes.Transparent; top.Cursor = System.Windows.Input.Cursors.SizeAll; top.MouseLeftButtonDown += delegate { try { DragMove(); } catch (InvalidOperationException) { return; } w.S.MiniX = Left; w.S.MiniY = Top; w.SaveSettings(); };
            SourceInitialized += delegate { IntPtr h = new WindowInteropHelper(this).Handle; SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80 | 0x08000000); }; Rect a = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight); bool ok = w.S.MiniX > -99999 && a.Contains(new Point(w.S.MiniX + 40, w.S.MiniY + 15)); Left = ok ? w.S.MiniX : SystemParameters.WorkArea.Right - 270; Top = ok ? w.S.MiniY : SystemParameters.WorkArea.Top + 60;
            t.Interval = TimeSpan.FromMilliseconds(100); t.Tick += delegate { Tick(); }; Loaded += delegate { w.Mix.Mini = true; w.Mix.Refresh(); Tick(); t.Start(); }; Closed += delegate { t.Stop(); w.Mix.Mini = false; };
        }
        void Tick() { List<MixApp> a = w.Mix.Apps; string s = string.Join("|", a.Select(x => x.Key + x.Mute + (w.S.AppPics.ContainsKey(x.Key) ? w.S.AppPics[x.Key] : ""))); if (s != shape) { shape = s; Fill(a); } foreach (Action x in ticks) x(); }
        void Fill(List<MixApp> apps)
        {
            rows.Children.Clear(); ticks.Clear(); foreach (MixApp x in apps.Take(12))
            {
                string key = x.Key; Func<MixApp> cur = () => w.Mix.Apps.FirstOrDefault(q => q.Key == key) ?? x; Button m = Ui.Icon(x.Mute ? "\uE74F" : "\uE767", (x.Mute ? "Unmute " : "Mute ") + x.Name, () => { MixPage.Flip(w, key, "mute"); w.MixRedraw(); Tick(); }, 13); if (x.Mute) ((TextBlock)m.Content).Res(TextBlock.ForegroundProperty, "Warn"); DockPanel.SetDock(m, Dock.Left); Slider s = new Slider { Minimum = 0, Maximum = 100, Value = x.Volume * 100, SmallChange = 1, LargeChange = 10, Focusable = false }; s.Named(x.Name + " volume"); Meter p = new Meter { Height = 3, Margin = new Thickness(6, 1, 6, 0) }; bool quiet = false; s.ValueChanged += delegate { if (!quiet) w.Mix.Volume(key, s.Value / 100); };
                ticks.Add(() => { MixApp a = cur(); p.Push(a.Mute ? 0 : a.Peak); if (!s.IsMouseCaptureWithin && Math.Abs(a.Volume * 100 - s.Value) > 0.6) { quiet = true; s.Value = a.Volume * 100; quiet = false; } }); TextBlock n = Ui.Text(x.Name, "Text", 11).Margin(6, 0, 0, 0); n.TextTrimming = TextTrimming.CharacterEllipsis; DockPanel d = new DockPanel(); Border face = Faces.Make(w, key, x.Name, 24); DockPanel.SetDock(face, Dock.Left); d.Children.Add(face.Margin(0, 0, 4, 0)); d.Children.Add(m); d.Children.Add(Ui.V(n, s, p)); rows.Children.Add(d.Margin(0, 3, 0, 3));
            }
            if (apps.Count == 0) rows.Children.Add(Ui.Wrap("No app is playing sound right now.").Margin(2, 6, 0, 4));
        }
    }

    public partial class MainWindow
    {
        public Games Play; Mini mini;
        /// Opens or closes the mini mixer.
        public void MiniToggle() { if (mini != null) { Mini m = mini; mini = null; m.Close(); return; } mini = new Mini(this); mini.Show(); }
        public bool MiniOpen { get { return mini != null; } }
    }

    /// Voicemeeter's own noise gate on the microphones it has.
    public partial class AudioPage
    {
        class GateNow { public int Kind; public List<string> Names = new List<string>(); public double Value; public string Error = ""; }
        static GateNow ReadGate() { GateNow g = new GateNow(); try { g.Kind = Vm.Kind; if (g.Kind > 0) { g.Names = Vm.Gates(g.Kind); g.Value = g.Names.Count == 0 ? 0 : g.Names.Max(n => Vm.Get(n)); } } catch (Exception ex) { g.Error = ex.Message; } return g; }
        FrameworkElement GateCard()
        {
            StackPanel s = Ui.V(Ui.Wrap("Looking for Voicemeeter…")); FrameworkElement card = Ui.Card("Noise gate", "Cuts keyboard and fan noise from your mic while you're not talking.", s); if (!Vm.Installed) { s.Children.Clear(); s.Children.Add(Ui.Wrap("This uses Voicemeeter, which is free and not installed yet.")); s.Children.Add(Ui.W(Ui.Btn("Get Voicemeeter (free)", () => MainWindow.Shell("https://vb-audio.com/Voicemeeter/"))).Margin(0, 8, 0, 0)); return card; }
            Action<GateNow> show = null; Action look = async () => { GateNow g = await Task.Run(() => ReadGate()); show(g); }; show = g =>
            {
                s.Children.Clear(); if (g.Error != "") { s.Children.Add(Ui.Wrap(g.Error, "Warn")); return; } if (g.Kind == 0) { s.Children.Add(Ui.Wrap("Voicemeeter is not open. The gate works inside it, so open it to change this. Voicemeeter remembers the setting.")); Button o = null; o = Ui.Btn("Open Voicemeeter", async () => { o.IsEnabled = false; string bad = null; try { await Task.Run(() => Vm.Launch()); } catch (Exception ex) { bad = ex.Message; } if (bad != null) { w.Say(bad, true); o.IsEnabled = true; } else look(); }); s.Children.Add(Ui.W(o).Margin(0, 8, 0, 0)); return; }
                if (g.Names.Count == 0) { s.Children.Add(Ui.Wrap("Choose your microphone under Hardware Input 1 in Voicemeeter first.", "Warn")); s.Children.Add(Ui.W(Ui.Btn("Look again", look)).Margin(0, 8, 0, 0)); return; }
                Action<double> put = v => Task.Run(() => { try { foreach (string n in g.Names) Vm.Set(n, (float)v); } catch (Exception ex) { Dispatcher.BeginInvoke((Action)(() => w.Say(ex.Message, true))); } }); SliderRow r = null; CheckBox on = Ui.Check("Noise gate on", g.Value > 0.05, v => { r.IsEnabled = v; put(v ? w.S.GateAmt : 0); }); r = new SliderRow("Strength", "", 0.5, 10, g.Value > 0.05 ? g.Value : w.S.GateAmt, 3, 0.1, v => { w.S.GateAmt = v; w.SaveSettings(); put(v); }, 104); r.IsEnabled = g.Value > 0.05;
                s.Children.Add(on); s.Children.Add(r.Margin(0, 8, 0, 0)); s.Children.Add(Ui.Wrap((g.Kind == 1 ? "This is Voicemeeter's Audibility knob, which also evens out your volume. " : "") + "Start around 3. If the beginnings of your words get cut off, use less.").Margin(0, 6, 0, 0));
            }; look(); return card;
        }
    }
}
