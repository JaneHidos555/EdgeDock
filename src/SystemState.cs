using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32;
#if !WIN7
using Windows.Devices.Radios;
using Windows.Networking.Connectivity;
#endif

namespace EdgeDock
{
#if WIN7
    public enum RadioKind { WiFi, Bluetooth } // no switches for these in Windows 7
#endif
    // What the control center shows. -1 means: this computer does not have it.
    public class SystemState
    {
        public int Wifi = -1, Bluetooth = -1, Battery = -1, Volume = -1; // radios: 0 off, 1 on
        public string Network; public bool Charging, Saver, Muted, DarkMode, IconsHidden;

        public string Levels = ""; // tells whether something about the screens has changed
        public List<Display> Displays { get; private set; }
        public SystemState() { Displays = new List<Display>(); }

        [StructLayout(LayoutKind.Sequential)] struct POWER { public byte ac, flag, percent, saver; public int left, full; }
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out POWER p);

        public static async Task<SystemState> Read()
        {
            var s = new SystemState();
            await Task.Run(() =>
            {
                POWER p;
                if (GetSystemPowerStatus(out p)) { if ((p.flag & 128) == 0 && p.percent <= 100) s.Battery = p.percent; s.Charging = p.ac == 1; s.Saver = p.saver == 1; }
                s.DarkMode = Reg(@"Themes\Personalize", "AppsUseLightTheme", 1) == 0;
                s.IconsHidden = Reg(@"Explorer\Advanced", "HideIcons", 0) == 1;
                Guard(() => Audio(v => { float f; v.GetMasterVolumeLevelScalar(out f); s.Volume = (int)Math.Round(f * 100); bool m; v.GetMute(out m); s.Muted = m; }));
                Guard(() =>
                {
                    s.Displays = Display.Read();
                    s.Levels = string.Join(",", s.Displays.Select(d => d.Id + "=" + d.Brightness));
                });
#if !WIN7
                Guard(() =>
                {
                    foreach (var c in NetworkInformation.GetConnectionProfiles())
                        if (c.IsWlanConnectionProfile && c.GetNetworkConnectivityLevel() != NetworkConnectivityLevel.None) { s.Network = c.ProfileName; break; }
                });
#endif
            });
#if !WIN7
            try
            {
                foreach (var r in await Media.Wait(Radio.GetRadiosAsync()))
                    if (r.Kind == RadioKind.WiFi) s.Wifi = r.State == RadioState.On ? 1 : 0;
                    else if (r.Kind == RadioKind.Bluetooth) s.Bluetooth = r.State == RadioState.On ? 1 : 0;
            }
            catch (Exception e) { Util.Log(e); }
#endif
            return s;
        }

        static void Guard(Action a)
        {
            try { a(); }
            catch (ManagementException) { } // no display with adjustable brightness
            catch (COMException) { }        // no sound device
            catch (Exception e) { Util.Log(e); }
        }
        const string Base = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\";
        static int Reg(string key, string name, int standard) { object v = Registry.GetValue(Base + key, name, standard); return v is int ? (int)v : standard; }

        // ---------- changing things ----------

#if WIN7
        public static Task<bool> SetRadio(RadioKind kind, bool on) { return Task.FromResult(false); }
#else
        public static async Task<bool> SetRadio(RadioKind kind, bool on)
        {
            try
            {
                if (await Media.Wait(Radio.RequestAccessAsync()) != RadioAccessStatus.Allowed) return false;
                foreach (var r in await Media.Wait(Radio.GetRadiosAsync()))
                    if (r.Kind == kind) return await Media.Wait(r.SetStateAsync(on ? RadioState.On : RadioState.Off)) == RadioAccessStatus.Allowed;
            }
            catch (Exception e) { Util.Log(e); }
            return false;
        }
#endif

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, int m, IntPtr w, string l, int f, int ms, out IntPtr r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);

        public static void SetDark(bool dark)
        {
            foreach (string n in new[] { "AppsUseLightTheme", "SystemUsesLightTheme" }) Registry.SetValue(Base + @"Themes\Personalize", n, dark ? 0 : 1, RegistryValueKind.DWord);
            IntPtr r; SendMessageTimeout(new IntPtr(0xFFFF), 0x1A, IntPtr.Zero, "ImmersiveColorSet", 2, 300, out r); // tell the open programs
        }

        // The same command as "Show desktop icons" in the desktop's own menu.
        public static void ToggleIcons()
        {
            IntPtr view = IntPtr.Zero;
            Native.EnumWindows((h, l) => { view = FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null); return view == IntPtr.Zero; }, IntPtr.Zero);
            if (view != IntPtr.Zero) SendMessage(view, 0x111, new IntPtr(0x7402), IntPtr.Zero);
        }

        public static void SetVolume(int v) { Guard(() => Audio(a => { var g = Guid.Empty; a.SetMasterVolumeLevelScalar(v / 100f, ref g); if (v > 0) a.SetMute(false, ref g); })); }
        public static void SetMute(bool m) { Guard(() => Audio(a => { var g = Guid.Empty; a.SetMute(m, ref g); })); }

        // ---------- sound device ----------

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceEnumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices { void EnumAudioEndpoints(int flow, int mask, out IntPtr all); void GetDefaultAudioEndpoint(int flow, int role, out IDevice d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice { void Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IVolume
        {
            void RegisterControlChangeNotify(IntPtr n); void UnregisterControlChangeNotify(IntPtr n); void GetChannelCount(out int n);
            void SetMasterVolumeLevel(float db, ref Guid g); void SetMasterVolumeLevelScalar(float v, ref Guid g);
            void GetMasterVolumeLevel(out float db); void GetMasterVolumeLevelScalar(out float v);
            void SetChannelVolumeLevel(int c, float db, ref Guid g); void SetChannelVolumeLevelScalar(int c, float v, ref Guid g);
            void GetChannelVolumeLevel(int c, out float db); void GetChannelVolumeLevelScalar(int c, out float v);
            void SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g); void GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
        }
        static void Audio(Action<IVolume> use)
        {
            object e = new DeviceEnumerator(), o = null; IDevice d = null;
            try
            {
                ((IDevices)e).GetDefaultAudioEndpoint(0, 1, out d);
                var id = typeof(IVolume).GUID; d.Activate(ref id, 23, IntPtr.Zero, out o);
                use((IVolume)o);
            }
            finally { if (o != null) Marshal.ReleaseComObject(o); if (d != null) Marshal.ReleaseComObject(d); Marshal.ReleaseComObject(e); }
        }
    }

    // Runs the newest request and skips those that a faster mouse has already overtaken.
    public class Newest
    {
        Action next; bool busy;
        public void Post(Action a)
        {
            lock (this) { next = a; if (busy) return; busy = true; }
            Task.Run(() =>
            {
                while (true)
                {
                    Action run;
                    lock (this) { run = next; next = null; if (run == null) { busy = false; return; } }
                    try { run(); } catch (Exception e) { Util.Log(e); }
                }
            });
        }
    }
}
