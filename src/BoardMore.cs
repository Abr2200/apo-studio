using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace ApoStudio
{
    /// Folders, trimming, text to speech, the recorder, "Clip that" and quieter music while talking.
    public partial class BoardPage
    {
        // ---------- shared ----------
        AudioDevice Real { get { return w.Devices.FirstOrDefault(d => d.Input && d.Guid == w.S.DuckMic) ?? w.Devices.FirstOrDefault(d => d.Input && d.Default && !Board.Virtual(d)) ?? w.Devices.FirstOrDefault(d => d.Input && !Board.Virtual(d)); } }
        /// Where a sound goes: to friends and to me. Empty when nothing is chosen.
        KeyValuePair<string, Func<double>>[] Targets(Func<double> vol)
        {
            Settings s = w.S; w.FreshDevices(); AudioDevice send = Send, me = Me; List<KeyValuePair<string, Func<double>>> to = new List<KeyValuePair<string, Func<double>>>(); if (send != null) to.Add(new KeyValuePair<string, Func<double>>(send.Id, () => s.BoardVol / 100 * vol()));
            if (s.BoardHearOn && me != null && (send == null || me.Id != send.Id)) to.Add(new KeyValuePair<string, Func<double>>(me.Id, () => s.BoardHearVol / 100 * vol())); if (to.Count == 0) w.Say("Choose where the soundboard plays first.", true); return to.ToArray();
        }
        void OnlyMe(string id, Func<Pcm> p) { AudioDevice me = Me; if (me == null) { w.Say("No speakers or headphones are connected.", true); return; } Board.Start(id, p, w.S.BoardEven, false, new KeyValuePair<string, Func<double>>(me.Id, () => Math.Max(0.05, w.S.BoardHearVol / 100))); }
        /// Saves a sound made in the app as a new clip.
        public async Task<Clip> AddSound(Pcm p, string name)
        {
            Clip c = new Clip { Id = Guid.NewGuid().ToString("N").Substring(0, 8), Name = name.Length > 40 ? name.Substring(0, 40).Trim() + "…" : name, Folder = w.S.Folder }; c.File = c.Id + ".wav"; try { await Task.Run(() => { Directory.CreateDirectory(Dir); Wav.Write(Path.Combine(Dir, c.File), p); }); } catch (IOException ex) { w.Say("Not saved: " + ex.Message, true); return null; } catch (UnauthorizedAccessException ex) { w.Say("Not saved: " + ex.Message, true); return null; } w.S.Clips.Add(c); w.SaveSettings(); w.BoardRedraw(); return c;
        }
        Button KeyFor(string id, string what) { Button b = null; bool has = w.S.Hot.ContainsKey(id), bad = w.Hot.Failed.Contains(id); b = Ui.Btn(!has ? "Set a key" : bad ? "Key in use" : "Key: " + w.Hot.Label(id), () => { if (w.S.Hot.ContainsKey(id)) { w.Hot.Set(id, null); Build(); } else w.Hot.Pick(b, id, Build); }); b.Named("Key for " + what); b.ToolTip = has ? "Click to remove this key" : "Set a key"; return b.Keys(w, id, Build); }

        // ---------- folders ----------
        bool Shown(Clip c) { return w.S.Folder == "" || c.Folder == w.S.Folder; }
        public void Folder(string f) { w.S.Folder = f; w.SaveSettings(); w.BoardRedraw(); }
        /// For the hotkey. Returns the folder that is open now.
        public string NextFolder() { List<string> f = new[] { "" }.Concat(w.S.Folders).ToList(); Folder(f[(f.IndexOf(w.S.Folder) + 1) % f.Count]); return w.S.Folder == "" ? "All sounds" : w.S.Folder; }
        void NewFolder(Action<string> then) { w.Ask("New folder", "", "Add folder", n => { string have = w.S.Folders.FirstOrDefault(x => x.Equals(n, StringComparison.OrdinalIgnoreCase)); if (have == null) w.S.Folders.Add(have = n); then(have); }); }
        public void MoveTo(Clip c, string f)
        {
            c.Folder = f; string id = "clip:" + c.Id, key; if (w.S.Hot.TryGetValue(id, out key) && w.S.Hot.Any(x => x.Key != id && x.Value == key && !w.Hot.Share(x.Key, id))) { w.Hot.Set(id, null); w.Say("Its key is already used in that folder, so it was removed."); } w.Hot.Register(); w.SaveSettings(); w.BoardRedraw();
        }
        void FolderOptions(ContextMenu m, string f)
        {
            m.Items.Add(Ui.Item("Rename folder", () => w.Ask("Rename folder", f, "Rename", n => { if (n != f && w.S.Folders.Any(x => x != f && x.Equals(n, StringComparison.OrdinalIgnoreCase))) { w.Say("There is already a folder with that name.", true); return; } int i = w.S.Folders.IndexOf(f); if (i < 0) return; w.S.Folders[i] = n; foreach (Clip c in w.S.Clips.Where(x => x.Folder == f)) c.Folder = n; Folder(n); }))); m.Items.Add(Ui.Item("Remove folder, keep its sounds", () => { w.S.Folders.Remove(f); foreach (Clip c in w.S.Clips.Where(x => x.Folder == f).ToList()) MoveTo(c, ""); Folder(""); }));
        }
        FrameworkElement FolderRow()
        {
            WrapPanel p = new WrapPanel(); Action<string, string> tab = (f, t) => { Button b = Ui.Btn(t, () => Folder(f), w.S.Folder == f ? "Primary" : null); b.Named(f == "" ? "Show all sounds" : "Folder " + f); if (f != "") b.Menu(m => { m.Add("Open", () => Folder(f)); FolderOptions(m, f); }); p.Children.Add(b.Margin(0, 0, 6, 6)); }; if (w.S.Folders.Count > 0) { tab("", "All"); foreach (string f in w.S.Folders) tab(f, f); }
            if (w.S.Folder != "") { string f = w.S.Folder; Button o = null; o = Ui.Btn("…", () => { ContextMenu m = new ContextMenu(); FolderOptions(m, f); Ui.Popup(o, m); }).Named("Options for folder " + f); p.Children.Add(o.Margin(0, 0, 6, 6)); }
            p.Children.Add(Ui.Btn("+ Folder", () => NewFolder(Folder), "Ghost").Named("New folder…").Margin(0, 0, 6, 6)); if (w.S.Folders.Count > 0) { TextBlock l = Ui.Text("Next folder:", "Muted"); l.VerticalAlignment = VerticalAlignment.Center; p.Children.Add(l.Margin(12, 0, 8, 6)); p.Children.Add(KeyFor("folder", "the next folder").Margin(0, 0, 0, 6)); } return p;
        }
        MenuItem FolderMenu(Clip c)
        {
            MenuItem m = Ui.Item("Move to folder", null); foreach (string f in new[] { "" }.Concat(w.S.Folders)) { string x = f; MenuItem i = Ui.Item(x == "" ? "No folder" : Ui.Esc(x), () => MoveTo(c, x)); i.IsChecked = c.Folder == x; m.Items.Add(i); } m.Items.Add(new Separator()); m.Items.Add(Ui.Item("New folder…", () => NewFolder(f => MoveTo(c, f)))); return m;
        }

        // ---------- trim ----------
        public async void Trim(Clip c)
        {
            Pcm p; float[] peaks; try { string f = Path.Combine(Dir, c.File); p = await Task.Run(() => Board.Load(f)); peaks = await Task.Run(() => Wav.Peaks(p, 260)); } catch (Exception ex) { w.Say(ex.Message, true); return; }
            double len = p.Seconds, most = Math.Min(5, len); Wave v = new Wave { Peaks = peaks, Length = len, From = Math.Min(c.Start, len), To = c.End > 0 ? Math.Min(c.End, len) : len, FadeIn = Math.Min(c.FadeIn, most), FadeOut = Math.Min(c.FadeOut, most) }; if (v.To <= v.From) { v.From = 0; v.To = len; } v.Named("Sound picture"); TextBlock info = Ui.Text("", "Muted"); SliderRow a = null, b = null, i = null, o = null;
            Action show = () => { info.Text = Num.F(v.To - v.From, 2) + " of " + Num.F(len, 2) + " seconds"; a.Show(v.From); b.Show(v.To); i.Show(v.FadeIn); o.Show(v.FadeOut); v.InvalidateVisual(); }; double gap = Math.Min(0.05, len);
            a = new SliderRow("Start", "s", 0, len, v.From, 0, 0.01, x => { v.From = Math.Max(0, Math.Min(x, v.To - gap)); show(); }, 80); b = new SliderRow("End", "s", 0, len, v.To, len, 0.01, x => { v.To = Math.Min(len, Math.Max(x, v.From + gap)); show(); }, 80); i = new SliderRow("Fade in", "s", 0, most, v.FadeIn, 0, 0.05, x => { v.FadeIn = x; show(); }, 80); o = new SliderRow("Fade out", "s", 0, most, v.FadeOut, 0, 0.05, x => { v.FadeOut = x; show(); }, 80); v.Moved += show; show();
            Button play = Ui.Btn("Listen", () => { if (Board.Playing("trim")) Board.Stop("trim"); else { double s = v.From, e = v.To, fi = v.FadeIn, fo = v.FadeOut; OnlyMe("trim", () => Wav.Cut(p, s, e, fi, fo)); } }); play.ToolTip = "Only you hear this";
            Button save = Ui.Btn("Save", () => { c.Start = v.From < 0.005 ? 0 : v.From; c.End = v.To > len - 0.005 ? 0 : v.To; c.FadeIn = v.FadeIn; c.FadeOut = v.FadeOut; w.SaveSettings(); w.CloseSheet(); w.Say(c.Trimmed() ? c.Name + " now plays only that part." : c.Name + " plays in full."); w.BoardRedraw(); }, "Primary").Named("Keep this part"), all = Ui.Btn("Whole sound", () => { v.From = 0; v.To = len; v.FadeIn = v.FadeOut = 0; show(); });
            w.Sheet("Trim " + c.Name, Ui.V(Ui.Wrap("Drag the two edges. The sound file itself is never changed, so you can undo this at any time."), v.Margin(0, 12, 0, 6), info.Margin(0, 0, 0, 8), a, b, i, o, Ui.W(save.Margin(0, 0, 8, 0), play.Margin(0, 0, 8, 0), all).Margin(0, 14, 0, 0)), 720, () => Board.Stop("trim"));
        }

        // ---------- text to speech ----------
        static List<string> voices;
        public void Speak(string text = null)
        {
            string t = (text ?? w.S.SayText).Trim(), v = w.S.SayVoice; int r = (int)w.S.SayRate; if (t == "") { w.Say("Type something to say first.", true); return; } KeyValuePair<string, Func<double>>[] to = Targets(() => 1); if (to.Length > 0) Board.Start("say", () => Speech.Say(t, v, r), w.S.BoardEven, false, to);
        }
        FrameworkElement SpeechCard()
        {
            Settings s = w.S; TextBox t = new TextBox { Text = s.SayText, MinHeight = 32, FontSize = 13, MaxLength = Speech.MaxLength, VerticalContentAlignment = VerticalAlignment.Center }; t.Named("Text to say"); t.TextChanged += delegate { s.SayText = t.Text; w.SaveSettings(); }; t.KeyDown += (o, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; Speak(); } };
            ComboBox c = new ComboBox { MinWidth = 220 }; c.Named("Voice"); Action fill = () => { c.Items.Clear(); foreach (string x in voices) c.Items.Add(x); c.SelectedItem = voices.Contains(s.SayVoice) ? s.SayVoice : voices.FirstOrDefault(); }; bool quiet = true; c.SelectionChanged += delegate { if (!quiet && c.SelectedItem != null) { s.SayVoice = (string)c.SelectedItem; w.SaveSettings(); } };
            if (voices != null) { fill(); quiet = false; } else Task.Run(() => { List<string> v = Speech.Voices(); Dispatcher.BeginInvoke((Action)(() => { voices = v; quiet = true; fill(); quiet = false; })); });
            Button save = Ui.Btn("Save as sound", async () => { string x = s.SayText.Trim(), v = s.SayVoice; int r = (int)s.SayRate; if (x == "") { w.Say("Type something to say first.", true); return; } Pcm p; try { p = await Task.Run(() => Speech.Say(x, v, r)); } catch (Exception ex) { w.Say(ex.Message, true); return; } if (await AddSound(p, x) != null) w.Say("Added to your soundboard."); });
            DockPanel d = new DockPanel(); TextBlock l = Ui.Text("Voice"); l.Width = 170; DockPanel.SetDock(l, Dock.Left); d.Children.Add(l); d.Children.Add(c); c.HorizontalAlignment = HorizontalAlignment.Left;
            return Ui.Card("Text to speech", "Type something and a voice says it in your mic. Press Enter to say it.", Ui.V(t, d.Margin(0, 10, 0, 4), new SliderRow("Speed", "", -10, 10, s.SayRate, 0, 1, v => { s.SayRate = v; w.SaveSettings(); }, 170), Ui.W(Ui.Btn("Say it", () => Speak(), "Primary").Margin(0, 0, 8, 0), Ui.Btn("Stop talking", () => Board.Stop("say")).Margin(0, 0, 8, 0), save.Margin(0, 0, 8, 0), KeyFor("say", "saying it again")).Margin(0, 10, 0, 0)));
        }

        // ---------- recorder ----------
        readonly Recorder rec = new Recorder(); Pcm take; readonly DispatcherTimer recT = new DispatcherTimer(); Action recShow; string recSaid = "";
        void RecordKey() { if (rec.On) EndTake(); else { AudioDevice m = Mic; if (m == null) { w.Say("No microphone is connected.", true); return; } take = null; recSaid = ""; Board.Stop("take"); rec.Start(m.Id); recT.Start(); } if (recShow != null) recShow(); }
        void EndTake() { recT.Stop(); string err = rec.Error; take = rec.Stop(); recSaid = err != "" ? err : take == null || Wav.Peaks(take, 200).Max() < 0.002 ? "Only silence came in. Check the mic under “Mic details”, and that Voicemeeter is running if you use it." : ""; if (recSaid != "" && take != null && Wav.Peaks(take, 200).Max() < 0.002) take = null; if (recShow != null) recShow(); }
        FrameworkElement RecordCard()
        {
            Meter m = new Meter(); TextBlock t = Ui.Wrap(""); Button go = Ui.Btn("", RecordKey, "Primary"), play = Ui.Btn("", () => { if (Board.Playing("take")) Board.Stop("take"); else if (take != null) { Pcm p = take; OnlyMe("take", () => p); } }); play.ToolTip = "Only you hear this";
            Button add = Ui.Btn("Add to soundboard", async () => { if (take != null && await AddSound(take, "Recording " + DateTime.Now.ToString("HH.mm")) != null) w.Say("Added to your soundboard."); }), save = Ui.Btn("Save as WAV…", async () => { Pcm p = take; if (p == null) return; SaveFileDialog f = new SaveFileDialog { Filter = "WAV sound|*.wav", FileName = "Recording " + DateTime.Now.ToString("yyyy-MM-dd HH.mm") }; if (f.ShowDialog(w) != true) return; try { await Task.Run(() => Wav.Write(f.FileName, p)); w.Say("Saved."); } catch (IOException ex) { w.Say(ex.Message, true); } catch (UnauthorizedAccessException ex) { w.Say(ex.Message, true); } });
            recShow = () => { go.Content = rec.On ? "Stop recording" : take != null ? "Record again" : "Record"; play.Content = Board.Playing("take") ? "Stop playing" : "Play it"; play.IsEnabled = add.IsEnabled = save.IsEnabled = take != null && !rec.On; m.Push(rec.On ? rec.Peak : 0); TimeSpan at = TimeSpan.FromSeconds(rec.On ? rec.Seconds : take != null ? take.Seconds : 0); t.Text = rec.On ? "Recording " + at.ToString(@"m\:ss") + " of 5:00" : recSaid != "" ? recSaid : take != null ? "Recorded " + at.ToString(@"m\:ss") + ". Nothing is saved until you choose to." : "Records “" + (Mic == null ? "no mic" : Mic.Connection) + "”, the mic your friends hear."; t.Res(TextBlock.ForegroundProperty, recSaid != "" && !rec.On ? "Warn" : "Muted"); }; recShow();
            return Ui.Card("Voice recorder", "Record yourself the way your friends hear you, with your effects on.", Ui.V(m, t.Margin(0, 8, 0, 10), Ui.W(go.Margin(0, 0, 8, 0), play.Margin(0, 0, 8, 0), add.Margin(0, 0, 8, 0), save)));
        }

        // ---------- clip that ----------
        readonly Replay back = new Replay(); readonly DispatcherTimer care = new DispatcherTimer(); bool clipping; TextBlock clipState, duckState;
        /// Keeps the listeners that are switched on running, and follows a change of speakers or mic.
        public void Care()
        {
            Settings s = w.S; string be = back.On ? "" : back.Error, ke = w.Mix.Duck.Running ? "" : w.Mix.Duck.Error; /* starting again below clears them */ if (s.ClipOn) { string o = null; try { o = Audio.DefaultOutput(); } catch (System.Runtime.InteropServices.COMException) { } if (o != null && (!back.On || back.Id != o)) back.Start(o, (int)s.ClipSec); } else if (back.Id != "") back.Stop();
            Duck k = w.Mix.Duck; k.Threshold = s.DuckAt; k.Depth = s.DuckDepth; AudioDevice m = Real; Line.Only = s.MusicOnly; Line.Duck(s.DuckOn && Straight, s.DuckAt, s.DuckDepth); bool want = s.DuckOn && !Straight && m != null && SendId != "" && (SongPlaying || s.Apps.Values.Any(x => x.Mic)); if (want && (!k.Running || k.Id != m.Id)) k.Start(m.Id); else if (!want && k.Id != "") k.Stop();
            if (clipState != null) clipState.Text = !s.ClipOn ? "Off. Nothing is being kept." : be != "" ? be : "On. The last " + Num.F(s.ClipSec, 0) + " seconds stay in memory only and are overwritten all the time."; if (duckState != null) { duckState.Text = !s.DuckOn ? "" : Straight ? "Listens to your voice right in the mic." : m == null ? "No real microphone is connected." : ke != "" ? ke : k.Running ? "Listening to " + m.Connection + (k.Talking ? ": you are talking" : "") : "Starts when music plays in your mic."; duckState.Visibility = duckState.Text == "" ? Visibility.Collapsed : Visibility.Visible; }
        }
        /// Returns what to show on screen.
        public async Task<string> ClipThat()
        {
            if (!w.S.ClipOn) return "Clip that is off. Turn it on first."; if (clipping) return "Still saving the last clip"; clipping = true; try { Pcm p = await Task.Run(() => back.Take()); if (p == null) return "Nothing to clip: it was silent"; Clip c = await AddSound(p, "Clip " + DateTime.Now.ToString("MMM d HH.mm.ss")); string to = w.S.ClipDir, bad = to == "" ? null : await Task.Run(() => KeepClip(p, to, DateTime.Now)); return c == null ? "The clip could not be saved" : bad != null ? "Clipped, but not saved to your clip folder: " + bad : "Clipped the last " + Num.F(p.Seconds, 0) + " seconds"; } finally { clipping = false; }
        }
        /// Also saves a clip as a normal sound file in the folder the user picked. Returns what went wrong, or null.
        public static string KeepClip(Pcm p, string dir, DateTime when)
        {
            try { Directory.CreateDirectory(dir); string name = Path.Combine(dir, "Clip " + when.ToString("yyyy-MM-dd HH.mm.ss")), f = name + ".wav"; for (int i = 2; File.Exists(f); i++) f = name + " (" + i + ").wav"; Wav.Write(f, p); return null; } catch (Exception ex) { return ex.Message; }
        }
        /// The row that picks where clips go. The soundboard always keeps its own copy, so emptying that folder breaks nothing.
        FrameworkElement ClipFolder()
        {
            Settings s = w.S; TextBlock path = Ui.Text(s.ClipDir == "" ? "Only on the soundboard" : s.ClipDir, s.ClipDir == "" ? "Muted" : "Text"); path.TextTrimming = TextTrimming.CharacterEllipsis; path.ToolTip = s.ClipDir == "" ? null : s.ClipDir; path.VerticalAlignment = VerticalAlignment.Center;
            Button pick = Ui.Btn(s.ClipDir == "" ? "Choose folder…" : "Change…", () => { using (System.Windows.Forms.FolderBrowserDialog f = new System.Windows.Forms.FolderBrowserDialog { Description = "Where should clips be saved?", SelectedPath = s.ClipDir != "" ? s.ClipDir : Environment.GetFolderPath(Environment.SpecialFolder.MyVideos) }) if (f.ShowDialog() == System.Windows.Forms.DialogResult.OK) { s.ClipDir = f.SelectedPath; w.SaveSettings(); Build(); } }).Named("Choose the clip folder"); StackPanel b = Ui.H(pick);
            if (s.ClipDir != "") { b.Children.Add(Ui.Btn("Open", () => { if (Directory.Exists(s.ClipDir)) MainWindow.Shell(s.ClipDir); else w.Say("That folder is not there right now. It is made again with your next clip.", true); }).Named("Open the clip folder").Margin(8, 0, 0, 0)); b.Children.Add(Ui.Btn("Don't use a folder", () => { s.ClipDir = ""; w.SaveSettings(); Build(); }, "Ghost").Margin(8, 0, 0, 0)); }
            DockPanel d = new DockPanel(); TextBlock l = Ui.Text("Save clips to"); l.Width = 104; l.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(l, Dock.Left); DockPanel.SetDock(b, Dock.Right); d.Children.Add(l); d.Children.Add(b.Margin(12, 0, 0, 0)); d.Children.Add(path); return d;
        }
        FrameworkElement ClipCard()
        {
            Settings s = w.S; object[] n = { "15 seconds", "30 seconds", "60 seconds" }; double[] sec = { 15, 30, 60 }; ComboBox c = Ui.Combo(n, n[Math.Max(0, Array.IndexOf(sec, s.ClipSec))], o => { s.ClipSec = sec[Array.IndexOf(n, o)]; w.SaveSettings(); back.Stop(); Care(); }); c.Width = 120; c.Named("Clip length"); clipState = Ui.Wrap(""); Button now = Ui.Btn("Clip that", async () => w.Say(await ClipThat()), "Primary"); now.IsEnabled = s.ClipOn;
            CheckBox on = Ui.Check("Keep the last", s.ClipOn, v => { s.ClipOn = v; now.IsEnabled = v; w.SaveSettings(); Care(); }); on.Named("Keep the last seconds ready"); Care(); return Ui.Card("Clip that", "Something funny happened? Press a key and the last seconds of what you heard become a new sound.", Ui.V(Ui.W(on.Margin(0, 0, 8, 0), c.Margin(0, 0, 8, 0), Ui.Text("ready")), clipState.Margin(0, 8, 0, 0), Ui.Wrap("It hears everything your speakers play, including people in a call. Ask them before you share a clip.").Margin(0, 4, 0, 10), Ui.W(now.Margin(0, 0, 8, 0), KeyFor("clipthat", "Clip that")), ClipFolder().Margin(0, 14, 0, 0)));
        }

        // ---------- quieter music while talking ----------
        FrameworkElement DuckPart()
        {
            Settings s = w.S; duckState = Ui.Wrap(""); SliderRow a = new SliderRow("Turn down by", "%", 10, 100, s.DuckDepth, 70, 1, v => { s.DuckDepth = v; w.SaveSettings(); Care(); }, 170), b = new SliderRow("Counts as talking", "dB", -70, -10, s.DuckAt, -40, 1, v => { s.DuckAt = v; w.SaveSettings(); Care(); }, 170); b.ToolTip = "Lower reacts to quieter talking. Raise it if keyboard noise turns the music down.";
            List<AudioDevice> mics = w.Devices.Where(d => d.Input && !Board.Virtual(d)).ToList(); ComboBox m = Ui.Combo(mics, Real, o => { s.DuckMic = ((AudioDevice)o).Guid; w.SaveSettings(); Care(); }); m.Named("Mic you talk into"); DockPanel md = new DockPanel(); TextBlock l = Ui.Text("Mic you talk into"); l.Width = 170; DockPanel.SetDock(l, Dock.Left); md.Children.Add(l); md.Children.Add(m);
            StackPanel more = Ui.V(md.Margin(0, 4, 0, 4), a, b, duckState.Margin(0, 6, 0, 0)); more.Visibility = s.DuckOn ? Visibility.Visible : Visibility.Collapsed; CheckBox on = Ui.Check("Quieter music while I talk", s.DuckOn, v => { s.DuckOn = v; more.Visibility = v ? Visibility.Visible : Visibility.Collapsed; w.SaveSettings(); Care(); }); on.ToolTip = "Friends hear you over the music. Wear headphones, or your speakers count as talking."; Care(); return Ui.V(on.Margin(0, 10, 0, 4), more);
        }
        /// Called once, and again when the app closes.
        void StartMore() { care.Interval = TimeSpan.FromSeconds(1); care.Tick += delegate { Care(); }; care.Start(); recT.Interval = TimeSpan.FromMilliseconds(80); recT.Tick += delegate { if (rec.On && (rec.Seconds >= Recorder.Max || rec.Error != "")) EndTake(); else if (recShow != null) recShow(); }; Board.Changed += () => Dispatcher.BeginInvoke((Action)(() => { if (recShow != null) recShow(); })); }
        public void EndMore() { care.Stop(); recT.Stop(); rec.Stop(); back.Stop(); }
    }
}
