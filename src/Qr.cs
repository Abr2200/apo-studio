using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace ApoStudio
{
    /// Makes QR codes for short texts (ISO 18004): byte mode, medium error correction, versions 1 to 10.
    public static class Qr
    {
        // For each version: error words per block, blocks and data words of the first kind, blocks and data words of the second kind.
        static readonly int[][] plan = { new[] { 10, 1, 16, 0, 0 }, new[] { 16, 1, 28, 0, 0 }, new[] { 26, 1, 44, 0, 0 }, new[] { 18, 2, 32, 0, 0 }, new[] { 24, 2, 43, 0, 0 }, new[] { 16, 4, 27, 0, 0 }, new[] { 18, 4, 31, 0, 0 }, new[] { 22, 2, 38, 2, 39 }, new[] { 22, 3, 36, 2, 37 }, new[] { 26, 4, 43, 1, 44 } };
        static readonly int[][] marks = { new int[0], new[] { 6, 18 }, new[] { 6, 22 }, new[] { 6, 26 }, new[] { 6, 30 }, new[] { 6, 34 }, new[] { 6, 22, 38 }, new[] { 6, 24, 42 }, new[] { 6, 26, 46 }, new[] { 6, 28, 50 } };
        static readonly int[] exp = new int[512], log = new int[256];
        static Qr() { int x = 1; for (int i = 0; i < 255; i++) { exp[i] = exp[i + 255] = x; log[x] = i; x <<= 1; if (x > 255) x ^= 0x11D; } }
        /// Reed-Solomon error correction words.
        public static byte[] Correct(byte[] data, int n)
        {
            int[] g = { 1 }; for (int i = 0; i < n; i++) { int[] m = new int[g.Length + 1]; for (int k = 0; k < g.Length; k++) { m[k] ^= g[k]; if (g[k] != 0) m[k + 1] ^= exp[log[g[k]] + i]; } g = m; }
            int[] r = data.Select(b => (int)b).Concat(new int[n]).ToArray(); for (int i = 0; i < data.Length; i++) if (r[i] != 0) { int f = log[r[i]]; for (int k = 0; k < g.Length; k++) if (g[k] != 0) r[i + k] ^= exp[log[g[k]] + f]; } return r.Skip(data.Length).Select(v => (byte)v).ToArray();
        }
        static int Rest(int v, int poly, int bits) { int top = 31; while ((poly >> top & 1) == 0) top--; int r = v << bits; for (int i = 31; i >= top; i--) if ((r >> i & 1) != 0) r ^= poly << (i - top); return v << bits | r; }
        public static int Format(int mask) { return Rest(0 << 3 | mask, 0x537, 10) ^ 0x5412; } public static int VersionBits(int v) { return Rest(v, 0x1F25, 12); }
        /// True = dark. Null when the text is too long.
        public static bool[,] Make(string text)
        {
            byte[] t = Encoding.UTF8.GetBytes(text); int v = 0, room = 0; for (int i = 1; i <= plan.Length; i++) { int[] q = plan[i - 1]; room = q[1] * q[2] + q[3] * q[4]; if (4 + (i < 10 ? 8 : 16) + t.Length * 8 <= room * 8) { v = i; break; } } if (v == 0) return null;
            List<bool> bits = new List<bool>(); Action<int, int> put = (x, n) => { for (int i = n - 1; i >= 0; i--) bits.Add((x >> i & 1) != 0); }; put(4, 4); put(t.Length, v < 10 ? 8 : 16); foreach (byte b in t) put(b, 8); put(0, Math.Min(4, room * 8 - bits.Count)); while (bits.Count % 8 != 0) bits.Add(false); for (int i = 0; bits.Count < room * 8; i++) put(i % 2 == 0 ? 0xEC : 0x11, 8);
            byte[] all = new byte[room]; for (int i = 0; i < bits.Count; i++) if (bits[i]) all[i / 8] |= (byte)(128 >> i % 8); int[] p = plan[v - 1]; List<byte[]> data = new List<byte[]>(); int at = 0; for (int k = 0; k < p[1] + p[3]; k++) { int n = k < p[1] ? p[2] : p[4]; data.Add(all.Skip(at).Take(n).ToArray()); at += n; } List<byte[]> fix = data.Select(d => Correct(d, p[0])).ToList();
            List<byte> words = new List<byte>(); for (int i = 0; i < data.Max(d => d.Length); i++) foreach (byte[] d in data) if (i < d.Length) words.Add(d[i]); for (int i = 0; i < p[0]; i++) foreach (byte[] d in fix) words.Add(d[i]);
            int size = 17 + v * 4; bool[,] m = new bool[size, size], own = new bool[size, size]; Action<int, int, bool> set = (y, x, on) => { if (y < 0 || x < 0 || y >= size || x >= size) return; m[y, x] = on; own[y, x] = true; };
            foreach (int[] c in new[] { new[] { 3, 3 }, new[] { 3, size - 4 }, new[] { size - 4, 3 } }) for (int y = -4; y <= 4; y++) for (int x = -4; x <= 4; x++) { int far = Math.Max(Math.Abs(y), Math.Abs(x)); set(c[0] + y, c[1] + x, far != 2 && far != 4); }
            for (int i = 8; i < size - 8; i++) { set(6, i, i % 2 == 0); set(i, 6, i % 2 == 0); } int[] a = marks[v - 1]; foreach (int y in a) foreach (int x in a) if (!((y == 6 && x == 6) || (y == 6 && x == a.Last()) || (y == a.Last() && x == 6))) for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) set(y + dy, x + dx, Math.Max(Math.Abs(dy), Math.Abs(dx)) != 1);
            Action<bool[,], int> info = (q, mask) => { int f = Format(mask); for (int i = 0; i < 15; i++) { bool on = (f >> i & 1) != 0; if (i < 6) q[i, 8] = on; else if (i < 8) q[i + 1, 8] = on; else if (i == 8) q[8, 7] = on; else q[8, 14 - i] = on; if (i < 8) q[8, size - 1 - i] = on; else q[size - 15 + i, 8] = on; } q[size - 8, 8] = true; };
            for (int i = 0; i < 9; i++) { own[8, i] = own[i, 8] = true; if (i < 8) own[8, size - 1 - i] = own[size - 1 - i, 8] = true; } if (v >= 7) { int f = VersionBits(v); for (int i = 0; i < 18; i++) { bool on = (f >> i & 1) != 0; set(i / 3, size - 11 + i % 3, on); set(size - 11 + i % 3, i / 3, on); } }
            int bit = 0; bool up = true; for (int right = size - 1; right > 0; right -= 2, up = !up) { if (right == 6) right--; for (int k = 0; k < size; k++) { int y = up ? size - 1 - k : k; for (int x = right; x > right - 2; x--) if (!own[y, x]) { m[y, x] = bit < words.Count * 8 && (words[bit / 8] >> (7 - bit % 8) & 1) != 0; bit++; } } }
            bool[,] best = null; int low = int.MaxValue; for (int mask = 0; mask < 8; mask++) { bool[,] q = (bool[,])m.Clone(); for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) if (!own[y, x] && Flip(mask, y, x)) q[y, x] = !q[y, x]; info(q, mask); int s = Score(q, size); if (s < low) { low = s; best = q; } } return best;
        }
        static bool Flip(int mask, int y, int x) { switch (mask) { case 0: return (y + x) % 2 == 0; case 1: return y % 2 == 0; case 2: return x % 3 == 0; case 3: return (y + x) % 3 == 0; case 4: return (y / 2 + x / 3) % 2 == 0; case 5: return y * x % 2 + y * x % 3 == 0; case 6: return (y * x % 2 + y * x % 3) % 2 == 0; default: return ((y + x) % 2 + y * x % 3) % 2 == 0; } }
        /// How hard a pattern is to read; the lowest one is used.
        static int Score(bool[,] q, int n)
        {
            int s = 0, dark = 0; bool[] eye = { true, false, true, true, true, false, true }; for (int way = 0; way < 2; way++) for (int a = 0; a < n; a++)
                {
                    Func<int, bool> at = i => way == 0 ? q[a, i] : q[i, a]; int run = 1; for (int i = 1; i <= n; i++) { if (i < n && at(i) == at(i - 1)) run++; else { if (run >= 5) s += run - 2; run = 1; } }
                    for (int i = 0; i + 7 <= n; i++) { bool hit = true; for (int k = 0; k < 7 && hit; k++) hit = at(i + k) == eye[k]; if (hit && (Enumerable.Range(1, 4).All(k => i - k < 0 || !at(i - k)) || Enumerable.Range(7, 4).All(k => i + k >= n || !at(i + k)))) s += 40; }
                }
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { if (q[y, x]) dark++; if (y > 0 && x > 0 && q[y, x] == q[y - 1, x] && q[y, x] == q[y, x - 1] && q[y, x] == q[y - 1, x - 1]) s += 3; } return s + Math.Abs(dark * 20 - n * n * 10) / (n * n) * 10;
        }
    }

    /// Draws a code, always black on white with the quiet edge a camera needs.
    public class QrView : FrameworkElement
    {
        string text = ""; bool[,] code; public string Text { get { return text; } set { if (text == value) return; text = value; code = value == "" ? null : Qr.Make(value); InvalidateVisual(); } }
        public QrView() { Width = Height = 190; SnapsToDevicePixels = true; HorizontalAlignment = HorizontalAlignment.Left; }
        protected override void OnRender(DrawingContext d)
        {
            if (code == null) return; int n = code.GetLength(0); double cell = Math.Max(1, Math.Floor(ActualWidth / (n + 8))), edge = Math.Floor((ActualWidth - cell * n) / 2); d.DrawRoundedRectangle(Brushes.White, null, new Rect(0, 0, ActualWidth, ActualHeight), 6, 6);
            StreamGeometry g = new StreamGeometry { FillRule = FillRule.Nonzero }; using (StreamGeometryContext c = g.Open()) for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) if (code[y, x]) { double l = edge + x * cell, t = edge + y * cell; c.BeginFigure(new Point(l, t), true, true); c.LineTo(new Point(l + cell, t), false, false); c.LineTo(new Point(l + cell, t + cell), false, false); c.LineTo(new Point(l, t + cell), false, false); } g.Freeze(); d.DrawGeometry(Brushes.Black, null, g);
        }
    }
}
