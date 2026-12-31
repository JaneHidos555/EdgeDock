using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace EdgeDock
{
    // Where the sound comes out, how loud every program is, and connecting Bluetooth headsets, all through Windows' own interfaces.
    public class Output { public string Id, Kind, Name; public int Form; public bool Current; }
    public class Voice { public string Key, Name, Exe; public int Volume; public bool Muted, System; }
    public class SoundState
    {
        public List<Output> Outputs = new List<Output>(); public List<Voice> Voices = new List<Voice>(); public int Volume = -1; public bool Muted, Read;
        public string Describe() { return Read + "" + Volume + Muted + string.Join("|", Outputs.Select(x => x.Id + x.Name + x.Current)) + string.Join("|", Voices.Select(x => x.Key + x.Volume + x.Muted)); }
    }

    public static class Sound
    {
        [StructLayout(LayoutKind.Sequential)] struct KEY { public Guid Set; public int Id; public KEY(string g, int i) { Set = new Guid(g); Id = i; } }
        [StructLayout(LayoutKind.Sequential)] struct VALUE { public ushort Type, a, b, c; public IntPtr P, Q; }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref VALUE v);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder s, ref int size);

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceEnumerator { }
        [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class PolicyClient { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices { void EnumAudioEndpoints(int flow, int mask, out ICollected all); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice d); void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice d); }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICollected { void GetCount(out int n); void Item(int i, out IDevice d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); void OpenPropertyStore(int mode, out IStore s); void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id); void GetState(out int s); }
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IStore { void GetCount(out int n); void GetAt(int i, out KEY k); [PreserveSig] int GetValue(ref KEY k, out VALUE v); }
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IManager { void a(); void b(); void GetSessionEnumerator(out ISessions s); }
        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISessions { void GetCount(out int n); void GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }
        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISession
        {
            void GetState(out int s); [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string s); void c(); void d(); void e(); void f(); void g(); void h(); void i(); void j(); void k();
            [PreserveSig] int GetProcessId(out uint pid); [PreserveSig] int IsSystemSounds();
        }
        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ILoud { void SetMasterVolume(float v, ref Guid g); void GetMasterVolume(out float v); void SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g); void GetMute([MarshalAs(UnmanagedType.Bool)] out bool m); }
        // Not described by Microsoft, but unchanged since Windows 7; every program that switches the output uses it.
        [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicy { void a(); void b(); void c(); void d(); void e(); void f(); void g(); void h(); void i(); void j(); [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role); }
        [ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDeviceTopology { void GetConnectorCount(out int n); [PreserveSig] int GetConnector(int i, out IConnector c); }
        [ComImport, Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IConnector { void a(); void b(); void c(); void d(); void e(); void f(); void g(); [PreserveSig] int GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id); }
        [StructLayout(LayoutKind.Sequential)] struct PROPERTY { public Guid Set; public int Id, Flags; }
        [ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IKsControl { [PreserveSig] int KsProperty(ref PROPERTY p, int size, IntPtr data, int length, out int returned); }

        static readonly KEY DescKey = new KEY("a45c254e-df1c-4efd-8020-67d146a850e0", 2), AdapterKey = new KEY("026e516e-b814-414b-83cd-856d6fef4822", 2), FormKey = new KEY("1da5d803-d492-4edd-8c23-e0c0ffee7f0e", 0), ContainerKey = new KEY("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c", 2);

        static object Value(IDevice d, KEY k)
        {
            IStore s; d.OpenPropertyStore(0, out s); VALUE v; object r = null;
            try
            {
                if (s.GetValue(ref k, out v) != 0) return null;
                if (v.Type == 31) r = Marshal.PtrToStringUni(v.P);
                else if (v.Type == 19) r = (int)(v.P.ToInt64() & 0x7FFFFFFF);
                else if (v.Type == 72) r = Marshal.PtrToStructure(v.P, typeof(Guid));
                PropVariantClear(ref v); return r;
            }
            finally { Marshal.ReleaseComObject(s); }
        }
        static T Part<T>(IDevice d) where T : class { var id = typeof(T).GUID; object o; return d.Activate(ref id, 23, IntPtr.Zero, out o) == 0 ? o as T : null; }

        // Windows hands out the same object every time, so only one may use it at a time.
        static readonly object one = new object();
        static void With(Action<IDevices> use) { lock (one) { var e = new DeviceEnumerator(); try { use((IDevices)e); } finally { Marshal.ReleaseComObject(e); } } }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IVolume
        {
            void RegisterControlChangeNotify(IntPtr n); void UnregisterControlChangeNotify(IntPtr n); void GetChannelCount(out int n);
            void SetMasterVolumeLevel(float db, ref Guid g); void SetMasterVolumeLevelScalar(float v, ref Guid g);
            void GetMasterVolumeLevel(out float db); void GetMasterVolumeLevelScalar(out float v);
            void SetChannelVolumeLevel(int c, float db, ref Guid g); void SetChannelVolumeLevelScalar(int c, float v, ref Guid g);
            void GetChannelVolumeLevel(int c, out float db); void GetChannelVolumeLevelScalar(int c, out float v);
            void SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g); void GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
        }
        internal static void Master(Action<IVolume> use)
        {
            With(e =>
            {
                IDevice d; if (e.GetDefaultAudioEndpoint(0, 1, out d) != 0) return;
                var v = Part<IVolume>(d); if (v == null) return;
                try { use(v); } finally { Marshal.ReleaseComObject(v); }
            });
        }
        static List<IDevice> All(IDevices e, int flow, int mask)
        {
            ICollected l; e.EnumAudioEndpoints(flow, mask, out l); int n; l.GetCount(out n); var r = new List<IDevice>();
            for (int i = 0; i < n; i++) { IDevice d; l.Item(i, out d); r.Add(d); }
            Marshal.ReleaseComObject(l); return r;
        }

        public static SoundState Read()
        {
            var s = new SoundState { Read = true };
            With(e =>
            {
                IDevice now; string id = null;
                if (e.GetDefaultAudioEndpoint(0, 1, out now) == 0) now.GetId(out id); else now = null;
                foreach (var d in All(e, 0, 1))
                {
                    string x; d.GetId(out x);
                    s.Outputs.Add(new Output { Id = x, Kind = Value(d, DescKey) as string ?? "扬声器", Name = Value(d, AdapterKey) as string ?? "", Form = (Value(d, FormKey) as int?) ?? 1, Current = x == id });
                }
                s.Outputs = s.Outputs.OrderBy(x => x.Kind + x.Name).ToList(); // the order stays when another one is chosen
                if (now == null) return;
                SystemState.Loud(out s.Volume, out s.Muted);
                Each(now, (key, exe, system, title, pid, v) =>
                {
                    if (s.Voices.Any(o => o.Key == key)) return;
                    float f; bool m; v.GetMasterVolume(out f); v.GetMute(out m);
                    s.Voices.Add(new Voice { Key = key, Exe = exe, System = system, Name = system ? "系统声音" : NameOf(exe, title, pid), Volume = (int)Math.Round(f * 100), Muted = m });
                });
                s.Voices = s.Voices.OrderBy(x => !x.System).ThenBy(x => x.Name).ToList();
            });
            return s;
        }

        // One program may have several sounds; they are changed together.
        static void Each(IDevice d, Action<string, string, bool, string, uint, ILoud> use)
        {
            var m = Part<IManager>(d); if (m == null) return;
            ISessions l; m.GetSessionEnumerator(out l); int n; l.GetCount(out n);
            for (int i = 0; i < n; i++)
            {
                object o; l.GetSession(i, out o);
                try
                {
                    var c = (ISession)o; int state; c.GetState(out state); if (state == 2) continue; // ended
                    uint pid; c.GetProcessId(out pid); bool system = c.IsSystemSounds() == 0;
                    string exe = system ? null : PathOf(pid); if (!system && exe == null) continue;
                    string title; c.GetDisplayName(out title);
                    use(system ? "system" : exe.ToLowerInvariant(), exe, system, title, pid, (ILoud)o);
                }
                finally { Marshal.ReleaseComObject(o); }
            }
            Marshal.ReleaseComObject(l);
        }

        // The programs that can be heard just now. One that is muted counts as long as its sound runs.
        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMeter { void GetPeakValue(out float v); }
        public static HashSet<string> Heard()
        {
            var r = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            With(e =>
            {
                foreach (var d in All(e, 0, 1)) Each(d, (key, exe, system, title, pid, v) =>
                {
                    if (system) return; int state; ((ISession)v).GetState(out state); if (state != 1) return; float peak, loud; bool mute; ((IMeter)v).GetPeakValue(out peak); v.GetMasterVolume(out loud); v.GetMute(out mute);
                    if (peak > 0.00001f || mute || loud == 0) r.Add(Path.GetFileNameWithoutExtension(exe));
                });
            });
            return r;
        }

        static string PathOf(uint pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return null;
            try { var s = new StringBuilder(1000); int n = 1000; return QueryFullProcessImageName(h, 0, s, ref n) ? s.ToString() : null; } finally { CloseHandle(h); }
        }
        static string NameOf(string exe, string title, uint pid)
        {
            if (!string.IsNullOrEmpty(title) && title[0] != '@') return title;
            return Named.Of(exe, pid);
        }

        // With mute null the volume is set, otherwise only the muting.
        public static void Set(string key, int volume, bool? mute)
        {
            With(e =>
            {
                IDevice d; if (e.GetDefaultAudioEndpoint(0, 1, out d) != 0) return;
                Each(d, (k, exe, system, title, pid, v) =>
                {
                    if (k != key) return;
                    var g = Guid.Empty;
                    if (mute == null) { v.SetMasterVolume(volume / 100f, ref g); if (volume > 0) v.SetMute(false, ref g); } else v.SetMute(mute.Value, ref g);
                });
            });
        }

        public static bool Use(string id)
        {
            var c = new PolicyClient(); bool ok = true;
            try { for (int role = 0; role < 3; role++) ok &= ((IPolicy)c).SetDefaultEndpoint(id, role) == 0; } finally { Marshal.ReleaseComObject(c); }
            return ok;
        }

        // A paired headset hangs off an audio filter of the Bluetooth driver, which can be asked to connect it or let it go
        // (the way of Atrium, github.com/wynter-yaxley/atrium-desktop, MIT). With act null it only tells whether there is one.
        public static bool Headset(Guid container, bool? act)
        {
            bool any = false; var ask = new List<IKsControl>();
            With(e =>
            {
                var done = new HashSet<string>();
                foreach (var d in All(e, 2, 1 | 8))
                {
                    if (!container.Equals(Value(d, ContainerKey))) continue;
                    var t = Part<IDeviceTopology>(d); IConnector c; string id;
                    if (t == null || t.GetConnector(0, out c) != 0 || c.GetDeviceIdConnectedTo(out id) != 0 || id == null) continue;
                    if (id.IndexOf("BTH", StringComparison.OrdinalIgnoreCase) < 0 || !done.Add(id)) continue;
                    if (act == null) { any = true; continue; }
                    IDevice filter; e.GetDevice(id, out filter); var ks = Part<IKsControl>(filter); if (ks != null) ask.Add(ks);
                }
            });
            // Connecting may take seconds. Everything else about sound can be asked meanwhile.
            foreach (var ks in ask)
            {
                    var p = new PROPERTY { Set = new Guid("7fa06c40-b8f6-4c7e-8556-e8c33a12e54d"), Id = act.Value ? 0 : 1, Flags = 1 }; int n;
                    any |= ks.KsProperty(ref p, Marshal.SizeOf(typeof(PROPERTY)), IntPtr.Zero, 0, out n) >= 0;
            }
            return any;
        }

        // Which headsets can be heard right now. The radio link says little: it stays for a while after the sound has gone, and it is
        // there before the sound comes.
        public static Dictionary<Guid, bool> Live()
        {
            var r = new Dictionary<Guid, bool>();
            With(e =>
            {
                foreach (var d in All(e, 2, 1 | 8))
                {
                    var box = Value(d, ContainerKey) as Guid?; if (box == null) continue;
                    int s; d.GetState(out s); bool on; r.TryGetValue(box.Value, out on); r[box.Value] = on || s == 1;
                }
            });
            return r;
        }
    }
}
