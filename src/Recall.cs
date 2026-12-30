using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace EdgeDock
{
    // Closed with the cross many programs only hide and go on beside the clock. Started once more they do not come back but begin
    // a second time, and want to be logged in to anew. So the one that is running is called back first.
    static class Recall
    {
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int how);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr part, IntPtr region, int how);
        delegate bool Each(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(Each e, IntPtr l);

        // The windows each program was seen with, the latest first. Among its hidden ones nobody could tell which is meant.
        static readonly ConcurrentDictionary<string, List<IntPtr>> had = new ConcurrentDictionary<string, List<IntPtr>>(StringComparer.OrdinalIgnoreCase);
        public static void Saw(string exe, IntPtr h)
        {
            if (string.IsNullOrEmpty(exe)) return; var l = had.GetOrAdd(exe, k => new List<IntPtr>());
            lock (l) { if (l.Count > 0 && l[0] == h) return; l.Remove(h); l.Insert(0, h); if (l.Count > 6) l.RemoveAt(6); }
        }

        static uint Pid(IntPtr h) { uint p; Native.GetWindowThreadProcessId(h, out p); return p; }
        static bool Is(uint pid, string exe, string aumid) { return pid != 0 && (string.IsNullOrEmpty(aumid) ? !string.IsNullOrEmpty(exe) && Named.Same(Named.PathOf(pid), exe) : Named.AumidOf(pid) == aumid); }
        static HashSet<IntPtr> Open(string exe, string aumid)
        {
            var l = new HashSet<IntPtr>(); var own = new Dictionary<uint, bool>();
            EnumWindows((h, x) =>
            {
                if (!Native.IsWindowVisible(h) || GetWindowTextLength(h) == 0 || (Native.GetWindowLong(h, -20) & 0x80) != 0) return true;
                uint p = Pid(h); bool mine; if (!own.TryGetValue(p, out mine)) own[p] = mine = Is(p, exe, aumid); if (mine) l.Add(h); return true;
            }, IntPtr.Zero);
            return l;
        }
        static DateTime Born(uint pid) { try { using (var p = System.Diagnostics.Process.GetProcessById((int)pid)) return p.StartTime; } catch (Exception) { return DateTime.MaxValue; } }
        static List<IntPtr> Kept(string exe, string aumid)
        {
            var l = new List<IntPtr>(); foreach (var x in had.Values) lock (x) l.AddRange(x);
            return l.Where(h => Native.IsWindow(h) && !Native.IsWindowVisible(h) && Is(Pid(h), exe, aumid)).ToList();
        }
        // A browser is not called back: it opens the page it is asked for.
        static bool Fits(string exe, string aumid) { return !string.IsNullOrEmpty(aumid) || !string.IsNullOrEmpty(exe) && exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !Scanner.IsBrowser(exe); }

        // True: a window of it has come. Takes up to three seconds, so never on the thread of the panel.
        public static bool Back(string exe, string aumid)
        {
            if (!Fits(exe, aumid)) return false;
            var kept = Kept(exe, aumid); var known = new HashSet<uint>(kept.Select(Pid));
            // With several running the one whose window was seen counts, else the one that has been there longest.
            var icon = Tray.Icons().Where(i => !i.Silent && Is(Pid(i.Window), exe, aumid)).OrderBy(i => known.Contains(Pid(i.Window)) ? 0 : 1).ThenBy(i => Born(Pid(i.Window))).FirstOrDefault();
            if (icon == null && kept.Count == 0) return false;
            var before = Open(exe, aumid); string own = icon == null ? null : Tray.ExeOf(icon); var small = own == null ? null : Tray.Seen(own);
            Func<int, bool> came = ms =>
            {
                for (int n = 0; n < ms; n += 50) { Thread.Sleep(50); var h = Open(exe, aumid).FirstOrDefault(x => !before.Contains(x)); if (h != IntPtr.Zero) { Native.Activate(h); return true; } }
                return false;
            };
            if (icon != null) { Tray.Click(icon, false, false); if (came(1500)) return true; }
            Func<bool> twice = () => { if (icon == null || !small.SetEquals(Tray.Seen(own))) return false; Tray.Click(icon, false, true); return came(900); }; // some want it twice; not when a menu has opened
#if WIN7
            if (twice()) return true; // shown by somebody else, some stay an empty grey frame there: only when nothing else helps
#endif
            foreach (var h in kept.Take(1)) { ShowWindowAsync(h, 5); if (came(700)) { RedrawWindow(h, IntPtr.Zero, IntPtr.Zero, 0x485); return true; } }
#if !WIN7
            if (twice()) return true;
#endif
            return false;
        }

        // For a click in the panel: calls it back, or does what starts it.
        public static void Or(string exe, string aumid, Action start)
        {
            var ui = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            Task.Run(() => { bool back = false; try { back = Back(exe, aumid); } catch (Exception e) { Util.Log(e); } if (!back) ui.BeginInvoke(start); });
        }
    }
}
