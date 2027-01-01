using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ApoStudio
{
    public class AudioDevice
    {
        public string Id, Guid, Connection, Adapter; public bool Input, Default, ApoInstalled;
        public int Rate, Bits, Channels;
        public string Name { get { return Connection + " – " + Adapter; } }
        public string Pattern { get { return Connection + " " + Adapter + " " + Guid; } }
        public string Format { get { return Rate == 0 ? "" : Num.F(Rate / 1000.0, 1) + " kHz · " + Bits + "-bit · " + (Channels == 1 ? "mono" : Channels == 2 ? "stereo" : Channels + " channels"); } }
        public override string ToString() { return Name; }
    }

    public class AppSession
    {
        public string Name; public uint Pid; public bool Active; internal object Ctl;
        public float Volume { get { float v; ((ISimpleAudioVolume)Ctl).GetMasterVolume(out v); return v; } set { System.Guid g = System.Guid.Empty; ((ISimpleAudioVolume)Ctl).SetMasterVolume(value, ref g); } }
        public bool Mute { get { bool m; ((ISimpleAudioVolume)Ctl).GetMute(out m); return m; } set { System.Guid g = System.Guid.Empty; ((ISimpleAudioVolume)Ctl).SetMute(value, ref g); } }
        public float Peak { get { float p; ((IAudioMeterInformation)Ctl).GetPeakValue(out p); return p; } }
    }

    /// Volume, mute and level meter of one device.
    public class Endpoint
    {
        readonly IAudioEndpointVolume vol; readonly IAudioMeterInformation meter;
        internal Endpoint(IMMDevice d)
        {
            object o; System.Guid g = typeof(IAudioEndpointVolume).GUID; Marshal.ThrowExceptionForHR(d.Activate(ref g, 23, IntPtr.Zero, out o)); vol = (IAudioEndpointVolume)o;
            g = typeof(IAudioMeterInformation).GUID; Marshal.ThrowExceptionForHR(d.Activate(ref g, 23, IntPtr.Zero, out o)); meter = (IAudioMeterInformation)o;
        }
        public float Volume { get { float v; vol.GetMasterVolumeLevelScalar(out v); return v; } set { System.Guid g = System.Guid.Empty; vol.SetMasterVolumeLevelScalar(value, ref g); } }
        public bool Mute { get { bool m; vol.GetMute(out m); return m; } set { System.Guid g = System.Guid.Empty; vol.SetMute(value, ref g); } }
        public float Peak { get { float p; meter.GetPeakValue(out p); return p; } }
        /// The same volume in dB. Devices differ: a mic may go from -17 to +24.
        public float Level { get { float v; vol.GetMasterVolumeLevel(out v); return v; } set { System.Guid g = System.Guid.Empty; vol.SetMasterVolumeLevel(value, ref g); } }
        /// False when the device has no useful range of its own.
        public bool Range(out double min, out double max) { float a, b, s; int hr = vol.GetVolumeRange(out a, out b, out s); min = a; max = b; return hr == 0 && b - a >= 1; }
    }

    public static class Audio
    {
        static PropKey KDesc = new PropKey("a45c254e-df1c-4efd-8020-67d146a850e0", 2), KIface = new PropKey("026e516e-b814-414b-83cd-856d6fef4822", 2), KFmt = new PropKey("f19f064d-082c-4e27-bc73-6882a1bb8e4c", 0);
        static IMMDeviceEnumerator Enumerator() { return (IMMDeviceEnumerator)new MMDeviceEnumeratorCom(); }

        public static List<AudioDevice> Devices()
        {
            List<AudioDevice> r = new List<AudioDevice>(); 
            IMMDeviceEnumerator en = Enumerator();
            for (int flow = 0; flow < 2; flow++)
            {
                string def = null; IMMDevice dd; if (en.GetDefaultAudioEndpoint(flow, 0, out dd) == 0 && dd != null) dd.GetId(out def);
                IMMDeviceCollection col; if (en.EnumAudioEndpoints(flow, 1, out col) != 0) continue;
                int n; col.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    IMMDevice d; if (col.Item(i, out d) != 0) continue;
                    AudioDevice a = new AudioDevice(); d.GetId(out a.Id); a.Input = flow == 1; a.Default = a.Id == def;
                    a.Guid = a.Id.Substring(a.Id.LastIndexOf('.') + 1); a.ApoInstalled = ApoSetup.Mode(a.Guid) != "";
                    IPropertyStore ps; if (d.OpenPropertyStore(0, out ps) == 0)
                    {
                        a.Connection = Str(ps, KDesc); a.Adapter = Str(ps, KIface);
                        PropVariant v; if (ps.GetValue(ref KFmt, out v) == 0)
                        {
                            if (v.vt == 65 && v.size >= 16) { a.Channels = Marshal.ReadInt16(v.blob, 2); a.Rate = Marshal.ReadInt32(v.blob, 4); a.Bits = Marshal.ReadInt16(v.blob, 14); if (v.size >= 20 && Marshal.ReadInt16(v.blob, 0) == -2) a.Bits = Marshal.ReadInt16(v.blob, 18); }
                            PropVariantClear(ref v);
                        }
                    }
                    r.Add(a);
                }
            }
            return r.OrderBy(x => x.Input).ThenByDescending(x => x.Default).ThenBy(x => x.Name).ToList();
        }
        static string Str(IPropertyStore ps, PropKey k)
        {
            PropVariant v; if (ps.GetValue(ref k, out v) != 0) return "";
            string s = v.vt == 31 ? Marshal.PtrToStringUni(v.ptr) : ""; PropVariantClear(ref v); return s ?? "";
        }
        /// Devices APO is attached to, as recorded by its own Device Selector.
        internal static IMMDevice Get(string id) { IMMDevice d; Marshal.ThrowExceptionForHR(Enumerator().GetDevice(id, out d)); return d; }
        public static string DefaultOutput() { IMMDevice d; string id; return Enumerator().GetDefaultAudioEndpoint(0, 0, out d) == 0 && d != null && d.GetId(out id) == 0 ? id : null; }
        /// Connected outputs, without reading their names.
        public static List<string> OutputIds() { List<string> r = new List<string>(); IMMDeviceCollection c; if (Enumerator().EnumAudioEndpoints(0, 1, out c) != 0) return r; int n; c.GetCount(out n); for (int i = 0; i < n; i++) { IMMDevice d; string id; if (c.Item(i, out d) == 0 && d.GetId(out id) == 0) r.Add(id); } return r; }
        public static Endpoint Open(AudioDevice a) { return new Endpoint(Get(a.Id)); }
        public static void SetDefault(AudioDevice a)
        {
            IPolicyConfig p = (IPolicyConfig)new PolicyConfigCom();
            for (int role = 0; role < 3; role++) Marshal.ThrowExceptionForHR(p.SetDefaultEndpoint(a.Id, role));
        }
        public static List<AppSession> Sessions(AudioDevice a)
        {
            List<AppSession> r = new List<AppSession>(); object o; Guid g = typeof(IAudioSessionManager2).GUID;
            if (Get(a.Id).Activate(ref g, 23, IntPtr.Zero, out o) != 0) return r;
            IAudioSessionEnumerator en; if (((IAudioSessionManager2)o).GetSessionEnumerator(out en) != 0) return r;
            int n; en.GetCount(out n);
            for (int i = 0; i < n; i++)
            {
                IAudioSessionControl2 c; if (en.GetSession(i, out c) != 0) continue;
                int st; c.GetState(out st); if (st == 2) continue; // expired
                AppSession s = new AppSession(); s.Ctl = c; s.Active = st == 1; c.GetProcessId(out s.Pid);
                if (c.IsSystemSoundsSession() == 0) s.Name = "System sounds";
                else
                {
                    try { using (Process p = Process.GetProcessById((int)s.Pid)) { s.Name = p.MainWindowTitle; if (string.IsNullOrEmpty(s.Name) || s.Name.Length > 40) s.Name = p.ProcessName; } }
                    catch (ArgumentException) { continue; } catch (InvalidOperationException) { continue; }
                }
                r.Add(s);
            }
            return r.OrderBy(x => x.Name).ToList();
        }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant v);
    }

    [StructLayout(LayoutKind.Sequential)] struct PropKey { Guid f; int id; public PropKey(string g, int i) { f = new Guid(g); id = i; } }
    [StructLayout(LayoutKind.Explicit, Size = 24)] struct PropVariant { [FieldOffset(0)] public short vt; [FieldOffset(8)] public IntPtr ptr; [FieldOffset(8)] public int size; [FieldOffset(16)] public IntPtr blob; }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCom { }
    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class PolicyConfigCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection c);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice d);
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection { [PreserveSig] int GetCount(out int n); [PreserveSig] int Item(int i, out IMMDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [PreserveSig] int OpenPropertyStore(int mode, out IPropertyStore s);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int s);
    }
    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetAt(int i, out PropKey k); [PreserveSig] int GetValue(ref PropKey k, out PropVariant v); }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr p); int UnregisterControlChangeNotify(IntPtr p); int GetChannelCount(out int n);
        int SetMasterVolumeLevel(float db, ref Guid g); int SetMasterVolumeLevelScalar(float v, ref Guid g);
        int GetMasterVolumeLevel(out float db); int GetMasterVolumeLevelScalar(out float v);
        int SetChannelVolumeLevel(uint c, float db, ref Guid g); int SetChannelVolumeLevelScalar(uint c, float v, ref Guid g);
        int GetChannelVolumeLevel(uint c, out float db); int GetChannelVolumeLevelScalar(uint c, out float v);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g); int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
        int GetVolumeStepInfo(out uint at, out uint count); int VolumeStepUp(ref Guid g); int VolumeStepDown(ref Guid g); int QueryHardwareSupport(out uint mask);
        [PreserveSig] int GetVolumeRange(out float min, out float max, out float step);
    }
    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioMeterInformation { [PreserveSig] int GetPeakValue(out float p); }
    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume { int SetMasterVolume(float v, ref Guid g); int GetMasterVolume(out float v); int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g); int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m); }
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2 { int A(IntPtr a, int b, out IntPtr c); int B(IntPtr a, int b, out IntPtr c); [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator e); }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetSession(int i, out IAudioSessionControl2 s); }
    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int s);
        [PreserveSig] int GetDisplayName(out IntPtr s); [PreserveSig] int SetDisplayName(IntPtr s, IntPtr g); [PreserveSig] int GetIconPath(out IntPtr s); [PreserveSig] int SetIconPath(IntPtr s, IntPtr g);
        [PreserveSig] int GetGroupingParam(out Guid g); [PreserveSig] int SetGroupingParam(IntPtr a, IntPtr g); [PreserveSig] int Reg(IntPtr p); [PreserveSig] int Unreg(IntPtr p);
        [PreserveSig] int GetSessionIdentifier(out IntPtr s); [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr s);
        [PreserveSig] int GetProcessId(out uint pid); [PreserveSig] int IsSystemSoundsSession();
    }
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        int M1(); int M2(); int M3(); int M4(); int M5(); int M6(); int M7(); int M8(); int M9(); int M10();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}
