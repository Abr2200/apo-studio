using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ApoStudio
{
    public enum Kind { Text, Preamp, Filter, GraphicEQ, Delay, Copy, Channel, Device, Stage, Include, Convolution, Vst, Loudness, Expression }

    /// One line of a config file. Raw is always the exact text; edits replace it.
    public class ConfigLine
    {
        static readonly Regex Rx = new Regex(@"^(\s*)(#\s*)?([A-Za-z]+)(\s*\d*\s*):(.*)$", RegexOptions.Compiled | RegexOptions.Singleline);
        string raw;
        public event Action<object> Changed;
        public Kind Kind { get; private set; }
        public bool Enabled { get; private set; }
        public string Key { get; private set; }     // e.g. "Filter 1"
        public string Args { get; private set; }
        public string Indent { get; private set; }

        public ConfigLine(string s) { raw = s; Parse(); }
        public string Raw { get { return raw; } }

        public void Set(string s, object source)
        {
            raw = s; Parse();
            if (Changed != null) Changed(source);
        }

        void Parse()
        {
            Kind = Kind.Text; Enabled = !raw.TrimStart().StartsWith("#"); Key = ""; Args = raw; Indent = "";
            Match m = Rx.Match(raw);
            if (!m.Success) return;
            Kind k = KindOf(m.Groups[3].Value);
            if (k == Kind.Text) return;
            Kind = k; Indent = m.Groups[1].Value; Enabled = !m.Groups[2].Success;
            Key = (m.Groups[3].Value + m.Groups[4].Value).TrimEnd(); Args = m.Groups[5].Value.Trim();
        }

        static Kind KindOf(string c)
        {
            switch (c.ToLowerInvariant())
            {
                case "preamp": return Kind.Preamp;
                case "filter": return Kind.Filter;
                case "graphiceq": return Kind.GraphicEQ;
                case "delay": return Kind.Delay;
                case "copy": return Kind.Copy;
                case "channel": return Kind.Channel;
                case "device": return Kind.Device;
                case "stage": return Kind.Stage;
                case "include": return Kind.Include;
                case "convolution": return Kind.Convolution;
                case "vstplugin": return Kind.Vst;
                case "loudnesscorrection": return Kind.Loudness;
                case "if": case "elseif": case "else": case "endif": case "eval": return Kind.Expression;
                default: return Kind.Text;
            }
        }

        public string Compose(bool enabled, string args)
        {
            return Indent + (enabled ? "" : "# ") + Key + ":" + (args.Length > 0 ? " " + args : "");
        }
    }

    public class ConfigDoc
    {
        public string Path;
        public Encoding Enc = new UTF8Encoding(false);
        public string NewLine = "\r\n";
        public bool FinalNewLine;
        public ObservableCollection<ConfigLine> Lines = new ObservableCollection<ConfigLine>();
        public bool Dirty { get; private set; }
        public DateTime DiskTime;
        public event Action Edited;         // any content change
        public event Action StateChanged;   // dirty flag, path

        readonly List<string[]> undo = new List<string[]>(), redo = new List<string[]>();
        string lastEditKey; DateTime lastEditAt;

        public string Name { get { return Path == null ? "untitled.txt" : System.IO.Path.GetFileName(Path); } }

        public static string ReadText(string path, out Encoding enc)
        {
            byte[] b;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            { MemoryStream ms = new MemoryStream(); fs.CopyTo(ms); b = ms.ToArray(); }
            if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF)
            { enc = new UTF8Encoding(true); return Encoding.UTF8.GetString(b, 3, b.Length - 3); }
            try { string s = new UTF8Encoding(false, true).GetString(b); enc = new UTF8Encoding(false); return s; }
            catch (DecoderFallbackException) { enc = Encoding.Default; return enc.GetString(b); }
        }

        public static ConfigDoc Load(string path)
        {
            ConfigDoc d = new ConfigDoc(); d.Path = path; d.ReadFrom(path); return d;
        }

        /// Rows whose text is unchanged keep their object, so an open plugin window stays connected to its row.
        static ConfigLine Reuse(List<ConfigLine> old, string raw)
        {
            int i = old == null ? -1 : old.FindIndex(l => l.Raw == raw); if (i < 0) return new ConfigLine(raw);
            ConfigLine x = old[i]; old.RemoveAt(i); return x;
        }
        /// Same content, ignoring how lines end.
        public bool SameAs(string text) { return text.Replace("\r\n", "\n") == Text().Replace("\r\n", "\n"); }

        void ReadFrom(string path, List<ConfigLine> old = null)
        {
            string t = ReadText(path, out Enc);
            DiskTime = File.GetLastWriteTimeUtc(path);
            NewLine = t.Contains("\r\n") || !t.Contains("\n") ? "\r\n" : "\n";
            // Equalizer APO ends a line at every \n, so a file with mixed line endings must be split the same way.
            string[] parts = t.Split('\n'); if (NewLine == "\r\n") for (int i = 0; i < parts.Length; i++) if (parts[i].EndsWith("\r")) parts[i] = parts[i].Substring(0, parts[i].Length - 1);
            int n = parts.Length;
            FinalNewLine = n > 1 && parts[n - 1].Length == 0;
            if (FinalNewLine || (n == 1 && parts[0].Length == 0)) n--;
            Lines.Clear();
            for (int i = 0; i < n; i++) Lines.Add(Reuse(old, parts[i]));
        }

        public void Reload()
        {
            string[] was = Lines.Select(l => l.Raw).ToArray(); List<ConfigLine> old = Lines.ToList();
            ReadFrom(Path, old); undo.Add(was); if (undo.Count > 200) undo.RemoveAt(0); redo.Clear(); lastEditKey = null; Dirty = false; Fire(); FireState();
        }

        public string Text()
        {
            string t = string.Join(NewLine, Lines.Select(l => l.Raw));
            return FinalNewLine && Lines.Count > 0 ? t + NewLine : t;
        }

        /// Half of an emoji cannot be stored in any file. It becomes the usual "unknown" sign, here and in the file, so both stay the same.
        static string Whole(string s)
        {
            StringBuilder b = null; for (int i = 0; i < s.Length; i++) { if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { i++; continue; } if (!char.IsSurrogate(s[i])) continue; if (b == null) b = new StringBuilder(s); b[i] = '\uFFFD'; } return b == null ? s : b.ToString();
        }
        public void Save(string path)
        {
            foreach (ConfigLine l in Lines.ToList()) { string whole = Whole(l.Raw); if (whole != l.Raw) l.Set(whole, this); } string t = Text();
            if (!(Enc is UTF8Encoding) && Enc.GetString(Enc.GetBytes(t)) != t) Enc = new UTF8Encoding(false);
            if (File.Exists(path)) Backup.Keep(path);
            byte[] body = Enc.GetPreamble().Concat(Enc.GetBytes(t)).ToArray();
            // One write call, retried briefly: the APO service may be reading the file.
            for (int tryNo = 0; ; tryNo++)
            {
                try
                {
                    // Room is made first, so a full disk fails here and never leaves an emptied config behind.
                    using (FileStream fs = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read)) { if (body.Length > fs.Length) fs.SetLength(body.Length); fs.Write(body, 0, body.Length); fs.Flush(); fs.SetLength(body.Length); }
                    break;
                }
                catch (IOException) { if (tryNo >= 5) throw; System.Threading.Thread.Sleep(30); }
            }
            Path = path; DiskTime = File.GetLastWriteTimeUtc(path); Dirty = false; FireState();
        }

        // --- edits, all undoable ---
        void Snapshot(string key)
        {
            if (key != null && key == lastEditKey && (DateTime.UtcNow - lastEditAt).TotalMilliseconds < 800)
            { lastEditAt = DateTime.UtcNow; return; }
            lastEditKey = key; lastEditAt = DateTime.UtcNow;
            undo.Add(Lines.Select(l => l.Raw).ToArray());
            if (undo.Count > 200) undo.RemoveAt(0);
            redo.Clear();
        }
        void Fire() { if (Edited != null) Edited(); }
        void FireState() { if (StateChanged != null) StateChanged(); }
        void Touch() { bool was = Dirty; Dirty = true; if (!was) FireState(); Fire(); }

        public void Edit(ConfigLine l, string text, object source)
        {
            text = text.Replace("\r", "").Replace("\n", " ");
            if (text == l.Raw || !Lines.Contains(l)) return; // a row that was deleted meanwhile has nothing to change
            Snapshot("line" + l.GetHashCode()); l.Set(text, source); Touch();
        }
        public void Insert(int at, IEnumerable<string> raws)
        {
            Snapshot(null);
            at = Math.Max(0, Math.Min(at, Lines.Count));
            foreach (string r in raws) Lines.Insert(at++, new ConfigLine(r));
            Touch();
        }
        public void Remove(IList<ConfigLine> ls)
        {
            if (ls.Count == 0) return;
            Snapshot(null); foreach (ConfigLine l in ls) Lines.Remove(l); Touch();
        }
        public void Move(IList<ConfigLine> ls, int to)
        {
            List<ConfigLine> order = Lines.Where(ls.Contains).ToList();
            if (order.Count == 0) return;
            int before = Lines.Take(to).Count(order.Contains);
            Snapshot(null);
            foreach (ConfigLine l in order) Lines.Remove(l);
            int at = to - before;
            foreach (ConfigLine l in order) Lines.Insert(at++, l);
            Touch();
        }
        public bool CanUndo { get { return undo.Count > 0; } }
        public bool CanRedo { get { return redo.Count > 0; } }
        public void Undo() { Swap(undo, redo); }
        public void Redo() { Swap(redo, undo); }
        void Swap(List<string[]> from, List<string[]> to)
        {
            if (from.Count == 0) return;
            to.Add(Lines.Select(l => l.Raw).ToArray());
            string[] s = from[from.Count - 1]; from.RemoveAt(from.Count - 1);
            // Reuse equal rows at both ends so the list does not rebuild everything.
            int a = 0; while (a < s.Length && a < Lines.Count && Lines[a].Raw == s[a]) a++;
            int e = 0; while (e < s.Length - a && e < Lines.Count - a && Lines[Lines.Count - 1 - e].Raw == s[s.Length - 1 - e]) e++;
            int oldMid = Lines.Count - a - e, newMid = s.Length - a - e;
            if (oldMid == newMid) for (int i = a; i < a + newMid; i++) { if (Lines[i].Raw != s[i]) Lines[i].Set(s[i], null); }
            else
            {
                List<ConfigLine> old = Lines.Skip(a).Take(oldMid).ToList();
                for (int i = 0; i < oldMid; i++) Lines.RemoveAt(a);
                for (int i = 0; i < newMid; i++) Lines.Insert(a + i, Reuse(old, s[a + i]));
            }
            lastEditKey = null; Touch();
        }
    }

    /// Copies a config aside before this app first overwrites it in a session.
    public static class Backup
    {
        static readonly HashSet<string> done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static string Dir { get { return System.IO.Path.Combine(Env.DataDir, "backups"); } }
        /// Marks copies of files from other folders. Restore only knows the config folder, so those are kept but not offered.
        const string Else = " (other folder)";
        /// Newest first: backup file, config name, time.
        public static List<Tuple<string, string, DateTime>> List()
        {
            List<Tuple<string, string, DateTime>> r = new List<Tuple<string, string, DateTime>>(); if (!Directory.Exists(Dir)) return r;
            foreach (string f in Directory.GetFiles(Dir, "*.txt")) { Match m = Regex.Match(System.IO.Path.GetFileNameWithoutExtension(f), @"^(.+) (\d{4}-\d\d-\d\d \d\d\.\d\d\.\d\d)$"); DateTime t; if (m.Success && !m.Groups[1].Value.EndsWith(Else) && DateTime.TryParseExact(m.Groups[2].Value, "yyyy-MM-dd HH.mm.ss", Num.C, DateTimeStyles.None, out t)) r.Add(Tuple.Create(f, m.Groups[1].Value + ".txt", t)); }
            return r.OrderByDescending(x => x.Item3).ToList();
        }
        /// Puts a backup in place. The version it replaces is backed up first, so this can be reversed.
        public static string Restore(string file, string name)
        {
            byte[] b = File.ReadAllBytes(file); string to = System.IO.Path.Combine(Env.ConfigDir, name); if (File.Exists(to)) { done.Remove(to); Keep(to); } File.WriteAllBytes(to, b); return to;
        }
        public static void Keep(string path)
        {
            if (done.Contains(path)) return; // only marked once the copy exists, so a failed backup is tried again
            Directory.CreateDirectory(Dir);
            string n = System.IO.Path.GetFileNameWithoutExtension(path); if (!string.Equals(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)), System.IO.Path.GetFullPath(Env.ConfigDir).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) n += Else; DateTime at = DateTime.Now; string to;
            while (File.Exists(to = System.IO.Path.Combine(Dir, n + " " + at.ToString("yyyy-MM-dd HH.mm.ss") + ".txt"))) at = at.AddSeconds(1); File.Copy(path, to); done.Add(path);
            foreach (string old in Directory.GetFiles(Dir, "*.txt")
                .Where(f => Regex.IsMatch(System.IO.Path.GetFileName(f), "^" + Regex.Escape(n) + @" \d{4}-\d\d-\d\d \d\d\.\d\d\.\d\d\.txt$"))
                .OrderByDescending(f => f).Skip(20)) try { File.Delete(old); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    public static class Num
    {
        public static readonly CultureInfo C = CultureInfo.InvariantCulture;
        public static string F(double v, int digits = 2)
        {
            double r = Math.Round(v, digits); if (r == 0) r = 0;
            return r.ToString("0." + new string('#', digits), C);
        }
        public static bool Try(string s, out double v) { return double.TryParse((s ?? "").Trim().Replace(',', '.'), NumberStyles.Float, C, out v) && !double.IsNaN(v) && !double.IsInfinity(v); }
        /// File name of a path that may contain characters Windows does not allow.
        public static string FileName(string p) { return p.Substring(p.LastIndexOfAny(new[] { '\\', '/' }) + 1); }
        public static double Clamp(double v, double a, double b) { return v < a ? a : v > b ? b : v; }
    }

    /// Parametric filter arguments. TryParse fails on anything it could not write back faithfully.
    public class FilterSpec
    {
        public string Type = "PK"; public string Slope = "";   // "6dB", "12dB" (LS/HS) or "10.8 dB" (LSC/HSC)
        public double Freq = 1000; public double? Gain; public double? Q; public bool Bw;
        const string N = @"([-+]?\d+(?:\.\d+)?)";
        static readonly Regex Rx = new Regex(@"^ON\s+(PK|PEQ|Modal|LPQ|LP|HPQ|HP|BP|NO|AP|LSC|HSC|LS|HS)(?:\s+(\d+(?:\.\d+)?)\s*dB)?\s+Fc\s+" + N +
            @"\s*Hz(?:\s+Gain\s+" + N + @"\s*dB)?(?:\s+(Q|BW\s+Oct)\s+" + N + @")?\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static readonly string[][] Types = {
            new[]{"PK","Peaking"}, new[]{"LSC","Low shelf"}, new[]{"HSC","High shelf"}, new[]{"LPQ","Low-pass"}, new[]{"HPQ","High-pass"},
            new[]{"BP","Band-pass"}, new[]{"NO","Notch"}, new[]{"AP","All-pass"}, new[]{"LS","Low shelf (corner)"}, new[]{"HS","High shelf (corner)"} };

        public string Base { get { string t = Type.ToUpperInvariant(); return t == "PEQ" || t == "MODAL" ? "PK" : t == "LP" ? "LPQ" : t == "HP" ? "HPQ" : t; } }
        public bool HasGain { get { return Base == "PK" || IsShelf; } }
        public bool IsShelf { get { return Base.StartsWith("LS") || Base.StartsWith("HS"); } }
        public double DefaultQ { get { return Base == "NO" ? 30 : 0.7071; } }

        public static FilterSpec TryParse(string args)
        {
            Match m = Rx.Match(args.Trim());
            if (!m.Success) return null;
            FilterSpec f = new FilterSpec(); f.Type = m.Groups[1].Value;
            if (m.Groups[2].Success) { f.Slope = m.Groups[2].Value; if (double.Parse(f.Slope, Num.C) <= 0) return null; }
            f.Freq = double.Parse(m.Groups[3].Value, Num.C);
            if (m.Groups[4].Success) f.Gain = double.Parse(m.Groups[4].Value, Num.C);
            if (m.Groups[6].Success) { f.Q = double.Parse(m.Groups[6].Value, Num.C); f.Bw = m.Groups[5].Value[0] != 'Q' && m.Groups[5].Value[0] != 'q'; }
            if (f.Freq <= 0 || (f.Q.HasValue && f.Q <= 0)) return null;
            if (f.Slope != "" && !f.IsShelf) return null;
            if (f.HasGain && !f.Gain.HasValue) return null;
            return f;
        }

        public override string ToString()
        {
            string s = "ON " + Type;
            if (Slope != "") s += " " + Slope + (Base.EndsWith("C") ? " dB" : "dB");
            s += " Fc " + Num.F(Freq) + " Hz";
            if (HasGain) s += " Gain " + Num.F(Gain ?? 0) + " dB";
            if (Q.HasValue) s += (Bw ? " BW Oct " : " Q ") + Num.F(Q.Value, 4);
            return s;
        }

        public void ChangeType(string t)
        {
            Type = t; Slope = "";
            if (HasGain && !Gain.HasValue) Gain = 0;
            if (!HasGain) Gain = null;
            if (Bw || !Q.HasValue) { Bw = false; Q = Base == "PK" ? 1 : DefaultQ; }
        }
    }

    public static class Bands
    {
        public static readonly double[] B15 = { 25, 40, 63, 100, 160, 250, 400, 630, 1000, 1600, 2500, 4000, 6300, 10000, 16000 };
        public static readonly double[] B31 = { 20, 25, 31.5, 40, 50, 63, 80, 100, 125, 160, 200, 250, 315, 400, 500, 630, 800, 1000, 1250, 1600, 2000, 2500, 3150, 4000, 5000, 6300, 8000, 10000, 12500, 16000, 20000 };

        public static List<double[]> Parse(string args)
        {
            List<double[]> r = new List<double[]>();
            foreach (string part in args.Split(';'))
            {
                string p = part.Trim(); if (p == "") continue;
                string[] x = p.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                double f, g;
                if (x.Length != 2 || !double.TryParse(x[0], NumberStyles.Float, Num.C, out f) || !double.TryParse(x[1], NumberStyles.Float, Num.C, out g) || f <= 0) return null;
                r.Add(new[] { f, g });
            }
            r.Sort((a, b) => a[0].CompareTo(b[0]));
            return r;
        }
        public static string Format(IEnumerable<double[]> b) { return string.Join("; ", b.Select(x => Num.F(x[0]) + " " + Num.F(x[1]))); }
        public static double At(List<double[]> b, double f)
        {
            if (b.Count == 0) return 0;
            if (f <= b[0][0]) return b[0][1];
            for (int i = 1; i < b.Count; i++) if (f <= b[i][0])
                {
                    double w = Math.Log(b[i][0] / b[i - 1][0]);
                    double t = w <= 0 ? 1 : Math.Log(f / b[i - 1][0]) / w;
                    return b[i - 1][1] + t * (b[i][1] - b[i - 1][1]);
                }
            return b[b.Count - 1][1];
        }
        public static bool Same(List<double[]> b, double[] f)
        {
            if (b.Count != f.Length) return false;
            for (int i = 0; i < f.Length; i++) if (Math.Abs(b[i][0] - f[i]) > 0.01) return false;
            return true;
        }
    }

    /// VSTPlugin line: Library <file> then either ChunkData "..." or name/value pairs.
    public class VstSpec
    {
        public string Library = ""; public string Rest = "";
        public static VstSpec Parse(string args)
        {
            Match m = Regex.Match(args, "^Library\\s+(?:\"([^\"]*)\"|(\\S+))\\s*(.*)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (!m.Success) return null;
            VstSpec v = new VstSpec();
            v.Library = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value; v.Rest = m.Groups[3].Value;
            return v;
        }
        public override string ToString() { return "Library " + Quote(Library) + (Rest == "" ? "" : " " + Rest); }
        public static string Quote(string s) { return s.Length == 0 || s.IndexOf(' ') >= 0 ? "\"" + s + "\"" : s; }
        public string FullPath
        {
            get { try { return Path.IsPathRooted(Library) ? Library : Path.Combine(Env.PluginDir, Library); } catch (ArgumentException) { return Library; } }
        }
    }
}
