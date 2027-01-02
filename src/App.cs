using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Markup;

[assembly: AssemblyTitle("APO Studio")]
[assembly: AssemblyProduct("APO Studio")]
[assembly: AssemblyVersion("1.9.0.0")]

namespace ApoStudio
{
    public static class Program
    {
        [System.Runtime.InteropServices.DllImport("user32")] static extern bool AllowSetForegroundWindow(int pid);
        static string Arg(string[] a, string n) { int i = Array.IndexOf(a, n); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
        public static void Overrides(string[] a)
        {
            Env.Detect(); string v; if ((v = Arg(a, "--config")) != null) { Env.ConfigDir = Path.GetFullPath(v); Env.TestConfig = true; }
            if ((v = Arg(a, "--data")) != null) Env.DataDir = Path.GetFullPath(v); if ((v = Arg(a, "--plugins")) != null) Env.PluginDirOverride = Path.GetFullPath(v);
        }
        public static Application Boot()
        {
            Application app = new Application(); app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme.xaml")) app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(s));
            return app;
        }
        static int Open(System.Collections.Generic.IEnumerable<string> a, string exe = null) { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe ?? Assembly.GetExecutingAssembly().Location, Update.Quote(a)) { UseShellExecute = false }).Dispose(); return 0; } catch (System.ComponentModel.Win32Exception) { return 1; } }
        static void Log(object what) { try { Directory.CreateDirectory(Env.DataDir); string log = Path.Combine(Env.DataDir, "errors.log"); if (File.Exists(log) && new FileInfo(log).Length > 1000000) File.Delete(log); File.AppendAllText(log, DateTime.Now + "\r\n" + what + "\r\n\r\n"); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        [STAThread]
        public static int Main(string[] a)
        {
            if (a.Length >= 2 && a[0] == "--vst") return VstForm.Run(a[1], a.Length < 3 || a[2] == "1");
            if (a.Length == 2 && a[0] == "--install") { Env.Detect(); if (!Env.Installed) return 2; try { Plugins.CopyAll(a[1]); return 0; } catch (IOException) { return 1; } catch (UnauthorizedAccessException) { return 1; } }
            if (a.Length == 1 && a[0] == "--hear") return Hear.Helper();
            int owner; if (a.Length == 2 && a[0] == "--fps" && int.TryParse(a[1], out owner)) return Frames.Helper(owner);
            if (a.Length == 3 && a[0] == "--apo") return ApoSetup.Helper(a[1], a[2]);
            if (a.Length == 1 && a[0] == "--setup") { try { Install.Put(true); } catch (IOException) { return 1; } catch (UnauthorizedAccessException) { return 1; } catch (System.Runtime.InteropServices.COMException) { return 1; } return Open(new string[0], Install.Exe); }
            Overrides(a);
            // One window per config folder: two editors would overwrite each other's changes.
            bool first; string name = "ApoStudio-" + Env.ConfigDir.ToLowerInvariant().Replace('\\', '/'); using (EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, name + "-show")) using (Mutex m = new Mutex(true, name, out first))
            {
                if (a.Length == 1 && a[0] == "--uninstall") return Install.Uninstall(!first);
                if (!first) { AllowSetForegroundWindow(-1); show.Set(); return 0; } // the open window comes to the front
                if (Update.Apply()) { m.ReleaseMutex(); return Open(a); }
                Install.Refresh(); bool fresh = !File.Exists(Path.Combine(Env.DataDir, "settings.json")); Settings s = Settings.Load(); if (Install.First(s)) { m.ReleaseMutex(); return Open(a, Install.Exe); } // continue in the installed copy, before any window shows
                AppDomain.CurrentDomain.UnhandledException += (o, e) => Log(e.ExceptionObject); Application app = Boot(); app.DispatcherUnhandledException += (o, e) =>
                {
                    Log(e.Exception);
                    if (MainWindow.I != null && MainWindow.I.Ready) { e.Handled = true; MainWindow.I.Say("Something went wrong: " + e.Exception.Message, true); }
                };
                fresh = fresh || (s.InstallAsked && s.Seen == ""); /* installing restarts the app before the guide */ ToolsFile.Unmark(s.Audio); Theming.Apply(s.Theme); MainWindow w = new MainWindow(s); app.MainWindow = w; w.Loaded += delegate { w.Dispatcher.BeginInvoke((Action)(() => w.OfferInstall(() => w.Welcome(fresh)))); }; app.SessionEnding += delegate { w.Leaving = true; };
                RegisteredWaitHandle wait = ThreadPool.RegisterWaitForSingleObject(show, (o, t) => w.Dispatcher.BeginInvoke((Action)w.Reveal), null, -1, false); if (!a.Contains("--tray")) w.Show(); int code = app.Run(); wait.Unregister(null); if (w.Again) { m.ReleaseMutex(); Open(a.Where(x => x != "--tray"), w.Moved ? Install.Exe : null); } return code;
            }
        }
    }
}
