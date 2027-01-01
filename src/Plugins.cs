using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace ApoStudio
{
    public class CatalogItem
    {
        public string Name, By, What, Page, Repo, Asset; public string[] Files;
        public bool OneClick { get { return Repo != null; } }
        public bool Installed { get { return Files.Any(f => File.Exists(Path.Combine(Env.PluginDir, f))); } }
        public CatalogItem(string name, string by, string what, string page, string repo, string asset, params string[] files)
        { Name = name; By = by; What = what; Page = page; Repo = repo; Asset = asset; Files = files; }
    }

    public static class Plugins
    {
        // One-click items come from the developer's own GitHub releases. The rest use installers or need the
        // developer's download page, so we open that page and import the file afterwards.
        public static readonly CatalogItem[] Catalog = {
            new CatalogItem("RNNoise", "werman", "Removes background noise from your mic. Made for voice.", "https://github.com/werman/noise-suppression-for-voice", "werman/noise-suppression-for-voice", "win-rnnoise.zip", "rnnoise_stereo.dll", "rnnoise_mono.dll"),
            new CatalogItem("Dragonfly Reverb", "Michael Willis", "Hall, room, plate and early-reflection reverbs.", "https://github.com/michaelwillis/dragonfly-reverb", "michaelwillis/dragonfly-reverb", "win64.zip", "DragonflyHallReverb-vst.dll", "DragonflyRoomReverb-vst.dll", "DragonflyHallReverb.dll"),
            new CatalogItem("Wolf Shaper", "Wolf Plugins", "Draw-your-own distortion and waveshaping.", "https://github.com/wolf-plugins/wolf-shaper", "wolf-plugins/wolf-shaper", "windows-x64.zip", "wolf-shaper-vst.dll", "wolf-shaper.dll"),
            new CatalogItem("DPF Plugins", "DISTRHO", "Bundle: 3-band EQ, ping-pong pan, MVerb and more (75 MB).", "https://github.com/DISTRHO/DPF-Plugins", "DISTRHO/DPF-Plugins", "win64.zip", "3BandEQ-vst.dll", "MVerb-vst.dll", "3BandEQ.dll"),
            new CatalogItem("ReaPlugs", "Cockos", "ReaEQ, ReaComp, ReaGate, ReaFIR: light and reliable.", "https://www.reaper.fm/reaplugs/", null, null, "reaeq-standalone.dll", "reacomp-standalone.dll"),
            new CatalogItem("LoudMax", "Thomas Mundt", "Transparent limiter that stops clipping.", "https://loudmax.blogspot.com/", null, null, "LoudMax64.dll", "LoudMax.dll"),
            new CatalogItem("TDR Nova", "Tokyo Dawn", "Dynamic EQ, great for harsh voices and sibilance.", "https://www.tokyodawn.net/tdr-nova/", null, null, "TDR_Nova.dll", "TDR Nova.dll"),
            new CatalogItem("TDR Kotelnikov", "Tokyo Dawn", "Clean mastering compressor.", "https://www.tokyodawn.net/tdr-kotelnikov/", null, null, "TDR_Kotelnikov.dll", "TDR Kotelnikov.dll"),
            new CatalogItem("SPAN", "Voxengo", "Real-time spectrum analyser.", "https://www.voxengo.com/product/span/", null, null, "SPAN.dll"),
            new CatalogItem("TAL-Reverb-4", "TAL Software", "Lush vintage-style plate reverb.", "https://tal-software.com/products/tal-reverb-4", null, null, "TAL-Reverb-4-64.dll", "TAL-Reverb-4.dll"),
            new CatalogItem("Graillon", "Auburn Sounds", "Pitch shifting and correction for voice.", "https://www.auburnsounds.com/products/Graillon.html", null, null, "Auburn Sounds Graillon 2-64.dll", "Auburn_Sounds_Graillon_2-64.dll"),
            new CatalogItem("basiQ", "Kuassa", "Simple three-band tone EQ.", "https://www.kuassa.com/products/basiq/", null, null, "basiQ.dll"),
            new CatalogItem("GVST bundle", "GVST", "Tiny gain, gate, limiter, pitch and chorus tools.", "https://gvst.uk/", null, null, "GGain.dll", "GGate.dll", "GSnap.dll"),
            new CatalogItem("MFreeFXBundle", "MeldaProduction", "Dozens of effects in one installer.", "https://www.meldaproduction.com/MFreeFXBundle", null, null, "MEqualizer.dll", "MCompressor.dll")
        };

        /// True only for 64-bit DLLs that export a VST2 entry point.
        public static bool IsVst2x64(string file)
        {
            try
            {
                using (BinaryReader r = new BinaryReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
                {
                    if (r.BaseStream.Length < 512 || r.ReadUInt16() != 0x5A4D) return false;
                    r.BaseStream.Position = 0x3C; uint pe = r.ReadUInt32(); r.BaseStream.Position = pe;
                    if (r.ReadUInt32() != 0x4550 || r.ReadUInt16() != 0x8664) return false;
                    int secs = r.ReadUInt16(); r.BaseStream.Position = pe + 20; int opt = r.ReadUInt16();
                    r.BaseStream.Position = pe + 24; if (r.ReadUInt16() != 0x20B) return false;
                    r.BaseStream.Position = pe + 24 + 112; uint exp = r.ReadUInt32(); if (exp == 0) return false;
                    long secAt = pe + 24 + opt;
                    Func<uint, long> map = rva =>
                    {
                        for (int i = 0; i < secs; i++)
                        {
                            r.BaseStream.Position = secAt + i * 40 + 8; uint vs = r.ReadUInt32(), va = r.ReadUInt32(), rs = r.ReadUInt32(), raw = r.ReadUInt32();
                            if (rva >= va && rva < va + Math.Max(vs, rs)) return raw + (rva - va);
                        }
                        return -1;
                    };
                    long ed = map(exp); if (ed < 0) return false;
                    r.BaseStream.Position = ed + 24; uint names = r.ReadUInt32(); r.ReadUInt32(); uint nr = r.ReadUInt32();
                    long nt = map(nr); if (nt < 0) return false;
                    for (int i = 0; i < names && i < 5000; i++)
                    {
                        r.BaseStream.Position = nt + i * 4; long at = map(r.ReadUInt32()); if (at < 0) continue;
                        r.BaseStream.Position = at; StringBuilder sb = new StringBuilder(); byte c; while (sb.Length < 20 && (c = r.ReadByte()) != 0) sb.Append((char)c);
                        string s = sb.ToString(); if (s == "VSTPluginMain" || s == "main") return true;
                    }
                    return false;
                }
            }
            catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; }
        }

        public static string NewStaging() { string d = Path.Combine(Path.GetTempPath(), "apostudio-plugins-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d); return d; }

        public static void Discard(string dir) { try { foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

        /// Collects usable plugin DLLs from a dll, zip or folder. Returns how many were found.
        public static int Collect(string source, string staging)
        {
            if (Directory.Exists(source))
            {
                int n = 0; foreach (string f in SafeFiles(source)) n += Take(f, staging); return n;
            }
            if (!source.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return Take(source, staging);
            int c = 0; string tmp = NewStaging();
            try
            {
                using (ZipArchive z = ZipFile.OpenRead(source))
                {
                    int i = 0;
                    foreach (ZipArchiveEntry e in z.Entries)
                    {
                        if (!e.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || e.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
                        string d = Path.Combine(tmp, (i++).ToString()); Directory.CreateDirectory(d); string f = Path.Combine(d, e.Name); // name only: no path from the zip is used
                        e.ExtractToFile(f); c += Take(f, staging);
                    }
                }
            }
            finally { Discard(tmp); }
            return c;
        }
        static IEnumerable<string> SafeFiles(string dir)
        {
            string[] f = new string[0], d = f;
            try { f = Directory.GetFiles(dir, "*.dll"); d = Directory.GetDirectories(dir); } catch (UnauthorizedAccessException) { } catch (IOException) { }
            return f.Concat(d.SelectMany(SafeFiles));
        }
        static int Take(string f, string staging)
        {
            if (!f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || !IsVst2x64(f)) return 0;
            File.Copy(f, Path.Combine(staging, Path.GetFileName(f)), true); return 1;
        }

        static WebClient Web() { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; WebClient w = new WebClient(); w.Headers["User-Agent"] = "APO-Studio"; return w; }

        public static async Task<int> Download(CatalogItem it, string staging, Action<string> progress)
        {
            progress("Finding the latest version…"); string json;
            using (WebClient w = Web()) json = await w.DownloadStringTaskAsync("https://api.github.com/repos/" + it.Repo + "/releases/latest");
            Dictionary<string, object> rel = (Dictionary<string, object>)new JavaScriptSerializer { MaxJsonLength = 20000000 }.DeserializeObject(json);
            Dictionary<string, object> a = ((object[])rel["assets"]).Cast<Dictionary<string, object>>().FirstOrDefault(x => ((string)x["name"]).EndsWith(it.Asset, StringComparison.OrdinalIgnoreCase));
            if (a == null) throw new Exception("The latest release has no Windows download. Use its website instead.");
            string url = (string)a["browser_download_url"]; if (!url.StartsWith("https://github.com/" + it.Repo + "/", StringComparison.OrdinalIgnoreCase)) throw new Exception("Unexpected download address.");
            string zip = Path.Combine(Path.GetTempPath(), "apostudio-" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                using (WebClient w = Web()) { w.DownloadProgressChanged += (s, e) => progress("Downloading… " + e.ProgressPercentage + "%"); await w.DownloadFileTaskAsync(url, zip); }
                object dg; string want = a.TryGetValue("digest", out dg) ? dg as string : null;
                if (want != null && want.StartsWith("sha256:"))
                    if (await Task.Run(() => { using (SHA256 h = SHA256.Create()) using (FileStream fs = File.OpenRead(zip)) return BitConverter.ToString(h.ComputeHash(fs)).Replace("-", "").ToLowerInvariant(); }) != want.Substring(7)) throw new Exception("The download was damaged. Try again.");
                progress("Unpacking…"); return await Task.Run(() => Collect(zip, staging));
            }
            finally { if (File.Exists(zip)) File.Delete(zip); }
        }

        /// Copies staged DLLs into APO's plugin folder. Asks Windows for admin rights only if the folder needs them.
        public static string Install(string staging)
        {
            string[] files = Directory.GetFiles(staging, "*.dll"); int have = files.Count(f => File.Exists(Path.Combine(Env.PluginDir, Path.GetFileName(f))));
            if (files.Length == 0) return "No 64-bit VST2 plugins found in there.";
            if (have == files.Length) return "Already installed.";
            if (!TryCopy(staging))
            {
                ProcessStartInfo si = new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--install \"" + staging + "\""); si.UseShellExecute = true; si.Verb = "runas";
                try { using (Process p = Process.Start(si)) { p.WaitForExit(); if (p.ExitCode != 0) return "Copying into the plugin folder failed."; } }
                catch (Win32Exception) { return "Cancelled. Windows needs your permission to add plugins."; }
            }
            int now = files.Count(f => File.Exists(Path.Combine(Env.PluginDir, Path.GetFileName(f)))); int added = now - have;
            return added + (added == 1 ? " plugin added." : " plugins added.") + (have > 0 ? " " + have + " already there, left alone." : "");
        }
        static bool TryCopy(string staging)
        {
            try { CopyAll(staging); return true; } catch (UnauthorizedAccessException) { return false; }
        }
        /// Never overwrites: an existing plugin may be in use by your configs.
        public static void CopyAll(string staging)
        {
            Directory.CreateDirectory(Env.PluginDir);
            foreach (string f in Directory.GetFiles(staging, "*.dll"))
            {
                string to = Path.Combine(Env.PluginDir, Path.GetFileName(f));
                if (!File.Exists(to) && IsVst2x64(f)) File.WriteAllBytes(to, File.ReadAllBytes(f)); // new file: inherits folder permissions
            }
        }
    }
}
