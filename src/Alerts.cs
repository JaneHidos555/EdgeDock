using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace EdgeDock
{
    // A program that wants something blinks: its icon beside the clock, or its button in the taskbar. With the taskbar hidden nobody
    // sees that, so a small card comes out at the left edge of the screen until the program has been looked at.
    public class Alert { public string Exe, Name, Aumid; public uint Pid; public IntPtr Window; public TrayIcon Tray; public DateTime Last; }

    public static class Alerts
    {
        public static Action<Alert> Raised; // called on other threads

        public static string ExeOf(IntPtr h)
        {
            uint pid = PidOf(h);
            return pid == 0 || pid == System.Diagnostics.Process.GetCurrentProcess().Id ? null : Named.PathOf(pid);
        }
        // Apps from the Store lie in the window of a program that is the same for all of them.
        static uint PidOf(IntPtr h)
        {
            uint pid; Native.GetWindowThreadProcessId(h, out pid);
            if (Native.Class(h) == "ApplicationFrameWindow") { IntPtr c = FindWindowEx(h, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null); if (c != IntPtr.Zero) Native.GetWindowThreadProcessId(c, out pid); }
            return pid;
        }
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        public static void Blink(TrayIcon t) { Raise(t.Window, t); }
        public static void Flash(IntPtr h)
        {
            DateTime q; lock (expected) if (expected.TryGetValue(h, out q) && (DateTime.UtcNow - q).TotalSeconds < 10) return;
            string exe = ExeOf(h); if (exe == null || Never(exe)) return;
            Raise(h, null);
        }
        // Windows lets the button of a window blink seven times when it wanted to the front and was not allowed to. That is no message:
        // not when this program asked for it, and not when a window has only just been opened.
        static readonly Dictionary<IntPtr, DateTime> expected = new Dictionary<IntPtr, DateTime>();
        public static void Expect(IntPtr h)
        {
            var now = DateTime.UtcNow;
            lock (expected) { foreach (var old in expected.Where(x => (now - x.Value).TotalSeconds > 10).Select(x => x.Key).ToList()) expected.Remove(old); expected[h] = now; }
        }
        // Called up or put away with its own keys a program often makes its button or icon blink once or twice. That is no message either.
        // One that really has something new goes on blinking, and is heard a moment later.
        static readonly Dictionary<string, DateTime> stirred = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase); static string inFront;
        const double Calm = 4;
        public static void Stir(IntPtr h, bool front)
        {
            string exe = ExeOf(h); var now = DateTime.UtcNow;
            lock (stirred)
            {
                if (front) { if (inFront != null) stirred[inFront] = now; inFront = exe; } // the one that was in front until now has just left it
                if (exe != null) stirred[exe] = now;
                if (stirred.Count > 60) foreach (var old in stirred.Where(x => (now - x.Value).TotalSeconds > Calm).Select(x => x.Key).ToList()) stirred.Remove(old);
            }
        }
        static bool JustMoved(string exe) { DateTime q; lock (stirred) return stirred.TryGetValue(exe, out q) && (DateTime.UtcNow - q).TotalSeconds < Calm; }
        // Folders have nothing to tell.
        public static bool Never(string exe) { return Named.Same(exe, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")); }
        static void Raise(IntPtr h, TrayIcon t)
        {
            var r = Raised; if (r == null || Store.C.NoAlerts) return;
            string exe = ExeOf(h); if (exe != null && JustMoved(exe)) return;
            uint pid = PidOf(h);
            if (exe != null) r(new Alert { Exe = exe, Pid = pid, Aumid = Named.AumidOf(pid) ?? (Native.Class(h) == "ApplicationFrameWindow" ? Native.WindowAumid(h) : null), Window = t == null ? h : IntPtr.Zero, Tray = t, Last = DateTime.UtcNow });
        }
    }

    public partial class PanelWindow
    {
        readonly List<Alert> alerts = new List<Alert>(); DispatcherTimer alertTimer; AlertWindow alertWindow;
        static bool SameExe(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        bool Calls(string exe) { return alerts.Any(a => SameExe(a.Exe, exe)); }

        void WatchAlerts() { Alerts.Raised = a => Dispatcher.BeginInvoke(new Action(() => Take(a)), DispatcherPriority.Background); }

        async void Take(Alert a)
        {
            var old = alerts.FirstOrDefault(x => SameExe(x.Exe, a.Exe));
            if (old != null) { old.Last = a.Last; if (a.Tray != null) { old.Tray = a.Tray; old.Window = IntPtr.Zero; TrayCalls(old.Name); } else if (old.Tray == null) old.Window = a.Window; return; } // the icon beside the clock knows when it is over
            // Put away while it was still blinking: only counts again after a pause.
            DateTime q; if (quiet.TryGetValue(a.Exe, out q)) { if ((a.Last - q).TotalSeconds < 5) { quiet[a.Exe] = a.Last; return; } quiet.Remove(a.Exe); }
            if (Store.C.Muted.Any(m => Named.Same(m, a.Exe)) || pendingAlerts.Contains(a.Exe)) return;
            // A window that is just coming to the front blinks once as well.
            pendingAlerts.Add(a.Exe);
            try
            {
                var pause = System.Threading.Tasks.Task.Delay(500);
                if (Apps.All.Count == 0) await System.Threading.Tasks.Task.WhenAny(Apps.Refresh(), System.Threading.Tasks.Task.Delay(4000)); // their names
                a.Name = await System.Threading.Tasks.Task.Run(() => Named.Of(a.Exe, a.Pid, a.Aumid, a.Window)); await pause;
            }
            finally { pendingAlerts.Remove(a.Exe); }
            if (!Store.C.Alerted.ContainsKey(a.Exe) || Store.C.Alerted[a.Exe] != a.Name) { foreach (string gone in Store.C.Alerted.Keys.Where(x => Named.Same(x, a.Exe)).ToList()) Store.C.Alerted.Remove(gone); Store.C.Alerted[a.Exe] = a.Name; Store.Save(); }
            if (a.Tray != null) TrayCalls(a.Name); else if (Store.C.TrayCalls.Contains(a.Name)) return; // says so beside the clock when there is something new
            if (Silent(a.Name)) return; // a helper of a program that was told to be quiet
            if (Store.C.NoAlerts || Calls(a.Exe) || SameExe(Alerts.ExeOf(Native.GetForegroundWindow()), a.Exe)) return;
            alerts.Add(a);
            if (alertTimer == null) { alertTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) }; alertTimer.Tick += (s, e) => CheckAlerts(); }
            alertTimer.Start(); AlertsChanged();
        }
        static void TrayCalls(string name) { if (string.IsNullOrEmpty(name) || Store.C.TrayCalls.Contains(name)) return; Store.C.TrayCalls.Add(name); Store.Save(); }
        readonly HashSet<string> pendingAlerts = new HashSet<string>();

        // Runs only while there is one. Looked at, no longer blinking, or gone: then it is over.
        void CheckAlerts()
        {
            string front = Alerts.ExeOf(Native.GetForegroundWindow()); var now = DateTime.UtcNow;
            int n = alerts.RemoveAll(a => Store.C.NoAlerts || SameExe(a.Exe, front)
                || (a.Tray != null && a.Window == IntPtr.Zero && ((now - a.Tray.Blinks).TotalSeconds > 4 || !Native.IsWindow(a.Tray.Window)))
                || (a.Window != IntPtr.Zero && !Native.IsWindow(a.Window)));
            if (n > 0) AlertsChanged(); else ShowAlerts();
            if (alerts.Count == 0) alertTimer.Stop();
        }
        void AlertsChanged() { if (shown && !moving) RebuildGrid(); ShowAlerts(); if (lightStrip != null) lightStrip.Dot(); }

        // While the panel is out the icons in it carry a dot instead. The island shows them only while its programs are open.
        bool Dots { get { return shown && !alone && (!Slender || isle == "apps" && !flyShown); } }
        internal System.Drawing.Rectangle Bar { get { return shown && !alone && Slender ? OnScreen(panel) : System.Drawing.Rectangle.Empty; } }
        static System.Drawing.Rectangle OnScreen(FrameworkElement e)
        {
            if (e == null || !e.IsVisible || e.ActualWidth < 1) return System.Drawing.Rectangle.Empty;
            var p = e.PointToScreen(new Point()); var q = e.PointToScreen(new Point(e.ActualWidth, e.ActualHeight)); return System.Drawing.Rectangle.FromLTRB((int)p.X, (int)p.Y, (int)q.X, (int)q.Y);
        }
        // The colour the island has at its end, which with glass comes from what lies behind it.
        internal Brush Tone()
        {
            var b = panel.Background as ImageBrush; var s = b == null ? null : b.ImageSource as BitmapSource;
            if (s == null || s.PixelWidth < 40 || s.PixelHeight < 30) return panel.Background is SolidColorBrush ? panel.Background : new SolidColorBrush(Theme.Back);
            var c = new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0); int w = 16, h = 8; var a = new byte[w * h * 4]; c.CopyPixels(new Int32Rect(12, Side == AtTop ? 18 : s.PixelHeight - 26, w, h), a, w * 4, 0);
            int x = 0, y = 0, z = 0, n = w * h; for (int k = 0; k < a.Length; k += 4) { x += a[k + 2]; y += a[k + 1]; z += a[k]; } return new SolidColorBrush(Color.FromRgb((byte)(x / n), (byte)(y / n), (byte)(z / n)));
        }
        // Everything of the panel the cards have to keep clear of.
        internal List<System.Drawing.Rectangle> Taken()
        {
            var l = new List<System.Drawing.Rectangle> { Bar }; if (shown && flyShown) l.Add(OnScreen(flyout)); if (shown) foreach (var v in noteViews) l.Add(OnScreen(v.Card));
            return l.Where(r => r.Width > 0).ToList();
        }
        // The bar of the island, whatever is open: its row and its left and right end. Where it would be while it is away.
        internal System.Drawing.Rectangle Row(System.Drawing.Rectangle wa, double k)
        {
            var b = Bar; int high = (int)((BarH + 2) * k); if (b.Width > 0) return new System.Drawing.Rectangle(b.Left, Side == AtTop ? b.Top : b.Bottom - high, b.Width, high);
            double w = Slender ? barLong : 0; int mid = wa.Left + (int)(k * (Gap + Math.Max(0, wa.Width / k - 2 * Gap - PanelW) * At + PanelW / 2)), gap = (int)(Gap * k);
            return new System.Drawing.Rectangle(mid - (int)(w * k / 2), Side == AtTop ? wa.Top + gap : wa.Bottom - gap - high, (int)(w * k), high);
        }
        internal static int CardWay { get { return !Flat ? 0 : Side == AtTop ? 1 : -1; } } // at the top and bottom the cards come out beside the island, in one row with it
        void ShowAlerts()
        {
            var bar = Flat ? Bar : System.Drawing.Rectangle.Empty; var sc = bar.Width > 0 ? WF.Screen.FromRectangle(bar) : WF.Screen.PrimaryScreen;
            if (alerts.Count == 0 || Lean || Dots || Native.ForegroundIsFullscreen(sc.Bounds)) { if (alertWindow != null) { alertWindow.Close(); alertWindow = null; } return; }
            if (alertWindow == null) alertWindow = new AlertWindow(this);
            alertWindow.Set(alerts, sc.WorkingArea, ScaleOf(sc.WorkingArea));
        }

        public async void Answer(Alert a)
        {
            quiet[a.Exe] = DateTime.UtcNow; alerts.Remove(a); AlertsChanged();
            var t = a.Tray != null && Native.IsWindow(a.Tray.Window) ? a.Tray : null; string main = Named.Main(a.Exe, a.Name);
            // The icon beside the clock opens what is new, the window by itself only comes to the front. And it may be hidden.
            if (t == null && (Talks(main) || Store.C.TrayCalls.Contains(a.Name) || !Native.IsWindowVisible(a.Window)))
                t = Tray.Icons().FirstOrDefault(i => { string e = Tray.ExeOf(i); return SameExe(e, a.Exe) || SameExe(e, main); });
            if (t == null) { Tray.Show(main, a.Window); return; }
            string exe = Tray.ExeOf(t) ?? main; Tray.Click(t, false, false);
            if (!t.Silent && !await Came(exe) && !SameExe(Alerts.ExeOf(Native.GetForegroundWindow()), a.Exe)) Tray.Show(exe, a.Window);
        }
        public void Drop(Alert a, bool mute)
        {
            if (mute) { Mute(a.Name, true); alerts.RemoveAll(x => x.Name == a.Name); }
            quiet[a.Exe] = DateTime.UtcNow; alerts.Remove(a); AlertsChanged();
        }
        readonly Dictionary<string, DateTime> quiet = new Dictionary<string, DateTime>();
        public FrameworkElement FaceFor(Alert a, double size)
        {
            string exe = string.IsNullOrEmpty(a.Aumid) ? Named.Main(a.Exe, a.Name) : a.Exe;
            var own = Store.C.Faces.Values.FirstOrDefault(f => (SameExe(f.Path, a.Exe) || SameExe(f.Path, exe)) && Dressed(f));
            if (own != null) return Face(own, size);
            var i = Ui.Img(size); Icons.Shell(i, Util.IconOf(exe, a.Aumid)); return i;
        }
        public ContextMenu AlertMenu(Alert a)
        {
            var m = Menu(); m.Items.Add(Ui.Item("知道了", () => Drop(a, false))); m.Items.Add(Ui.Item("不再提醒这个软件", () => Drop(a, true)));
            Dress(m); return m;
        }

        void AlertSettings(Panel p)
        {
            var c = Store.C;
            Heading(p, Lean ? "红点提醒" : "弹出提醒"); var g = Group(p);
            Toggle(g, Lean ? "有新消息时在图标上亮红点" : "有新消息时在屏幕边上弹出", !c.NoAlerts, v => { c.NoAlerts = !v; Store.Save(); if (!v) { alerts.Clear(); AlertsChanged(); } ShowSettings(); }, Lean ? "放在小图标条里的软件才会亮。点一下就打开。" : "软件的托盘图标或任务栏按钮闪烁时弹出，点一下就打开。");
            if (c.NoAlerts) return;
            var apps = CallingApps(); int off = apps.Count(a => a.Off);
            if (!Fold(g, "alerts", "\uE74C", "哪些软件可以提醒", off > 0 ? "已关掉 " + off + " 个" : "每个软件都能单独关掉")) return;
            if (Apps.All.Count == 0) NamesLater();
            foreach (var x in apps)
            {
                var a = x; var d = Toggle(g, a.Name, !a.Off, v => { Mute(a.Name, !v); if (!v) { alerts.RemoveAll(o => o.Name == a.Name); AlertsChanged(); } ShowSettings(); });
                var icon = FaceFor(new Alert { Exe = a.Exe, Name = a.Name, Aumid = a.Aumid }, 20); icon.Margin = new Thickness(1, 0, 11, 0); DockPanel.SetDock(icon, Dock.Left); d.Children.Insert(0, icon);
            }
        }
        async void NamesLater() { await Apps.Refresh(); if (settingsOpen && shown) ShowSettings(); }

        // Every program that has called, that is open now or sits beside the clock. Helpers count as their program: one switch for one name.
        class Caller { public string Name, Exe, Aumid; public bool Off, Before; public List<string> All = new List<string>(); }
        List<Caller> CallingApps()
        {
            var l = new List<Caller>(); var c = Store.C; string me = System.Reflection.Assembly.GetEntryAssembly().Location;
            Action<string, string, string, bool> add = (exe, name, aumid, before) =>
            {
                if (string.IsNullOrEmpty(exe) || string.IsNullOrWhiteSpace(name) || Named.Same(exe, me) || Alerts.Never(exe)) return;
                var a = l.FirstOrDefault(x => x.Name == name); if (a == null) l.Add(a = new Caller { Name = name, Exe = exe, Aumid = aumid });
                a.Before |= before; a.All.Add(exe); if (c.Muted.Any(m => Named.Same(m, exe))) a.Off = true;
            };
            foreach (var r in snap.Apps) { string exe = r.Exe; if (Named.IsHost(exe) && string.IsNullOrEmpty(r.Aumid)) continue; add(exe, Named.Of(exe, 0, r.Aumid), r.Aumid, false); }
            foreach (var t in Tray.Icons()) { uint pid; Native.GetWindowThreadProcessId(t.Window, out pid); string exe = Named.PathOf(pid); if (exe != null) { string id = Named.AumidOf(pid); add(exe, Named.Of(exe, pid, id, t.Window), id, false); } }
            foreach (var p in c.Alerted) if (File.Exists(p.Key)) add(p.Key, p.Value, null, true);
            foreach (string m in c.Muted) if (!l.Any(a => a.All.Any(x => Named.Same(x, m)))) add(m, Named.Of(m), null, true);
            return l.OrderBy(a => a.Before ? 0 : 1).ThenBy(a => a.Name, StringComparer.CurrentCulture).ToList();
        }
        bool Silent(string name) { return Store.C.Alerted.Any(p => p.Value == name && Store.C.Muted.Any(m => Named.Same(m, p.Key))) || Store.C.Muted.Any(m => Named.Of(m) == name); }
        void Mute(string name, bool on)
        {
            var a = CallingApps().FirstOrDefault(x => x.Name == name); var c = Store.C;
            var exes = a != null ? a.All : c.Alerted.Where(p => p.Value == name).Select(p => p.Key).ToList();
            c.Muted.RemoveAll(m => exes.Any(x => Named.Same(m, x)) || Named.Of(m) == name); if (on) c.Muted.AddRange(exes.Distinct(StringComparer.OrdinalIgnoreCase));
            Store.Save();
        }
    }

    // The cards at the edge, or beside the island at the top or bottom. Each comes out with its name, hops, and after a while only its icon is left.
    public class AlertWindow : Window
    {
        const double CardH = 46, Gone = -300; const int Most = 4; readonly int low = PanelWindow.CardWay;
        readonly PanelWindow owner; readonly IntPtr hwnd; readonly StackPanel all = new StackPanel(); readonly Dictionary<Alert, Border> cards = new Dictionary<Alert, Border>();

        public AlertWindow(PanelWindow panel)
        {
            owner = panel; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ShowInTaskbar = false; ShowActivated = false; Topmost = true; ResizeMode = ResizeMode.NoResize;
            Title = "Portside"; FontFamily = Theme.Font; UseLayoutRounding = true; Content = all; Width = 300; Height = 10; if (low != 0) { all.Orientation = Orientation.Horizontal; all.HorizontalAlignment = HorizontalAlignment.Right; }
            hwnd = new WindowInteropHelper(this).EnsureHandle();
            Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x08000000 | 0x80); // never takes the keyboard away
        }

        public void Set(List<Alert> list, System.Drawing.Rectangle area, double scale)
        {
            var now = list.Take(Most).ToList(); screen = area; size = scale;
            foreach (var a in cards.Keys.Except(now).ToList()) { full.Remove(cards[a]); all.Children.Remove(cards[a]); cards.Remove(a); }
            var fresh = now.Where(a => !cards.ContainsKey(a)).ToList();
            foreach (var a in fresh) { var c = low != 0 ? Pill(a) : Card(a); cards[a] = c; if (low != 0 && !right) all.Children.Insert(0, c); else all.Children.Add(c); } // the oldest next to the island
            if (low != 0) { Height = CardH + 8; Width = Math.Max(1, cards.Count) * 250; } else Height = Math.Max(1, cards.Count) * (CardH + 8) + 8;
            Func<int> x = () => { Native.RECT r; Native.GetWindowRect(hwnd, out r); return Ui.Flip ? area.Right - (r.R - r.L) : area.Left; };
            Native.SetWindowPos(hwnd, IntPtr.Zero, x(), area.Top, 0, 0, 0x15);
            Letters.Apply(this, scale); Screens.Fit(this, hwnd, scale);
            int left = x(), high = (int)(Height * scale), top = area.Top + (area.Height - high) / 2, gap = (int)(8 * scale); var bar = owner.Bar;
            if (low != 0) Beside(area, (int)(Width * scale), high, gap, ref left, ref top);
            else if (bar.Width > 0 && bar.IntersectsWith(new System.Drawing.Rectangle(left, top, (int)(Width * scale), high))) top = bar.Bottom + gap + high <= area.Bottom ? bar.Bottom + gap : Math.Max(area.Top, bar.Top - gap - high); // beside the island
            Native.SetWindowPos(hwnd, new IntPtr(-1), left, top, 0, 0, 0x11);
            if (!IsVisible) Show();
            foreach (var a in fresh) if (low != 0) Drop(cards[a]); else Hop(cards[a]);
        }

        // What the panel opens or closes moves the cards at once, not only with the next look at them.
        System.Drawing.Rectangle screen; double size = 1;
        public void Follow()
        {
            if (low == 0 || cards.Count == 0 || screen.Width == 0) return; Native.RECT r; Native.GetWindowRect(hwnd, out r); int left = r.L, top = r.T;
            Beside(screen, (int)(Width * size), (int)(Height * size), (int)(8 * size), ref left, ref top); if (left != r.L || top != r.T) Native.SetWindowPos(hwnd, IntPtr.Zero, left, top, 0, 0, 0x15);
        }

        // Left of the island, in one row with it, and past whatever it has opened there. On its right if there is no room.
        bool right; readonly Dictionary<Border, double> full = new Dictionary<Border, double>();
        void Beside(System.Drawing.Rectangle area, int wide, int high, int gap, ref int left, ref int top)
        {
            var row = owner.Row(area, size); var taken = owner.Taken(); taken.Add(row); int y = row.Top + (row.Height - high) / 2, need = cards.Values.Sum(c => (int)((full[c] + 8) * size)); int l = row.Left, r = row.Right;
            foreach (var x in taken.Where(q => q.Top < y + high && q.Bottom > y)) { l = Math.Min(l, x.Left); r = Math.Max(r, x.Right); }
            bool turn = l - gap - need < area.Left && r + gap + need <= area.Right;
            if (turn != right) { right = turn; all.HorizontalAlignment = right ? HorizontalAlignment.Left : HorizontalAlignment.Right; var list = all.Children.Cast<UIElement>().Reverse().ToList(); all.Children.Clear(); foreach (var c in list) all.Children.Add(c); }
            left = right ? r + gap / 2 : l - gap / 2 - wide; top = y;
        }

        // The card beside the island. Later on it is small, next to it.
        Border Pill(Alert a)
        {
            var icon = owner.FaceFor(a, 26);  DockPanel.SetDock(icon, Dock.Left);
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) }; var name = Ui.Text(a.Name, 13, Theme.Text, true); name.MaxWidth = 190; t.Children.Add(name); t.Children.Add(Ui.Text(a.Tray != null ? "有新消息" : "有新提醒", 11.5, Theme.Sub));
            var d = new DockPanel(); d.Children.Add(icon); d.Children.Add(t);
            var b = new Border
            {
                Child = d, Tag = t, Height = CardH, Padding = new Thickness(9, 0, 9, 0), Margin = new Thickness(4), CornerRadius = new CornerRadius(16), Cursor = Cursors.Hand,
                Background = owner.Tone(), BorderBrush = Theme.Track, BorderThickness = new Thickness(1), RenderTransform = new TranslateTransform(right ? -60 : 60, 0), Opacity = 0
            };
            b.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); double most = full[b] = Math.Ceiling(b.DesiredSize.Width) - 2; b.Width = most;
            Ui.Click(b, () => owner.Answer(a));
            b.MouseEnter += (s, e) => Wide(b, most, 0, 180); b.MouseLeave += (s, e) => Wide(b, CardH, 0, 260);
            b.MouseRightButtonUp += (s, e) => { e.Handled = true; Native.SetForegroundWindow(hwnd); var m = owner.AlertMenu(a); m.PlacementTarget = b; m.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint; m.IsOpen = true; };
            return b;
        }
        static void Wide(Border b, double to, double wait, int ms)
        {
            var soft = new CubicEase { EasingMode = EasingMode.EaseOut }; var at = TimeSpan.FromSeconds(wait);
            b.BeginAnimation(WidthProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = soft, BeginTime = at }); ((UIElement)b.Tag).BeginAnimation(OpacityProperty, new DoubleAnimation(to > CardH ? 1 : 0, TimeSpan.FromMilliseconds(ms)) { BeginTime = at });
        }
        void Drop(Border b)
        {
            var k = new DoubleAnimationUsingKeyFrames(); IEasingFunction soft = new CubicEase { EasingMode = EasingMode.EaseOut }, fall = new QuadraticEase { EasingMode = EasingMode.EaseIn }, rise = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            Action<double, double, IEasingFunction> to = (s, y, e) => k.KeyFrames.Add(new EasingDoubleKeyFrame(y, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(s)), e));
            int way = right ? 1 : -1; to(0, -way * 60, null); to(0.32, 0, soft); double t = 0.55; foreach (double h in new[] { 5, 3.5, 2 }) { to(t, 0, null); to(t + 0.12, way * h, rise); to(t + 0.26, 0, fall); t += 0.30; }
            b.RenderTransform.BeginAnimation(TranslateTransform.XProperty, k); b.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
            if (!b.IsMouseOver) Wide(b, CardH, 5.5, 350);
        }

        Border Card(Alert a)
        {
            var icon = owner.FaceFor(a, 26); icon.Margin = Ui.Flip ? new Thickness(0, 0, 10, 0) : new Thickness(10, 0, 0, 0); DockPanel.SetDock(icon, Ui.Flip ? Dock.Left : Dock.Right);
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var name = Ui.Text(a.Name, 13, Theme.Text, true); name.MaxWidth = 170; t.Children.Add(name); t.Children.Add(Ui.Text(a.Tray != null ? "有新消息" : "有新提醒", 11.5, Theme.Sub));
            var d = new DockPanel(); d.Children.Add(icon); d.Children.Add(t);
            var b = new Border
            {
                Child = d, Height = CardH, Padding = Ui.Flip ? new Thickness(10, 0, 26, 0) : new Thickness(26, 0, 10, 0), Margin = Ui.Flip ? new Thickness(0, 4, -12, 4) : new Thickness(-12, 4, 0, 4), CornerRadius = new CornerRadius(14), HorizontalAlignment = Ui.Flip ? HorizontalAlignment.Right : HorizontalAlignment.Left, Cursor = Cursors.Hand,
                Background = new SolidColorBrush(Theme.Back), BorderBrush = Theme.Track, BorderThickness = new Thickness(1), RenderTransform = new TranslateTransform(Ui.Flip ? -Gone : Gone, 0)
            };
            Ui.Click(b, () => owner.Answer(a));
            b.MouseEnter += (s, e) => Slide(b, 0, 180);
            b.MouseLeave += (s, e) => Slide(b, Rest(b), 260);
            b.MouseRightButtonUp += (s, e) => { e.Handled = true; Native.SetForegroundWindow(hwnd); var m = owner.AlertMenu(a); m.PlacementTarget = b; m.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint; m.IsOpen = true; };
            return b;
        }
        // So far to the left that just the icon looks out.
        static double Rest(Border b) { return (Ui.Flip ? 1 : -1) * (b.ActualWidth - 12 - 46); }
        static void Slide(Border b, double to, int ms) { b.RenderTransform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }); }

        static void Hop(Border b)
        {
            b.UpdateLayout(); int way = Ui.Flip ? -1 : 1; double away = -way * b.ActualWidth;
            var k = new DoubleAnimationUsingKeyFrames(); IEasingFunction soft = new CubicEase { EasingMode = EasingMode.EaseOut }, fall = new QuadraticEase { EasingMode = EasingMode.EaseIn }, rise = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            Action<double, double, IEasingFunction> to = (s, x, e) => k.KeyFrames.Add(new EasingDoubleKeyFrame(x, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(s)), e));
            to(0, away, null); to(0.32, 0, soft); // out, then three hops, each smaller than the one before
            double t = 0.55; foreach (double h in new[] { 11, 7, 3.5 }) { to(t, 0, null); to(t + 0.12, way * h, rise); to(t + 0.26, 0, fall); t += 0.30; }
            to(5.5, 0, null); to(5.85, Rest(b), soft);
            b.RenderTransform.BeginAnimation(TranslateTransform.XProperty, k);
        }
    }
}
