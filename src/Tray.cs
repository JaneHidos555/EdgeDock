using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WF = System.Windows.Forms;

namespace EdgeDock
{
    public class TrayIcon
    {
        public string Key, Tip = "", App = ""; public IntPtr Window; public uint Id; public int Callback, Version = -1, State; public Guid Guid; // Version: -1 as long as the program has not been heard to name one
        public bool Silent { get { return Callback == 0; } } // is in the taskbar, but has never said how it wants to be told of a click
        public BitmapSource Image; public bool Blank; public int Row; public DateTime Went, Blinks; // when it last disappeared, and when it was last seen to blink
    }

    // Programs announce their notification icons by sending a message to the window of class Shell_TrayWnd.
    // An invisible window of that class, kept in front of Explorer's, hears them first and passes everything on,
    // so the taskbar goes on working and still has all icons when EdgeDock is closed.
    public static class Tray
    {
        delegate IntPtr Proc(IntPtr h, int m, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WNDCLASS { public int style; public Proc proc; public int a, b; public IntPtr inst, icon, cursor, back; public string menu, name; }
        [StructLayout(LayoutKind.Sequential)] struct COPYDATA { public IntPtr kind; public int size; public IntPtr data; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern ushort RegisterClass(ref WNDCLASS c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateWindowEx(int ex, string cls, string title, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, int m, IntPtr w, IntPtr l, int f, int ms, out IntPtr r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SendNotifyMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string s);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetProp(IntPtr h, string n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetProp(IntPtr h, string n, IntPtr v);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr RemoveProp(IntPtr h, string n);
        [DllImport("user32.dll")] static extern bool ChangeWindowMessageFilterEx(IntPtr h, int m, int a, IntPtr s);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(uint pid);
        [DllImport("user32.dll")] static extern bool InSendMessage();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);

        const string Cls = "Shell_TrayWnd", Band = "TaskbandHWND";
        const int WM_COPYDATA = 0x4A;

        static readonly object gate = new object();
        static readonly List<TrayIcon> icons = new List<TrayIcon>();
        // Volume, network, battery and notifications: Windows 11 draws these itself and does not show the old icons.
        static readonly string[] BuiltIn = { "7820ae73", "7820ae74", "7820ae75", "7820ae76" };
        static Proc proc; // must stay alive as long as the window class
        static IntPtr window; static Thread thread; static volatile bool want;
        static string clicked; static DateTime clickedAt; static Native.POINT clickedPoint;
        public static Action Changed;

        public static IntPtr Window { get { return window; } }

        public static List<TrayIcon> Icons()
        {
            uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            lock (gate)
            {
                icons.RemoveAll(i => !Native.IsWindow(i.Window)); // the program ended without tidying up
                return icons.Where(i => { uint pid; Native.GetWindowThreadProcessId(i.Window, out pid); return pid != me && !BuiltIn.Contains(i.Guid.ToString().Substring(0, 8)) && (i.State & 1) == 0 && (i.Image != null || (i.Image = FaceOf(i.Window)) != null); })
                    .OrderBy(i => i.App, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Id).ToList();
            }
        }

        public static void Set(bool on)
        {
            want = on;
            if (!on || thread != null) return;
            thread = new Thread(Run) { IsBackground = true, Name = "tray" }; // not the UI thread: a busy panel must not hold up other programs
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        public static IntPtr Explorer()
        {
            IntPtr h = IntPtr.Zero;
            do h = FindWindowEx(IntPtr.Zero, h, Cls, null); while (h != IntPtr.Zero && !IsReal(h));
            return h;
        }

        // Other programs may have a window like ours; passing messages between two of them would never end.
        public static bool IsReal(IntPtr h)
        {
            uint shell, pid;
            Native.GetWindowThreadProcessId(GetShellWindow(), out shell); Native.GetWindowThreadProcessId(h, out pid);
            return shell != 0 && pid == shell;
        }
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();

        static void Run()
        {
            try
            {
                proc = Handle;
                var c = new WNDCLASS { proc = proc, inst = GetModuleHandle(null), name = Cls };
                if (RegisterClass(ref c) == 0) throw new System.ComponentModel.Win32Exception();
                var t = new WF.Timer { Interval = 500 };
                t.Tick += (s, e) => { try { Keep(); } catch (Exception x) { Util.Log(x); } };
                t.Start(); quick = t; Keep();
                WF.Application.Run();
            }
            catch (Exception e) { Util.Log(e); }
        }

        static void Keep()
        {
            IntPtr real = Explorer();
            // Without Explorer's taskbar there is nobody to pass things on to, and Explorer should not find a rival when it starts.
            if (!want || real == IntPtr.Zero) { Close(); return; }
            if (window == IntPtr.Zero)
            {
                window = CreateWindowEx(0x08000088, Cls, "", unchecked((int)0x80000000), 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
                if (window == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
                ChangeWindowMessageFilterEx(window, WM_COPYDATA, 1, IntPtr.Zero);
                Front();
                // Everybody announces the icons again, as after a restart of Explorer.
                Everybody(RegisterWindowMessage("TaskbarCreated"));
                since = DateTime.UtcNow; compared = 0; if (quick != null) quick.Interval = 30; // they all answer now, and must find this window first
            }
            else if (InUse(real)) { if (!aside) { aside = true; Native.SetWindowPos(window, new IntPtr(1), 0, 0, 0, 0, 0x13); } if (quick != null) quick.Interval = 100; return; }
            else if (aside || FindWindowEx(IntPtr.Zero, IntPtr.Zero, Cls, null) != window)
            {
                // Back again, and what was announced meanwhile is looked for soon.
                Front(); if (aside) { aside = false; looked = true; var soon = DateTime.UtcNow.AddSeconds(listed ? -3 : -11); if (comparedAt > soon) comparedAt = soon; }
            }
            double age = (DateTime.UtcNow - since).TotalSeconds;
            int pace = Native.IsWindowVisible(real) ? 100 : 250; if (age > 5 && quick != null && quick.Interval != pace) quick.Interval = pace; // the taskbar can be seen: the mouse may be on it any moment
            // While somebody is looking at the icons, those of programs started meanwhile are there within seconds.
            bool seen = compared > 1 && looked && (DateTime.UtcNow - comparedAt).TotalSeconds > (listed ? 4 : 12);
            if (seen || (compared < 2 ? age > (compared == 0 ? 3 : 9) : (DateTime.UtcNow - comparedAt).TotalSeconds > 60))
            {
                if (comparing) return; comparing = true; looked = false; comparedAt = DateTime.UtcNow; compared++; bool first = compared == 1;
                System.Threading.Tasks.Task.Run(() => { try { Compare(first); } catch (Exception e) { Util.Log(e); } finally { comparing = false; } }); // asks this very window, so not from here
            }
            IntPtr band = GetProp(real, Band);
            if (GetProp(window, Band) != band) SetProp(window, Band, band);
        }
        // While somebody uses the taskbar itself this window steps behind it. Explorer, and programs that change the taskbar, then talk to
        // the real one directly and never wait for this program.
        static bool aside;
        static readonly string[] Overflow = { "TopLevelWindowForOverflowXamlIsland", "NotifyIconOverflowWindow" };
        static bool InUse(IntPtr real)
        {
            Native.POINT c; Native.GetCursorPos(out c); Func<IntPtr, bool> on = h => { Native.RECT r; return Native.IsWindowVisible(h) && Native.GetWindowRect(h, out r) && c.X >= r.L - 4 && c.X < r.R + 4 && c.Y >= r.T - 4 && c.Y < r.B + 4; };
            if (on(real)) return true; if (Native.IsWindowVisible(real) && Native.GetForegroundWindow() == real) return true;
            for (IntPtr h = IntPtr.Zero; (h = FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero; ) if (on(h)) return true;
            foreach (string n in Overflow) for (IntPtr h = IntPtr.Zero; (h = FindWindowEx(IntPtr.Zero, h, n, null)) != IntPtr.Zero; ) if (Native.IsWindowVisible(h) && !Native.IsCloaked(h)) return true;
            return false;
        }

        // ---------- what was missed ----------

        // An icon announced in the moment Explorer's window was in front again went past this one. Windows 11 keeps a list of all
        // icons there ever were; those that are in the taskbar now but not here are asked for once more, and nobody else is.
        static WF.Timer quick; static DateTime since, comparedAt; static int compared; static volatile bool looked, comparing, listed = true; static HashSet<uint> met; // met: programs seen before, on systems without a list
        public static void Look() { looked = true; }
        static readonly Dictionary<uint, int> asked = new Dictionary<uint, int>();
        [StructLayout(LayoutKind.Sequential)] struct IDENT { public int size; public IntPtr window; public uint id; public Guid guid; }
        [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(ref IDENT i, out Native.RECT r);
        delegate bool Each(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(Each e, IntPtr l);
        static bool There(IntPtr h, uint id, Guid g) { Native.RECT r; var i = new IDENT { window = h, id = id, guid = g }; i.size = Marshal.SizeOf(i); return Shell_NotifyIconGetRect(ref i, out r) == 0; }
        // Also the windows that only receive messages: a call to everybody does not reach them.
        static List<IntPtr> Tops()
        {
            var l = new List<IntPtr>(); EnumWindows((h, x) => { l.Add(h); return true; }, IntPtr.Zero);
            IntPtr m = IntPtr.Zero; for (int n = 0; n < 5000 && (m = FindWindowEx(new IntPtr(-3), m, null, null)) != IntPtr.Zero; n++) l.Add(m);
            return l;
        }

        // Some programs never announce their icon a second time: run as administrator they do not even hear the question. The icon is
        // in the taskbar all the same, so it is shown here with the picture Windows has kept of it, and a click opens the program.
        static void StandIn(IntPtr window, uint id, Guid g, byte[] picture)
        {
            if (window == IntPtr.Zero) return;
            string key = g != Guid.Empty ? g.ToString() : window + "/" + id; BitmapSource face = null;
            if (picture != null && picture.Length > 0) try { using (var s = new MemoryStream(picture)) { var f = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); f.Freeze(); if (!Empty(f)) face = f; } } catch (Exception) { }
            var t = new TrayIcon { Key = key, App = AppOf(window), Window = window, Id = id, Guid = g, Image = face ?? FaceOf(window) }; if (t.Image == null) return;
            lock (gate) { if (Known(key)) return; icons.Add(t); }
            Notify();
        }
        static BitmapSource FaceOf(IntPtr window)
        {
            uint pid; Native.GetWindowThreadProcessId(window, out pid); string exe = Named.PathOf(pid); if (exe == null) return null;
            try { using (var i = System.Drawing.Icon.ExtractAssociatedIcon(exe)) return i == null ? null : Picture(i.Handle); } catch (Exception) { return null; }
        }
        static void DropStandIns()
        {
            List<TrayIcon> l; lock (gate) l = icons.Where(i => i.Silent).ToList();
            foreach (var t in l) if (!(t.Guid != Guid.Empty ? There(IntPtr.Zero, 0, t.Guid) : There(t.Window, t.Id, Guid.Empty))) { lock (gate) icons.Remove(t); Notify(); }
        }
        // Older systems keep no such list. There the usual numbers are tried with each window of the programs that have no icon here.
        static void Search()
        {
            uint shell, me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id; Native.GetWindowThreadProcessId(GetShellWindow(), out shell);
            var has = new HashSet<uint> { shell, me }; lock (gate) foreach (var i in icons) { uint p; Native.GetWindowThreadProcessId(i.Window, out p); has.Add(p); }
            var tops = Tops(); var now = new HashSet<uint>();
            foreach (var g in tops.GroupBy(h => { uint p; Native.GetWindowThreadProcessId(h, out p); return p; }))
            {
                now.Add(g.Key); if (met != null && !met.Contains(g.Key) && !has.Contains(g.Key)) Again(g.Key, g.ToList()); // started meanwhile and not heard of: asked by itself
            }
            met = now;
            foreach (var h in tops)
            {
                uint pid; Native.GetWindowThreadProcessId(h, out pid); if (has.Contains(pid)) continue;
                for (uint id = 0; id < 8; id++) if (There(h, id, Guid.Empty)) { StandIn(h, id, Guid.Empty, null); has.Add(pid); break; }
            }
        }

        static void Compare(bool first)
        {
            using (var all = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings"))
            {
                if (all == null) // older systems: everybody is asked a second time
                {
                    listed = false;
                    if (first) { int m = RegisterWindowMessage("TaskbarCreated"); Everybody(m); IntPtr h = IntPtr.Zero; for (int n = 0; n < 5000 && (h = FindWindowEx(new IntPtr(-3), h, null, null)) != IntPtr.Zero; n++) SendNotifyMessage(h, m, IntPtr.Zero, IntPtr.Zero); }
                    else { DropStandIns(); Search(); }
                    return;
                }
                if (!first) DropStandIns();
                uint shell, me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id; Native.GetWindowThreadProcessId(GetShellWindow(), out shell);
                var apps = Tops().GroupBy(h => { uint p; Native.GetWindowThreadProcessId(h, out p); return p; }).Where(g => g.Key != shell && g.Key != me)
                    .Select(g => new { Pid = g.Key, Name = AppOf(g.First()), Windows = g.ToList() }).Where(a => a.Name.Length > 0).ToLookup(a => a.Name, StringComparer.OrdinalIgnoreCase);
                foreach (string n in all.GetSubKeyNames())
                    using (var k = all.OpenSubKey(n))
                    {
                        string exe = k.GetValue("ExecutablePath") as string; if (string.IsNullOrEmpty(exe)) continue;
                        var from = apps[exe.Substring(exe.LastIndexOf('\\') + 1).Replace(".exe", "")]; if (!from.Any()) continue;
                        Guid g; object uid = k.GetValue("UID");
                        if (Guid.TryParse(k.GetValue("IconGuid") as string, out g))
                        {
                            if (Known(g.ToString()) || !There(IntPtr.Zero, 0, g)) continue;
                            foreach (var a in from) Again(a.Pid, a.Windows);
                            if (!first) { var a = from.FirstOrDefault(x => x.Windows.Any(Native.IsWindowVisible)) ?? from.First(); StandIn(a.Windows[0], 0, g, k.GetValue("IconSnapshot") as byte[]); }
                        }
                        else if (uid != null)
                        {
                            uint id = unchecked((uint)Convert.ToInt64(uid));
                            foreach (var a in from)
                            {
                                IntPtr at = a.Windows.FirstOrDefault(h => !Known(h + "/" + id) && There(h, id, Guid.Empty)); if (at == IntPtr.Zero) continue;
                                Again(a.Pid, a.Windows); if (!first) StandIn(at, id, Guid.Empty, k.GetValue("IconSnapshot") as byte[]);
                            }
                        }
                    }
            }
        }
        static bool Known(string key) { lock (gate) return icons.Any(i => i.Key == key || i.Window + "/" + i.Id == key); }
        static void Again(IntPtr h)
        {
            uint pid; if (h == IntPtr.Zero || Native.GetWindowThreadProcessId(h, out pid) == 0) return;
            Again(pid, Tops().Where(x => { uint p; Native.GetWindowThreadProcessId(x, out p); return p == pid; }).ToList());
        }
        // These reach into Explorer whenever they hear that there is a new taskbar. It has not really been made anew, and Explorer
        // may crash when they do it twice. So everybody hears of it but them.
        static bool Meddles(string app) { return app.StartsWith("TranslucentTB", StringComparison.OrdinalIgnoreCase); }
        static void Everybody(int m)
        {
            bool there = false; foreach (var p in System.Diagnostics.Process.GetProcesses()) using (p) if (Meddles(p.ProcessName)) there = true;
            if (!there) { SendNotifyMessage(new IntPtr(0xFFFF), m, IntPtr.Zero, IntPtr.Zero); return; }
            var skip = new Dictionary<uint, bool>();
            EnumWindows((h, x) =>
            {
                uint p; Native.GetWindowThreadProcessId(h, out p); bool no; if (!skip.TryGetValue(p, out no)) skip[p] = no = Meddles(AppOf(h));
                if (!no) SendNotifyMessage(h, m, IntPtr.Zero, IntPtr.Zero); return true;
            }, IntPtr.Zero);
        }
        static void Again(uint pid, List<IntPtr> windows)
        {
            if (windows.Count > 0 && Meddles(AppOf(windows[0]))) return;
            lock (asked) { int n; asked.TryGetValue(pid, out n); if (n >= 3) return; asked[pid] = n + 1; } // it may not know how to
            int m = RegisterWindowMessage("TaskbarCreated");
            foreach (var h in windows) SendNotifyMessage(h, m, IntPtr.Zero, IntPtr.Zero);
        }

        static void Front() { Native.SetWindowPos(window, new IntPtr(-1), 0, 0, 0, 0, 0x13); }

        static void Close()
        {
            if (window == IntPtr.Zero) return;
            RemoveProp(window, Band);
            DestroyWindow(window); window = IntPtr.Zero;
            lock (gate) icons.Clear();
            Notify();
        }
        static void Notify() { var c = Changed; if (c != null) c(); }

        static IntPtr Handle(IntPtr h, int m, IntPtr w, IntPtr l)
        {
            if (m != WM_COPYDATA && m != 0x111 && m < 0x400) return DefWindowProc(h, m, w, l);
            bool ours = false;
            if (m == WM_COPYDATA)
                try
                {
                    var c = (COPYDATA)Marshal.PtrToStructure(l, typeof(COPYDATA));
                    if (c.kind == new IntPtr(1) && c.size >= 296) ours = Take(c.data, c.size);
                    else if (c.kind == new IntPtr(3) && c.size >= 40) { int at = Where(c.data); if (at != 0) return new IntPtr(at); }
                }
                catch (Exception e) { Util.Log(e); }
            IntPtr r = IntPtr.Zero, real = Explorer();
            if (real == IntPtr.Zero) return ours ? new IntPtr(1) : r;
            // Only as long as somebody waits for the answer, and never for long: the one who asks may be Explorer itself.
            if (m != WM_COPYDATA && !InSendMessage()) SendNotifyMessage(real, m, w, l);
            else SendMessageTimeout(real, m, w, l, 2, m == WM_COPYDATA ? 1000 : 300, out r);
            // Explorer refuses icons it already has, but for the program this must look like success.
            return ours ? new IntPtr(1) : r;
        }

        // The data has the layout of 32-bit programs, whatever the sender is.
        static int I(IntPtr p, int at) { return Marshal.ReadInt32(p, at); }
        static string S(IntPtr p, int at, int chars) { string s = Marshal.PtrToStringUni(new IntPtr(p.ToInt64() + at), chars); int n = s.IndexOf('\0'); return n < 0 ? s : s.Substring(0, n); }
        static Guid G(IntPtr p, int at) { var b = new byte[16]; Marshal.Copy(new IntPtr(p.ToInt64() + at), b, 0, 16); return new Guid(b); }

        static bool Take(IntPtr p, int size)
        {
            int what = I(p, 4), flags = I(p, 20); // 0 add, 1 modify, 2 delete, 3 focus, 4 version
            var hwnd = new IntPtr((uint)I(p, 12)); uint id = (uint)I(p, 16);
            Guid guid = (flags & 0x20) != 0 && size >= 960 ? G(p, 944) : Guid.Empty;
            string key = guid != Guid.Empty ? guid.ToString() : hwnd + "/" + id;
            TrayIcon t;
            lock (gate) t = icons.FirstOrDefault(i => i.Key == key) ?? icons.FirstOrDefault(i => i.Window == hwnd && i.Id == id);
            if (what == 2)
            {
                if (t == null) return false;
                lock (gate) icons.Remove(t);
                Notify(); return false;
            }
            if (what == 4) { if (t != null && size >= 812) t.Version = I(p, 808); return false; }
            if (what != 0 && what != 1) return false;
            bool isNew = t == null;
            if (isNew)
            {
                if (what == 1 && (flags & 3) != 3) { Again(hwnd); return false; } // a change of something not known yet, and not enough to show it
                if (hwnd == IntPtr.Zero) return false;
                t = new TrayIcon { Key = key, App = AppOf(hwnd) };
                if (what == 1) Again(hwnd); // came in halfway: it says the rest when it announces itself once more
            }
            // With a GUID a program may leave out the window later on. It is still the one the icon was made with.
            if (hwnd != IntPtr.Zero) { t.Window = hwnd; t.Id = id; }
            if (guid != Guid.Empty) t.Guid = guid;
            if ((flags & 1) != 0) t.Callback = I(p, 24);
            if ((flags & 2) != 0) { var icon = new IntPtr(I(p, 28)); var now = Picture(icon); t.Image = now ?? t.Image; Watch(t, icon == IntPtr.Zero || now != null && Empty(now)); }
            if ((flags & 4) != 0) t.Tip = S(p, 32, 128);
            if ((flags & 8) != 0) { int mask = I(p, 292); t.State = (t.State & ~mask) | (I(p, 288) & mask); if ((mask & 1) != 0) Watch(t, (t.State & 1) != 0); }
            if (isNew) lock (gate) icons.Add(t);
            Notify();
            return what == 0;
        }

        // Programs with something new take their icon away and put it back, again and again. Others only change what it shows.
        static void Watch(TrayIcon t, bool blank)
        {
            if (blank == t.Blank) return;
            t.Blank = blank; if (!blank) return;
            var now = DateTime.UtcNow; bool again = (now - t.Went).TotalSeconds < 2.5; t.Went = now;
            t.Row = again ? t.Row + 1 : 1; if (t.Row < 3) return; // once or twice may be anything
            t.Blinks = now; Alerts.Blink(t);
        }
        static bool Empty(BitmapSource s)
        {
            if (s.Format.BitsPerPixel != 32) return false;
            int w = s.PixelWidth, h = s.PixelHeight; var a = new byte[w * h * 4]; s.CopyPixels(a, w * 4, 0);
            for (int i = 3; i < a.Length; i += 4) if (a[i] > 12) return false;
            return true;
        }

        static BitmapSource Picture(IntPtr icon)
        {
            if (icon == IntPtr.Zero) return null;
            try { var b = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); b.Freeze(); return b; }
            catch (Exception) { return null; } // the program has destroyed it already
        }

        static string AppOf(IntPtr h)
        {
            uint pid; Native.GetWindowThreadProcessId(h, out pid);
            IntPtr p = Native.OpenProcess(0x1000, false, pid);
            if (p == IntPtr.Zero) return "";
            try { int n = 1024; var s = new StringBuilder(n); return Native.QueryFullProcessImageName(p, 0, s, ref n) ? Path.GetFileNameWithoutExtension(s.ToString()) : ""; }
            finally { Native.CloseHandle(p); }
        }

        // Programs that ask where their icon is, to open something beside it, get the place of the click.
        static int Where(IntPtr p)
        {
            if (clicked == null || (DateTime.Now - clickedAt).TotalSeconds > 3) return 0;
            var g = G(p, 24); string key = g != Guid.Empty ? g.ToString() : new IntPtr((uint)I(p, 16)) + "/" + (uint)I(p, 20);
            if (key != clicked) return 0;
            if (I(p, 4) == 2) return (16 << 16) | 16; // asked for the size
            return ((clickedPoint.Y - 8) << 16) | ((clickedPoint.X - 8) & 0xFFFF);
        }

        // ---------- clicks ----------

        public static void Click(TrayIcon t, bool right, bool twice)
        {
            Native.GetCursorPos(out clickedPoint); clickedAt = DateTime.Now; clicked = t.Key;
            uint pid; Native.GetWindowThreadProcessId(t.Window, out pid);
            AllowSetForegroundWindow(pid); // so that its window or menu may come to the front
            if (t.Silent)
            {
                string own = Named.PathOf(pid); if (own != null) Show(own, IntPtr.Zero);
                return;
            }
            if (t.Version < 0)
            {
                // Never heard which way it wants to be told: both. Each kind of program passes over the other form.
                int up = right ? 0x205 : twice ? 0x203 : 0x202;
                if (!twice) Native.PostMessage(t.Window, t.Callback, new IntPtr(t.Id), new IntPtr(right ? 0x204 : 0x201)); Native.PostMessage(t.Window, t.Callback, new IntPtr(t.Id), new IntPtr(up));
                IntPtr place = new IntPtr((clickedPoint.Y << 16) | (clickedPoint.X & 0xFFFF)); int rest = (int)((t.Id & 0xFFFF) << 16);
                if (!right && !twice) Native.PostMessage(t.Window, t.Callback, place, new IntPtr(rest | 0x400));
                if (right)
                {
                    // Some know both forms and would open their menu twice: the other one only when no menu has come.
                    string exe = Named.PathOf(pid); var seen = exe == null ? new HashSet<IntPtr>() : Seen(exe);
                    System.Threading.Tasks.Task.Run(() => { Thread.Sleep(300); if (exe == null || seen.SetEquals(Seen(exe))) { AllowSetForegroundWindow(pid); Native.PostMessage(t.Window, t.Callback, place, new IntPtr(rest | 0x7B)); } });
                }
                return;
            }
            if (right) { Send(t, 0x204); Send(t, 0x205); if (t.Version >= 3) Send(t, 0x7B); return; }
            Send(t, twice ? 0x203 : 0x201); Send(t, 0x202);
            if (t.Version >= 3) Send(t, 0x400);
        }

        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        // The window of a program that can be seen, or else the program once more: most of them then show the window they have.
        public static void Show(string exe, IntPtr window)
        {
            if (window == IntPtr.Zero || !Native.IsWindowVisible(window)) window = MainOf(exe);
            if (window != IntPtr.Zero) { Native.Activate(window); return; }
            try { using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true })) { } } catch (System.ComponentModel.Win32Exception) { }
        }
        static IntPtr MainOf(string exe)
        {
            IntPtr window = IntPtr.Zero;
            EnumWindows((h, x) => { if (Native.IsWindowVisible(h) && GetWindowTextLength(h) > 0 && (Native.GetWindowLong(h, -20) & 0x80) == 0 && string.Equals(Alerts.ExeOf(h), exe, StringComparison.OrdinalIgnoreCase)) { window = h; return false; } return true; }, IntPtr.Zero);
            return window;
        }
        public static bool HasWindow(string exe) { return MainOf(exe) != IntPtr.Zero; }
        // Everything of a program that can be seen just now, menus and little windows too.
        public static HashSet<IntPtr> Seen(string exe)
        {
            var l = new HashSet<IntPtr>(); var own = new Dictionary<uint, bool>();
            EnumWindows((h, x) =>
            {
                if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) return true;
                uint p; Native.GetWindowThreadProcessId(h, out p); bool mine; if (!own.TryGetValue(p, out mine)) own[p] = mine = string.Equals(Named.PathOf(p), exe, StringComparison.OrdinalIgnoreCase);
                if (mine) l.Add(h); return true;
            }, IntPtr.Zero);
            return l;
        }
        public static string ExeOf(TrayIcon t) { uint pid; return Native.GetWindowThreadProcessId(t.Window, out pid) == 0 ? null : Named.PathOf(pid); }

        static void Send(TrayIcon t, int message)
        {
            if (t.Version >= 4)
                Native.PostMessage(t.Window, t.Callback, new IntPtr((clickedPoint.Y << 16) | (clickedPoint.X & 0xFFFF)), new IntPtr((int)((t.Id & 0xFFFF) << 16) | message));
            else Native.PostMessage(t.Window, t.Callback, new IntPtr(t.Id), new IntPtr(message));
        }
    }

    public partial class PanelWindow
    {
        const string TrayFold = "tray-icons";
        Border trayCard; StackPanel trayBox; TextBlock trayCount, trayArrow; WrapPanel trayRow; int trayPending;
        readonly Dictionary<string, KeyValuePair<Image, TextBlock>> trayShown = new Dictionary<string, KeyValuePair<Image, TextBlock>>();

        FrameworkElement BuildTray()
        {
            trayRow = new WrapPanel(); trayShown.Clear();
            trayCard = new Border { CornerRadius = new CornerRadius(13), Background = Theme.Card, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), Padding = new Thickness(5, 4, 5, 4), Margin = new Thickness(0, 4, 0, 0), Child = trayRow };
            var chip = new Border { Child = Ui.Text("托盘图标", 12, Theme.Sub, true), Padding = new Thickness(5, 3, 9, 4), HorizontalAlignment = HorizontalAlignment.Left };
            trayArrow = Ui.Glyph("", 10, Theme.Sub);
            var fold = Ui.Hoverable(trayArrow, 7); fold.Width = 30; fold.Height = 24;
            trayCount = Ui.Text("", 11.5, Theme.Sub); trayCount.Margin = new Thickness(0, 0, 4, 0);
            var bar = new DockPanel { Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand, Tag = "trayfold" };
            DockPanel.SetDock(fold, Dock.Right); DockPanel.SetDock(trayCount, Dock.Right);
            bar.Children.Add(fold); bar.Children.Add(trayCount); bar.Children.Add(chip);
            bar.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                if (!Store.C.Collapsed.Remove(TrayFold)) Store.C.Collapsed.Add(TrayFold);
                Store.Save(); Glide(RefreshTray);
            };
            trayBox = new StackPanel { Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
            trayBox.Children.Add(bar); trayBox.Children.Add(trayCard);
            Tray.Changed = () =>
            {
                if (!shown || Interlocked.Exchange(ref trayPending, 1) == 1) return;
                Dispatcher.BeginInvoke(new Action(() => { trayPending = 0; if (!moving) RefreshTray(); }), System.Windows.Threading.DispatcherPriority.Background);
            };
            RefreshTray();
            return trayBox;
        }

        void RefreshTray()
        {
            if (shown) { Tray.Look(); ReadBin(); }
            var list = Store.C.Hidden.Contains("tray") ? new List<TrayIcon>() : Tray.Icons();
            bool folded = Store.C.Collapsed.Contains(TrayFold);
            trayBox.Visibility = list.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            trayCard.Visibility = folded ? Visibility.Collapsed : Visibility.Visible;
            trayArrow.Text = folded ? "\uE76C" : "\uE70D";
            string count = folded ? list.Count.ToString() : "";
            if (trayCount.Text != count) trayCount.Text = count;
            if (Laid && flatApps != null) Dispatcher.BeginInvoke(new Action(Refit), System.Windows.Threading.DispatcherPriority.Background);
            if (folded) return; // nothing to draw until it is opened again
            if (!list.Select(i => i.Key).SequenceEqual(trayRow.Children.OfType<Border>().Select(b => (string)b.Tag)))
            {
                trayRow.Children.Clear(); trayShown.Clear();
                foreach (var i in list) trayRow.Children.Add(TrayButton(i));
            }
            foreach (var i in list) // icons that change, such as a thermometer, only get a new picture
            {
                var p = trayShown[i.Key];
                if (p.Key.Tag != i.Image) Crisp.Show(p.Key, i.Image, Tray.ExeOf(i), TrayPx, K);
                string tip = i.Tip.Trim().Length > 0 ? i.Tip.Trim() : i.App;
                if (p.Value.Text != tip) p.Value.Text = tip;
            }
        }

        FrameworkElement TrayButton(TrayIcon t)
        {
            var img = Ui.Img(TrayPx);
            var b = Ui.Hoverable(img, 8); b.Width = TrayPx + TrayGap + 0.5; b.Height = TrayPx + TrayGap; b.Tag = t.Key;
            Ui.Tip(b, t.Tip, PlacementMode.Top);
            trayShown[t.Key] = new KeyValuePair<Image, TextBlock>(img, (TextBlock)((ToolTip)b.ToolTip).Content);
            b.MouseLeftButtonDown += (s, e) => { e.Handled = true; if (e.ClickCount == 2) Tray.Click(t, false, true); };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; if ((DateTime.Now - trayTwice).TotalMilliseconds > 400) Press(t); };
            b.PreviewMouseLeftButtonDown += (s, e) => { if (e.ClickCount == 2) trayTwice = DateTime.Now; };
            b.MouseRightButtonUp += (s, e) => { e.Handled = true; Tray.Click(t, true, false); };
            return b;
        }
        DateTime trayTwice;

        // With these a click on the icon goes straight to what is new.
        static readonly string[] Talkers = { "weixin", "wechat", "wxwork", "qq", "tim", "dingtalk", "feishu", "lark", "telegram", "aliworkbench", "aliim", "discord", "slack", "teams", "ms-teams", "whatsapp", "line", "skype", "kook", "welink" };
        static bool Talks(string exe) { return exe != null && Talkers.Contains(Path.GetFileNameWithoutExtension(exe).ToLowerInvariant()); }

        // A click has to do something. When the program stays as it was, it is brought by other means.
        static readonly HashSet<string> deaf = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // showed nothing even then: it has nothing to show
        async void Press(TrayIcon t)
        {
            string exe = Tray.ExeOf(t); var before = exe == null ? null : Tray.Seen(exe); Tray.Click(t, false, false);
            if (exe == null || t.Silent || deaf.Contains(exe) || Alerts.Never(exe)) return;
            DateTime at = DateTime.Now;
            for (int n = 0; n < 12; n++)
            {
                await System.Threading.Tasks.Task.Delay(100);
                if (trayTwice > at || SameExe(Alerts.ExeOf(Native.GetForegroundWindow()), exe) || !before.SetEquals(Tray.Seen(exe))) return;
            }
            if (before.Count > 0 && !Tray.HasWindow(exe)) return; // just a little bar that is always there
            Tray.Show(exe, IntPtr.Zero);
            await System.Threading.Tasks.Task.Delay(4000);
            if (before.Count == 0 && Tray.Seen(exe).Count == 0) deaf.Add(exe);
        }
        static async System.Threading.Tasks.Task<bool> Came(string exe)
        {
            for (int n = 0; n < 12; n++) { await System.Threading.Tasks.Task.Delay(100); if (SameExe(Alerts.ExeOf(Native.GetForegroundWindow()), exe)) return true; }
            return false;
        }
    }
}
