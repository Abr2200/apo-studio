using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
namespace ApoStudio
{
    /// Robot user plus junk files. Always run on a copy: --config <copy> --data <temp> --seed n --steps n. Never touches devices, autostart, the clipboard or the internet.
    static class Stress
    {
        static Random R; static readonly Dictionary<string, int> bugs = new Dictionary<string, int>(); static string last = ""; static int beat; static readonly StringBuilder trail = new StringBuilder();
        static void Bug(string where, Exception ex) { string at = string.Join(" < ", (ex.StackTrace ?? "").Split('\n').Where(x => x.Contains("ApoStudio.") && !x.Contains("Stress")).Take(3).Select(x => x.Trim().Replace("at ApoStudio.", "").Split('(')[0])); string k = ex.GetType().Name + ": " + ex.Message.Split('\n')[0].Trim() + " @ " + at; int n; bugs.TryGetValue(k, out n); bugs[k] = n + 1; if (n == 0) Console.WriteLine("BUG [" + where + "] " + k); }
        static void Bug(string s) { int n; bugs.TryGetValue(s, out n); bugs[s] = n + 1; if (n == 0) Console.WriteLine("BUG " + s); }
        static void Pump(int ms = 0) { DateTime end = DateTime.UtcNow.AddMilliseconds(ms); do { DispatcherFrame f = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, (Action)(() => f.Continue = false)); Dispatcher.PushFrame(f); if (ms > 0) Thread.Sleep(5); } while (DateTime.UtcNow < end); beat++; }
        delegate bool Each(IntPtr h, IntPtr p); [System.Runtime.InteropServices.DllImport("user32")] static extern bool EnumWindows(Each e, IntPtr p); [System.Runtime.InteropServices.DllImport("user32")] static extern bool EnumChildWindows(IntPtr h, Each e, IntPtr p); [System.Runtime.InteropServices.DllImport("user32")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid); [System.Runtime.InteropServices.DllImport("user32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n); [System.Runtime.InteropServices.DllImport("user32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
        static string Dialogs() { StringBuilder r = new StringBuilder(); int me = System.Diagnostics.Process.GetCurrentProcess().Id; Each text = (h, p) => { StringBuilder t = new StringBuilder(500); GetWindowTextW(h, t, 500); if (t.Length > 0) r.Append(t.ToString().Replace("\n", " ")).Append(" / "); return true; }; EnumWindows((h, p) => { int pid; GetWindowThreadProcessId(h, out pid); StringBuilder c = new StringBuilder(50); GetClassNameW(h, c, 50); if (pid == me && c.ToString() == "#32770") { text(h, p); EnumChildWindows(h, text, p); } return true; }, IntPtr.Zero); return r.Length == 0 ? "none" : r.ToString(); }
        static T Any<T>(IList<T> a) { return a[R.Next(a.Count)]; }

        static readonly string[] Seeds = { "Preamp: -6 dB", "Filter 1: ON PK Fc 100 Hz Gain 3 dB Q 1", "Filter: ON LSC 10.8 dB Fc 300 Hz Gain 5 dB", "Filter: ON LS 6dB Fc 50 Hz Gain 7.2 dB", "Filter: ON BP Fc 900 Hz Q 0.7", "GraphicEQ: 25 0; 40 1; 63 -2", "Delay: 10 ms", "Delay: 40 samples", "Copy: L=0.5*L+0.5*R R=-3dB*L", "Channel: L R", "Device: all", "Stage: post-mix capture", "Include: other.txt", "Include: junk.txt", "Convolution: a b.wav", "VSTPlugin: Library GGain.dll Gain 0.5", "VSTPlugin: Library \"a b.dll\" ChunkData \"AAAA\"", "LoudnessCorrection: State 1 ReferenceLevel 75 ReferenceOffset 0 Attenuation 1.0", "If: sampleRate == 48000", "ElseIf: 1", "Else:", "EndIf:", "Eval: x=1", "# note", "", "   ", "random text" };
        static readonly string[] Bits = { "0", "-", ".", "999999999999", "1e308", "NaN", " ", "", "\"", "<", "|", ":", ";", "é", "\u0007", "\t", "*", "\\", "..\\", "C:\\", "ON", "dB", "=", "1/0", "\uD83D", "%", "{0}", "_", "Hz" };
        static string Junk() { string s = Any(Seeds); for (int i = R.Next(4); i > 0; i--) { int a = R.Next(s.Length + 1), n = R.Next(Math.Min(4, s.Length - a) + 1); s = s.Substring(0, a) + (R.Next(5) == 0 ? "" : Any(Bits)) + s.Substring(a + n); } return s; }

        static void Parsers(int n)
        {
            string dir = Path.Combine(Env.ConfigDir, "junkdir"); Directory.CreateDirectory(dir); string file = Path.Combine(dir, "junk.txt");
            for (int i = 0; i < n; i++)
            {
                beat++; string[] rows = Enumerable.Range(0, R.Next(1, 12)).Select(x => Junk()).ToArray(); string shown = string.Join(" | ", rows);
                try { Curve c = new Analyzer(48000, new[] { "L", "R" }, "Speakers X {g}", p => p == "x" ? rows : new[] { "Preamp: 0 dB" }).Run("x", "L"); if (c.Db.Any(v => double.IsNaN(v) || double.IsInfinity(v))) Bug("graph has impossible numbers"); if (c.Db.Any(double.IsNaN) && bugs.Count < 40) trail.AppendLine("nan: " + shown); } catch (Exception ex) { Bug("graph " + shown, ex); }
                foreach (string r in rows) try { ConfigLine l = new ConfigLine(r); ConfigLine b = new ConfigLine(new ConfigLine(l.Compose(!l.Enabled, l.Args)).Compose(l.Enabled, l.Args)); if (l.Kind != Kind.Text && (b.Args != l.Args || b.Enabled != l.Enabled)) Bug("off and on changes the row: " + r); FilterSpec f = l.Kind == Kind.Filter ? FilterSpec.TryParse(l.Args) : null; if (f != null && FilterSpec.TryParse(f.ToString()) == null) Bug("filter cannot be read back: " + r + " -> " + f); } catch (Exception ex) { Bug("row " + r, ex); }
                try
                {
                    string nl = Any(new[] { "\r\n", "\n" }); StringBuilder sb = new StringBuilder(); foreach (string r in rows) sb.Append(r).Append(R.Next(12) == 0 ? "\n" : nl); if (R.Next(2) == 0) sb.Length = Math.Max(0, sb.Length - nl.Length); File.WriteAllBytes(file, Encoding.UTF8.GetBytes(sb.ToString())); ConfigDoc d = ConfigDoc.Load(file);
                    if (d.Lines.Any(l => l.Raw.Contains("\n"))) Bug("two lines of a file shown as one row"); string t0 = d.Text(); int edits = R.Next(1, 8), did = 0;
                    for (int k = 0; k < edits; k++) { if (d.Lines.Count == 0) { d.Insert(0, new[] { Junk() }); did++; continue; } ConfigLine l = Any(d.Lines); switch (R.Next(4)) { case 0: string j = Junk(); if (j != l.Raw) { d.Edit(l, j, null); did++; } break; case 1: d.Insert(R.Next(d.Lines.Count + 1), new[] { Junk(), Junk() }); did++; break; case 2: d.Remove(new[] { l }); did++; break; case 3: d.Move(new[] { l }, R.Next(d.Lines.Count + 1)); did++; break; } }
                    string t1 = d.Text(); while (d.CanUndo) d.Undo(); if (d.Text() != t0) Bug("undoing everything does not restore the file"); while (d.CanRedo) d.Redo(); if (d.Text() != t1) Bug("redo does not restore the edits"); d.Save(file); ConfigDoc e = ConfigDoc.Load(file); if (!e.Lines.Select(l => l.Raw).SequenceEqual(d.Lines.Select(l => l.Raw)) && d.Lines.Count > 0 && d.Lines.Last().Raw != "") Bug("saved file reads back differently" + (d.Lines.Any(l => l.Raw.Contains("\uD83D")) ? " (only the half character)" : ": " + string.Join(" | ", d.Lines.Select(l => l.Raw)) + " => " + string.Join(" | ", e.Lines.Select(l => l.Raw))));
                }
                catch (Exception ex) { Bug("file " + shown, ex); }
            }
            Directory.Delete(dir, true);
        }

        static void Broken(int n)
        {
            string f = Path.Combine(Env.DataDir, "settings.json"); Settings s = new Settings(); s.Hot["pack"] = "2,80"; s.Clips.Add(new Clip { Id = "a", Name = "b", File = "c.wav" }); s.Audio.Eq = new double[10].ToList(); s.Save(); Pump(400); string good = File.Exists(f) ? File.ReadAllText(f) : new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(s);
            for (int i = 0; i < n; i++)
            {
                beat++; string t = good; for (int k = R.Next(1, 4); k > 0; k--) switch (R.Next(4)) { case 0: t = t.Substring(0, R.Next(t.Length)); break; case 1: { int a = R.Next(t.Length), m = R.Next(Math.Min(12, t.Length - a)); t = t.Remove(a, m).Insert(a, Any(Bits)); break; } default: { System.Text.RegularExpressions.MatchCollection v = System.Text.RegularExpressions.Regex.Matches(t, ":(\"[^\"]*\"|-?[\\d.]+|true|false)"); if (v.Count == 0) break; System.Text.RegularExpressions.Match x = v[R.Next(v.Count)]; t = t.Remove(x.Index + 1, x.Length - 1).Insert(x.Index + 1, Any(new[] { "null", "-5", "0", "1e300", "\"x\"", "\"\"", "[]", "{}", "NaN", "true" })); break; } } if (t == "") t = " ";
                File.WriteAllBytes(f, Encoding.UTF8.GetBytes(t)); try
                {
                    Settings r = Settings.Load(); Theming.Apply(r.Theme); if (r.Audio.Eq == null || r.Clips.Any(c => c == null || c.File == null || c.Name == null || c.Id == null) || r.Theme.Image == null || r.Channel == null || r.Layout == null || r.Audio.Device == null || r.Device == null || r.Hot.Values.Any(z => z == null)) Bug("damaged settings leave empty values"); new CornerRadius(r.Theme.Corner); new GridLength(r.AnalysisH); Window w = new Window(); w.Width = r.W; w.Height = r.H;
                    ToolsFile.Build(r.Audio, "", new[] { 48000 }); if (r.Audio.EchoTime > 100000) Bug("damaged settings give a huge echo");
                }
                catch (Exception ex) { Bug("settings", ex); }
            }
            foreach (string x in Directory.GetFiles(Env.DataDir)) File.Delete(x);
        }

        // ---------- robot user ----------
        static readonly string[] No = { "…", "Open folder", "Open config folder", "Open backups", "Open plugin folder", "Website", "website", "Choose equalizer devices", "Windows sound settings", "Classic sound", "original editor", "Choose my mic", "Choose devices", "Download page", "Install", "Import", "Start with Windows", "Cut", "Copy", "Paste", "Exit", "Find it for me", "Open panel", "Swap for another", "Choose plugin", "Show file in folder", "Mute", "Save", "Open (", "New", "which devices use", "Browse", "Open Spotify", "Get Voicemeeter", "Choose my speakers", "Sound mode" };
        static string NameOf(FrameworkElement e) { string n = System.Windows.Automation.AutomationProperties.GetName(e), c = ""; ContentControl cc = e as ContentControl; if (cc != null) c = cc.Content as string ?? ""; HeaderedItemsControl h = e as HeaderedItemsControl; if (h != null) c = h.Header as string ?? ""; return (n + " " + c + " " + (e.ToolTip as string ?? "")).Trim(); }
        static string Card(DependencyObject e) { for (; e != null; e = VisualTreeHelper.GetParent(e)) { Border b = e as Border; StackPanel s = b == null ? null : b.Child as StackPanel; if (s != null && s.Children.Count > 0 && s.Children[0] is TextBlock && ((TextBlock)s.Children[0]).FontSize == 15) return ((TextBlock)s.Children[0]).Text; } return ""; }
        static bool Allowed(FrameworkElement e) { string n = NameOf(e), c = Card(e); return !No.Any(n.Contains) && c != "Input" && c != "Output" && c != "App volumes" && c != "Mic test"; }
        static IEnumerable<FrameworkElement> All(DependencyObject d) { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { DependencyObject c = VisualTreeHelper.GetChild(d, i); FrameworkElement f = c as FrameworkElement; if (f != null && f.Visibility != Visibility.Visible) continue; if (f != null) yield return f; foreach (FrameworkElement x in All(c)) yield return x; } }
        static void Call(object o, string m, params object[] a) { for (Type t = o.GetType(); t != null; t = t.BaseType) { MethodInfo i = t.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly).FirstOrDefault(x => x.Name == m && x.GetParameters().Length == a.Length); if (i != null) { try { i.Invoke(o, a); } catch (TargetInvocationException ex) { throw ex.InnerException; } return; } } throw new MissingMethodException(m); }
        static void Menu(ItemsControl m, int depth) { List<MenuItem> it = m.Items.OfType<MenuItem>().Where(x => x.IsEnabled && !No.Any(((x.Header as string) ?? "").Contains)).ToList(); if (it.Count == 0) return; MenuItem i = Any(it); if (i.Items.Count > 0 && depth < 4) { Menu(i, depth + 1); return; } last += " > " + i.Header; i.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, i)); }
        static void Step(MainWindow w)
        {
            if (R.Next(14) == 0) { int g = R.Next(4); last = "page " + g; w.Go(g); return; }
            if (R.Next(25) == 0) { string h = Any(new[] { "pack", "voice", "fx", "easy", "music:mic", "music:play", "app:spotify:eq", "app:game:mute", "app:discord:mic", "app:gone:eq", "fps", "easy:Bass", "easy:none" }); last = "hotkey " + h; w.Hot.Do(h); return; }
            if (R.Next(30) == 0 && !w.Docs.Any(d => d.Dirty)) { last = "file changed by another program"; string p = Env.MainConfig; if (File.Exists(p)) File.AppendAllText(p, "\r\n" + Junk().Replace("\uD83D", "")); Call(w, "CheckDisk"); return; }
            List<FrameworkElement> e = All(w).Where(x => x.IsEnabled && (x is ButtonBase || x is ComboBox || x is Slider || x is Knob || x is TextBox || x is GraphBase) && Allowed(x)).ToList(); if (e.Count == 0) { w.Go(R.Next(5)); return; }
            FrameworkElement f = Any(e); last = f.GetType().Name + " \"" + NameOf(f) + "\""; trail.AppendLine(last);
            if (f is ButtonBase) { if (NameOf(f).StartsWith("Close ") && w.Docs.Any(d => d.Dirty)) return; Call(f, "OnClick"); }
            else if (f is ComboBox) { ComboBox c = (ComboBox)f; if (c.Items.Count > 0) c.SelectedIndex = R.Next(c.Items.Count); }
            else if (f is Slider) { Slider s = (Slider)f; s.Value = s.Minimum + R.NextDouble() * (s.Maximum - s.Minimum); }
            else if (f is Knob) { Knob k = (Knob)f; Call(k, "Go", k.Min + R.NextDouble() * (k.Max - k.Min)); }
            else if (f is TextBox) { TextBox t = (TextBox)f; t.Text = R.Next(3) == 0 ? Junk() : Any(Bits); t.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, t, null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent }); }
            else { FieldInfo hot = f.GetType().GetField("hot", BindingFlags.Instance | BindingFlags.NonPublic); int n = f is GraphicEqView ? ((GraphicEqView)f).Pts.Count : ((ResponseGraph)f).Handles.Count; hot.SetValue(f, n == 0 ? -1 : R.Next(n)); f.InvalidateVisual(); if (R.Next(2) == 0) f.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, R.Next(2) == 0 ? 120 : -120) { RoutedEvent = UIElement.MouseWheelEvent }); }
        }

        static void Ok(bool c, string n) { Console.WriteLine((c ? "ok   " : "FAIL ") + n); if (!c) Bug("scenario: " + n); }
        static void Blur(TextBox t) { t.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, t, null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent }); }
        static T Named<T>(DependencyObject w, string n) where T : FrameworkElement { return All(w).OfType<T>().FirstOrDefault(x => NameOf(x).Contains(n)); }
        static bool Lit(Button b) { return b != null && b.Style != null && b.Style == Application.Current.FindResource("Primary"); }
        /// Bugs that were found by hand once; they must not come back.
        static void Again(MainWindow w)
        {
            w.S.Apps.Clear(); w.Go(4); Pump(400); Call(Named<Button>(w, "Show Spotify"), "OnClick"); Pump(150); Call(Named<Button>(w, "Gaming for Spotify"), "OnClick"); Pump(150);
            Ok(Lit(Named<Button>(w, "Gaming for Spotify")), "chosen preset is lit"); MixPage.Of(w, "spotify").Eq = false; w.MixRedraw(); Pump(150); Slider b = All(w).OfType<Slider>().First(x => System.Windows.Automation.AutomationProperties.GetName(x) == "Bass"); b.Value = 9; Pump(150); Ok(MixPage.Of(w, "spotify").Eq && Lit(Named<Button>(w, "EQ for Spotify")) && !Lit(Named<Button>(w, "Gaming for Spotify")) && !Lit(Named<Button>(w, "Normal for Spotify")), "moving a slider lights EQ and clears the preset"); w.S.Apps.Clear(); w.MixChanged();
            if (w.S.Clips.Count > 0) { Clip c = w.S.Clips.Last(); bool was = c.Loop; c.Loop = true; w.Hot.Do("clip:" + c.Id); Pump(300); Ok(Board.Playing(c.Id), "a key starts a repeating sound"); w.Hot.Do("clip:" + c.Id); Pump(200); Ok(!Board.Playing(c.Id), "the same key stops it"); c.Loop = was; Board.Stop(); }
        }
        static void Mixing(MainWindow w)
        {
            w.S.BoardSend = ""; w.S.BoardMic = ""; w.S.Apps.Clear(); Vm.FakeKind = 0; Vm.Fake = new Dictionary<string, float> { { "Strip[0].B1", 1 }, { "Strip[4].Gain", -60 } }; w.Go(4); Pump(400); Ok(Named<Button>(w, "EQ for Spotify") != null && Named<Slider>(w, "Game volume") != null, "mixer shows a strip for each app"); Call(Named<Button>(w, "Friends hear Spotify"), "OnClick"); Pump(100); Ok(!MixPage.Of(w, "spotify").Mic, "music stays out of the mic until that is set up");
            w.Go(3); Pump(200); Call(Named<Button>(w, "Play through my mic"), "OnClick"); Pump(1200); bool there = w.Devices.Any(d => d.Connection == "Voicemeeter Out B1"); Ok(!there || (w.BoardTab().SendId != "" && Vm.Get("Strip[4].B1") == 1 && Vm.Get("Strip[4].Gain") == 0), "one click connects the soundboard to the mic"); if (there) { Call(Named<Button>(w, "Play music in my mic"), "OnClick"); Pump(700); Ok(MixPage.Of(w, "spotify").Mic && Named<Button>(w, "Friends hear your music") != null, "music goes into the mic"); w.Hot.Do("music:mic"); Pump(500); Ok(!MixPage.Of(w, "spotify").Mic, "a key takes it out again"); }
            Call(Named<Button>(w, "Next song"), "OnClick"); Pump(500); Ok(Music.Last == "next", "song buttons work"); w.Go(4); Pump(100); Call(Named<Button>(w, "EQ for Game"), "OnClick"); Pump(100); Ok(MixPage.Of(w, "game").Eq && MixPage.Of(w, "game").Preset == "Bass + Clear", "EQ button turns on a sound you can hear"); Call(Named<Button>(w, "Gaming for Game"), "OnClick"); Pump(100); Ok(MixPage.Of(w, "game").Preset == "Gaming" && MixPage.Of(w, "game").Clear == 6, "app preset"); w.Hot.Do("app:game:mute"); Ok(w.Mix.Apps.First(a => a.Key == "game").Mute, "mute key for one app"); w.Hot.Do("app:game:mute");
            w.Hot.Do("easy:Clear"); Pump(500); Ok(w.S.Audio.On && w.S.Audio.Clarity == 5 && File.ReadAllText(Path.Combine(Env.ConfigDir, ToolsFile.Name)).Contains("Fc 3500 Hz Gain 5 dB"), "simple preset is written without plugins"); w.Hot.Do("easy"); Pump(300); Ok(w.S.Audio.Bass == 6 && w.S.Audio.Clarity == 4, "next simple preset");
            w.Go(3); Pump(200); Action<ContextMenu> was = Ui.PopupHook; try { Ui.PopupHook = m => { MenuItem i = m.Items.OfType<MenuItem>().First(x => (x.Header as string) == "Music").Items.OfType<MenuItem>().First(x => (x.Header as string) == "Next song"); i.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); }; Button k = All(w).OfType<Button>().First(b => NameOf(b).StartsWith("Key Q ")); Call(k, "OnClick"); Pump(200); Ok(w.S.Hot.ContainsKey("music:next") && w.S.Hot["music:next"] == "0,81" && !w.Hot.Failed.Contains("music:next"), "keyboard assigns a letter key"); } finally { Ui.PopupHook = was; w.Hot.Set("music:next", null); }
            foreach (string n in LiveView.Names) { w.S.Theme.Live = n; w.ApplyTheme(); Pump(60); } w.S.Theme.Live = "None"; w.ApplyTheme(); w.Hot.Do("fps"); Ok(w.Fps.On, "FPS counter on"); w.Hot.Do("fps"); Ok(!w.Fps.On, "FPS counter off"); w.S.Audio.On = false; w.AudioTab().Commit(); Pump(400);
        }
        static void Finds(MainWindow w)
        {
            string cfg = Env.MainConfig; List<string> sets = ToolsFile.Sets(w).Select(l => l.Args).ToList(); Ok(sets.Count > 1, sets.Count + " presets found in config.txt"); string other = sets.Last(x => x != ToolsFile.Sets(w).Where(l => l.Enabled).Select(l => l.Args).FirstOrDefault()); w.Hot.Do("set:" + other); Pump(300); Ok(ToolsFile.Sets(w).Where(l => l.Enabled).Select(l => l.Args).SequenceEqual(new[] { other }) && File.ReadAllText(cfg).Contains("\nInclude: " + other), "a preset key turns only that preset on"); w.Hot.Do("preset"); Pump(300); Ok(ToolsFile.Sets(w).Count(l => l.Enabled) == 1 && ToolsFile.Sets(w).First(l => l.Enabled).Args != other, "next preset"); w.Hot.Do("set:gone.txt");
            List<Hit> all = Search.Index(w); List<string> miss = new List<string>(); foreach (Hit h in all.Where(x => x.Target != null)) { h.Go(); Pump(30); FrameworkElement page = h.Where == "Audio" ? (FrameworkElement)w.AudioTab() : h.Where == "Soundboard" ? w.BoardTab() : (FrameworkElement)w.SettingsP; if (Search.Locate(page, h.Target) == null) miss.Add(h.Where + "/" + h.Target); } Ok(miss.Count == 0, all.Count(x => x.Target != null) + " searchable settings all lead somewhere; missing: " + string.Join(", ", miss));
            w.Go(2); Pump(50); TextBox t = Named<TextBox>(w, "Search settings"); t.Text = "horn"; Pump(100); Ok(Named<Button>(w, "Play Horn") != null, "search finds your own sound"); t.Text = "telephone"; Pump(100); Call(Named<Button>(w, "Use Telephone"), "OnClick"); Pump(600); Ok(w.S.Audio.On && w.S.Audio.Voice == "Telephone", "search result can be used right away"); t.Text = "bass"; Pump(50); Call(w.SettingsP, "First"); Pump(100); Ok(t.Text == "" && w.AudioTab().IsVisible, "opening a result clears the search and shows its page"); w.Go(2); foreach (string q in new[] { "zzzz", "\"(", "é", " ", "sound" }) { t.Text = q; Pump(20); } Ok(Named<Button>(w, "Add custom sounds") != null || All(w).OfType<Button>().Any(b => (b.Content as string) == "Add custom sounds…"), "add your own sounds from search"); w.SettingsP.Show("Setup"); Pump(50); Ok(t.Text == "" && Named<Button>(w, "Restore ") != null, "backups are listed"); foreach (string n in new[] { "Appearance", "Hotkeys", "FPS counter", "Get plugins", "Setup and general" }) Ok(All(w.SettingsP).OfType<Tgl>().Any(b => (b.Content as string) == n && b.IsVisible), "settings menu shows " + n);
            w.S.Audio.PackOff = 1; w.Hot.Do("pack"); Ok(w.S.Audio.Packing, "packing on"); Pump(1600); Ok(!w.S.Audio.Packing, "packing turns itself off"); w.S.Audio.PackOff = 0; w.S.Audio.On = false; w.S.Audio.Voice = "None"; w.AudioTab().Commit(); Pump(500);
        }
        /// Things a random robot cannot judge.
        static void Scenarios(MainWindow w, string wav)
        {
            string junk = Path.Combine(Env.DataDir, "not a sound.mp3"); File.WriteAllText(junk, "hello"); w.Go(3); Pump(100); int before = w.S.Clips.Count; w.BoardTab().AddFiles(new[] { junk, wav }); Pump(2500); Ok(w.S.Clips.Count == before + 1, "a bad sound file does not stop the next one"); Clip c = w.S.Clips.Last();
            ContextMenu m = null; Ui.PopupHook = x => m = x; Action rename = () => { Call(Named<Button>(w, "Options for " + c.Name), "OnClick"); m.Items.OfType<MenuItem>().First(x => (string)x.Header == "Rename").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); Pump(50); };
            rename(); TextBox t = Named<TextBox>(w, "New name"); Ok(t != null, "rename box opens"); Blur(t); Pump(100); Ok(Named<TextBox>(w, "New name") == null && Named<Button>(w, "Play " + c.Name) != null, "leaving the rename box unchanged brings the button back"); rename(); t = Named<TextBox>(w, "New name"); t.Text = "Horn"; Blur(t); Pump(100); Ok(c.Name == "Horn" && Named<Button>(w, "Play Horn") != null, "rename works");
            w.Go(1); Pump(100); Call(w, "New"); Pump(50); Ok(((ContentControl)typeof(MainWindow).GetField("page", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(w)).Content == typeof(MainWindow).GetField("eq", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(w), "New shows the new file"); w.Select(w.Docs[0]);
            w.S.Audio.On = true; w.AudioTab().Commit(); Pump(500); ConfigLine inc = w.Docs[0].Lines.FirstOrDefault(l => l.Args == ToolsFile.Name); Ok(inc != null && inc.Enabled, "effects row is added"); if (inc != null) w.Docs[0].Remove(new[] { inc }); Pump(500); w.Go(1); Pump(100); Ok(!w.S.Audio.On, "deleting the row turns the switch off"); Slider v = All(w).OfType<Slider>().First(x => NameOf(x).StartsWith("Bass")); Chk on = Named<Chk>(w, "Use sound effects"); Call(on, "OnClick"); v.Value = 7; Call(w.AudioP, "Flush"); Ok(File.ReadAllText(Path.Combine(Env.ConfigDir, ToolsFile.Name)).Contains("Gain 7 dB") && ToolsFile.MicLinked == false, "a change made right before closing is kept"); w.Go(0); Pump(200); Finds(w); Mixing(w); Again(w);
        }

        [STAThread] static int Main(string[] a)
        {
            Func<string, int, int> arg = (n, d) => { int i = Array.IndexOf(a, n); return i < 0 ? d : int.Parse(a[i + 1]); }; int seed = arg("--seed", 1), steps = arg("--steps", 1500); R = new Random(seed); Program.Overrides(a);
            if (!Env.TestConfig || !a.Contains("--data")) { Console.WriteLine("Refusing to run on real files. Give --config and --data copies."); return 9; } Directory.CreateDirectory(Env.DataDir);
            Thread dog = new Thread(() => { int was = -1; while (true) { Thread.Sleep(30000); if (beat == was) { Console.WriteLine("BUG FROZEN after: " + last + " | open dialog: " + Dialogs()); Environment.Exit(3); } was = beat; } }); dog.IsBackground = true; dog.Start();
            Application app = Program.Boot(); app.ShutdownMode = ShutdownMode.OnExplicitShutdown; app.DispatcherUnhandledException += (o, e) => { e.Handled = true; Bug(last, e.Exception); };
            Theming.Apply(new ThemeData()); Broken(arg("--settings", 600)); Parsers(arg("--parsers", 1500));
            File.WriteAllBytes(Path.Combine(Env.ConfigDir, "junk.txt"), Encoding.UTF8.GetBytes(string.Join("\r\n", Enumerable.Range(0, 40).Select(x => Junk()))));
            Settings s = new Settings { Open = new List<string> { Env.MainConfig, Path.Combine(Env.ConfigDir, "junk.txt") }, Active = Env.MainConfig, Tray = false, Osd = false, BoardVol = 0, BoardHearVol = 0 }; for (int i = 0; i < 4; i++) s.Clips.Add(new Clip { Id = "c" + i, Name = "Missing " + i, File = "missing" + i + ".wav" });
            MainWindow w = new MainWindow(s) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false }; Ui.PopupHook = m => Menu(m, 0); w.Show(); Pump(300); long mem = 0; int wv = Array.IndexOf(a, "--wav"); if (wv >= 0) try { Scenarios(w, a[wv + 1]); } catch (Exception ex) { Bug("scenario", ex); } Ui.PopupHook = m => Menu(m, 0);
            for (int i = 0; i < steps; i++)
            {
                try { Step(w); } catch (Exception ex) { Bug(last, ex); } Pump(R.Next(6) == 0 ? 60 : 0); if (i == steps / 4) mem = GC.GetTotalMemory(true); if (Quick.Capture != null && R.Next(3) == 0) { w.Go(0); Quick.Capture = null; w.Hot.Register(); }
                foreach (ConfigDoc d in w.Docs.Where(d => d.Lines.Count > 150).ToList()) d.Remove(d.Lines.Skip(60).ToList());
            }
            w.S.Instant = true; Pump(900); foreach (ConfigDoc d in w.Docs) { if (d.Path == null) continue; Call(w, "CheckDisk"); Encoding enc; if (d.Dirty) { try { d.Save(d.Path); } catch (Exception ex) { Bug("save", ex); } } else if (ConfigDoc.ReadText(d.Path, out enc).Replace("\r", "") != d.Text().Replace("\r", "")) { string[] disk = ConfigDoc.ReadText(d.Path, out enc).Replace("\r", "").Split('\n'); ConfigLine x = d.Lines.Where((l, i) => i >= disk.Length || disk[i] != l.Raw).FirstOrDefault(); Bug("window and file differ: " + d.Name + (d.Lines.Any(l => l.Raw.Contains("\uD83D")) ? " (only the half character)" : " at " + (x == null ? "end" : x.Raw))); } }
            Console.WriteLine("seed " + seed + ": " + steps + " actions, " + bugs.Count + " kinds of bug, memory " + mem / 1048576 + " -> " + GC.GetTotalMemory(true) / 1048576 + " MB"); File.WriteAllText(Path.Combine(Env.DataDir, "trail.txt"), trail.ToString()); foreach (ConfigDoc d in w.Docs.Where(x => x.Path == null).ToList()) w.Docs.Remove(d); w.Leaving = true; w.Close(); return bugs.Count;
        }
    }
}
