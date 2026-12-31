#if !WIN7
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading;

namespace EdgeDock
{
    public class Net
    {
        public string Name, Profile; public byte[] Ssid; public int Bars, Auth, Cipher; public bool Secured, On, Can = true;
        public bool Saved { get { return !string.IsNullOrEmpty(Profile); } }
        // Those with one password for everybody can be entered here. A user name, a certificate or the old WEP are left to Windows.
        public bool Simple { get { return !Secured || Auth == 10 || Auth == 4 || Auth == 7 || Auth == 9; } }
        public bool NeedsKey { get { return Secured && Auth != 10; } }
    }
    public class WifiState { public bool Denied; public List<Net> Nets = new List<Net>(); }

    // The networks around, as Windows knows them.
    public static class Wlan
    {
        [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(uint version, IntPtr r, out uint got, out IntPtr h);
        [DllImport("wlanapi.dll")] static extern int WlanCloseHandle(IntPtr h, IntPtr r);
        [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr p);
        [DllImport("wlanapi.dll")] static extern int WlanEnumInterfaces(IntPtr h, IntPtr r, out IntPtr list);
        [DllImport("wlanapi.dll")] static extern int WlanGetAvailableNetworkList(IntPtr h, ref Guid g, uint flags, IntPtr r, out IntPtr list);
        [DllImport("wlanapi.dll")] static extern int WlanScan(IntPtr h, ref Guid g, IntPtr ssid, IntPtr ie, IntPtr r);
        [DllImport("wlanapi.dll")] static extern int WlanConnect(IntPtr h, ref Guid g, ref PARAMS p, IntPtr r);
        [DllImport("wlanapi.dll")] static extern int WlanDisconnect(IntPtr h, ref Guid g, IntPtr r);
        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] static extern int WlanSetProfile(IntPtr h, ref Guid g, uint flags, string xml, string rights, bool over, IntPtr r, out uint reason);
        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] static extern int WlanGetProfile(IntPtr h, ref Guid g, string name, IntPtr r, out IntPtr xml, ref uint flags, out uint access);
        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] static extern int WlanDeleteProfile(IntPtr h, ref Guid g, string name, IntPtr r);
        delegate void Heard(IntPtr data, IntPtr context);
        [DllImport("wlanapi.dll")] static extern int WlanRegisterNotification(IntPtr h, uint source, bool once, Heard f, IntPtr context, IntPtr r, IntPtr before);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct PARAMS { public int Mode; [MarshalAs(UnmanagedType.LPWStr)] public string Profile; public IntPtr Ssid, Bssids; public int Type; public uint Flags; }

        const int NoRight = 5;
        // What the page asks; another source can be put in to try the page out.
        internal static Func<WifiState> Look = Read; internal static Func<Net, string, string> Enter = Connect;

        static T With<T>(Func<IntPtr, Guid, T> f, T none)
        {
            uint v; IntPtr h, l; if (WlanOpenHandle(2, IntPtr.Zero, out v, out h) != 0) return none;
            try
            {
                if (WlanEnumInterfaces(h, IntPtr.Zero, out l) != 0) return none;
                var g = Guid.Empty;
                try
                {
                    // With several of them the one that is connected.
                    int n = Marshal.ReadInt32(l); for (int i = 0; i < n; i++) { int at = 8 + i * 532; if (g != Guid.Empty && Marshal.ReadInt32(l, at + 528) != 1) continue; var b = new byte[16]; Marshal.Copy(IntPtr.Add(l, at), b, 0, 16); g = new Guid(b); }
                }
                finally { WlanFreeMemory(l); }
                return g == Guid.Empty ? none : f(h, g);
            }
            finally { WlanCloseHandle(h, IntPtr.Zero); }
        }

        public static WifiState Read()
        {
            return With((h, g) =>
            {
                var s = new WifiState(); IntPtr l; int r = WlanGetAvailableNetworkList(h, ref g, 0, IntPtr.Zero, out l);
                if (r != 0) { s.Denied = r == NoRight; return s; }
                try { s.Nets = Sorted(Parse(l)); } finally { WlanFreeMemory(l); }
                return s;
            }, new WifiState());
        }
        internal static List<Net> Parse(IntPtr l)
        {
            var all = new List<Net>(); int n = Marshal.ReadInt32(l);
            for (int i = 0; i < n; i++)
            {
                var p = IntPtr.Add(l, 8 + i * 628); int len = Marshal.ReadInt32(p, 512); if (len <= 0 || len > 32) continue; // it does not tell its name
                var b = new byte[len]; Marshal.Copy(IntPtr.Add(p, 516), b, 0, len); if (b.All(x => x == 0)) continue;
                int quality = Marshal.ReadInt32(p, 604);
                all.Add(new Net { Profile = Marshal.PtrToStringUni(p), Ssid = b, Name = NameOf(b), Can = Marshal.ReadInt32(p, 556) != 0, Bars = quality > 75 ? 4 : quality > 50 ? 3 : quality > 25 ? 2 : 1, Secured = Marshal.ReadInt32(p, 608) != 0, Auth = Marshal.ReadInt32(p, 612), Cipher = Marshal.ReadInt32(p, 616), On = (Marshal.ReadInt32(p, 620) & 1) != 0 });
            }
            return all;
        }
        static string NameOf(byte[] b) { try { return new UTF8Encoding(false, true).GetString(b); } catch (ArgumentException) { return Encoding.GetEncoding(936).GetString(b); } } // older routers with a Chinese name
        // The same name is listed several times: once for what is saved, once for what is in the air.
        internal static List<Net> Sorted(List<Net> all)
        {
            return all.GroupBy(x => x.Name).Select(g => { var x = g.OrderByDescending(y => y.On).ThenByDescending(y => y.Saved).ThenByDescending(y => y.Bars).First(); x.Bars = g.Max(y => y.Bars); return x; })
                .OrderByDescending(x => x.On).ThenByDescending(x => x.Saved).ThenByDescending(x => x.Bars).ThenBy(x => x.Name, StringComparer.CurrentCulture).ToList();
        }
        // Those that were used before. Windows tells them to everybody, unlike the ones around, for which it wants to be asked about the location.
        [DllImport("wlanapi.dll")] static extern int WlanGetProfileList(IntPtr h, ref Guid g, IntPtr r, out IntPtr list);
        public static List<Net> Known(string now)
        {
            var all = With((h, g) =>
            {
                var r = new List<Net>(); IntPtr l; if (WlanGetProfileList(h, ref g, IntPtr.Zero, out l) != 0) return r;
                try { int n = Marshal.ReadInt32(l); for (int i = 0; i < n; i++) { string s = Marshal.PtrToStringUni(IntPtr.Add(l, 8 + i * 516)); r.Add(new Net { Name = s, Profile = s, Ssid = Encoding.UTF8.GetBytes(s), Bars = 4, Secured = true, On = s == now }); } } finally { WlanFreeMemory(l); }
                return r;
            }, new List<Net>());
            if (now != null && !all.Any(x => x.On)) all.Add(new Net { Name = now, Ssid = Encoding.UTF8.GetBytes(now), Bars = 4, Secured = true, On = true });
            return all.OrderByDescending(x => x.On).ToList(); // otherwise as Windows prefers them
        }
        public static void Scan() { With((h, g) => WlanScan(h, ref g, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero), 0); }
        public static void Disconnect() { With((h, g) => WlanDisconnect(h, ref g, IntPtr.Zero), 0); }
        public static bool Forget(string profile) { return With((h, g) => WlanDeleteProfile(h, ref g, profile, IntPtr.Zero), 1) == 0; }

        internal static string Describe(Net n, string key)
        {
            string auth = !n.Secured ? "open" : n.Auth == 10 ? "OWE" : n.Auth == 9 ? "WPA3SAE" : n.Auth == 4 ? "WPAPSK" : "WPA2PSK", how = !n.Secured ? "none" : n.Cipher == 2 ? "TKIP" : "AES";
            bool raw = key != null && key.Length == 64 && n.Auth != 9;
            return "<?xml version=\"1.0\"?><WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\"><name>" + SecurityElement.Escape(n.Name) + "</name><SSIDConfig><SSID><hex>" + string.Concat(n.Ssid.Select(x => x.ToString("X2"))) + "</hex></SSID></SSIDConfig><connectionType>ESS</connectionType><connectionMode>auto</connectionMode><MSM><security><authEncryption><authentication>"
                + auth + "</authentication><encryption>" + how + "</encryption><useOneX>false</useOneX></authEncryption>" + (key == null ? "" : "<sharedKey><keyType>" + (raw ? "networkKey" : "passPhrase") + "</keyType><protected>false</protected><keyMaterial>" + SecurityElement.Escape(key) + "</keyMaterial></sharedKey>") + "</security></MSM></WLANProfile>";
        }

        // Waits until it is in, or not. Null when it worked. What was saved before stays as it was if it did not.
        public static string Connect(Net n, string key)
        {
            return With((h, g) =>
            {
                string name = n.Profile, before = null; bool made = false; uint why, flags = 0, access;
                if (!n.Saved || key != null)
                {
                    IntPtr old; if (n.Saved && WlanGetProfile(h, ref g, n.Profile, IntPtr.Zero, out old, ref flags, out access) == 0) { before = Marshal.PtrToStringUni(old); WlanFreeMemory(old); }
                    string xml = Describe(n, key); int r = WlanSetProfile(h, ref g, flags & 2, xml, null, true, IntPtr.Zero, out why); if (r == NoRight) r = WlanSetProfile(h, ref g, 2, xml, null, true, IntPtr.Zero, out why); // only for this user
                    if (r != 0) return key != null ? "这个密码不能用，检查一下" : "没连上"; name = n.Name; made = true;
                }
                var done = new ManualResetEvent(false); bool ok = false;
                Heard f = (d, c) =>
                {
                    int code = Marshal.ReadInt32(d, 4); if (code != 10 && code != 11) return; var x = Marshal.ReadIntPtr(d, 32); if (x == IntPtr.Zero || Marshal.PtrToStringUni(IntPtr.Add(x, 4)) != name) return;
                    ok = code == 10 && Marshal.ReadInt32(x, 560) == 0; done.Set();
                };
                WlanRegisterNotification(h, 8, false, f, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                var p = new PARAMS { Mode = 0, Profile = name, Type = 1 }; bool sent = WlanConnect(h, ref g, ref p, IntPtr.Zero) == 0, came = false; for (int i = 0; sent && !came && i < 50; i++) { came = done.WaitOne(500); if (!came && i > 2 && SystemState.NetworkName() == name) ok = came = true; } // in case nobody says so
                WlanRegisterNotification(h, 0, false, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); GC.KeepAlive(f);
                if (ok) return null;
                if (made) { if (before != null) WlanSetProfile(h, ref g, flags & 2, before, null, true, IntPtr.Zero, out why); else WlanDeleteProfile(h, ref g, name, IntPtr.Zero); }
                return key != null && came ? "没连上，看看密码对不对" : "没连上，可能离得太远";
            }, "这台电脑没有 Wi-Fi");
        }
    }
}
#endif
