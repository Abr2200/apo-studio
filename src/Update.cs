using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace ApoStudio
{
    /// The donation page behind the small heart in the top bar. Without an https address the button is not shown.
    public static class Support { public static string Url = ""; public static bool Ready { get { Uri u; return Uri.TryCreate(Url, UriKind.Absolute, out u) && u.Scheme == "https"; } } }

    /// Fetches new versions from GitHub. A new version is downloaded and checked while the app runs, and swapped in the next time it starts.
    public static class Update
    {
        public const string Repo = "Abr2200/apo-studio", Asset = "APO-Studio.exe"; public static bool Ready { get { return !Repo.StartsWith("OWNER/"); } }
        // Only the tests change these two.
        internal static string Api = "https://api.github.com/repos/" + Repo + "/releases/latest", Files = "https://github.com/" + Repo + "/releases/download/";
        public static Version Mine { get { return Assembly.GetExecutingAssembly().GetName().Version; } }
        static string Dir { get { return Path.Combine(Env.DataDir, "update"); } } static string New { get { return Path.Combine(Dir, "new.exe"); } } static string Sum { get { return Path.Combine(Dir, "new.sha256"); } }
        public static string Show(Version v) { return v.Major + "." + v.Minor + "." + Math.Max(0, v.Build); }
        static Version Norm(Version v) { return new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision)); }
        internal static Version Parse(string tag) { Version v; return Version.TryParse((tag ?? "").TrimStart('v', 'V'), out v) ? Norm(v) : null; }
        static string Hash(string f) { using (SHA256 h = SHA256.Create()) using (FileStream s = File.OpenRead(f)) return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant(); }
        static Version Of(string f) { FileVersionInfo i = FileVersionInfo.GetVersionInfo(f); return i.ProductName == "APO Studio" ? Parse(i.FileVersion) : null; }
        static WebClient Web() { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; WebClient w = new WebClient(); w.Headers["User-Agent"] = "APO-Studio"; return w; }

        /// The newer version that is downloaded and undamaged, or null.
        public static Version Waiting()
        {
            try { if (!File.Exists(New) || !File.Exists(Sum) || Hash(New) != File.ReadAllText(Sum).Trim()) return null; Version v = Of(New); return v != null && v > Norm(Mine) ? v : null; }
            catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
        }
        /// Looks for a newer version and downloads it. Null means this one is the newest. Call off the UI thread.
        public static Version Fetch()
        {
            string json; using (WebClient w = Web()) json = w.DownloadString(Api); Dictionary<string, object> rel = (Dictionary<string, object>)new JavaScriptSerializer { MaxJsonLength = 20000000 }.DeserializeObject(json);
            Version v = Parse(rel["tag_name"] as string); if (v == null || v <= Norm(Mine)) return null; Version have = Waiting(); if (have != null && have >= v) return have;
            Dictionary<string, object> a = ((object[])rel["assets"]).Cast<Dictionary<string, object>>().FirstOrDefault(x => (string)x["name"] == Asset); if (a == null) return null; // the release is still being uploaded
            string url = (string)a["browser_download_url"]; if (!url.StartsWith(Files, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Unexpected download address.");
            object dg; string want = a.TryGetValue("digest", out dg) ? dg as string : null; if (want == null || !want.StartsWith("sha256:")) throw new InvalidDataException("GitHub gave no checksum for the new version.");
            Directory.CreateDirectory(Dir); string part = Path.Combine(Dir, "part.exe"); try
            {
                using (WebClient w = Web()) w.DownloadFile(url, part); string got = Hash(part); if (got != want.Substring(7).ToLowerInvariant()) throw new InvalidDataException("The download was damaged. Try again."); if (Of(part) != v) throw new InvalidDataException("The download is not the version it claims to be.");
                File.Delete(Sum); File.Delete(New); File.Move(part, New); File.WriteAllText(Sum, got); return v;
            }
            finally { File.Delete(part); }
        }
        public static void Forget() { try { File.Delete(Sum); File.Delete(New); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        /// Puts a waiting version in place of this program. True when the new one should be started instead.
        /// Any failure leaves the current version where it was.
        public static bool Apply()
        {
            string me = Assembly.GetExecutingAssembly().Location, old = me + ".old", next = me + ".new"; try { File.Delete(old); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            if (Waiting() == null) { try { if (File.Exists(New)) { File.Delete(New); File.Delete(Sum); } } catch (IOException) { } catch (UnauthorizedAccessException) { } return false; }
            try
            {
                File.Copy(New, next, true); if (File.Exists(old)) File.Delete(old); File.Move(me, old); // Windows allows renaming a running program
                try { File.Move(next, me); } catch (Exception) { File.Move(old, me); throw; }
                return true;
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { } try { File.Delete(next); } catch (IOException) { } catch (UnauthorizedAccessException) { } return false;
        }
        /// False when Windows does not let this program replace itself where it is.
        public static bool CanWrite() { try { using (File.Create(Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), ".apostudio-" + Guid.NewGuid().ToString("N") + ".tmp"), 1, FileOptions.DeleteOnClose)) { } return true; } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; } }
        public static string Quote(IEnumerable<string> a) { return string.Join(" ", a.Select(x => "\"" + x.TrimEnd('\\') + "\"")); }
    }

    /// Checks shortly after start and every six hours, and keeps the button in the window up to date.
    public class Updater
    {
        readonly MainWindow w; readonly System.Windows.Threading.DispatcherTimer t = new System.Windows.Threading.DispatcherTimer(); bool busy; public Version Found; public string Status = ""; public event Action Changed;
        public Updater(MainWindow w) { this.w = w; Found = null; t.Interval = TimeSpan.FromSeconds(8); t.Tick += delegate { t.Interval = TimeSpan.FromHours(6); if (w.S.AutoUpdate) Check(false); }; if (Update.Ready && !Env.TestConfig) t.Start(); }
        public async void Check(bool asked)
        {
            if (busy || !Update.Ready || Env.TestConfig) return; busy = true; Set("Checking…"); string bad = null; Version v = null; try { v = await Task.Run(() => Update.Fetch()); } catch (Exception ex) { bad = ex is WebException ? "Could not reach GitHub. It tries again later." : ex.Message; }
            busy = false; if (v != null) { Found = v; if (Update.CanWrite()) { Set("Version " + Update.Show(v) + " is ready. It starts the next time you open APO Studio."); w.Say("Version " + Update.Show(v) + " is ready."); } else Set("Version " + Update.Show(v) + " is ready, but Windows blocks changes in this folder. Move APO Studio.exe to a folder of yours, such as Documents."); } else Set(bad ?? "You have the newest version."); if (asked && bad != null) w.Say(bad, true);
        }
        void Set(string s) { Status = s; if (Changed != null) Changed(); }
        /// Updates were turned off: a version that is already waiting must not start next time either.
        public void Forget() { Update.Forget(); if (Found == null) return; Found = null; Set(""); }
        /// Closes the app the normal way, asking about unsaved files, then opens it again.
        public void Restart() { w.Again = true; w.Exit(); if (!w.Leaving) w.Again = false; }
    }
}
