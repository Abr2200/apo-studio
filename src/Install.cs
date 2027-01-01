using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace ApoStudio
{
    /// Gives the app a fixed place, a Start menu entry that Windows search finds, a desktop shortcut and a line in Windows' list of apps.
    /// It goes in the user's own programs folder, so it needs no administrator rights and can still update itself.
    public static class Install
    {
        const string App = "APO Studio"; const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        // Tests replace these four.
        public static string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", App), Menu = Environment.GetFolderPath(Environment.SpecialFolder.Programs), Desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); public static string RegRoot = ""; public static bool Testing;
        static string UnKey { get { return RegRoot + @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + App; } }
        static string Me { get { return Assembly.GetExecutingAssembly().Location; } }
        public static string Exe { get { return Path.Combine(Folder, App + ".exe"); } }
        public static string MenuLink { get { return Path.Combine(Menu, App + ".lnk"); } }
        public static string DeskLink { get { return Path.Combine(Desk, App + ".lnk"); } }
        public static bool Allowed { get { return !Env.TestConfig || Testing; } }
        public static bool Here { get { return string.Equals(Me, Exe, StringComparison.OrdinalIgnoreCase); } }
        public static bool Done { get { return File.Exists(Exe) && File.Exists(MenuLink); } }

        /// Copies the app and makes the shortcuts. Running it again repairs whatever is missing.
        public static void Put(bool desktop)
        {
            if (!Here && !Newer())
            {
                Directory.CreateDirectory(Folder); string next = Exe + ".new", old = Exe + ".old"; File.Copy(Me, next, true); if (File.Exists(old)) File.Delete(old); bool had = File.Exists(Exe); if (had) File.Move(Exe, old); // Windows allows renaming a running program
                try { File.Move(next, Exe); } catch (Exception) { if (had) File.Move(old, Exe); throw; } try { File.Delete(old); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            Directory.CreateDirectory(Menu); Link(MenuLink, Exe); if (desktop) Link(DeskLink, Exe);
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UnKey)) { k.SetValue("DisplayName", App); k.SetValue("DisplayIcon", Exe); k.SetValue("DisplayVersion", Update.Show(Update.Mine)); k.SetValue("Publisher", App); k.SetValue("InstallLocation", Folder); k.SetValue("UninstallString", "\"" + Exe + "\" --uninstall"); k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1); k.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024)); }
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegRoot + RunKey, true)) if (k != null && k.GetValue(App) != null) k.SetValue(App, "\"" + Exe + "\" --tray"); // start with Windows from the new place
        }
        /// The first start makes the shortcuts by itself. Only once, so one you delete stays deleted. True when the installed copy should take over.
        public static bool First(Settings s)
        {
            if (!Allowed || s.Placed || Settings.Locked) return false; bool had = Here || Done; try { if (!had) Put(true); s.Placed = s.InstallAsked = true; s.Save(); return !had; } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; } catch (COMException) { return false; } catch (System.Security.SecurityException) { return false; } // the old question is asked instead
        }
        /// An installed copy that has already updated itself is never replaced by an older download.
        static bool Newer() { if (!File.Exists(Exe)) return false; Version v; return Version.TryParse(FileVersionInfo.GetVersionInfo(Exe).FileVersion ?? "", out v) && v > Update.Mine; }
        /// Keeps the version in Windows' list right after an update.
        public static void Refresh() { if (!Here || !Allowed) return; try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(UnKey, true)) if (k != null) k.SetValue("DisplayVersion", Update.Show(Update.Mine)); } catch (UnauthorizedAccessException) { } catch (System.Security.SecurityException) { } }

        /// Takes away what Put made. Presets, settings and sounds stay.
        public static void Remove()
        {
            File.Delete(MenuLink); if (Target(DeskLink).Equals(Exe, StringComparison.OrdinalIgnoreCase)) File.Delete(DeskLink); Registry.CurrentUser.DeleteSubKeyTree(UnKey, false);
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegRoot + RunKey, true)) if (k != null && ((k.GetValue(App) as string) ?? "").StartsWith("\"" + Exe + "\"", StringComparison.OrdinalIgnoreCase)) k.DeleteValue(App, false);
            foreach (string f in new[] { Exe + ".old", Exe + ".new" }) File.Delete(f);
            if (Here) { string gone = Path.Combine(Path.GetTempPath(), "apo-studio-" + Guid.NewGuid().ToString("N") + ".exe"); File.Move(Exe, gone); ProcessStartInfo p = new ProcessStartInfo("cmd.exe", "/c ping -n 4 127.0.0.1 >nul & del \"%APO_OLD%\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() }; p.EnvironmentVariables["APO_OLD"] = gone; Process.Start(p).Dispose(); } // a running program can be moved but not deleted
            else File.Delete(Exe); if (Directory.Exists(Folder) && !Directory.EnumerateFileSystemEntries(Folder).Any()) Directory.Delete(Folder);
        }
        /// Started from Windows' list of apps.
        public static int Uninstall(bool open)
        {
            if (open) { MessageBox.Show("APO Studio is still open. Close it first, also next to the clock.", App); return 1; } if (MessageBox.Show("Remove APO Studio from this PC?\n\nYour presets, settings and Equalizer APO stay.", App, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return 1;
            try { Remove(); return 0; } catch (IOException ex) { MessageBox.Show(ex.Message, App); return 1; } catch (UnauthorizedAccessException ex) { MessageBox.Show(ex.Message, App); return 1; }
        }

        static void Link(string file, string target)
        {
            IShellLink l = (IShellLink)new ShellLink(); try { l.SetPath(target); l.SetWorkingDirectory(Path.GetDirectoryName(target)); l.SetDescription("Equalizer, mic effects and soundboard"); l.SetIconLocation(target, 0); ((IPersistFile)l).Save(file, true); } finally { Marshal.ReleaseComObject(l); }
        }
        /// Where a shortcut leads, or "".
        public static string Target(string file)
        {
            if (!File.Exists(file)) return ""; IShellLink l = (IShellLink)new ShellLink(); try { ((IPersistFile)l).Load(file, 0); StringBuilder b = new StringBuilder(1024); l.GetPath(b, b.Capacity, IntPtr.Zero, 0); return b.ToString(); } catch (COMException) { return ""; } finally { Marshal.ReleaseComObject(l); }
        }
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLink
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr data, uint flags); void GetIDList(out IntPtr id); void SetIDList(IntPtr id); void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int max); void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int max); void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir); void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max); void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args); void GetHotkey(out short key); void SetHotkey(short key); void GetShowCmd(out int cmd); void SetShowCmd(int cmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int max, out int index); void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index); void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved); void Resolve(IntPtr window, uint flags); void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }
    }

    public partial class MainWindow
    {
        public bool Moved; // the installed copy opens after this one closes
        /// Installs, then continues in the installed copy.
        public void InstallApp(bool desktop)
        {
            try { Install.Put(desktop); } catch (IOException ex) { Say(ex.Message, true); return; } catch (UnauthorizedAccessException ex) { Say(ex.Message, true); return; } catch (COMException ex) { Say("Windows could not make the shortcut. " + ex.Message, true); return; }
            if (Install.Here || Install.Testing) { Say("Done. Search for “APO Studio” in the Start menu."); SettingsP.Refresh("Setup"); return; } Moved = Again = true; Exit(); if (!Leaving) { Moved = Again = false; Say("Installed. Search for “APO Studio” in the Start menu."); }
        }
        /// Asked once, when the app runs from a download.
        public void OfferInstall(Action after)
        {
            if (!Install.Allowed || Install.Here || Install.Done || S.InstallAsked) { after(); return; } S.InstallAsked = true; SaveSettings(); CheckBox d = Ui.Check("Also put a shortcut on my desktop", true, v => { }); bool go = false; Button yes = Ui.Btn("Install", () => { go = true; CloseSheet(); InstallApp(d.IsChecked == true); if (!Leaving) after(); }, "Primary"), no = Ui.Btn("Not now", CloseSheet);
            Sheet("Install APO Studio?", Ui.V(Ui.Wrap("Then you can find it by typing “APO Studio” in the Start menu. No administrator rights needed, and you can remove it like any other app."), d.Margin(0, 14, 0, 16), Ui.H(yes, no.Margin(8, 0, 0, 0))), 460, () => { if (!go) after(); });
        }
    }

    public partial class SettingsPage
    {
        FrameworkElement InstallCard()
        {
            bool done = Install.Done; CheckBox d = Ui.Check("Desktop shortcut too", !done || File.Exists(Install.DeskLink), v => { }); Button b = Ui.Btn(done ? "Make the shortcuts again" : "Install APO Studio", () => w.InstallApp(d.IsChecked == true), done ? null : "Primary"); b.HorizontalAlignment = HorizontalAlignment.Left; b.IsEnabled = Install.Allowed;
            return Ui.Card("Start menu and shortcut", done ? "Installed. Type “APO Studio” in the Start menu to find it. You can remove it under Windows Settings → Apps." : "Puts APO Studio in your programs, so typing its name in the Start menu finds it.", Ui.V(d, b.Margin(0, 10, 0, 0)));
        }
    }
}
