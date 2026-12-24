using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;

namespace EdgeDock
{
    // A screen that is in use. Built-in panels are dimmed through Windows, external ones
    // by commands over the video cable (DDC/CI), which not every monitor understands.
    public class Display
    {
        public string Id, Name = ""; public int Brightness = -1; public bool BuiltIn; public string Place = ""; // -1: cannot be set from here
        internal IntPtr Monitor; int Slot; bool Main;
        readonly Newest queue = new Newest();

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PHYSICAL { public IntPtr h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string name; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct INFO { public int cb; public Native.RECT all, work; public int flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string device; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVICE
        {
            public int cb; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string text; public int flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string key;
        }
        delegate bool Each(IntPtr m, IntPtr dc, IntPtr r, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr r, Each p, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr m, ref INFO i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string d, int i, ref DEVICE v, int f);
        [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr m, out int n);
        [DllImport("dxva2.dll", CharSet = CharSet.Unicode)] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr m, int n, [Out] PHYSICAL[] a);
        [DllImport("dxva2.dll")] static extern bool GetMonitorBrightness(IntPtr h, out uint min, out uint now, out uint max);
        [DllImport("dxva2.dll")] static extern bool SetMonitorBrightness(IntPtr h, uint v);
        [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitor(IntPtr h);

        class Known { public int Value; public uint Min, Max; public DateTime Read; }
        // Asking a monitor takes a while, so its answer is kept for half a minute.
        static readonly Dictionary<string, Known> known = new Dictionary<string, Known>();
        static readonly Dictionary<string, Display> all = new Dictionary<string, Display>(); // the same object each time, for its queue

        public static List<Display> Read()
        {
            var levels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Wmi("SELECT InstanceName, CurrentBrightness FROM WmiMonitorBrightness", m => levels[(string)m["InstanceName"]] = Convert.ToInt32(m["CurrentBrightness"]));
            Wmi("SELECT InstanceName, UserFriendlyName FROM WmiMonitorID", m =>
            {
                var c = m["UserFriendlyName"] as ushort[];
                if (c != null) names[(string)m["InstanceName"]] = new string(c.TakeWhile(x => x != 0).Select(x => (char)x).ToArray()).Trim();
            });

            var res = new List<Display>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, dc, r, l) =>
            {
                var i = new INFO { cb = Marshal.SizeOf(typeof(INFO)) };
                if (!GetMonitorInfo(h, ref i)) return true;
                var v = new DEVICE { cb = Marshal.SizeOf(typeof(DEVICE)) };
                bool first = (i.flags & 1) != 0;
                for (int j = 0; EnumDisplayDevices(i.device, j, ref v, 1); j++, v = new DEVICE { cb = Marshal.SizeOf(typeof(DEVICE)) }) // several when they mirror each other
                {
                if ((v.flags & 1) == 0) continue;
                // \\?\DISPLAY#ABC123#5&1&0&UID257#{…} is called DISPLAY\ABC123\5&1&0&UID257_0 by WMI.
                var p = v.id.Split('#');
                string id = p.Length > 2 ? "DISPLAY\\" + p[1] + "\\" + p[2] + "_0" : i.device;
                Display d;
                lock (all) if (!all.TryGetValue(id, out d)) all[id] = d = new Display { Id = id };
                d.Monitor = h; d.Slot = j; d.Main = first;
                string n; if (names.TryGetValue(id, out n)) d.Name = n;
                int b; d.BuiltIn = levels.TryGetValue(id, out b);
                d.Brightness = d.BuiltIn ? b : d.Ask();
                res.Add(d);
                }
                return true;
            }, IntPtr.Zero);
            bool apart = res.Select(d => d.Monitor).Distinct().Count() > 1;
            foreach (var d in res) d.Place = !apart ? "" : d.Main ? "主屏" : "副屏";
            return res.OrderBy(d => !d.Main).ToList();
        }

        static void Wmi(string query, Action<ManagementObject> each)
        {
            try { using (var q = new ManagementObjectSearcher(@"root\wmi", query)) foreach (ManagementObject m in q.Get()) each(m); }
            catch (ManagementException) { } // no screen of this kind
            catch (COMException) { }
        }

        // One cable command at a time: monitors get confused by overlapping ones.
        static readonly object cable = new object();
        T With<T>(Func<IntPtr, T> use, T none)
        {
            lock (cable)
            {
                int n;
                if (!GetNumberOfPhysicalMonitorsFromHMONITOR(Monitor, out n) || n == 0) return none;
                var a = new PHYSICAL[n];
                if (!GetPhysicalMonitorsFromHMONITOR(Monitor, n, a)) return none;
                // Mirrored screens share one list; the one that answered last time comes first.
                try { T r = none; foreach (var x in a.Skip(Slot).Concat(a.Take(Slot))) { r = use(x.h); if (!Equals(r, none) && !(r is Known && (r as Known).Value < 0)) break; } return r; } finally { foreach (var x in a) DestroyPhysicalMonitor(x.h); }
            }
        }

        int Ask()
        {
            Known k;
            lock (known) if (known.TryGetValue(Id, out k) && (DateTime.Now - k.Read).TotalSeconds < 30) return k.Value;
            k = With(h =>
            {
                for (int i = 0; i < 3; i++) // the first question after a pause is sometimes lost
                {
                    uint min, now, max;
                    if (GetMonitorBrightness(h, out min, out now, out max) && max > min) return new Known { Min = min, Max = max, Value = (int)Math.Round((now - (double)min) * 100 / (max - min)) };
                    Thread.Sleep(60);
                }
                return new Known { Value = -1 };
            }, new Known { Value = -1 });
            k.Read = DateTime.Now;
            lock (known) known[Id] = k;
            return k.Value;
        }

        public void Set(int v)
        {
            v = Math.Max(0, Math.Min(100, v)); Brightness = v;
            Known k = null;
            if (!BuiltIn) lock (known) if (known.TryGetValue(Id, out k)) { k.Value = v; k.Read = DateTime.Now; }
            queue.Post(() =>
            {
                if (BuiltIn) { Wmi("SELECT * FROM WmiMonitorBrightnessMethods", m => { if (string.Equals((string)m["InstanceName"], Id, StringComparison.OrdinalIgnoreCase)) m.InvokeMethod("WmiSetBrightness", new object[] { 0u, (byte)v }); }); return; }
                if (k == null || k.Max <= k.Min) return;
                uint to = k.Min + (uint)Math.Round((k.Max - k.Min) * v / 100.0);
                With(h => SetMonitorBrightness(h, to) || (Pause() && SetMonitorBrightness(h, to)), false);
                Pause(); // the standard asks for 50 ms between commands
            });
        }
        static bool Pause() { Thread.Sleep(50); return true; }
    }
}
