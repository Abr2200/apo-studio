using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace ApoStudio
{
    /// One thing the search bar can find: a control to show, or something to use right away.
    public class Hit
    {
        public string Title, Where, Words = "", Target, Verb = "Show"; public Action Go;
        /// 0 = no match; higher is better. Every word typed must appear somewhere.
        public int Score(string[] q)
        {
            string t = Title.ToLowerInvariant(), all = t + " " + Where.ToLowerInvariant() + " " + Words.ToLowerInvariant(); if (q.Length == 0 || !q.All(all.Contains)) return 0;
            return t.StartsWith(string.Join(" ", q)) ? 4 : q.All(x => t.StartsWith(x) || t.Contains(" " + x)) ? 3 : q.All(t.Contains) ? 2 : 1;
        }
    }

    public static class Search
    {
        public static string[] Split(string s) { return s.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); }
        public static List<Hit> Index(MainWindow w)
        {
            List<Hit> r = new List<Hit>(); Action<string, string, string> set = (tab, title, words) => r.Add(new Hit { Title = title, Where = "Settings, " + (tab == "Plugins" ? "Get plugins" : tab == "Fps" ? "FPS counter" : tab), Words = words, Target = title, Go = () => { w.Go(2); w.SettingsP.Show(tab); Reveal(w.SettingsP, title); } });
            Action<string, string> aud = (title, words) => r.Add(new Hit { Title = title, Where = "Audio", Words = words, Target = title, Go = () => { w.Go(1); Reveal(w.AudioTab(), title); } }), brd = (title, words) => r.Add(new Hit { Title = title, Where = "Soundboard", Words = words, Target = title, Go = () => { w.Go(3); Reveal(w.BoardTab(), title); } });
            Action<string, string, string, Action> use = (title, where, words, go) => r.Add(new Hit { Title = title, Where = where, Words = words, Verb = "Use", Go = go });

            set("Appearance", "Theme", "color colour dark light skin look"); set("Appearance", "Background", "picture image gif wallpaper photo animated"); set("Appearance", "Picture strength", "background opacity image"); set("Appearance", "Blur", "background picture"); set("Appearance", "GIF speed", "background animation fast slow"); set("Appearance", "Picture size", "background fill fit stretch center"); set("Appearance", "Interactive background", "live animated particles waves stars bubbles mouse visualizer"); set("Appearance", "Effect strength", "interactive background"); set("Appearance", "Move with the sound", "interactive background visualizer music"); set("Fps", "FPS counter", "frames per second game overlay frame rate"); set("Appearance", "Pause the background when another window is in use", "background performance cpu");
            set("Appearance", "Colors", "colour custom hex graph text"); set("Appearance", "See-through rows", "transparent opacity glass"); set("Appearance", "Glass", "transparent see through clear frosted desktop window acrylic blur"); set("Appearance", "Glass color", "tint transparent glass"); set("Appearance", "Rounded corners", "radius shape"); set("Appearance", "Interface size", "zoom scale bigger smaller text dpi"); set("Appearance", "Font", "text typeface letters"); set("Appearance", "Share your theme", "export import save load reset");
            foreach (string[] a in Quick.Actions) set("Hotkeys", a[1], "hotkey shortcut keybind key bind " + a[2]); set("Setup", "System tray", "background icon clock hide close"); set("Setup", "Keep running in the tray when I close the window", "background system tray icon"); set("Setup", "Hide in the tray when I minimize the window", "minimise system tray icon background"); set("Hotkeys", "Show a small message on screen when a hotkey is used", "overlay osd popup notification"); set("Setup", "Start with Windows, hidden in the tray", "autostart startup boot launch");
            set("Games", "Game profiles", "game switch automatic per game sound volumes keys"); set("Phone", "Phone remote", "mobile android app iphone wifi control sounds volume sliders remember pin qr code camera mic mute"); set("Share", "Share packs", "export import friends send file sounds theme keys"); set("Setup", "First-start guide", "help tutorial setup wizard mic"); set("Setup", "What's new", "changes update news version");
            set("Plugins", "Install from a file…", "vst dll zip add"); set("Plugins", "Import from other plugin folders", "vst dll scan"); set("Plugins", "Open plugin folder", "vst dll"); foreach (CatalogItem c in Plugins.Catalog) set("Plugins", c.Name, "vst plugin install download get " + c.By + " " + c.What);
            set("Setup", "Setup check", "install equalizer apo devices broken not working fix"); set("Setup", "Updates", "new version automatic update github check download"); set("Setup", "Backups", "restore old version undo recover config"); set("Setup", "Open the original editor", "peace configuration editor");

            aud("Output", "volume speakers headphones default device mute"); aud("Input", "volume microphone default device mute"); if (ToolsFile.Sets(w).Count > 1) aud("My presets", "switch config set voice"); aud("Simple presets", "easy bass clear loud gaming music no plugins sets"); aud("Mic test", "hear myself record playback listen"); aud("Voice changer", "deep robot high radio monster helium pitch hold key"); if (Directory.Exists(Env.ConfigDir)) aud("Podcast voice", "yeti blue mic bass deep close in head voicemeeter banana slider fader loud robotic cuts out limiter compressor too loud light clipping red before after record compare my voices save own preset key"); aud("Noise canceler", "noise canceller cancel remove background suppression rnnoise slider strength mic"); aud("Mic check", "test volume noise clarity best settings automatic"); aud("My mic", "set up microphone gfx lfx sfx install equalizer apo effects not working fix check"); aud("Noise gate", "keyboard fan background noise voicemeeter mic"); aud("Packing mode", "loud mic super boost scream earrape"); aud("Power", "packing loud mic boost"); aud("Turn off by itself", "packing timer auto stop"); aud("Use sound effects", "enable turn on off");
            aud("Equalizer", "eq bands graphic sliders"); foreach (string x in new[] { "Volume|preamp gain", "EQ strength|stronger equalizer power more", "Sub bass|deep rumble low", "Punch|kick drum bass", "Warmth|full low mids", "Air|sparkle top highs", "Less sharp S|de-esser sibilance harsh hiss", "Metallic|robot ring hollow flanger", "Remove singing (karaoke)|vocal remover instrumental", "Bass|low boost", "Mids|middle", "Clarity|presence", "Treble|high boost", "Cut rumble|high pass low cut", "Cut hiss|low pass high cut", "Prevent clipping from boosts|headroom distortion", "Balance|left right pan", "Width|stereo wide", "Delay left|ms", "Delay right|ms", "Mono (same sound on both sides)|", "Swap left and right|channels", "Headphone crossfeed (feels more like speakers)|", "Reverb|room echo hall space", "Reverb amount|", "Echo|delay repeat", "Echo time|", "Echo amount|", "Echo repeats|", "Voice style|voice changer", "Remove background noise from mics|rnnoise suppression fan keyboard", "Noise gate (silence when you are not talking)|", "Limiter (stops peaks at -1 dB)|loud", "Chorus|" }) { string[] p = x.Split('|'); string name = p[0]; r.Add(new Hit { Title = name, Where = "Audio", Words = "sound effects " + p[1], Target = name, Go = () => { w.Go(1); Reveal(w.AudioTab(), name, () => w.AudioTab().EffectsPart); } }); } // "Volume" is also on the Output card
            r.Add(new Hit { Title = "Start menu and shortcut", Where = "Settings › Setup", Words = "install desktop program search find app uninstall remove", Go = () => { w.Go(2); w.SettingsP.Show("Setup"); Reveal(w.SettingsP, "Start menu and shortcut"); } }); r.Add(new Hit { Title = "App pictures", Where = "Mixer", Words = "profile picture pic icon avatar gif animated photo image app game", Go = () => w.Go(4) }); r.Add(new Hit { Title = "Arrange", Where = "Menu", Words = "move reorder order drag sort cards tabs pages layout customize", Go = w.ArrangeSheet }); r.Add(new Hit { Title = "Simple view", Where = "Settings", Words = "advanced show everything all options hide", Go = () => { w.Go(2); Reveal(w.SettingsP, "Simple view"); } }); if (!w.S.Simple) aud("App volumes", "mixer discord game spotify per app"); aud("More Windows audio settings", "control panel sound devices");
            brd("Save clips to", "clip folder path location where recordings directory save"); brd("Let friends hear it", "play straight into through my mic without voicemeeter discord connect setup"); brd("Music player", "spotify song play mic music only mute my voice"); brd("My songs", "playlist music files mp3 folder shuffle own songs mic without spotify"); brd("Play one after another", "queue order next wait"); brd("Same loudness for every sound", "normalize even volume equally loud"); brd("Panic", "stop everything emergency quiet off"); brd("Show the song name on screen when it changes", "popup pop-up now playing overlay title"); brd("Text to speech", "tts voice say type speak robot"); brd("Voice recorder", "record mic save myself"); brd("Clip that", "save last 30 seconds replay instant record"); brd("Quieter music while I talk", "duck ducking lower music voice"); brd("+ Folder", "folder group page organize sounds"); brd("Keyboard", "full keys numpad map bind"); r.Add(new Hit { Title = "Mixer", Where = "Mixer", Words = "apps volume eq mute sonar steelseries voicemeeter channels", Go = () => w.Go(4) }); brd("Add sounds…", "custom sound clip mp3 wav import upload"); brd("Stop all", "sound clip silence"); brd("Mic your friends hear", "voicemeeter discord"); brd("Send sounds to", "voicemeeter virtual cable output"); brd("Volume for friends", "sound loud"); brd("My volume", "sound hear"); brd("Play sounds to me too", "hear monitor");

            foreach (string n in ToolsFile.Sets(w).Select(l => l.Args).Distinct(StringComparer.OrdinalIgnoreCase)) { string x = n; use(ToolsFile.Label(x), "My presets", "preset config set", () => w.Hot.Do("set:" + x)); }
            foreach (string n in Easy.Names) { string x = n; use(x, "Simple preset", "sound easy", () => w.Hot.SetEasy(x)); } foreach (string n in Fx.Voices.Keys.Where(k => k != "None")) { string x = n; use(x, "Voice style", "voice changer effect", () => w.Hot.SetVoice(x)); } foreach (string n in Fx.Eq.Keys) { string x = n; use(x, "Equalizer preset", "eq sound", () => w.Hot.SetEq(x)); }
            foreach (string n in Space.Names.Where(k => k != "Off")) { string x = n; use(x + " reverb", "Reverb", "room echo effect", () => w.Hot.SetReverb(x)); } foreach (ThemeData t in ThemeData.Presets) { string x = t.Name; use(x, "Theme", "color colour look skin", () => { w.SettingsP.UseTheme(x); }); }
            if (Directory.Exists(Env.ConfigDir)) try { foreach (string f in Directory.GetFiles(Env.ConfigDir, "*.txt")) { string x = f; r.Add(new Hit { Title = Path.GetFileName(x), Where = "Config file", Words = "open edit", Verb = "Open", Go = () => w.OpenFile(x) }); } } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return r;
        }
        public static List<Hit> Find(List<Hit> all, string query, int max = 40) { string[] q = Split(query); return all.Select(h => new { h, s = h.Score(q) }).Where(x => x.s > 0).OrderByDescending(x => x.s).Take(max).Select(x => x.h).ToList(); }
        public static List<Clip> Sounds(MainWindow w, string query) { string[] q = Split(query); return w.S.Clips.Where(c => q.All(x => (c.Name + " sound clip soundboard custom").ToLowerInvariant().Contains(x))).ToList(); }

        static IEnumerable<FrameworkElement> All(DependencyObject d) { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { DependencyObject c = VisualTreeHelper.GetChild(d, i); FrameworkElement f = c as FrameworkElement; if (f != null) yield return f; foreach (FrameworkElement x in All(c)) yield return x; } }
        /// The element carrying this text, skipping the page's own menu buttons.
        public static FrameworkElement Locate(DependencyObject page, string text)
        {
            return All(page).FirstOrDefault(e => { TextBlock t = e as TextBlock; ContentControl c = e as ContentControl; return !(e is Tgl) && ((t != null && t.Text == text && !(t.TemplatedParent is Tgl)) || (c != null && c.Content as string == text) || (!(e is TextBox) && AutomationProperties.GetName(e) == text)); });
        }
        public static void Reveal(FrameworkElement page, string text, Func<DependencyObject> first = null)
        {
            page.Dispatcher.BeginInvoke((Action)(() =>
            {
                DependencyObject part = first == null ? null : first(); FrameworkElement e = (part == null ? null : Locate(part, text)) ?? Locate(page, text); if (e == null) return; for (DependencyObject x = e; x != null && x != page; x = VisualTreeHelper.GetParent(x)) { Border card = x as Border; Action open = card == null ? null : card.Tag as Action; if (open != null) { open(); page.UpdateLayout(); } } FrameworkElement show = VisualTreeHelper.GetParent(e) as FrameworkElement ?? e; show.BringIntoView();
                if (SystemParameters.ClientAreaAnimation) show.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0.2, TimeSpan.FromMilliseconds(260)) { AutoReverse = true, RepeatBehavior = new RepeatBehavior(3), FillBehavior = FillBehavior.Stop });
            }), DispatcherPriority.Loaded);
        }
    }
}
