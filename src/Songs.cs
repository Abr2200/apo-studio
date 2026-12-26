using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace ApoStudio
{
    /// Sounds that wait for their turn, and a playlist from the user's own files.
    public partial class BoardPage
    {
        // ---------- queue ----------
        const int MaxQueue = 100; readonly List<string> queue = new List<string>(); bool running; string turn = ""; TextBlock nextUp; WrapPanel queueRow;
        public int Waiting { get { return queue.Count; } }
        public void Enqueue(string id) { if (queue.Count >= MaxQueue) { w.Say("The queue is full.", true); return; } queue.Add(id); QueueShow(); RunQueue(); }
        public void ClearQueue() { queue.Clear(); QueueShow(); }
        /// Ends the sound whose turn it is; the next one starts by itself.
        public void SkipQueue() { if (turn != "") Board.Stop(turn); }
        async void RunQueue()
        {
            if (running) return; running = true; try
            {
                while (queue.Count > 0) { Clip c = w.S.Clips.FirstOrDefault(x => x.Id == queue[0]); queue.RemoveAt(0); if (c == null) continue; Task t = StartClip(c, false); if (t == null) { queue.Clear(); break; } turn = c.Id; QueueShow(); await t; turn = ""; }
            }
            finally { running = false; turn = ""; QueueShow(); }
        }
        string NameOf(string id) { Clip c = w.S.Clips.FirstOrDefault(x => x.Id == id); return c == null ? "" : c.Name; }
        void QueueShow() { if (queueRow == null) return; queueRow.Visibility = queue.Count > 0 ? Visibility.Visible : Visibility.Collapsed; nextUp.Text = "Up next: " + string.Join(", ", queue.Take(4).Select(NameOf).Where(x => x != "")) + (queue.Count > 4 ? " and " + (queue.Count - 4) + " more" : ""); }
        FrameworkElement QueuePart()
        {
            CheckBox on = Ui.Check("Play one after another", w.S.BoardQueue, v => { w.S.BoardQueue = v; w.SaveSettings(); }); on.ToolTip = "A sound you start while another one plays waits for its turn."; nextUp = Ui.Text("", "Muted"); nextUp.MaxWidth = 420; nextUp.TextTrimming = TextTrimming.CharacterEllipsis; queueRow = Ui.W(nextUp.Margin(18, 0, 10, 0), Ui.Btn("Skip", SkipQueue).Named("Skip to the next sound").Margin(0, 0, 6, 0), Ui.Btn("Clear", ClearQueue).Named("Clear the queue")); QueueShow();
            CheckBox even = Ui.Check("Same loudness for every sound", w.S.BoardEven, v => { w.S.BoardEven = v; w.SaveSettings(); }); even.ToolTip = "Quiet sounds come up and loud ones go down, for sounds, speech and your songs."; return Ui.W(even.Margin(0, 0, 18, 0), on, queueRow);
        }

        // ---------- my songs ----------
        public const int MaxSongs = 5000; const string SongId = "song"; readonly Stopwatch songClock = new Stopwatch(); double songFrom; int songGen, songFails; string songFile = ""; Pcm songPcm; bool songOn, songLoading; readonly List<string> songPast = new List<string>(); TextBlock songNow; Button songGo; ListBox songList;
        public bool SongPlaying { get { return songOn; } } public string SongName { get { return songFile == "" ? "" : Path.GetFileNameWithoutExtension(songFile); } }
        public void SongPress(string b) { if (b == "next") NextSong(1); else if (b == "prev") NextSong(-1); else if (songOn) PauseSong(); else PlaySong(songFile != "" ? songFile : w.S.Songs.ElementAtOrDefault((int)w.S.SongAt), songFile != "" ? songFrom : 0); }
        public void PauseSong() { if (!songOn) return; songFrom += songClock.Elapsed.TotalSeconds; songClock.Reset(); songGen++; songOn = false; songLoading = false; Board.Stop(SongId); SongShow(); }
        /// Friends hear it when sounds are sent to the mic, and I hear it when "Play sounds to me too" is on.
        async void PlaySong(string file, double from)
        {
            Settings s = w.S; if (file == null || s.Songs.Count == 0) { w.Say("Add some songs first.", true); return; } KeyValuePair<string, Func<double>>[] to = SongTargets(); if (to.Length == 0) return; if (file != songFile) { songPcm = null; songFile = file; if (from == 0) w.Hot.SongTitle(SongName, ""); } int at = s.Songs.FindIndex(x => x.Equals(file, StringComparison.OrdinalIgnoreCase)); if (at >= 0 && s.SongAt != at) { s.SongAt = at; w.SaveSettings(); }
            int mine = ++songGen; songFrom = from; songOn = songLoading = true; songClock.Reset(); SongShow(); double length = 0; Pcm keep = songPcm; Task t = Board.Start(SongId, () =>
            {
                Pcm p = keep ?? Decoder.Read(file); p.Music = true; length = p.Seconds; int f = p.Ch * 2, skip = (int)Math.Min(p.Data.Length / f - 1, Math.Max(0, from * p.Rate)) * f; Pcm q = p; if (skip > 0) { byte[] d = new byte[p.Data.Length - skip]; Buffer.BlockCopy(p.Data, skip, d, 0, d.Length); q = new Pcm { Data = d, Rate = p.Rate, Ch = p.Ch, Even = p.Even, Want = p.Want, Music = true }; }
                Dispatcher.BeginInvoke((Action)(() => { if (mine != songGen) return; songPcm = p; songLoading = false; songClock.Restart(); SongShow(); })); return q;
            }, s.BoardEven, false, to); await t; if (mine != songGen) return;
            // It ended by itself, or could not play. A song that breaks off at once counts as broken, so a missing device cannot race through the list.
            double played = songClock.Elapsed.TotalSeconds; bool bad = length == 0 || played < Math.Min(3, (length - from) / 2); songFails = bad ? songFails + 1 : 0; songClock.Reset(); songOn = songLoading = false; songFrom = 0; if (songFails >= Math.Min(5, s.Songs.Count)) { songFails = 0; SongShow(); return; } NextSong(1);
        }
        KeyValuePair<string, Func<double>>[] SongTargets()
        {
            KeyValuePair<string, Func<double>>[] to = Targets(() => w.S.SongVol / 100); string friends = SendId; if (Straight) return to; return to.Select(x => x.Key != friends ? x : new KeyValuePair<string, Func<double>>(x.Key, () => x.Value() * w.Mix.Duck.Now)).ToArray(); // straight into the mic, the plugin lowers music itself
        }
        void NextSong(int by)
        {
            List<string> all = w.S.Songs; if (all.Count == 0) { w.Say("Add some songs first.", true); return; } string go; if (by < 0 && songPast.Count > 0) { go = songPast[songPast.Count - 1]; songPast.RemoveAt(songPast.Count - 1); if (!all.Contains(go)) go = all[0]; }
            else { if (by > 0 && songFile != "") { songPast.Add(songFile); if (songPast.Count > 200) songPast.RemoveAt(0); } if (w.S.SongShuffle && all.Count > 1) { List<string> fresh = all.Where(x => x != songFile && !songPast.Skip(Math.Max(0, songPast.Count - all.Count + 1)).Contains(x)).ToList(); if (fresh.Count == 0) fresh = all.Where(x => x != songFile).ToList(); go = fresh[rnd.Next(fresh.Count)]; } else go = all[(((int)w.S.SongAt + by) % all.Count + all.Count) % all.Count]; }
            songFrom = 0; PlaySong(go, 0);
        }
        public async Task AddSongs(IEnumerable<string> paths)
        {
            List<string> from = paths.ToList(), got = await Task.Run(() => from.SelectMany(p => Directory.Exists(p) ? Inside(p, 0) : new List<string> { p }).Where(IsSound).Take(MaxSongs).ToList()); HashSet<string> have = new HashSet<string>(w.S.Songs, StringComparer.OrdinalIgnoreCase); int n = 0; foreach (string f in got) if (w.S.Songs.Count < MaxSongs && have.Add(f)) { w.S.Songs.Add(f); n++; } w.SaveSettings(); w.Say(n == 0 ? "No new songs found." : "Added " + n + (n == 1 ? " song." : " songs.") + (w.S.Songs.Count >= MaxSongs ? " The list is full." : "")); w.BoardRedraw();
        }
        static List<string> Inside(string dir, int deep)
        {
            List<string> r = new List<string>(); try { r.AddRange(Directory.GetFiles(dir).Where(IsSound).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase)); if (deep < 8) foreach (string d in Directory.GetDirectories(dir)) { if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0) r.AddRange(Inside(d, deep + 1)); if (r.Count > MaxSongs) break; } } catch (IOException) { } catch (UnauthorizedAccessException) { } return r; // folders that are off limits are skipped
        }
        public void RemoveSong(int i) { if (i < 0 || i >= w.S.Songs.Count) return; string f = w.S.Songs[i]; if (f == songFile) { PauseSong(); songFile = ""; songFrom = 0; songPcm = null; } w.S.Songs.RemoveAt(i); if (w.S.SongAt > i || w.S.SongAt >= w.S.Songs.Count) w.S.SongAt = Math.Max(0, w.S.SongAt - 1); w.SaveSettings(); Build(); }
        void SongShow()
        {
            if (songNow == null) return; songNow.Text = songFile == "" ? (w.S.Songs.Count == 0 ? "No songs yet" : w.S.Songs.Count + (w.S.Songs.Count == 1 ? " song ready" : " songs ready")) : SongName + (songLoading ? "  ·  opening…" : songOn ? "" : "  ·  paused"); songGo.Content = Ui.Glyph(songOn ? "\uE769" : "\uE768", 15); songGo.Tip(songOn ? "Pause my songs" : "Play my songs"); if (songList != null && !songList.IsMouseOver && !songList.IsKeyboardFocusWithin) { int i = (int)w.S.SongAt; if (songFile != "" && i < songList.Items.Count) { songList.SelectedIndex = i; songList.ScrollIntoView(songList.Items[i]); } }
        }
        FrameworkElement SongsCard()
        {
            Settings s = w.S; songNow = Ui.Text("", "Text", 15, true); songNow.TextTrimming = TextTrimming.CharacterEllipsis; songGo = Ui.Icon("\uE768", "Play my songs", () => SongPress("play"), 15); StackPanel b = Ui.H(Ui.Icon("\uE892", "Previous of my songs", () => SongPress("prev"), 15), songGo, Ui.Icon("\uE893", "Next of my songs", () => SongPress("next"), 15)); DockPanel d = new DockPanel(); DockPanel.SetDock(b, Dock.Right); d.Children.Add(b); d.Children.Add(songNow);
            Button files = Ui.Btn("Add songs…", async () => { OpenFileDialog f = new OpenFileDialog { Filter = "Songs|" + Types, Multiselect = true }; if (f.ShowDialog(w) == true) await AddSongs(f.FileNames); }), folder = Ui.Btn("Add a music folder…", async () => { using (System.Windows.Forms.FolderBrowserDialog f = new System.Windows.Forms.FolderBrowserDialog { Description = "Choose the folder with your music" }) if (f.ShowDialog() == System.Windows.Forms.DialogResult.OK) await AddSongs(new[] { f.SelectedPath }); });
            WrapPanel row = Ui.W(files.Margin(0, 0, 8, 0), folder.Margin(0, 0, 18, 0), Ui.Check("Shuffle", s.SongShuffle, v => { s.SongShuffle = v; w.SaveSettings(); })); StackPanel p = Ui.V(d, row.Margin(0, 12, 0, 8)); songList = null; if (s.Songs.Count > 0)
            {
                songList = new ListBox { MaxHeight = 210 }; songList.SetResourceReference(StyleProperty, "Rows"); songList.Named("My songs list"); foreach (string x in s.Songs) songList.Items.Add(new TextBlock { Text = Path.GetFileNameWithoutExtension(x), ToolTip = x, Padding = new Thickness(10, 6, 10, 6), TextTrimming = TextTrimming.CharacterEllipsis }); ListBox l = songList; Action play = () => { if (l.SelectedIndex >= 0 && l.SelectedIndex < s.Songs.Count) { if (songFile != "") songPast.Add(songFile); PlaySong(s.Songs[l.SelectedIndex], 0); } }; l.MouseDoubleClick += delegate { play(); }; l.PreviewKeyDown += (o, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; play(); } else if (e.Key == System.Windows.Input.Key.Delete) { e.Handled = true; RemoveSong(l.SelectedIndex); } };
                l.Menu(m => { int i = l.SelectedIndex; if (i < 0 || i >= s.Songs.Count) return; string f = s.Songs[i]; m.Add("Play this song", play); m.Add("Show in folder", () => w.Reveal(f)); m.Line(); m.Add("Take off the list", () => RemoveSong(i)); });
                p.Children.Add(l); p.Children.Add(Ui.W(Ui.Btn("Play this song", play).Margin(0, 0, 8, 0), Ui.Btn("Take off the list", () => RemoveSong(l.SelectedIndex)).Margin(0, 0, 8, 0), Ui.Btn("Empty the list", () => { PauseSong(); songFile = ""; songFrom = 0; songPcm = null; songPast.Clear(); s.Songs.Clear(); s.SongAt = 0; w.SaveSettings(); Build(); })).Margin(0, 8, 0, 6));
            }
            p.Children.Add(new SliderRow("Song volume", "%", 0, 300, s.SongVol, 150, 1, v => { s.SongVol = v; w.SaveSettings(); }, 170)); SongShow(); return Ui.Card("My songs", "Plays your own music files into your mic, one after another. No Spotify needed. The files stay where they are, and only the first " + Decoder.MaxSeconds / 60 + " minutes of a long file play.", p);
        }
    }
}
