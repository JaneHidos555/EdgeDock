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
        public string Key, Tip = "", App = ""; public IntPtr Window; public uint Id; public int Callback, Version, State; public Guid Guid;
        public BitmapSource Image;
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
                return icons.Where(i => { uint pid; Native.GetWindowThreadProcessId(i.Window, out pid); return pid != me && !BuiltIn.Contains(i.Guid.ToString().Substring(0, 8)) && (i.State & 1) == 0 && i.Image != null; })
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
                t.Start(); Keep();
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
                SendNotifyMessage(new IntPtr(0xFFFF), RegisterWindowMessage("TaskbarCreated"), IntPtr.Zero, IntPtr.Zero);
            }
            else if (FindWindowEx(IntPtr.Zero, IntPtr.Zero, Cls, null) != window) Front();
            IntPtr band = GetProp(real, Band);
            if (GetProp(window, Band) != band) SetProp(window, Band, band);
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
            if (real != IntPtr.Zero) SendMessageTimeout(real, m, w, l, 2, 3000, out r);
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
                if (what == 1 && (flags & 3) != 3) return false; // a change of something not known yet, and not enough to show it
                t = new TrayIcon { Key = key, App = AppOf(hwnd) };
            }
            t.Window = hwnd; t.Id = id; t.Guid = guid;
            if ((flags & 1) != 0) t.Callback = I(p, 24);
            if ((flags & 2) != 0) t.Image = Picture(new IntPtr(I(p, 28))) ?? t.Image;
            if ((flags & 4) != 0) t.Tip = S(p, 32, 128);
            if ((flags & 8) != 0) { int mask = I(p, 292); t.State = (t.State & ~mask) | (I(p, 288) & mask); }
            if (isNew) lock (gate) icons.Add(t);
            Notify();
            return what == 0;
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
            if (right) { Send(t, 0x204); Send(t, 0x205); if (t.Version >= 3) Send(t, 0x7B); return; }
            Send(t, twice ? 0x203 : 0x201); Send(t, 0x202);
            if (t.Version >= 3) Send(t, 0x400);
        }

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
                Dispatcher.BeginInvoke(new Action(() => { trayPending = 0; if (slideClock == null) RefreshTray(); }), System.Windows.Threading.DispatcherPriority.Background);
            };
            RefreshTray();
            return trayBox;
        }

        void RefreshTray()
        {
            var list = Store.C.Hidden.Contains("tray") ? new List<TrayIcon>() : Tray.Icons();
            bool folded = Store.C.Collapsed.Contains(TrayFold);
            trayBox.Visibility = list.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            trayCard.Visibility = folded ? Visibility.Collapsed : Visibility.Visible;
            trayArrow.Text = folded ? "\uE76C" : "\uE70D";
            string count = folded ? list.Count.ToString() : "";
            if (trayCount.Text != count) trayCount.Text = count;
            if (folded) return; // nothing to draw until it is opened again
            if (!list.Select(i => i.Key).SequenceEqual(trayRow.Children.OfType<Border>().Select(b => (string)b.Tag)))
            {
                trayRow.Children.Clear(); trayShown.Clear();
                foreach (var i in list) trayRow.Children.Add(TrayButton(i));
            }
            foreach (var i in list) // icons that change, such as a thermometer, only get a new picture
            {
                var p = trayShown[i.Key];
                if (p.Key.Source != i.Image) p.Key.Source = i.Image;
                string tip = i.Tip.Trim().Length > 0 ? i.Tip.Trim() : i.App;
                if (p.Value.Text != tip) p.Value.Text = tip;
            }
        }

        FrameworkElement TrayButton(TrayIcon t)
        {
            var img = Ui.Img(17);
            var b = Ui.Hoverable(img, 8); b.Width = 28.5; b.Height = 28; b.Tag = t.Key;
            Ui.Tip(b, t.Tip, PlacementMode.Top);
            trayShown[t.Key] = new KeyValuePair<Image, TextBlock>(img, (TextBlock)((ToolTip)b.ToolTip).Content);
            b.MouseLeftButtonDown += (s, e) => { e.Handled = true; if (e.ClickCount == 2) Tray.Click(t, false, true); };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; if ((DateTime.Now - trayTwice).TotalMilliseconds > 400) Tray.Click(t, false, false); };
            b.PreviewMouseLeftButtonDown += (s, e) => { if (e.ClickCount == 2) trayTwice = DateTime.Now; };
            b.MouseRightButtonUp += (s, e) => { e.Handled = true; Tray.Click(t, true, false); };
            return b;
        }
        DateTime trayTwice;
    }
}
