using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace ApoStudio
{
    /// One file with sounds, keys, sound settings or a theme, made to be sent to a friend.
    /// Packs come from other people, so names and sizes in them are never trusted.
    public class Pack
    {
        public int Version = 1; public string Name = ""; public List<Clip> Clips = new List<Clip>(); public List<string> Folders = new List<string>(); public Dictionary<string, string> Hot = new Dictionary<string, string>(); public AudioTools Audio; public ThemeData Theme;
        public const string Ext = ".apopack"; const int MaxClips = 500; const long MaxFile = 150L << 20, MaxAll = 1L << 30;
        static readonly HashSet<string> types = new HashSet<string> { ".mp3", ".wav", ".m4a", ".aac", ".wma", ".flac", ".ogg", ".opus", ".mp4" }, pictures = new HashSet<string> { ".gif", ".png", ".jpg", ".jpeg", ".bmp" };
        static JavaScriptSerializer Json { get { return new JavaScriptSerializer { MaxJsonLength = 5000000 }; } }

        /// Keys that make sense on another PC.
        static bool KeyOk(string id) { return id == "stopclips" || Quick.Actions.Any(a => a[0] == id) || (id.StartsWith("easy:") && Easy.Has(id.Substring(5))); }
        public static void Write(string file, Settings s, string soundDir, bool sounds, bool keys, bool audio, bool theme)
        {
            Pack p = new Pack { Name = Path.GetFileNameWithoutExtension(file) }; List<Clip> clips = sounds ? s.Clips.Where(c => File.Exists(Path.Combine(soundDir, c.File))).Take(MaxClips).ToList() : new List<Clip>(); foreach (Clip c in clips) p.Clips.Add(new Clip { Id = c.Id, Name = c.Name, File = c.File, Volume = c.Volume, Start = c.Start, End = c.End, FadeIn = c.FadeIn, FadeOut = c.FadeOut, Loop = c.Loop, Folder = c.Folder, Color = c.Color, Picture = Looks.Has(soundDir, c) ? c.Picture : "" }); if (sounds) p.Folders = s.Folders.ToList();
            if (keys) p.Hot = s.Hot.Where(h => KeyOk(h.Key) || clips.Any(c => "clip:" + c.Id == h.Key)).ToDictionary(h => h.Key, h => h.Value); if (audio) { p.Audio = s.Audio.Copy().KeepMic(new AudioTools()); p.Audio.Device = ""; p.Audio.Packing = p.Audio.PackKeys = false; } string pic = null; if (theme) { p.Theme = s.Theme.Clone(); pic = p.Theme.Image; p.Theme.Image = ""; if (pic != "" && (!File.Exists(pic) || !pictures.Contains(Path.GetExtension(pic).ToLowerInvariant()) || new FileInfo(pic).Length > MaxFile)) pic = null; if (string.IsNullOrEmpty(pic)) pic = null; }
            string tmp = file + ".part"; try
            {
                using (ZipArchive z = new ZipArchive(File.Create(tmp), ZipArchiveMode.Create)) { if (pic != null) { p.Theme.Image = "background" + Path.GetExtension(pic).ToLowerInvariant(); z.CreateEntryFromFile(pic, p.Theme.Image, CompressionLevel.Fastest); } using (Stream o = z.CreateEntry("pack.json").Open()) { byte[] b = Encoding.UTF8.GetBytes(Json.Serialize(p)); o.Write(b, 0, b.Length); } foreach (Clip c in clips) z.CreateEntryFromFile(Path.Combine(soundDir, c.File), "sounds/" + c.File, CompressionLevel.Fastest); foreach (Clip c in clips) if (Looks.Has(soundDir, c)) z.CreateEntryFromFile(Path.Combine(soundDir, c.Picture), "pictures/" + c.Picture, CompressionLevel.Fastest); }
                if (File.Exists(file)) File.Delete(file); File.Move(tmp, file);
            }
            finally { File.Delete(tmp); }
        }
        static byte[] Bytes(ZipArchiveEntry e, long max) { using (Stream s = e.Open()) using (MemoryStream m = new MemoryStream()) { byte[] b = new byte[81920]; for (int n; (n = s.Read(b, 0, b.Length)) > 0;) { m.Write(b, 0, n); if (m.Length > max) throw new InvalidDataException("This pack is too large."); } return m.ToArray(); } }
        /// Reads and checks what is inside, without copying anything yet.
        public static Pack Read(string file)
        {
            try
            {
                using (ZipArchive z = ZipFile.OpenRead(file))
                {
                    if (z.Entries.Count > MaxClips * 2 + 10) throw new InvalidDataException("This pack is too large."); ZipArchiveEntry j = z.GetEntry("pack.json"); if (j == null) throw new InvalidDataException("That file is not an APO Studio pack."); Pack p = Json.Deserialize<Pack>(Encoding.UTF8.GetString(Bytes(j, 5000000))); if (p == null) throw new InvalidDataException("That file is not an APO Studio pack."); if (p.Version > 1) throw new InvalidDataException("This pack was made with a newer APO Studio. Update first.");
                    Settings s = Settings.Repair(new Settings { Clips = (p.Clips ?? new List<Clip>()).Take(MaxClips).ToList(), Hot = p.Hot ?? new Dictionary<string, string>(), Folders = (p.Folders ?? new List<string>()).Take(100).ToList() }); p.Clips = s.Clips.Where(c => types.Contains(Path.GetExtension(c.File).ToLowerInvariant()) && z.GetEntry("sounds/" + c.File) != null).ToList(); p.Hot = s.Hot; foreach (Clip c in p.Clips) { c.Name = Short(c.Name); c.Folder = Short(c.Folder); } p.Folders = s.Folders.Select(Short).ToList(); p.Name = Short(p.Name ?? "");
                    if (p.Audio != null) { AudioTools a = p.Audio = Settings.Repair(p.Audio); a.Packing = a.PackKeys = false; a.Device = ""; if (!Fx.Voices.ContainsKey(a.Voice)) a.Voice = "None"; if (!Space.Names.Contains(a.Reverb)) a.Reverb = "Off"; if (!Fx.Eq.ContainsKey(a.EqName)) a.EqName = "Custom"; } if (p.Theme != null) p.Theme = Safe(p.Theme); return p;
                }
            }
            catch (Exception ex) { if (ex is InvalidDataException && (ex.Message.StartsWith("This pack") || ex.Message.StartsWith("That file"))) throw; if (ex is IOException && !(ex is InvalidDataException)) throw; throw new InvalidDataException("That file is not an APO Studio pack."); }
        }
        static string Short(string s) { s = new string((s ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim(); return s.Length > 60 ? s.Substring(0, 60) : s; }
        /// A theme from someone else: fonts only by name from this PC, so nothing is ever loaded from a network address.
        public static ThemeData Safe(ThemeData t) { t = Settings.Repair(t); if (!Fonts.SystemFontFamilies.Any(f => f.Source == t.Font)) t.Font = "Segoe UI"; if (!Array.Exists(LiveView.Names, n => n == t.Live)) t.Live = "None"; string e = Path.GetExtension(new string(t.Image.Where(c => !Path.GetInvalidPathChars().Contains(c)).ToArray())).ToLowerInvariant(); t.Image = t.Image == "background" + e && pictures.Contains(e) ? t.Image : ""; return t; }
        /// Copies the sounds under new names. Returns the clips that really play, by their old id.
        public Dictionary<string, Clip> CopySounds(string file, string dir, out int bad)
        {
            Dictionary<string, Clip> r = new Dictionary<string, Clip>(); bad = 0; long left = MaxAll; Directory.CreateDirectory(dir); using (ZipArchive z = ZipFile.OpenRead(file)) foreach (Clip c in Clips)
                {
                    string id = Guid.NewGuid().ToString("N").Substring(0, 8), name = id + Path.GetExtension(c.File).ToLowerInvariant(), to = Path.Combine(dir, name); try { byte[] b = Bytes(z.GetEntry("sounds/" + c.File), Math.Min(MaxFile, left)); left -= b.Length; File.WriteAllBytes(to, b); Decoder.Read(to); r[c.Id] = new Clip { Id = id, Name = c.Name == "" ? "Sound" : c.Name, File = name, Volume = c.Volume, Start = c.Start, End = c.End, FadeIn = c.FadeIn, FadeOut = c.FadeOut, Loop = c.Loop, Folder = c.Folder, Color = c.Color }; ZipArchiveEntry pic = c.Picture == "" ? null : z.GetEntry("pictures/" + c.Picture); if (pic != null) try { r[c.Id].Picture = Looks.Store(Bytes(pic, Looks.MaxBytes), dir, id, c.Picture); } catch (Exception) { } /* the sound itself is fine */ }
                    catch (Exception) { bad++; try { File.Delete(to); } catch (IOException) { } catch (UnauthorizedAccessException) { } } // one bad sound must not stop the others
                }
            return r;
        }
        public string CopyPicture(string file) { if (Theme == null || Theme.Image == "") return ""; try { using (ZipArchive z = ZipFile.OpenRead(file)) { ZipArchiveEntry e = z.GetEntry(Theme.Image); if (e == null) return ""; byte[] b = Bytes(e, MaxFile); string dir = Path.Combine(Env.DataDir, "Backgrounds"); Directory.CreateDirectory(dir); string to = Path.Combine(dir, Guid.NewGuid().ToString("N").Substring(0, 8) + Path.GetExtension(Theme.Image)); File.WriteAllBytes(to, b); return to; } } catch (InvalidDataException) { return ""; } }
        /// Adds the chosen parts to the settings. Keys only land where both the key and the action are still free.
        public string Use(Settings s, Dictionary<string, Clip> clips, bool keys, bool audio, string picture)
        {
            foreach (Clip c in clips.Values) { s.Clips.Add(c); if (c.Folder != "" && !s.Folders.Contains(c.Folder)) s.Folders.Add(c.Folder); } int set = 0, skipped = 0; if (keys) foreach (KeyValuePair<string, string> h in Hot) { Clip c; string id = h.Key.StartsWith("clip:") ? (clips.TryGetValue(h.Key.Substring(5), out c) ? "clip:" + c.Id : null) : KeyOk(h.Key) ? h.Key : null; if (id == null) continue; if (s.Hot.ContainsKey(id) || s.Hot.ContainsValue(h.Value)) { skipped++; continue; } s.Hot[id] = h.Value; set++; }
            if (audio && Audio != null) { AudioTools a = Audio.Copy().KeepMic(s.Audio); a.Device = s.Audio.Device; s.Audio = a; } if (picture != null && Theme != null) { ThemeData t = Theme.Clone(); t.Image = picture; s.Theme = t; } return skipped == 0 ? "" : " " + skipped + (skipped == 1 ? " key was" : " keys were") + " skipped because you already use " + (skipped == 1 ? "it." : "them.");
        }
    }

    public partial class MainWindow
    {
        string Sounds { get { return System.IO.Path.Combine(Env.DataDir, "Sounds"); } }
        FrameworkElement Parts(Pack p, string button, Action<bool, bool, bool, bool> go)
        {
            CheckBox a = Ui.Check(p.Clips.Count + (p.Clips.Count == 1 ? " sound" : " sounds"), p.Clips.Count > 0, v => { }), b = Ui.Check(p.Hot.Count + (p.Hot.Count == 1 ? " key" : " keys"), p.Hot.Count > 0, v => { }), c = Ui.Check("Sound settings from the Audio page", false, v => { }), d = Ui.Check("Theme" + (p.Theme != null ? " “" + p.Theme.Name + "”" : ""), false, v => { }); a.IsEnabled = p.Clips.Count > 0; b.IsEnabled = p.Hot.Count > 0; c.IsEnabled = p.Audio != null; d.IsEnabled = p.Theme != null; Button ok = null; ok = Ui.Btn(button, () => { if (a.IsChecked != true && b.IsChecked != true && c.IsChecked != true && d.IsChecked != true) { Say("Tick at least one thing.", true); return; } ok.IsEnabled = false; go(a.IsChecked == true, b.IsChecked == true, c.IsChecked == true, d.IsChecked == true); }, "Primary"); ok.HorizontalAlignment = HorizontalAlignment.Left;
            return Ui.V(a, b.Margin(0, 8, 0, 0), c.Margin(0, 8, 0, 0), d.Margin(0, 8, 0, 0), ok.Margin(0, 14, 0, 0));
        }
        public void MakePack()
        {
            Pack all = new Pack { Clips = S.Clips.ToList(), Hot = S.Hot.Where(h => !h.Key.StartsWith("app:") && !h.Key.StartsWith("set:")).ToDictionary(x => x.Key, x => x.Value), Audio = S.Audio, Theme = S.Theme }; Sheet("Make a share pack", Ui.V(Ui.Wrap("Choose what your friends get. Everything goes into one file."), Parts(all, "Save pack…", async (a, b, c, d) =>
            {
                SaveFileDialog f = new SaveFileDialog { Filter = "APO Studio pack|*" + Pack.Ext, FileName = "My pack" }; if (f.ShowDialog(this) != true) { CloseSheet(); return; } CloseSheet(); Say("Making the pack…"); string bad = null; try { await Task.Run(() => Pack.Write(f.FileName, S, Sounds, a, b, c, d)); } catch (Exception ex) { bad = ex.Message; } Say(bad ?? "Pack saved. Send " + System.IO.Path.GetFileName(f.FileName) + " to your friends.", bad != null);
            }).Margin(0, 12, 0, 0)), 480);
        }
        public async void OpenPack(string file)
        {
            Pack p; try { p = await Task.Run(() => Pack.Read(file)); } catch (Exception ex) { Say(ex.Message, true); return; }
            Sheet("Add “" + (p.Name == "" ? "share pack" : p.Name) + "”", Ui.V(Ui.Wrap("Choose what to add. Your own sounds stay. Sound settings and a theme replace the ones you use now."), Parts(p, "Add to APO Studio", async (a, b, c, d) => { object mine = sheet; string r = await AddPack(p, file, a, b, c, d); if (sheet == mine) CloseSheet(); Say(r); }).Margin(0, 12, 0, 0)), 480);
        }
        public async Task<string> AddPack(Pack p, string file, bool sounds, bool keys, bool audio, bool theme)
        {
            Say("Adding the pack…"); int bad = 0; Dictionary<string, Clip> clips = new Dictionary<string, Clip>(); string pic = null, note; try { if (sounds) clips = await Task.Run(() => p.CopySounds(file, Sounds, out bad)); } catch (Exception ex) { return ex.Message; } if (theme) try { pic = await Task.Run(() => p.CopyPicture(file)); } catch (Exception) { pic = ""; } // the theme still works without its picture
            note = p.Use(S, clips, keys, audio, theme ? pic : null); if (audio) { if (System.IO.Directory.Exists(Env.ConfigDir)) AudioTab().Commit(); AudioTab().Redraw(); } if (theme) { ApplyTheme(); if (SettingsP != null) SettingsP.Rebuild(); } Hot.Register(); SaveSettings(); BoardRedraw(); return "Added" + (sounds ? " " + clips.Count + (clips.Count == 1 ? " sound." : " sounds.") : ".") + (bad > 0 ? " " + bad + " could not be played, so " + (bad == 1 ? "it was" : "they were") + " left out." : "") + note;
        }
        public void BrowsePack() { OpenFileDialog f = new OpenFileDialog { Filter = "APO Studio pack|*" + Pack.Ext }; if (f.ShowDialog(this) == true) OpenPack(f.FileName); }
        public void SharePage(StackPanel p)
        {
            p.Children.Add(Ui.Card("Share packs", "Put your sounds, keys, sound settings or theme into one file and send it to a friend.", Ui.V(Ui.W(Ui.Btn("Make a pack…", MakePack, "Primary").Margin(0, 0, 8, 0), Ui.Btn("Open a pack…", BrowsePack)), Ui.Wrap("You can also drop a pack on this window. Before anything is added, you see what is inside and choose. Keys you already use are never replaced.").Margin(0, 10, 0, 0))));
        }
    }
}
