using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;

namespace ApoStudio
{
    /// Update checks against a pretend GitHub on this PC. Usage: updates.exe <newer exe> <empty folder> <config copy>
    static class UpdateTests
    {
        static int bad, good; static void Ok(bool b, string n) { if (b) good++; else bad++; Console.WriteLine((b ? "ok   " : "FAIL ") + n); }
        static string Try(Func<object> f) { try { return "" + f(); } catch (Exception e) { return e.GetType().Name + ": " + e.Message; } }
        [STAThread] static int Main(string[] a)
        {
            if (a[0] == "--config") { File.WriteAllText(Path.Combine(a[3], "again.txt"), string.Join("|", a)); return 0; } // started again by the app
            byte[] exe = File.ReadAllBytes(a[0]); string sum; using (SHA256 h = SHA256.Create()) sum = BitConverter.ToString(h.ComputeHash(exe)).Replace("-", "").ToLowerInvariant(); string tag = "v9.9.9", digest = "\"sha256:" + sum + "\"", asset = Update.Asset, host = "http://localhost:47811/"; byte[] body = exe; int downloads = 0;
            HttpListener l = new HttpListener(); l.Prefixes.Add(host); l.Start(); Thread t = new Thread(() => { try { while (true) { HttpListenerContext c = l.GetContext(); byte[] b; if (c.Request.Url.AbsolutePath == "/latest") b = System.Text.Encoding.UTF8.GetBytes("{\"tag_name\":\"" + tag + "\",\"assets\":[{\"name\":\"" + asset + "\",\"digest\":" + digest + ",\"browser_download_url\":\"" + host + "files/x.exe\"}]}"); else { downloads++; b = body; } c.Response.OutputStream.Write(b, 0, b.Length); c.Response.Close(); } } catch (HttpListenerException) { } }) { IsBackground = true }; t.Start();
            Env.DataDir = Path.Combine(a[1], "data"); Update.Api = host + "latest"; Update.Files = host + "files/"; string dir = Path.Combine(Env.DataDir, "update"), file = Path.Combine(dir, "new.exe");
            Ok(Update.Parse("v1.2") == new Version(1, 2, 0, 0) && Update.Parse("1.2.3") > Update.Parse("v1.2") && Update.Parse("v1.10.0") > Update.Parse("v1.9.9") && Update.Parse("beta") == null, "version numbers");
            tag = "v" + Update.Show(Update.Mine); Ok(Update.Fetch() == null && downloads == 0, "same version: nothing to do"); tag = "v0.9"; Ok(Update.Fetch() == null, "never goes back to an older version"); tag = "v9.9.9";
            asset = "other.zip"; Ok(Update.Fetch() == null, "release without the program is ignored"); asset = Update.Asset; digest = "null"; Ok(Try(() => Update.Fetch()).Contains("no checksum"), "no checksum: refused"); digest = "\"sha256:" + sum + "\"";
            body = (byte[])exe.Clone(); body[5000] ^= 1; Ok(Try(() => Update.Fetch()).Contains("damaged"), "one changed byte: refused"); body = exe; tag = "v9.9.10"; Ok(Try(() => Update.Fetch()).Contains("claims"), "wrong version inside: refused"); tag = "v9.9.9"; Update.Files = "https://github.com/x/"; Ok(Try(() => Update.Fetch()).Contains("address"), "other address: refused"); Update.Files = host + "files/"; Ok(!File.Exists(file) && !File.Exists(Path.Combine(dir, "part.exe")), "refused downloads leave nothing behind");
            downloads = 0; Ok(Update.Fetch() == new Version(9, 9, 9, 0) && File.Exists(file) && downloads == 1, "new version is downloaded"); Ok(Update.Fetch() != null && downloads == 1, "and not downloaded twice"); Ok(Update.Waiting() != null, "it is waiting for the next start"); byte[] cut = new byte[1000]; File.WriteAllBytes(file, cut); Ok(Update.Waiting() == null, "a file damaged later is not used"); Ok(Update.Fetch() != null && downloads == 2, "it is fetched again"); l.Close(); Ok(Try(() => Update.Fetch()).StartsWith("WebException"), "no internet: an error the app can show");
            // the button that restarts the app
            string d2 = Path.Combine(a[1], "data 2"); Directory.CreateDirectory(d2); new Thread(() => { while (MainWindow.I == null || !MainWindow.I.Ready) Thread.Sleep(50); MainWindow.I.Dispatcher.BeginInvoke((Action)(() => MainWindow.I.Up.Restart())); }) { IsBackground = true }.Start();
            Program.Main(new[] { "--config", a[2], "--data", d2, "--tray" }); string mark = Path.Combine(d2, "again.txt"); for (int i = 0; i < 50 && !File.Exists(mark); i++) Thread.Sleep(100); Ok(File.Exists(mark) && File.ReadAllText(mark) == "--config|" + a[2] + "|--data|" + d2, "Restart closes the app and opens it again");
            Console.WriteLine("updates: " + good + " passed, " + bad + " failed"); return bad;
        }
    }
}
