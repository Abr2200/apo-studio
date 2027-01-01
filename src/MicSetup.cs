using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.ServiceProcess;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace ApoStudio
{
    /// Puts Equalizer APO on a device, the same way its own Device Selector does. The original values go where Equalizer APO keeps them, so its own programs can undo this too.
    /// On a microphone, LFX/GFX mode uses the LFX slot only. The GFX slot exists for speakers.
    public static class ApoSetup
    {
        public const string Pre = "{EACD2258-FCAC-4FF4-B36D-419E924A6D79}", Post = "{EC1CC9CE-FAED-4822-828A-82A81A6F018F}", NoKey = "!KEY", NoValue = "!VALUE"; const string Fx = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},", Modes = "{d3993a3f-99c2-4402-b5ec-a92a0367664b},", Default = "{C18E2F7E-933D-4965-B7D1-1EEF228D2AF3}", Off = "{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5";
        const string Devices = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\", Apo = @"SOFTWARE\EqualizerAPO", Child = Apo + @"\Child APOs"; static readonly string[] slots = { Fx + "1", Fx + "2", Fx + "5", Fx + "6", Fx + "7" };
        /// Tests point this at a copy under HKEY_CURRENT_USER.
        public static Func<RegistryKey> Root = () => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        public static bool Valid(string guid) { return guid != null && Regex.IsMatch(guid, @"^\{[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}\}$"); }
        static bool Mine(string v) { return v != null && (v.Equals(Pre, StringComparison.OrdinalIgnoreCase) || v.Equals(Post, StringComparison.OrdinalIgnoreCase)); }
        static string Place(RegistryKey r, string guid, out bool input) { foreach (string f in new[] { "Capture", "Render" }) using (RegistryKey k = r.OpenSubKey(Devices + f + "\\" + guid)) if (k != null) { input = f == "Capture"; return Devices + f + "\\" + guid + "\\FxProperties"; } input = false; return null; }

        /// "gfx", "sfx", or "" when Equalizer APO is not really on this device. Windows updates can empty the slot while Equalizer APO's own list still names the device.
        public static string Mode(string guid)
        {
            if (!Valid(guid)) return ""; try { using (RegistryKey r = Root()) { bool input; string p = Place(r, guid, out input); if (p == null) return ""; using (RegistryKey k = r.OpenSubKey(p)) { if (k == null) return ""; bool[] at = slots.Select(s => Mine(k.GetValue(s) as string)).ToArray(); return at[0] || at[1] ? "gfx" : at[2] || at[3] || at[4] ? "sfx" : ""; } } } catch (SecurityException) { return ""; } catch (UnauthorizedAccessException) { return ""; } catch (IOException) { return ""; }
        }
        /// Virtual devices have no effect slots. Making them needs changed permissions, so that stays with Equalizer APO's own program.
        public static bool Possible(string guid) { if (!Valid(guid)) return false; try { using (RegistryKey r = Root()) { bool input; string p = Place(r, guid, out input); if (p == null) return false; using (RegistryKey k = r.OpenSubKey(p)) return k != null; } } catch (SecurityException) { return false; } catch (UnauthorizedAccessException) { return false; } catch (IOException) { return false; } }

        /// Needs administrator rights on the real registry. Everything is put back if a step fails.
        public static void Set(string guid, string mode)
        {
            if (!Valid(guid) || !new[] { "gfx", "sfx", "off" }.Contains(mode)) throw new ArgumentException("Unknown device or mode."); using (RegistryKey r = Root())
            {
                bool input; string path = Place(r, guid, out input), mine = Child + "\\" + guid; if (path == null) throw new InvalidOperationException("This device is no longer connected."); using (RegistryKey a = r.OpenSubKey(Apo)) if (a == null) throw new InvalidOperationException("Equalizer APO is not installed.");
                using (RegistryKey fx = r.OpenSubKey(path, RegistryKeyPermissionCheck.ReadWriteSubTree, System.Security.AccessControl.RegistryRights.ReadKey | System.Security.AccessControl.RegistryRights.SetValue))
                {
                    if (fx == null) throw new InvalidOperationException("Windows has no effect slots for this device."); string[] keep = slots.Concat(new[] { Modes + "5", Modes + "7", Off }).ToArray(); Dictionary<string, object> before = Take(fx, keep), child = null; using (RegistryKey c = r.OpenSubKey(mine)) if (c != null) child = Take(c, c.GetValueNames());
                    if (child != null && (child.ContainsKey("Version") ? child["Version"] as string : "1") != "2") throw new InvalidOperationException("This device was set up by another version of Equalizer APO. Use its Device Selector once first.");
                    try
                    {
                        // What was there before Equalizer APO. After a Windows update has reset the slots, what is there now counts.
                        bool on = slots.Any(s => Mine(Str(before, s))); string[] was = slots.Select(s => { string v = on && child != null ? Str(child, s) : null; if (v == null || v == NoKey) v = Str(before, s) ?? NoValue; return Mine(v) ? NoValue : v; }).ToArray();
                        bool whole = on && child != null && Str(child, slots[0]) == NoKey; for (int i = 0; i < slots.Length; i++) if (whole || was[i] == NoValue) fx.DeleteValue(slots[i], false); else fx.SetValue(slots[i], was[i]);
                        if (mode == "off") { if (child != null) r.DeleteSubKeyTree(mine, false); return; }
                        string own = on && child != null ? Str(child, "PreMixChild") : null, ownPost = on && child != null ? Str(child, "PostMixChild") : null;
                        using (RegistryKey c = r.CreateSubKey(mine)) { for (int i = 0; i < slots.Length; i++) c.SetValue(slots[i], whole ? NoKey : was[i]); c.SetValue("PreMixChild", own ?? First(mode, was, true)); c.SetValue("PostMixChild", ownPost ?? (input ? "" : First(mode, was, false))); c.SetValue("AllowSilentBufferModification", child != null && Str(child, "AllowSilentBufferModification") == "true" ? "true" : "false"); c.SetValue("Version", "2"); }
                        if (mode == "gfx") { fx.SetValue(slots[0], Pre); if (!input) fx.SetValue(slots[1], Post); for (int i = 2; i < 5; i++) fx.DeleteValue(slots[i], false); }
                        else { fx.DeleteValue(slots[0], false); fx.DeleteValue(slots[1], false); fx.SetValue(slots[2], Pre); if (fx.GetValue(Modes + "5") == null) fx.SetValue(Modes + "5", new[] { Default }, RegistryValueKind.MultiString); if (!input) { fx.SetValue(slots[4], Post); if (fx.GetValue(Modes + "7") == null) fx.SetValue(Modes + "7", new[] { Default }, RegistryValueKind.MultiString); } }
                        fx.DeleteValue(Off, false); // effects must be allowed on this device
                    }
                    catch (Exception)
                    {
                        Put(fx, keep, before); if (child == null) r.DeleteSubKeyTree(mine, false); else using (RegistryKey c = r.CreateSubKey(mine)) Put(c, c.GetValueNames().Concat(child.Keys).Distinct().ToArray(), child); throw;
                    }
                }
            }
        }
        static string Str(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) ? v as string : null; }
        static Dictionary<string, object> Take(RegistryKey k, IEnumerable<string> names) { return names.Where(n => k.GetValue(n) != null).ToDictionary(n => n, n => k.GetValue(n)); }
        static void Put(RegistryKey k, string[] names, Dictionary<string, object> v) { foreach (string n in names) if (v.ContainsKey(n)) k.SetValue(n, v[n]); else k.DeleteValue(n, false); }
        /// The maker's own effect that Equalizer APO keeps running next to yours.
        static string First(string mode, string[] was, bool pre)
        {
            int a = pre ? 0 : 1, b = pre ? 2 : 4, m = pre ? 2 : 3; string v; if (mode == "gfx") v = was[0] == NoValue && was[1] == NoValue ? was[m] : was[a]; else v = was[2] == NoValue && was[4] == NoValue ? was[a] : was[b]; return v == NoValue || v == NoKey ? "" : v;
        }

        static readonly string[] errors = { "", "Something went wrong. Nothing was changed.", "Windows did not allow it. Nothing was changed.", "It is set, but Windows sound could not restart. Restart your PC to finish." };
        /// Runs in a second copy of the app with administrator rights: --apo <device> <mode>.
        public static int Helper(string guid, string mode)
        {
            try { Set(guid, mode); } catch (UnauthorizedAccessException) { return 2; } catch (SecurityException) { return 2; } catch (Exception) { return 1; }
            try { Restart(); return 0; } catch (InvalidOperationException) { return 3; } catch (System.ServiceProcess.TimeoutException) { return 3; }
        }
        /// Windows only reads the slots when its sound service starts.
        static void Restart()
        {
            using (ServiceController s = new ServiceController("Audiosrv"))
            {
                List<string> also = s.DependentServices.Where(d => d.Status == ServiceControllerStatus.Running).Select(d => d.ServiceName).ToList(); if (s.Status != ServiceControllerStatus.Stopped) { s.Stop(); try { s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15)); } catch (System.ServiceProcess.TimeoutException) { } /* slow to stop: still start it again below */ }
                for (int i = 0; ; i++) try { s.Refresh(); if (s.Status == ServiceControllerStatus.Stopped) s.Start(); s.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(10)); break; } catch (Exception) { if (i >= 2) throw; System.Threading.Thread.Sleep(700); }
                foreach (string n in also) try { using (ServiceController d = new ServiceController(n)) if (d.Status == ServiceControllerStatus.Stopped) d.Start(); } catch (InvalidOperationException) { }
            }
        }
        /// Tests answer instead of Windows' permission question.
        public static Func<string, string, int> Fake;
        /// Asks Windows for permission and waits. "" means it worked.
        public static async Task<string> Ask(string guid, string mode)
        {
            if (Fake != null) return errors[Fake(guid, mode)]; if (Env.TestConfig) return "Not available in test mode."; try { int code = await Task.Run(() => { using (Process p = Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--apo " + guid + " " + mode) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden })) { p.WaitForExit(); return p.ExitCode; } }); return code >= 0 && code < errors.Length ? errors[code] : errors[1]; }
            catch (System.ComponentModel.Win32Exception) { return "You chose No, so nothing was changed."; }
        }
        /// A tiny constant offset, far too small to hear, that only a working Equalizer APO can add to a microphone.
        public const double Mark = 0.006; public static readonly string[] Marker = { "# Checks that Equalizer APO reaches this mic. APO Studio removes this by itself.", "Stage: capture", "Channel: all", "Copy: L=L+0.006 R=R+0.006 C=C+0.006" };
        public static bool Moved(double before, double during) { return during - before > Mark / 2 && during - before < Mark * 20; }
    }

    public partial class AudioPage
    {
        bool checking; string setMic = "", setSaid = ""; bool setGood;
        static async Task<double> Middle(AudioDevice d, int ms) { double sum = 0; long n = 0; using (Grab g = new Grab(d.Id, false, (b, c) => { lock (d) { for (int i = 0; i < c; i++) sum += b[i]; n += c; } })) { await Task.Delay(ms); lock (d) return n == 0 ? double.NaN : sum / n; } }
        /// True when Equalizer APO really changes this mic's sound; null when the mic gives no sound at all.
        async Task<bool?> Reaches(AudioDevice d)
        {
            if (ApoSetup.Fake != null) return ApoSetup.Mode(d.Guid) != ""; AudioTools a = w.S.Audio; double before = await Middle(d, 900); if (double.IsNaN(before)) return null; bool keys = a.PackKeys; try { ToolsFile.Checking = a.PackKeys = true; Commit(); await Task.Delay(900); double during = await Middle(d, 900); return double.IsNaN(during) ? (bool?)null : ApoSetup.Moved(before, during); } finally { ToolsFile.Checking = false; a.PackKeys = keys; Commit(); }
        }
        public static bool Tail() { try { return File.Exists(Env.MainConfig) && ToolsFile.EndsInSection(File.ReadAllLines(Env.MainConfig)); } catch (IOException) { return false; } }
        void SetSay(string s, bool good) { setSaid = s; setGood = good; Redraw(); }
        async void SetUp(AudioDevice d, string mode)
        {
            if (checking) return; checking = true; mic.Stop(); SetSay(mode == "off" ? "Removing it…" : "Setting it up… Say Yes when Windows asks. Sound stops for a few seconds.", true); string bad = "That did not work."; try { bad = await ApoSetup.Ask(d.Guid, mode); await Task.Delay(Env.TestConfig ? 50 : 1500); } finally { checking = false; } w.ReloadDevices(); w.MixChanged(); meter.Stop(); if (active) meter.Start();
            if (bad != "") { SetSay(bad, false); return; } if (mode == "off") SetSay("Equalizer APO is off for this mic.", true); else await CheckMic(d);
        }
        async void SetSpeakers(AudioDevice d)
        {
            if (checking) return; if (d == null || !ApoSetup.Possible(d.Guid)) { w.DeviceSelector(); return; } checking = true; mic.Stop(); w.Say("Setting it up… Say Yes when Windows asks."); string bad = "That did not work."; try { bad = await ApoSetup.Ask(d.Guid, "gfx"); await Task.Delay(Env.TestConfig ? 50 : 1500); } finally { checking = false; }
            w.ReloadDevices(); w.MixChanged(); if (active) Active(true); if (bad != "") w.Say(bad, true); else w.Say("Done. Presets now change what you hear on " + d.Connection + ".");
        }
        async Task CheckMic(AudioDevice d)
        {
            if (checking) return; checking = true; mic.Stop(); SetSay("Checking… this takes about three seconds.", true); bool? r = null; string bad = ""; try { r = await Reaches(d); } catch (Exception ex) { bad = ex.Message; } finally { checking = false; }
            if (bad != "") SetSay(bad, false); else if (r == null) SetSay("No sound came from this mic. Check that it is plugged in and that Windows lets desktop apps use it.", false); else if (r == true) SetSay("It works. Your effects reach this mic.", true); else SetSay("Your effects do not reach this mic yet. " + (Tail() ? "Your own rows end inside a Device or If section, so nothing after them counts. Add a “Device: all” or “EndIf:” row at the end." : "Try the other mode, or restart your PC once."), false);
        }
        FrameworkElement SetupCard()
        {
            List<AudioDevice> all = w.Devices.Where(d => d.Input && !Board.Virtual(d)).ToList(); if (all.Count == 0) return Ui.Card("My mic", "No microphone is connected. Plug one in to set it up.", null); AudioDevice cur = all.FirstOrDefault(d => d.Guid == setMic) ?? all.FirstOrDefault(d => d.Default) ?? all.FirstOrDefault(d => d.ApoInstalled) ?? all[0]; string mode = ApoSetup.Mode(cur.Guid);
            StackPanel s = new StackPanel(); if (all.Count > 1) { ComboBox c = Ui.Combo(all, cur, o => { setMic = ((AudioDevice)o).Guid; setSaid = ""; Dispatcher.BeginInvoke((Action)Redraw); }); c.Named("Mic to set up"); s.Children.Add(c.Margin(0, 0, 0, 8)); } bool on = mode != "", can = ApoSetup.Possible(cur.Guid);
            TextBlock st = Ui.Wrap((all.Count > 1 ? "" : cur.Connection + " (" + cur.Adapter + "): ") + (on ? "effects are on (" + (mode == "gfx" ? "GFX" : "SFX/EFX") + " mode)" : "effects are not set up")); st.Res(TextBlock.ForegroundProperty, on ? "Good" : "Warn"); s.Children.Add(st); WrapPanel row = new WrapPanel();
            if (!on) row.Children.Add(Ui.Btn("Set up my mic", () => { if (can) SetUp(cur, "gfx"); else w.DeviceSelector(); }, "Primary").Margin(0, 0, 8, 6)); else row.Children.Add(Ui.Btn("Check that it works", () => { Task t = CheckMic(cur); }, "Primary").Margin(0, 0, 8, 6));
            if (on && can) { string o = mode == "gfx" ? "sfx" : "gfx"; row.Children.Add(Ui.Btn("Fix it (set up again)", () => SetUp(cur, mode)).Margin(0, 0, 8, 6)); row.Children.Add(Ui.Btn(o == "gfx" ? "Use GFX mode" : "Try the other mode", () => SetUp(cur, o)).Margin(0, 0, 8, 6)); } if (!cur.Default) row.Children.Add(Ui.Btn("Make it my Windows mic", () => Try(() => { if (!Env.TestConfig) Audio.SetDefault(cur); w.Say("Windows now uses " + cur.Connection + "."); Dispatcher.BeginInvoke((Action)(() => Active(active))); })).Margin(0, 0, 8, 6));
            row.IsEnabled = !checking && (Env.Installed || Env.TestConfig); s.Children.Add(row.Margin(0, 10, 0, 0)); if (setSaid != "") { TextBlock t = Ui.Wrap(setSaid); t.Res(TextBlock.ForegroundProperty, checking ? "Muted" : setGood ? "Good" : "Warn"); System.Windows.Automation.AutomationProperties.SetLiveSetting(t, System.Windows.Automation.AutomationLiveSetting.Polite); s.Children.Add(t.Margin(0, 4, 0, 0)); }
            if (!cur.Default) s.Children.Add(Ui.Wrap("Windows uses another mic right now, so apps set to “Default” don't use this one.").Margin(0, 4, 0, 0)); return Ui.Card("My mic", "Puts your equalizer, plugins and packing on your microphone. Setting it up stops sound for a few seconds, also in calls.", s);
        }
    }
}
