using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ApoStudio
{
    /// One strip for each app, like a mixing desk: volume, on/off, EQ and "friends hear it".
    public partial class MixPage : ScrollViewer
    {
        readonly MainWindow w; readonly StackPanel body = new StackPanel(); readonly WrapPanel strips = new WrapPanel(); readonly ContentControl detail = new ContentControl(); readonly DispatcherTimer meter = new DispatcherTimer(DispatcherPriority.Background); readonly Dictionary<string, Button> eqs = new Dictionary<string, Button>(); readonly List<Action> ticks = new List<Action>(); string sel = ""; CheckBox eqTick; bool stale; // changed while something here was being dragged or typed
        public MixPage(MainWindow w)
        {
            this.w = w; VerticalScrollBarVisibility = ScrollBarVisibility.Auto; Focusable = false; body.Margin = new Thickness(8, 0, 8, 8); body.MaxWidth = 1100; Content = body; meter.Interval = TimeSpan.FromMilliseconds(50); meter.Tick += delegate { if (!w.IsVisible || w.WindowState == WindowState.Minimized) { w.Mix.Page = false; return; } w.Mix.Page = true; if (stale && !InUse) Build(); foreach (Action a in ticks) a(); }; w.Mix.Changed += () => Dispatcher.BeginInvoke((Action)(() => { if (!meter.IsEnabled) return; if (InUse) stale = true; else Build(); }));
            body.Children.Add(Ui.Card("Mixer", "One strip for each app that uses sound. Drag a fader or type the dB. ON mutes it for you, EQ opens its sound settings, MIC lets your friends hear it. Right-click an app for more.", strips)); body.Children.Add(detail);
        }
        /// Rebuilding now would pull a fader out of the user's hand or throw away a half-typed number.
        bool InUse { get { return strips.IsMouseCaptureWithin || detail.IsMouseCaptureWithin || (IsKeyboardFocusWithin && System.Windows.Input.Keyboard.FocusedElement is TextBox); } }
        public void Active(bool on) { meter.Stop(); w.Mix.Page = on; if (on) { w.Mix.Refresh(); Build(); meter.Start(); } }
        public void Redraw() { if (meter.IsEnabled) Build(); }
        static readonly string[] chat = { "discord", "teams", "ms-teams", "skype", "teamspeak", "ts3client_win64", "zoom", "guilded", "mumble" }; public static bool Chat(string key) { return chat.Contains(key); }

        public static AppMix Of(MainWindow w, string key) { AppMix m; if (!w.S.Apps.TryGetValue(key, out m)) w.S.Apps[key] = m = new AppMix(); return m; }
        /// Shared by the buttons, hotkeys and keyboard. What: mute, eq or mic. Returns a short message.
        public static string Flip(MainWindow w, string key, string what)
        {
            AppMix m = Of(w, key); MixApp a = w.Mix.Apps.FirstOrDefault(x => x.Key == key); string n = a != null ? a.Name : Label(key), r;
            if (what == "mute") { bool on = a != null ? !a.Mute : !m.Mute; m.Mute = on; w.Mix.Mute(key, on); r = n + (on ? " muted" : " on"); }
            else if (!Tap.Supported) { w.Say("This needs Windows 10 version 2004 or newer.", true); return n + ": not available"; }
            else if (what == "eq") { if (a != null) m.Mute = a.Mute; m.Eq = !m.Eq; if (m.Eq && m.Preset == "Normal" && m.Bass == 0 && m.Mid == 0 && m.Clear == 0 && m.Treble == 0) Preset(m, "Bass + Clear"); r = n + (m.Eq ? " EQ: " + m.Preset : " EQ off"); }
            else
            {
                if (!m.Mic && w.BoardTab().SendId == "" && !w.BoardTab().UseLine()) return "Mic is not set up yet"; if (a != null) m.Mute = a.Mute; m.Mic = !m.Mic; r = n + (m.Mic ? " plays in your mic" : " is out of your mic"); if (m.Mic && Chat(key)) w.Say("Careful: with " + n + " in your mic, people in the call may hear themselves.", true);
            }
            w.MixChanged(); return r;
        }
        public static string Label(string key) { return key.Length > 1 ? char.ToUpper(key[0]) + key.Substring(1) : key; }
        public static void Preset(AppMix m, string n) { double[] v = Easy.Get(n); m.Preset = n; m.Vol = v[4]; m.Bass = v[0]; m.Mid = v[1]; m.Clear = v[2]; m.Treble = v[3]; }

        FrameworkElement Strip(string key, string name, string tip, double lo, double hi, double db, Action<double> set, Func<double> now, Func<double> peak, bool chosen, Action pick, Action<ContextMenu> menu, params Button[] buttons)
        {
            Fader s = new Fader(lo, hi, db); s.Named(name + " volume"); s.ToolTip = "Double-click for 0 dB. After a click, the wheel and arrow keys work too."; bool quiet = false; DateTime moved = DateTime.MinValue; TextBox num = null; Action show = () => ((Action<string>)num.Tag)(s.Label);
            num = Ui.Box(s.Label, t => { double v; if (Fader.Read(t, lo, out v)) s.Value = Num.Clamp(v, lo, hi); show(); }, 76); num.TextAlignment = TextAlignment.Center; num.HorizontalAlignment = HorizontalAlignment.Center; num.Named(name + " volume in dB"); num.ToolTip = "Type a volume, such as -6"; s.ValueChanged += delegate { show(); if (quiet) return; moved = DateTime.UtcNow; set(s.Silent ? lo : Math.Round(s.Value, 1)); };
            Meter m = new Meter(); m.Width = 170; m.VerticalAlignment = VerticalAlignment.Center; m.LayoutTransform = new RotateTransform(-90); ticks.Add(() => { m.Push(peak()); double v = now(); if (!s.IsMouseCaptureWithin && !num.IsKeyboardFocusWithin && (DateTime.UtcNow - moved).TotalSeconds > 1 && Math.Abs(v - s.Value) > 0.06) { quiet = true; s.Value = v; quiet = false; } });
            Button title = Ui.Btn("", pick, "Ghost"); title.Content = new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold }; title.ToolTip = tip; title.Named("Show " + name); title.HorizontalAlignment = HorizontalAlignment.Stretch; StackPanel mid = Ui.H(m.Margin(0, 0, 6, 0), s); mid.HorizontalAlignment = HorizontalAlignment.Center; Button face = Faces.Pick(w, key, name, 44, Build); face.HorizontalAlignment = HorizontalAlignment.Center; StackPanel p = Ui.V(face, title.Margin(0, 2, 0, 0), mid.Margin(0, 8, 0, 4), num.Margin(0, 0, 0, 6)); foreach (Button b in buttons) { b.Margin(0, 4, 0, 0); b.HorizontalAlignment = HorizontalAlignment.Stretch; p.Children.Add(b); }
            Border c = new Border { Child = p, Uid = name, Width = 118, Padding = new Thickness(9), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Top }; c.Res(Border.BackgroundProperty, "Row").Res(Border.BorderBrushProperty, chosen ? "Accent" : "Line").Res(Border.CornerRadiusProperty, "Corner"); return c.Menu(menu).Margin(0, 0, 8, 8);
        }
        void Build()
        {
            stale = false; ticks.Clear(); eqs.Clear(); strips.Children.Clear(); if (!Env.TestConfig) try
                {
                    AudioDevice d = w.Devices.FirstOrDefault(x => x.Input && x.Default); if (d != null) { Endpoint e = Audio.Open(d); Button on = Ui.Btn(e.Mute ? "MUTED" : "ON", () => { w.Hot.Do("mute"); Build(); }, e.Mute ? null : "Primary").Named("Mute my mic"); double lo, hi; bool real = e.Range(out lo, out hi); double min = real ? Math.Max(lo, Math.Min(Fader.Low, hi - 1)) : Fader.Low, max = real ? hi : 0; Func<double> level = () => { double v = min; Safe(() => v = real ? (e.Volume <= 0 ? min : e.Level) : Fader.Db(e.Volume)); return Num.Clamp(v, min, max); };
                        strips.Children.Add(Strip(Faces.Mic, "My mic", d.Name, min, max, level(), v => Safe(() => { if (v <= min) e.Volume = 0; else if (real) e.Level = (float)v; else e.Volume = (float)Fader.Volume(v); }), level, () => { double v = 0; Safe(() => v = e.Peak); return v; }, false, () => w.Go(1), MicMenu, on)); }
                }
                catch (COMException) { }
            List<MixApp> apps = w.Mix.Apps; if (sel == "" || !apps.Any(a => a.Key == sel)) sel = apps.Count > 0 ? apps[0].Key : ""; foreach (MixApp x in apps)
            {
                string key = x.Key; AppMix m; w.S.Apps.TryGetValue(key, out m); Func<MixApp> cur = () => w.Mix.Apps.FirstOrDefault(q => q.Key == key) ?? x; Button on = null; on = Ui.Btn(x.Mute ? "MUTED" : "ON", () => { w.Say(Flip(w, key, "mute")); Build(); }, x.Mute ? null : "Primary").Named("Sound of " + x.Name);
                Button eq = Ui.Btn("EQ", () => OpenEq(key), m != null && m.Eq ? "Primary" : null).Named("EQ for " + x.Name), mic = Ui.Btn("MIC", () => { sel = key; string r = Flip(w, key, "mic"); if (!Chat(key) && w.BoardTab().SendId != "") w.Say(r); Build(); }, m != null && m.Mic ? "Primary" : null).Named("Friends hear " + x.Name); eqs[key] = eq; eq.ToolTip = "Open the EQ of this app. It stays on while you change it."; mic.ToolTip = "Play this app into your mic";
                strips.Children.Add(Strip(key, x.Name, x.Name, Fader.Low, 0, Fader.Db(x.Volume), v => w.Mix.Volume(key, Fader.Volume(v)), () => Fader.Db(cur().Volume), () => cur().Mute ? 0 : cur().Peak, key == sel, () => { sel = key; Build(); }, q => AppMenu(q, key, x.Name), on, eq, mic));
            }
            if (apps.Count == 0) strips.Children.Add(Ui.Wrap("No app is playing sound right now. Start some music or a game and it appears here.")); Places.Apply(w.S, "Mixer", strips); Detail();
        }
        static void Safe(Action a) { try { a(); } catch (COMException) { } catch (InvalidCastException) { } }
        void Detail()
        {
            MixApp a = w.Mix.Apps.FirstOrDefault(x => x.Key == sel); if (a == null) { detail.Content = null; return; } string key = a.Key; AppMix m = w.S.Apps.TryGetValue(key, out m) ? m : new AppMix(); Action custom = () => { }; StackPanel p = new StackPanel(); WrapPanel sets = new WrapPanel();
            if (a.Error != "") p.Children.Add(Ui.Wrap(a.Error, "Warn").Margin(0, 0, 0, 8)); foreach (string n in Easy.Names) { string q = n; Button b = Ui.Btn(q, () => Use(key, q), m.Eq && m.Preset == q || !m.Eq && q == "Normal" ? "Primary" : null); b.ToolTip = Easy.What[q]; b.Named(q + " for " + a.Name); custom += () => b.SetResourceReference(StyleProperty, typeof(Button)); sets.Children.Add(b.Margin(0, 0, 6, 6)); }
            eqTick = Ui.Check("EQ on", m.Eq, v => EqOn(key, v)); eqTick.Named("EQ on for " + a.Name); eqTick.ToolTip = "Turns the EQ off and on again without losing your settings"; p.Children.Insert(a.Error != "" ? 1 : 0, eqTick.Margin(0, 0, 0, 10)); p.Children.Add(sets); Action<string, double, Action<AppMix, double>> row = (t, v, f) => p.Children.Add(new SliderRow(t, "dB", -30, 30, v, 0, 0.5, x => { AppMix o = Of(w, key); bool was = o.Eq; f(o, x); o.Preset = "Custom"; if (!was) { o.Mute = a.Mute; o.Eq = true; } custom(); Button e; if (eqs.TryGetValue(key, out e)) e.SetResourceReference(StyleProperty, "Primary"); eqTick.IsChecked = true; w.MixChanged(); }, 130)); row("Boost", m.Vol, (o, v) => o.Vol = v); row("Bass", m.Bass, (o, v) => o.Bass = v); row("Mids", m.Mid, (o, v) => o.Mid = v); row("Clear", m.Clear, (o, v) => o.Clear = v); row("Treble", m.Treble, (o, v) => o.Treble = v);
            object same = "Where Windows sends it"; List<object> to = new List<object> { same }; List<AudioDevice> outs = w.Devices.Where(d => !d.Input).ToList(); to.AddRange(outs); object pick = m.Out == "" ? same : outs.FirstOrDefault(d => d.Guid == m.Out); if (pick == null) { pick = "Disconnected device"; to.Add(pick); }
            ComboBox speak = Ui.Combo(to, pick, o => { if (!(o is AudioDevice) && o != same) return; if (!Tap.Supported) { w.Say("This needs Windows 10 version 2004 or newer.", true); return; } AppMix x = Of(w, key); if (!x.Eq && x.Out == "") x.Mute = a.Mute; x.Out = o is AudioDevice ? ((AudioDevice)o).Guid : ""; w.MixChanged(); w.Say(a.Name + (x.Out == "" ? " plays where Windows sends it." : " now plays on " + ((AudioDevice)o).Connection + " while APO Studio is running.")); }); speak.Named("Speakers for " + a.Name); DockPanel sp = new DockPanel(); TextBlock sl = Ui.Text("Play it on"); sl.Width = 130; DockPanel.SetDock(sl, Dock.Left); sp.Children.Add(sl); sp.Children.Add(speak); p.Children.Add(sp.Margin(0, 8, 0, 0));
            p.Children.Add(new SliderRow("Volume for friends", "%", 0, 300, m.MicVol, 150, 1, v => { Of(w, key).MicVol = v; w.MixChanged(); }, 130).Margin(0, 8, 0, 8)); WrapPanel keys = new WrapPanel(); foreach (string[] k in new[] { new[] { "mute", "Mute" }, new[] { "eq", "EQ" }, new[] { "mic", "Mic" } }) { string id = "app:" + key + ":" + k[0]; Button b = null; b = Ui.Btn(k[1] + " key: " + (w.Hot.Failed.Contains(id) ? "in use" : w.Hot.Label(id).ToLowerInvariant() == "not set" ? "none" : w.Hot.Label(id)), () => { if (w.S.Hot.ContainsKey(id)) { w.Hot.Set(id, null); Build(); } else w.Hot.Pick(b, id, Build); }); b.ToolTip = w.S.Hot.ContainsKey(id) ? "Click to remove this key" : "Set a key"; b.Keys(w, id, Build); keys.Children.Add(b.Margin(0, 0, 6, 0)); }
            p.Children.Add(keys); p.Children.Add(Ui.Wrap("EQ and other speakers add a delay of about 50 ms, which is fine for music and chat. In fast shooters, leave it off for the game.").Margin(0, 8, 0, 0)); detail.Content = Ui.Card(a.Name, "These work without plugins and without Equalizer APO.", p);
        }
    }

    /// Full keyboard: click a key to choose what it does.
    public class KeyMap : StackPanel
    {
        readonly MainWindow w; int mods; public Action Rebuild;
        // label,virtual key,width in quarter keys. Key 0 is a gap, a negative key is shown but cannot be used.
        const string Rows = "F13,124,4|F14,125,4|F15,126,4|F16,127,4|F17,128,4|F18,129,4|F19,130,4|F20,131,4|F21,132,4|F22,133,4|F23,134,4|F24,135,4/Esc,-1,4|,0,4|F1,112,4|F2,113,4|F3,114,4|F4,115,4|,0,2|F5,116,4|F6,117,4|F7,118,4|F8,119,4|,0,2|F9,120,4|F10,121,4|F11,122,4|F12,123,4|,0,1|Prt,44,4|Scr,145,4|Pse,19,4/" +
            "`,192,4|1,49,4|2,50,4|3,51,4|4,52,4|5,53,4|6,54,4|7,55,4|8,56,4|9,57,4|0,48,4|-,189,4|=,187,4|Back,8,8|,0,1|Ins,45,4|Hm,36,4|PgU,33,4|,0,1|Num,-1,4|/,111,4|*,106,4|-,109,4/Tab,9,6|Q,81,4|W,87,4|E,69,4|R,82,4|T,84,4|Y,89,4|U,85,4|I,73,4|O,79,4|P,80,4|[,219,4|],221,4|\\,220,6|,0,1|Del,46,4|End,35,4|PgD,34,4|,0,1|7,103,4|8,104,4|9,105,4|+,107,4/" +
            "Caps,-1,7|A,65,4|S,83,4|D,68,4|F,70,4|G,71,4|H,72,4|J,74,4|K,75,4|L,76,4|;,186,4|',222,4|Enter,13,9|,0,14|4,100,4|5,101,4|6,102,4/Shift,-1,9|Z,90,4|X,88,4|C,67,4|V,86,4|B,66,4|N,78,4|M,77,4|,,188,4|.,190,4|/,191,4|Shift,-1,11|,0,5|↑,38,4|,0,5|1,97,4|2,98,4|3,99,4/Ctrl,-1,5|Win,-1,5|Alt,-1,5|Space,32,25|Alt,-1,5|Win,-1,5|Menu,93,5|Ctrl,-1,5|,0,1|←,37,4|↓,40,4|→,39,4|,0,1|0,96,8|.,110,4";
        public static IEnumerable<int> All { get { return Rows.Split('/').Length > 0 ? Parse().SelectMany(r => r).Where(k => k.Item2 > 0).Select(k => k.Item2) : null; } }
        static List<List<Tuple<string, int, int>>> Parse()
        {
            // "/" and "," are also keys, so read each entry from its end.
            List<List<Tuple<string, int, int>>> all = new List<List<Tuple<string, int, int>>>(); foreach (string row in System.Text.RegularExpressions.Regex.Split(Rows, @"(?<=\d)/")) { List<Tuple<string, int, int>> r = new List<Tuple<string, int, int>>(); foreach (string k in row.Split('|')) { int b = k.LastIndexOf(','), a = k.LastIndexOf(',', b - 1); r.Add(Tuple.Create(k.Substring(0, a), int.Parse(k.Substring(a + 1, b - a - 1)), int.Parse(k.Substring(b + 1)))); } all.Add(r); } return all;
        }
        public KeyMap(MainWindow w) { this.w = w; Draw(); }
        void Draw()
        {
            Children.Clear(); WrapPanel top = new WrapPanel(); top.Children.Add(Ui.Text("Together with:", "Muted").Margin(0, 0, 8, 0)); foreach (Tuple<string, int> m in new[] { Tuple.Create("No other key", 0), Tuple.Create("Ctrl", 2), Tuple.Create("Alt", 1), Tuple.Create("Shift", 4), Tuple.Create("Ctrl + Shift", 6), Tuple.Create("Ctrl + Alt", 3) }) { int v = m.Item2; top.Children.Add(Ui.Btn(m.Item1, () => { mods = v; Draw(); }, mods == v ? "Primary" : null).Named("Keys with " + m.Item1).Margin(0, 0, 6, 4)); }
            CheckBox live = Ui.Check("Sound mode: letters and numbers work alone (you can't type while it's on)", w.Hot.Single, v => { w.Hot.SetSingle(v); Draw(); }); Children.Add(top); Children.Add(live.Margin(0, 6, 0, 8)); Dictionary<int, string> used = new Dictionary<int, string>(); foreach (KeyValuePair<string, string> h in w.S.Hot) { Combo c = Combo.Parse(h.Value); if (c != null && c.Mods == mods) used[c.Vk] = w.Hot.Who(h.Value); }
            StackPanel rows = new StackPanel(); foreach (List<Tuple<string, int, int>> r in Parse())
            {
                StackPanel line = Ui.H(); foreach (Tuple<string, int, int> k in r)
                {
                    int vk = k.Item2; double width = k.Item3 * 11; if (vk == 0) { line.Children.Add(new Border { Width = width }); continue; } string id; used.TryGetValue(vk, out id); string does = id == null ? "" : w.Hot.Describe(id); Button b = null; b = Ui.Btn("", () => Menu(b, vk, id), id == null ? null : "Primary");
                    TextBlock big = new TextBlock { Text = k.Item1, FontSize = 11 }, small = new TextBlock { Text = does, FontSize = 8.5, TextTrimming = TextTrimming.CharacterEllipsis, Height = 11 }; b.Content = Ui.V(big, small); b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Padding = new Thickness(4, 2, 2, 1); b.MinWidth = 0; b.Width = width - 3; b.Height = 41; b.Margin(0, 0, 3, 3); b.IsEnabled = vk > 0; b.Menu(m => Fill(m, vk, id)); Combo c = new Combo { Mods = mods, Vk = Math.Max(1, vk) }; b.Named("Key " + c.Label); b.ToolTip = vk < 0 ? null : c.Label + (id == null ? ": nothing yet" : ": " + does + (w.Hot.Failed.Contains(id) ? " (another app already uses this key)" : !c.Safe && !w.Hot.Single ? " (turn on Sound mode to use it)" : "")); line.Children.Add(b);
                }
                rows.Children.Add(line);
            }
            Viewbox v2 = new Viewbox { Child = rows, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left }; Children.Add(v2);
        }
        void Menu(Button at, int vk, string id) { ContextMenu m = new ContextMenu(); Fill(m, vk, id); Ui.Popup(at, m); }
        void Fill(ContextMenu m, int vk, string id)
        {
            Combo c = new Combo { Mods = mods, Vk = vk }; Func<string, MenuItem> it = a => { MenuItem i = Ui.Item(Ui.Esc(w.Hot.Describe(a)), () => { w.Hot.Set(a, c); if (!w.S.Tray && w.S.Hot.Count == 1) w.S.Tray = true; if (!c.Safe && !w.Hot.Single) w.Say("Saved. Turn on Sound mode to use " + c.Label + " by itself."); if (Rebuild != null) Rebuild(); }); i.IsChecked = a == id; return i; }; Action<string, IEnumerable<string>> sub = (t, l) => { MenuItem s = Ui.Item(t, null); foreach (string a in l) s.Items.Add(it(a)); if (s.Items.Count > 0) m.Items.Add(s); };
            sub("Play a sound", w.S.Clips.Select(x => "clip:" + x.Id)); m.Items.Add(it("random")); m.Items.Add(it("stopclips")); m.Items.Add(it("panic")); m.Items.Add(it("skip")); m.Items.Add(it("folder")); m.Items.Add(it("clipthat")); m.Items.Add(it("say")); m.Items.Add(it("mini")); m.Items.Add(new Separator()); sub("Music", new[] { "music:play", "music:next", "music:prev", "music:mic", "song:play", "song:next", "song:prev" }); sub("Voice changer", Vox.Names.Select(n => "vox:" + n)); foreach (string key in w.Mix.Apps.Select(a => a.Key).Concat(w.S.Apps.Keys).Distinct().OrderBy(x => x).Take(20)) sub(MixPage.Label(key), new[] { "app:" + key + ":mute", "app:" + key + ":eq", "app:" + key + ":mic" });
            sub("Simple presets", new[] { "easy" }.Concat(Easy.Names.Select(n => "easy:" + n))); sub("My presets", ToolsFile.Sets(w).Select(l => "set:" + l.Args).Distinct()); sub("Mic and effects", new[] { "hold", "pack", "mute", "voice", "fx", "fps", "keys" }); if (id != null) { m.Items.Add(new Separator()); m.Items.Add(Ui.Item("Clear this key", () => { w.Hot.Set(id, null); if (Rebuild != null) Rebuild(); })); }
        }
    }
}
