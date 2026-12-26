using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace ApoStudio
{
    /// Draws the frames of a GIF one after another into Back (premultiplied BGRA).
    public class Gif
    {
        readonly BitmapDecoder dec; byte[] saved; int disposal, fx, fy, fw, fh, frame; public readonly int W, H; public readonly byte[] Back;
        public int Count { get { return dec.Frames.Count; } }
        public Gif(BitmapDecoder d, long most)
        {
            dec = d; W = Meta(d.Metadata, "/logscrdesc/Width", d.Frames[0].PixelWidth); H = Meta(d.Metadata, "/logscrdesc/Height", d.Frames[0].PixelHeight); if (W < 1 || H < 1 || (long)W * H > most) throw new InvalidDataException("That GIF is too large."); Back = new byte[W * H * 4];
        }
        static int Meta(ImageMetadata m, string q, int def) { try { object o = ((BitmapMetadata)m).GetQuery(q); return o == null ? def : Convert.ToInt32(o); } catch (Exception) { return def; } } // any metadata failure means "absent"
        public int Delay(int i) { int d = Meta(dec.Frames[i].Metadata, "/grctlext/Delay", 10) * 10; return d < 20 ? 100 : d; }
        /// Draws the next frame and returns how long it stays, in milliseconds.
        public int Next()
        {
            if (frame == 0) { Array.Clear(Back, 0, Back.Length); disposal = 0; }
            else if (disposal == 2) for (int y = 0; y < fh; y++) Array.Clear(Back, ((fy + y) * W + fx) * 4, fw * 4);
            else if (disposal == 3 && saved != null) Buffer.BlockCopy(saved, 0, Back, 0, Back.Length);
            BitmapFrame f = dec.Frames[frame]; ImageMetadata m = f.Metadata; int delay = Delay(frame); disposal = Meta(m, "/grctlext/Disposal", 0); fx = Meta(m, "/imgdesc/Left", 0); fy = Meta(m, "/imgdesc/Top", 0);
            int sw = f.PixelWidth, sh = f.PixelHeight; fw = Math.Max(0, Math.Min(sw, W - fx)); fh = Math.Max(0, Math.Min(sh, H - fy)); if (disposal == 3) { if (saved == null) saved = new byte[Back.Length]; Buffer.BlockCopy(Back, 0, saved, 0, Back.Length); }
            byte[] px = new byte[sw * sh * 4]; new FormatConvertedBitmap(f, PixelFormats.Pbgra32, null, 0).CopyPixels(px, sw * 4, 0);
            for (int y = 0; y < fh; y++) for (int x = 0; x < fw; x++) { int s = (y * sw + x) * 4; if (px[s + 3] != 0) { int d = ((fy + y) * W + fx + x) * 4; Back[d] = px[s]; Back[d + 1] = px[s + 1]; Back[d + 2] = px[s + 2]; Back[d + 3] = px[s + 3]; } }
            frame = (frame + 1) % dec.Frames.Count; return delay;
        }
    }

    /// Small moving pictures. All frames lie side by side in one PNG, ten in a row, and its name holds the speed and the number of frames.
    public static class Moving
    {
        public const int Side = 96, Across = 10, Most = 120;
        class Item { public FrameworkElement E; public ImageBrush B; public int Step, Count, Rows, Last; }
        static readonly List<Item> items = new List<Item>(); static readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background); static readonly Stopwatch clock = Stopwatch.StartNew(); static bool paused; public static int Shown;
        static Moving() { timer.Interval = TimeSpan.FromMilliseconds(50); timer.Tick += delegate { Tick(); }; }
        public static int Rows(int count) { return (count + Across - 1) / Across; }
        /// False for a normal picture.
        public static bool Read(string name, out int step, out int count)
        {
            step = count = 0; System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(name, @"-(\d{2,3})x(\d{1,3})\.png$"); return m.Success && int.TryParse(m.Groups[1].Value, out step) && int.TryParse(m.Groups[2].Value, out count) && step >= 50 && step <= 100 && count >= 2 && count <= Most;
        }
        /// Turns a GIF into one sheet of frames. Null when it does not move.
        public static BitmapSource Sheet(BitmapDecoder d, out int step, out int count)
        {
            step = count = 0; if (d.Frames.Count < 2) return null; Gif g = new Gif(d, 16000000); int least = 100; long all = 0; for (int i = 0; i < g.Count && all < Most * 100; i++) { int t = g.Delay(i); least = Math.Min(least, t); all += t; }
            step = all > Most * 50 ? 100 : Math.Max(50, least); int want = (int)Math.Min(Most, Math.Max(2, (all + step / 2) / step)), min = Math.Min(g.W, g.H), side = Math.Min(Side, min), wide = side * Across; byte[] sheet = new byte[wide * side * Rows(want) * 4]; long until = 0; int drawn = 0; byte[] one = null;
            for (int k = 0; k < want; k++)
            {
                bool fresh = one == null; try { while (until <= (long)k * step && drawn < g.Count) { until += g.Next(); drawn++; fresh = true; } } catch (Exception) { if (drawn == 0) throw; drawn = g.Count; } // a damaged frame: keep the ones before it
                if (fresh)
                {
                    BitmapSource b = new CroppedBitmap(BitmapSource.Create(g.W, g.H, 96, 96, PixelFormats.Pbgra32, null, g.Back, g.W * 4), new Int32Rect((g.W - min) / 2, (g.H - min) / 2, min, min)); if (min > side) b = new TransformedBitmap(b, new ScaleTransform((side + 0.01) / min, (side + 0.01) / min)); one = new byte[side * side * 4]; b.CopyPixels(new Int32Rect(0, 0, Math.Min(side, b.PixelWidth), Math.Min(side, b.PixelHeight)), one, side * 4, 0);
                }
                for (int y = 0; y < side; y++) Buffer.BlockCopy(one, y * side * 4, sheet, ((k / Across * side + y) * wide + k % Across * side) * 4, side * 4);
            }
            count = want; return BitmapSource.Create(wide, side * Rows(want), 96, 96, PixelFormats.Pbgra32, null, sheet, wide * 4);
        }
        public static bool Fits(int w, int h, int count) { int side = w / Across; return w % Across == 0 && side >= 1 && side <= Side && h == side * Rows(count); }
        static Rect Part(int i, int rows) { return new Rect((double)(i % Across) / Across, (double)(i / Across) / rows, 1.0 / Across, 1.0 / rows); }
        /// Fills an element with a picture, and keeps it moving for as long as it is on screen.
        public static ImageBrush Fill(FrameworkElement e, BitmapSource s, string name)
        {
            ImageBrush b = new ImageBrush(s) { Stretch = Stretch.UniformToFill }; int step, count; if (!Read(name, out step, out count)) return b; Item i = new Item { E = e, B = b, Step = step, Count = count, Rows = Rows(count) }; b.Viewbox = Part(0, i.Rows); e.Loaded += delegate { if (!items.Contains(i)) items.Add(i); if (!paused) timer.Start(); }; e.Unloaded += delegate { items.Remove(i); if (items.Count == 0) timer.Stop(); }; return b;
        }
        static void Tick() { long now = clock.ElapsedMilliseconds; foreach (Item i in items) { int n = (int)(now / i.Step % i.Count); if (n == i.Last || !i.E.IsVisible) continue; i.Last = n; i.B.Viewbox = Part(n, i.Rows); Shown++; } }
        public static void Pause(bool p) { paused = p; if (p || items.Count == 0) timer.Stop(); else timer.Start(); }
        public static int Running { get { return items.Count; } }
    }

    /// The round picture of an app: the one you chose, else the app's own icon, else its first letter.
    public static class Faces
    {
        public const string Mic = " mic", Filter = "Pictures and GIFs|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp;*.tif;*.tiff"; public static string Dir { get { return Path.Combine(Env.DataDir, "Pictures"); } }
        static readonly Dictionary<string, BitmapSource> icons = new Dictionary<string, BitmapSource>();
        [DllImport("kernel32")] static extern IntPtr OpenProcess(int access, bool inherit, int pid); [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h); [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder s, ref int size);
        static string PathOf(int pid) { IntPtr h = OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return null; try { StringBuilder b = new StringBuilder(1024); int n = b.Capacity; return QueryFullProcessImageName(h, 0, b, ref n) ? b.ToString() : null; } finally { CloseHandle(h); } }
        /// The icon of a program that is running. Null when it is not, or Windows does not let us look.
        static BitmapSource Icon(string key)
        {
            BitmapSource r; if (icons.TryGetValue(key, out r)) return r; if (key == Mic || key == "") return null; Process[] all; try { all = Process.GetProcessesByName(key); } catch (InvalidOperationException) { return null; }
            foreach (Process p in all) using (p) if (r == null) try { string f = PathOf(p.Id); if (f != null && !f.StartsWith("\\\\")) using (System.Drawing.Icon i = System.Drawing.Icon.ExtractAssociatedIcon(f)) { r = Imaging.CreateBitmapSourceFromHIcon(i.Handle, Int32Rect.Empty, null); r.Freeze(); } } catch (ArgumentException) { } catch (IOException) { } catch (InvalidOperationException) { } catch (COMException) { } catch (System.ComponentModel.Win32Exception) { }
            if (r != null) icons[key] = r; return r;
        }
        public static Border Make(MainWindow w, string key, string name, double size)
        {
            Border b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2) }; string pic; BitmapSource s = w.S.AppPics.TryGetValue(key, out pic) ? Looks.Open(Dir, pic) : null; if (s != null) { b.Background = Moving.Fill(b, s, pic); return b; }
            s = Icon(key); if (s != null) { b.CornerRadius = new CornerRadius(0); b.Background = new ImageBrush(s) { Stretch = Stretch.Uniform }; RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.HighQuality); return b; }
            b.Res(Border.BackgroundProperty, "Accent"); TextBlock t = key == Mic ? Ui.Glyph("\uE720", size * 0.42) : new TextBlock { Text = name == "" ? "?" : char.ToUpper(name[0]).ToString(), FontSize = size * 0.45, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center }; t.VerticalAlignment = VerticalAlignment.Center; t.Res(TextBlock.ForegroundProperty, "AccentText"); b.Child = t; return b;
        }
        public static void Items(ContextMenu m, MainWindow w, string key, Action done) { m.Add("Choose a picture or GIF…", () => { OpenFileDialog f = new OpenFileDialog { Filter = Filter }; if (f.ShowDialog(w) == true) Quiet(Set(w, key, f.FileName, done)); }); m.Add("Back to the normal picture", () => { Drop(w, key); done(); }, false, w.S.AppPics.ContainsKey(key)); }
        /// The same picture as a button that changes it. A picture can also be dropped on it.
        public static Button Pick(MainWindow w, string key, string name, double size, Action done)
        {
            Button b = null; b = Ui.Btn("", () => { ContextMenu m = new ContextMenu(); Items(m, w, key, done); Ui.Popup(b, m); }, "Ghost"); b.Menu(m => Items(m, w, key, done));
            b.Content = Make(w, key, name, size); b.Padding = new Thickness(3); b.MinWidth = 0; b.ToolTip = "Change this picture"; b.AllowDrop = true; b.DragOver += (o, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }; b.Drop += (o, e) => { string[] f = e.Data.GetData(DataFormats.FileDrop) as string[]; e.Handled = true; if (f != null && f.Length > 0) Quiet(Set(w, key, f[0], done)); }; return b.Named("Picture for " + name);
        }
        /// Import tells the user itself when something is wrong.
        public static void Quiet(Task t) { }
        static void Drop(MainWindow w, string key) { string old; if (!w.S.AppPics.TryGetValue(key, out old)) return; w.S.AppPics.Remove(key); Looks.Delete(Dir, old); w.SaveSettings(); }
        public static async Task Set(MainWindow w, string key, string file, Action done)
        {
            string n = await Looks.Import(w, file, Dir, "app"); if (n == null) return; Drop(w, key); w.S.AppPics[key] = n; w.SaveSettings(); done();
        }
    }
}
