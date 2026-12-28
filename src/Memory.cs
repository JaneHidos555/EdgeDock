using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace EdgeDock
{
    // Gives memory back that programs hold but do not use, as Mem Reduct does. The everyday way needs no special rights; the
    // thorough one also empties what Windows itself keeps, and Windows asks for permission before it.
    public static class Memory
    {
        [StructLayout(LayoutKind.Sequential)] struct STATUS { public int size, load; public ulong all, free, pageAll, pageFree, c, d, e; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref STATUS m);
        [StructLayout(LayoutKind.Sequential)] struct PERF { public int size; public IntPtr commit, limit, peak, phys, avail, cache, kernel, paged, nonpaged, page; public int handles, processes, threads; }
        [DllImport("psapi.dll")] static extern bool GetPerformanceInfo(out PERF p, int size);
        [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr p);
        [DllImport("ntdll.dll")] static extern int NtSetSystemInformation(int kind, ref int value, int size);
        [DllImport("ntdll.dll")] static extern int NtSetSystemInformation(int kind, IntPtr value, int size);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetSystemFileCacheSize(IntPtr min, IntPtr max, int flags);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr p, int access, out IntPtr token);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValue(string system, string name, out long id);
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct RIGHT { public int count; public long id; public int attr; }
        [DllImport("advapi32.dll")] static extern bool AdjustTokenPrivileges(IntPtr token, bool off, ref RIGHT r, int size, IntPtr old, IntPtr len);

        public class State { public double All, Used, PageAll, PageUsed, Cache; public int Load; }
        public static State Read()
        {
            var m = new STATUS { size = Marshal.SizeOf(typeof(STATUS)) }; GlobalMemoryStatusEx(ref m); PERF p; GetPerformanceInfo(out p, Marshal.SizeOf(typeof(PERF))); const double G = 1 << 30;
            return new State { All = m.all / G, Used = (m.all - m.free) / G, PageAll = m.pageAll / G, PageUsed = (m.pageAll - m.pageFree) / G, Cache = p.cache.ToInt64() * (double)p.page.ToInt64() / G, Load = m.load };
        }

        // The one in front is being used right now: it is left alone.
        public static void Sweep()
        {
            uint front; Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out front); string busy = Named.PathOf(front); int me = Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    if (p.Id <= 4 || p.Id == me || busy != null && string.Equals(Named.PathOf((uint)p.Id), busy, StringComparison.OrdinalIgnoreCase)) continue;
                    IntPtr h = Native.OpenProcess(0x1100, false, (uint)p.Id); if (h == IntPtr.Zero) continue; // of the system, or of an administrator
                    try { EmptyWorkingSet(h); } finally { Native.CloseHandle(h); }
                }
        }

        const string Word = "--clean-memory";
        // The program is started once more, with the rights for it, does this and ends.
        public static bool Handle(string[] args)
        {
            if (args.Length < 2 || args[1] != Word) return false;
            foreach (string r in new[] { "SeProfileSingleProcessPrivilege", "SeIncreaseQuotaPrivilege", "SeDebugPrivilege" }) Allow(r);
            int empty = 2, low = 5; NtSetSystemInformation(80, ref empty, 4);          // what the programs hold
            SetSystemFileCacheSize(new IntPtr(-1), new IntPtr(-1), 0);                  // files Windows has read
            NtSetSystemInformation(80, ref low, 4);                                     // kept in case somebody needs it again, but nobody has
            NtSetSystemInformation(155, IntPtr.Zero, 0);                                // the registry (8.1 and later)
            return true;
        }
        static void Allow(string name)
        {
            IntPtr t; if (!OpenProcessToken(new IntPtr(-1), 0x28, out t)) return;
            try { var r = new RIGHT { count = 1, attr = 2 }; if (LookupPrivilegeValue(null, name, out r.id)) AdjustTokenPrivileges(t, false, ref r, 0, IntPtr.Zero, IntPtr.Zero); } finally { Native.CloseHandle(t); }
        }

        // How much was gained in GB; below zero: the permission was not given.
        public static async Task<double> Clean(bool deep)
        {
            double was = Read().Used;
            bool went = await Task.Run(() =>
            {
                if (!deep) { Sweep(); return true; }
                try { using (var p = Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, Word) { UseShellExecute = true, Verb = "runas" })) return p != null && p.WaitForExit(30000); }
                catch (System.ComponentModel.Win32Exception) { return false; }
            });
            if (!went) return -1;
            await Task.Delay(600); return Math.Max(0, was - Read().Used);
        }
        public static string Size(double g) { return g >= 1 ? g.ToString("0.0") + " GB" : Math.Round(g * 1024) + " MB"; }
    }

    public partial class PanelWindow
    {
        DispatcherTimer sweeper; DateTime cleanedAt = DateTime.UtcNow;

        void MemoryMenu(UIElement at)
        {
            var m = Menu(); var s = Memory.Read(); var c = Store.C;
            var box = new StackPanel { Width = 214, Margin = new Thickness(0, 2, 0, 3) }; Action fill = () =>
            {
                box.Children.Clear();
                foreach (var x in new[] { Tuple.Create("物理内存", s.Used, s.All), Tuple.Create("虚拟内存", s.PageUsed, s.PageAll), Tuple.Create("系统缓存", s.Cache, 0.0) })
                {
                    var d = new DockPanel { Margin = new Thickness(0, box.Children.Count == 0 ? 0 : 7, 0, 0) }; var n = Ui.Text(x.Item3 > 0 ? x.Item2.ToString("0.0") + " / " + x.Item3.ToString("0.0") + " GB" : Memory.Size(x.Item2), 12, Theme.Text, true); DockPanel.SetDock(n, Dock.Right);
                    d.Children.Add(n); d.Children.Add(Ui.Text(x.Item1, 12, Theme.Sub)); box.Children.Add(d); if (x.Item3 <= 0) continue;
                    double part = Math.Max(0, Math.Min(1, x.Item2 / x.Item3));
                    box.Children.Add(new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Background = Theme.Track, Margin = new Thickness(0, 4, 0, 0), Child = new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Background = Theme.Accent, HorizontalAlignment = HorizontalAlignment.Left, Width = 214 * part } });
                }
            };
            fill(); m.Items.Add(new MenuItem { Header = box, IsHitTestVisible = false, Focusable = false });
            Func<string, bool, MenuItem> clean = (name, deep) =>
            {
                var i = new MenuItem { Header = name, StaysOpenOnClick = true, Tag = deep ? "deep" : "clean" }; bool on = false;
                i.Click += async (z, e) =>
                {
                    if (on) return; on = true; i.Header = "正在清理…"; double got = await Memory.Clean(deep); cleanedAt = DateTime.UtcNow;
                    s = Memory.Read(); fill(); ReadLoad(); i.Header = got < 0 ? "没有清理：没得到允许" : got < 0.02 ? "已经很干净了" : "释放了 " + Memory.Size(got); await Task.Delay(2500); i.Header = name; on = false;
                };
                return i;
            };
            m.Items.Add(clean("清理内存", false)); m.Items.Add(clean("深度清理（要管理员确认）", true));
            var auto = Ui.Item("自动清理", null); Action<string, int, int> way = (name, full, every) => auto.Items.Add(Ui.Item(name, () => { c.CleanAt = full; c.CleanEvery = every; Store.Save(); StartSweeper(); }, c.CleanAt == full && c.CleanEvery == every));
            way("关", 0, 0); way("占用到 80% 时", 80, 0); way("占用到 90% 时", 90, 0); way("每 30 分钟", 0, 30); way("每 60 分钟", 0, 60); m.Items.Add(auto);
            m.Items.Add(Ui.Item("打开任务管理器", () => { Util.Start("taskmgr.exe"); Leave(); }));
            Pop(m, null);
        }

        // Runs only when it is wanted, and never while a game or a film fills the screen.
        public void StartSweeper()
        {
            bool on = Store.C.CleanAt > 0 || Store.C.CleanEvery > 0;
            if (!on) { if (sweeper != null) sweeper.Stop(); return; }
            if (sweeper == null) { sweeper = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(60) }; sweeper.Tick += (s, e) => Sweeping(); }
            sweeper.Start();
        }
        async void Sweeping()
        {
            var c = Store.C; double since = (DateTime.UtcNow - cleanedAt).TotalMinutes; if (since < 10) return;
            if (!(c.CleanAt > 0 && Memory.Read().Load >= c.CleanAt || c.CleanEvery > 0 && since >= c.CleanEvery)) return;
            if (Native.ForegroundIsFullscreen(System.Windows.Forms.Screen.FromHandle(Native.GetForegroundWindow()).Bounds)) return;
            cleanedAt = DateTime.UtcNow; try { await Memory.Clean(false); } catch (Exception e) { Util.Log(e); }
        }
    }
}
