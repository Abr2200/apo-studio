using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace ApoStudio
{
    /// Colors and small pictures on sounds.
    public static class Looks
    {
        public const int Size = 160, MaxBytes = 20000000;
        public static readonly string[][] Colors = { new[] { "Red", "#D13B4B" }, new[] { "Orange", "#D9772B" }, new[] { "Yellow", "#E3B93C" }, new[] { "Green", "#2F9E5B" }, new[] { "Teal", "#1F97A3" }, new[] { "Blue", "#3B78D8" }, new[] { "Purple", "#7E57C9" }, new[] { "Pink", "#D45A9E" }, new[] { "Gray", "#6B7280" } };
        public static bool IsColor(string s) { return s == "" || Regex.IsMatch(s, "^#[0-9A-Fa-f]{6}$"); }
        /// Only names this app makes itself, so nothing outside the Sounds folder can be named.
        public static bool IsPicture(string s) { return s == "" || Regex.IsMatch(s, @"^[0-9A-Za-z]{1,40}-[0-9a-f]{4}(-\d{2,3}x\d{1,3})?\.png$"); }
        public static bool Has(string dir, Clip c) { return c.Picture != "" && IsPicture(c.Picture) && File.Exists(Path.Combine(dir, c.Picture)); }
        static string Save(BitmapSource b, string dir, string id, string more) { PngBitmapEncoder e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); Directory.CreateDirectory(dir); string name = id + "-" + Guid.NewGuid().ToString("N").Substring(0, 4) + more + ".png"; using (FileStream f = File.Create(Path.Combine(dir, name))) e.Save(f); return name; }
        /// Cuts the middle out of any picture and saves a small copy. A GIF keeps moving. Returns its name.
        public static string Store(byte[] data, string dir, string id, string was = "")
        {
            try
            {
                BitmapDecoder d = BitmapDecoder.Create(new MemoryStream(data), BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None); int w = d.Frames[0].PixelWidth, h = d.Frames[0].PixelHeight; if (w < 1 || h < 1 || (long)w * h > 100000000) throw new InvalidDataException("That picture is too large."); int step, count; if (Moving.Read(was, out step, out count))
                {
                    if (!Moving.Fits(w, h, count)) throw new InvalidDataException("That picture is damaged."); return Save(BitmapDecoder.Create(new MemoryStream(data), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0], dir, id, "-" + step + "x" + count); // moving pictures inside a pack
                }
                BitmapSource sheet = d is GifBitmapDecoder ? Moving.Sheet(d, out step, out count) : null; if (sheet != null) return Save(sheet, dir, id, "-" + step + "x" + count);
                BitmapImage b = new BitmapImage(); b.BeginInit(); b.StreamSource = new MemoryStream(data); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; if (Math.Min(w, h) > Size) { if (w < h) b.DecodePixelWidth = Size; else b.DecodePixelHeight = Size; } b.EndInit(); int side = Math.Min(b.PixelWidth, b.PixelHeight);
                return Save(new CroppedBitmap(b, new Int32Rect((b.PixelWidth - side) / 2, (b.PixelHeight - side) / 2, side, side)), dir, id, "");
            }
            catch (Exception ex) { if (ex is IOException && !(ex is FileFormatException) || ex is UnauthorizedAccessException || ex is InvalidDataException) throw; throw new InvalidDataException("Windows could not open that picture."); } // the decoders throw many kinds
        }
        static readonly Dictionary<string, BitmapSource> seen = new Dictionary<string, BitmapSource>();
        /// The file is read at once and closed, so it can be replaced or removed at any time. A name is never used twice, so what was read can be kept.
        public static BitmapSource Open(string dir, string name)
        {
            if (name == "" || !IsPicture(name)) return null; string f = Path.Combine(dir, name); BitmapSource had; if (seen.TryGetValue(f, out had)) return had;
            try { BitmapImage b = new BitmapImage(); b.BeginInit(); b.StreamSource = new MemoryStream(File.ReadAllBytes(f)); b.CacheOption = BitmapCacheOption.OnLoad; b.EndInit(); b.Freeze(); int step, count; if (Moving.Read(name, out step, out count) && !Moving.Fits(b.PixelWidth, b.PixelHeight, count)) return null; if (seen.Count > 60) seen.Clear(); return seen[f] = b; } catch (Exception) { return null; } // a missing or damaged picture shows as no picture
        }
        public static void Delete(string dir, string name) { if (name == "" || !IsPicture(name)) return; string f = Path.Combine(dir, name); seen.Remove(f); try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        public static void Drop(string dir, Clip c) { string p = c.Picture; c.Picture = ""; Delete(dir, p); }
        /// Reads a picture the user chose, away from the screen's thread because long GIFs take a moment. Null, with a message, when it does not work.
        public static async Task<string> Import(MainWindow w, string file, string dir, string id)
        {
            try { return await Task.Run(() => { if (new FileInfo(file).Length > MaxBytes) throw new InvalidDataException("That picture is too large. Choose one below 20 MB."); return Store(File.ReadAllBytes(file), dir, id); }); } catch (IOException ex) { w.Say(ex.Message, true); } catch (InvalidDataException ex) { w.Say(ex.Message, true); } catch (UnauthorizedAccessException ex) { w.Say(ex.Message, true); } return null;
        }
    }

    public partial class BoardPage
    {
        /// Name, and the picture if there is one.
        FrameworkElement Face(Clip c)
        {
            TextBlock name = new TextBlock { Text = c.Name, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 13, MaxHeight = 38, TextTrimming = TextTrimming.CharacterEllipsis }; BitmapSource s = Looks.Open(Dir, c.Picture); if (s == null) return name;
            name.TextAlignment = TextAlignment.Left; name.MaxWidth = 84; Border b = new Border { Width = 46, Height = 46, CornerRadius = new CornerRadius(5), Margin = new Thickness(-5, 0, 8, 0) }; b.Background = Moving.Fill(b, s, c.Picture); return Ui.H(b, name);
        }
        /// A sound that plays always looks the same, whatever color it has.
        static void Paint(Button b, Clip c, bool playing)
        {
            b.SetResourceReference(StyleProperty, playing ? (object)"Primary" : typeof(Button)); if (playing || c.Color == "" || !Looks.IsColor(c.Color)) { b.ClearValue(BackgroundProperty); b.ClearValue(ForegroundProperty); return; } Color k = Theming.Col(c.Color, System.Windows.Media.Colors.Gray); b.Background = new SolidColorBrush(k); b.Foreground = Theming.Lum(k) > 0.55 ? Brushes.Black : Brushes.White;
        }
        void ColorTo(Clip c, string hex) { c.Color = hex; w.SaveSettings(); Build(); }
        MenuItem ColorMenu(Clip c)
        {
            MenuItem m = Ui.Item("Color", null); foreach (string[] x in new[] { new[] { "No color", "" } }.Concat(Looks.Colors)) { string hex = x[1]; MenuItem i = Ui.Item(x[0], () => ColorTo(c, hex)); i.IsChecked = c.Color == hex; if (hex != "") i.Icon = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Theming.Col(hex, System.Windows.Media.Colors.Gray)) }; m.Items.Add(i); } return m;
        }
        MenuItem PictureMenu(Clip c)
        {
            MenuItem m = Ui.Item("Picture", null); m.Items.Add(Ui.Item("Choose a picture or GIF…", () => { OpenFileDialog f = new OpenFileDialog { Filter = Faces.Filter }; if (f.ShowDialog(w) == true) Faces.Quiet(Picture(c, f.FileName)); })); MenuItem no = Ui.Item("Remove picture", () => { Looks.Drop(Dir, c); w.SaveSettings(); Build(); }); no.IsEnabled = c.Picture != ""; m.Items.Add(no); return m;
        }
        public async Task Picture(Clip c, string file)
        {
            string n = await Looks.Import(w, file, Dir, c.Id); if (n == null) return; if (!w.S.Clips.Contains(c)) { Looks.Delete(Dir, n); return; } Looks.Drop(Dir, c); c.Picture = n; w.SaveSettings(); Build();
        }
        /// For the phone, which shows the first frame of a moving one. Null when that sound has no picture.
        public byte[] PictureOf(string id) { Clip c = w.S.Clips.FirstOrDefault(x => x.Id == id); if (c == null || !Looks.Has(Dir, c)) return null; int step, count; try { if (!Moving.Read(c.Picture, out step, out count)) return File.ReadAllBytes(Path.Combine(Dir, c.Picture)); BitmapSource s = Looks.Open(Dir, c.Picture); if (s == null) return null; int side = s.PixelWidth / Moving.Across; PngBitmapEncoder e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(new CroppedBitmap(s, new Int32Rect(0, 0, side, side)))); using (MemoryStream o = new MemoryStream()) { e.Save(o); return o.ToArray(); } } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; } }
    }
}
