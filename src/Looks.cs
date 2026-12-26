using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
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
        public static bool IsPicture(string s) { return s == "" || Regex.IsMatch(s, @"^[0-9A-Za-z]{1,40}-[0-9a-f]{4}\.png$"); }
        public static bool Has(string dir, Clip c) { return c.Picture != "" && IsPicture(c.Picture) && File.Exists(Path.Combine(dir, c.Picture)); }
        /// Cuts the middle out of any picture and saves a small copy. Returns its name.
        public static string Store(byte[] data, string dir, string id)
        {
            try
            {
                BitmapDecoder d = BitmapDecoder.Create(new MemoryStream(data), BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None); int w = d.Frames[0].PixelWidth, h = d.Frames[0].PixelHeight; if (w < 1 || h < 1 || (long)w * h > 100000000) throw new InvalidDataException("That picture is too large.");
                BitmapImage b = new BitmapImage(); b.BeginInit(); b.StreamSource = new MemoryStream(data); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; if (Math.Min(w, h) > Size) { if (w < h) b.DecodePixelWidth = Size; else b.DecodePixelHeight = Size; } b.EndInit(); int side = Math.Min(b.PixelWidth, b.PixelHeight);
                PngBitmapEncoder e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(new CroppedBitmap(b, new Int32Rect((b.PixelWidth - side) / 2, (b.PixelHeight - side) / 2, side, side)))); Directory.CreateDirectory(dir); string name = id + "-" + Guid.NewGuid().ToString("N").Substring(0, 4) + ".png"; using (FileStream f = File.Create(Path.Combine(dir, name))) e.Save(f); return name;
            }
            catch (Exception ex) { if (ex is IOException && !(ex is FileFormatException) || ex is UnauthorizedAccessException || ex is InvalidDataException) throw; throw new InvalidDataException("Windows could not open that picture."); } // the decoders throw many kinds
        }
        /// The file is read at once and closed, so it can be replaced or removed at any time.
        public static ImageSource Open(string dir, Clip c)
        {
            if (!Has(dir, c)) return null; try { BitmapImage b = new BitmapImage(); b.BeginInit(); b.StreamSource = new MemoryStream(File.ReadAllBytes(Path.Combine(dir, c.Picture))); b.CacheOption = BitmapCacheOption.OnLoad; b.EndInit(); b.Freeze(); return b; } catch (Exception) { return null; } // a damaged picture shows as no picture
        }
        public static void Drop(string dir, Clip c) { string p = c.Picture; c.Picture = ""; if (p != "" && IsPicture(p)) try { File.Delete(Path.Combine(dir, p)); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }

    public partial class BoardPage
    {
        /// Name, and the picture if there is one.
        FrameworkElement Face(Clip c)
        {
            TextBlock name = new TextBlock { Text = c.Name, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 13, MaxHeight = 38, TextTrimming = TextTrimming.CharacterEllipsis }; ImageSource s = Looks.Open(Dir, c); if (s == null) return name;
            name.TextAlignment = TextAlignment.Left; name.MaxWidth = 84; Border b = new Border { Width = 46, Height = 46, CornerRadius = new CornerRadius(5), Background = new ImageBrush(s) { Stretch = Stretch.UniformToFill }, Margin = new Thickness(-5, 0, 8, 0) }; return Ui.H(b, name);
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
            MenuItem m = Ui.Item("Picture", null); m.Items.Add(Ui.Item("Choose a picture…", () => { OpenFileDialog f = new OpenFileDialog { Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff" }; if (f.ShowDialog(w) == true) Picture(c, f.FileName); })); MenuItem no = Ui.Item("Remove picture", () => { Looks.Drop(Dir, c); w.SaveSettings(); Build(); }); no.IsEnabled = c.Picture != ""; m.Items.Add(no); return m;
        }
        public void Picture(Clip c, string file)
        {
            try { if (new FileInfo(file).Length > Looks.MaxBytes) throw new InvalidDataException("That picture is too large. Choose one below 20 MB."); string n = Looks.Store(File.ReadAllBytes(file), Dir, c.Id); Looks.Drop(Dir, c); c.Picture = n; w.SaveSettings(); Build(); } catch (IOException ex) { w.Say(ex.Message, true); } catch (InvalidDataException ex) { w.Say(ex.Message, true); } catch (UnauthorizedAccessException ex) { w.Say(ex.Message, true); }
        }
        /// For the phone. Null when that sound has no picture.
        public byte[] PictureOf(string id) { Clip c = w.S.Clips.FirstOrDefault(x => x.Id == id); if (c == null || !Looks.Has(Dir, c)) return null; try { return File.ReadAllBytes(Path.Combine(Dir, c.Picture)); } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; } }
    }
}
