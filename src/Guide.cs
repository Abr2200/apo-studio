using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ApoStudio
{
    /// What changed in each version, newest first.
    public static class News
    {
        public static readonly KeyValuePair<string, string[][]>[] All = {
            new KeyValuePair<string, string[][]>("1.9.0", new[] {
                new[] { "Too loud light", "A light next to the Podcast voice faders turns red when your mic cuts your voice off. One button turns the mic down for you." }, new[] { "Before and after", "Record five seconds once, then switch between your plain voice and the changed one. Move a fader while it plays and hear the difference." }, new[] { "My voices", "Save the mic faders under your own names and give each voice a key." }, new[] { "Broken characters", "Half an emoji in a config file no longer makes the window and the file differ." } }),
            new KeyValuePair<string, string[][]>("1.8.1", new[] {
                new[] { "Shortcuts by itself", "APO Studio now installs itself the first time you open it, with a shortcut on your desktop and in the Start menu. You can remove it under Windows Settings, Apps." } }),
            new KeyValuePair<string, string[][]>("1.8.0", new[] {
                new[] { "Podcast voice", "Four faders on the Audio page make your mic deep and close, like a podcast in someone's head. Loud words are turned down instead of crackling." }, new[] { "A Yeti button", "On a Blue Yeti, one click stops loud words from cutting out or sounding like a robot. Undo Yeti puts everything back." }, new[] { "Real faders in the Mixer", "Each app and your mic has an upright fader in dB with a scale and a level meter, like in Voicemeeter. Double-click for 0 dB, or type a number." }, new[] { "Volumes come back", "An app whose speakers were unplugged, or that was turned down when APO Studio closed badly, gets its normal volume again." }, new[] { "Safer files", "A full disk no longer empties your config, a busy settings file is no longer replaced, and turning updates off also drops one that was waiting." }, new[] { "Many small fixes", "Surround sounds keep all their channels, the mic check can't get stuck, the phone remote can't slow the app down, and a double-click on the output volume no longer jumps to 100%." } }),
            new KeyValuePair<string, string[][]>("1.7.0", new[] {
                new[] { "Pictures for your apps", "Every app in the Mixer and every game profile has a picture. Click it to choose your own, or drop one on it." }, new[] { "Right-click almost anything", "Apps, sounds, folders, sliders, keys, songs, games, cards and tabs all have a menu now." }, new[] { "Change the EQ while it is on", "The EQ button in the Mixer opens the sliders and leaves the EQ on. The new “EQ on” box turns it off." }, new[] { "Moving GIFs", "App pictures and soundboard buttons can be GIFs, up to 12 seconds long." } }),
            new KeyValuePair<string, string[][]>("1.6.0", new[] {
                new[] { "Louder", "Sounds, songs and music for friends go up to 300%, single sounds up to 500%. Every app has a Boost slider on the Mixer page. A bass boost no longer makes everything else quiet." }, new[] { "Music and the noise canceler", "Music in your mic starts at 150% and is never touched by the noise canceler. Noise removal under Sound effects now only works on mics, so it no longer eats the music you hear." }, new[] { "Stronger", "The presets are almost twice as strong, and EQ strength goes up to 500%." }, new[] { "More effects", "Sub bass, punch, warmth, air, less sharp S, metallic, karaoke, 4 new rooms, 5 voice styles and 18 equalizer presets, sorted into tabs under Sound effects." }, new[] { "Your own clip folder", "Pick where Clip that saves its files. They stay on the soundboard too." }, new[] { "Your own order", "Choose Menu, Arrange to move cards, tabs, apps, sounds and pages by dragging." }, new[] { "Tidier top bar", "Pages on the left, one menu on the right. Ctrl+1 to Ctrl+5 follow the same order." } }),
            new KeyValuePair<string, string[][]>("1.5.0", new[] {
                new[] { "Voice changer", "Hold a key and sound deep, high, like a monster, a robot or a radio. Let go and you sound normal. It's on the Audio page." }, new[] { "Mic check", "Talk for ten seconds and get the right volume, noise and clarity settings. It's on the Audio page." }, new[] { "Panic", "One key or button stops every sound, turns packing off and brings your normal voice back." }, new[] { "My songs", "Play your own music files into your mic, with shuffle and skip. No Spotify needed." }, new[] { "Queue and even loudness", "Sounds can wait for each other, and quiet ones play as loud as the rest. Both are at the top of the Soundboard page." },
                new[] { "Noise canceler slider", "Choose how much noise is removed from your mic. It's on the Audio page." }, new[] { "Stronger EQ", "Bass, mids, clarity and treble go twice as far, up to 30 dB. EQ strength makes the whole equalizer up to three times stronger." }, new[] { "Pictures and colors", "Press … on a sound to give it a picture or a color. Your phone shows them too." }, new[] { "Song name on screen", "See the new song's name on top of your game. Turn it on in the Music player card." }, new[] { "Phone: QR code and mic", "Scan a code instead of typing the address and PIN. Your phone can now mute your mic, turn on packing and change your voice." }, new[] { "Glass and 12 new themes", "See your desktop through the window, clear or frosted. It's in Settings, Appearance." } }),
            new KeyValuePair<string, string[][]>("1.4.0", new[] {
                new[] { "Music in your mic without Voicemeeter", "Press “Play straight into my mic” on the Soundboard page. Friends hear your voice with it, or tick “Music only”." }, new[] { "Android app", "Your soundboard and volume sliders on your phone. Get it from the APO Studio website, then turn on the phone remote in Settings, Extras." }, new[] { "System tray", "Keep APO Studio next to the clock when you close or minimize it. The options are in Settings, Setup and general." }, new[] { "Remembered phones", "Type the PIN once. The remote can turn on together with APO Studio." } }),
            new KeyValuePair<string, string[][]>("1.3.0", new[] {
                new[] { "One-click setup", "Puts your equalizer and packing on your mic in GFX mode, and checks that it really works. Your speakers have a button too. Both are on the Audio page." }, new[] { "Find it in the Start menu", "Install APO Studio with one click. Then type its name to open it, or use the desktop shortcut." }, new[] { "Simple view", "Things you rarely need are folded away. Click a title to open it, or turn Simple view off in Settings to see everything." } }),
            new KeyValuePair<string, string[][]>("1.2.0", new[] {
                new[] { "Trim and fade", "Cut a sound to the good part. Press … on a sound, then Trim and fade." }, new[] { "Folders", "Group your sounds. The same key can play a different sound in each folder." }, new[] { "Clip that", "Press a key to save the last seconds you heard. Off until you turn it on." }, new[] { "Text to speech", "Type something and a voice says it in your mic." }, new[] { "Voice recorder", "Record yourself with effects on and turn it into a sound." },
                new[] { "Quieter music while you talk", "Friends hear you over your music. It's in the Music player card." }, new[] { "Noise gate", "Cuts keyboard and fan noise. It's on the Audio page." }, new[] { "Game profiles", "Each game gets its own sound, volumes and keys." }, new[] { "Mini mixer", "App volumes on top of your game. Set a key under Hotkeys." }, new[] { "Speakers for each app", "Click an app on the Mixer page and choose where it plays." }, new[] { "Share packs", "Send sounds, keys and themes to friends as one file." }, new[] { "Phone remote", "Play sounds from your phone. Turn it on in Settings." } }) };
        /// Versions newer than the one last seen. Someone who never saw this screen gets the newest only.
        public static List<KeyValuePair<string, string[][]>> Since(string seen) { Version v = Update.Parse(seen); return All.Where((x, i) => v == null ? i == 0 : Update.Parse(x.Key) > v).ToList(); }
    }

    public partial class MainWindow
    {
        /// First time: the guide. After an update: what changed. Otherwise nothing.
        public void Welcome(bool first) { string me = Update.Show(Update.Mine), was = S.Seen; if (was == me) return; S.Seen = me; SaveSettings(); if (first) Guide(); else if (News.Since(was).Count > 0) WhatsNew(was); }
        public void WhatsNew(string since = "")
        {
            StackPanel p = new StackPanel(); foreach (KeyValuePair<string, string[][]> v in News.Since(since)) { p.Children.Add(Ui.Text("Version " + v.Key, "Muted").Margin(0, 0, 0, 8)); foreach (string[] n in v.Value) p.Children.Add(Ui.V(Ui.Text(n[0], "Text", 13, true), Ui.Wrap(n[1])).Margin(0, 0, 0, 10)); }
            Button ok = Ui.Btn("Got it", CloseSheet, "Primary"); ok.HorizontalAlignment = HorizontalAlignment.Left; p.Children.Add(ok.Margin(0, 4, 0, 0)); Sheet("What's new", p, 560);
        }

        /// Pick the mic, connect it, test it, add sounds.
        public void Guide() { GuideStep(0); }
        void GuideStep(int step)
        {
            StackPanel p = new StackPanel { Width = 500 }; string title = ""; Action leave = () => { }; Action<string> text = s => p.Children.Add(Ui.Wrap(s, "Text").Margin(0, 0, 0, 10)); string next = "Next"; ReloadDevices(); List<AudioDevice> mics = Devices.Where(d => d.Input && !Board.Virtual(d)).ToList();
            if (step == 0) { title = "Welcome to APO Studio"; text("Let's get your mic and soundboard ready. It takes about two minutes, and you can skip any step."); next = "Start"; }
            else if (step == 1)
            {
                title = "1. Your microphone"; if (mics.Count == 0) text("No microphone is connected. Plug one in, or go on and do this later."); else
                {
                    text("Choose the microphone you talk into, then say something. The bar should move."); AudioDevice cur = mics.FirstOrDefault(d => d.Guid == S.DuckMic) ?? mics.FirstOrDefault(d => d.Default) ?? mics[0]; S.DuckMic = cur.Guid; float peak = 0; TextBlock said = Ui.Wrap(""); Meter m = new Meter(); bool heard = false, gone = false; Grab g = null; Action listen = () => { if (g != null) g.Dispose(); heard = false; g = new Grab(cur.Id, false, (d, n) => { float t = 0; for (int i = 0; i < n; i++) t = Math.Max(t, Math.Abs(d[i])); peak = Math.Max(peak, t); }); }; listen(); DateTime at = DateTime.UtcNow;
                    DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) }; tick.Tick += delegate { float v = peak; peak = 0; m.Push(v); if (v > 0.02) heard = true; said.Text = g.Error != "" ? g.Error : heard ? "Your mic works." : (DateTime.UtcNow - at).TotalSeconds > 6 ? "Nothing yet. Check that it isn't muted, and that Windows lets desktop apps use the mic." : "Listening…"; said.Res(TextBlock.ForegroundProperty, heard ? "Good" : g.Error != "" ? "Warn" : "Muted"); }; tick.Start(); leave = () => { gone = true; tick.Stop(); g.Dispose(); };
                    ComboBox c = Ui.Combo(mics, cur, o => { cur = (AudioDevice)o; S.DuckMic = cur.Guid; SaveSettings(); at = DateTime.UtcNow; listen(); }); c.Named("Your microphone"); p.Children.Add(c); p.Children.Add(m.Margin(0, 12, 0, 6)); p.Children.Add(said);
                    if (!cur.ApoInstalled && (Env.Installed || Env.TestConfig) && ApoSetup.Possible(cur.Guid)) { TextBlock fx = Ui.Wrap("Your equalizer and packing are not on this mic yet. Setting it up stops sound for a few seconds."); Button put = null; put = Ui.Btn("Put my effects on this mic", async () => { put.IsEnabled = false; tick.Stop(); g.Dispose(); fx.Text = "Setting it up… Say Yes when Windows asks."; string bad = await ApoSetup.Ask(cur.Guid, "gfx"); ReloadDevices(); MixChanged(); fx.Text = bad == "" ? "Done. Your effects are on this mic." : bad; fx.Res(TextBlock.ForegroundProperty, bad == "" ? "Good" : "Warn"); put.IsEnabled = bad != ""; if (!gone) { at = DateTime.UtcNow; listen(); tick.Start(); } }); p.Children.Add(fx.Margin(0, 14, 0, 8)); p.Children.Add(Ui.W(put)); }
                }
            }
            else if (step == 2)
            {
                title = "2. Let friends hear your sounds"; TextBlock st = Ui.Wrap(""); AudioDevice lm = Line.Mic(this); if (lm == null) text("Go back one step and press “Put my effects on this mic” first. Then your music and sounds can play straight into it.");
                else { text("Your music and sounds can play straight into “" + lm.Connection + "”, together with your voice. No other program needed."); Button go = null; go = Ui.Btn("Connect my mic", () => { bool ok = BoardTab().UseLine(); st.Text = ok ? "Connected. Choose “" + lm.Connection + "” as the input device in Discord." : "That did not work."; st.Res(TextBlock.ForegroundProperty, ok ? "Good" : "Warn"); go.IsEnabled = !ok; }, "Primary"); p.Children.Add(Ui.W(go)); p.Children.Add(st.Margin(0, 10, 0, 0)); }
            }
            else if (step == 3)
            {
                title = "3. Hear what your friends hear"; text("Press the button, talk for five seconds, and it plays back to you."); TextBlock st = Ui.Wrap("Wear headphones if you can."); Recorder r = new Recorder(); DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) }; Meter m = new Meter(); Button go = null; go = Ui.Btn("Record 5 seconds and play back", () => { AudioDevice d = BoardTab().FriendsMic; if (d == null) { st.Text = "No microphone is connected."; return; } go.IsEnabled = false; r.Start(d.Id); tick.Start(); }, "Primary");
                tick.Tick += delegate { m.Push(r.Peak); st.Text = "Recording… " + Num.F(Math.Max(0, 5 - r.Seconds), 0); st.Res(TextBlock.ForegroundProperty, "Muted"); if (r.Seconds < 5 && r.Error == "") return; tick.Stop(); m.Push(0); string err = r.Error; Pcm take = r.Stop(); go.IsEnabled = true; bool silent = take == null || Wav.Peaks(take, 200).Max() < 0.002; st.Text = err != "" ? err : silent ? "Only silence came in. Go back one step, or check your mic in Voicemeeter." : "Playing it back. If you hear yourself, you're ready."; st.Res(TextBlock.ForegroundProperty, err != "" || silent ? "Warn" : "Good"); if (!silent) BoardTab().Hear("take", take); }; leave = () => { tick.Stop(); r.Stop(); Board.Stop("take"); };
                p.Children.Add(Ui.W(go)); p.Children.Add(m.Margin(0, 12, 0, 6)); p.Children.Add(st);
            }
            else { title = "4. Add your sounds"; text("Add sound files, then give each one a key. Keys work inside games while APO Studio is running."); p.Children.Add(Ui.W(Ui.Btn("Add sounds…", () => BoardTab().Browse()).Margin(0, 0, 8, 0))); text(""); text("In Discord, choose “" + (BoardTab().FriendsMic == null ? "your mic" : BoardTab().FriendsMic.Connection) + "” as the input device."); next = "Finish"; }
            Button ok2 = Ui.Btn(next, () => { if (step < 4) GuideStep(step + 1); else { CloseSheet(); Go(3); } }, "Primary"), back = Ui.Btn("Back", () => GuideStep(step - 1)); StackPanel nav = Ui.H(ok2); if (step > 0) nav.Children.Add(back.Margin(8, 0, 0, 0)); if (step < 4) nav.Children.Add(Ui.Btn("Skip the guide", CloseSheet, "Ghost").Margin(8, 0, 0, 0)); p.Children.Add(nav.Margin(0, 20, 0, 0)); Sheet(title, p, 560, () => leave());
        }
    }
}
