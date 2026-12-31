using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace EdgeDock
{
    // One part of the dial. Kind: app (programs and folders), web, do (something Windows or the panel does), keys, text.
    public class DialItem { public string Kind, Name, Value; public SpaceItem App; public int Mods, Key; }

    // The dial: a round menu that comes up around the mouse while Alt and the left button, or the keys that were chosen, are held.
    // Let go over a part and it is done. Let go without having moved, and it stays for a click.
    // The picture of it, used on the screen and in the settings. Two shapes: a disc with a name under each icon, and petals, each a piece of its
    // own. The skin is the picture of the glass, as large as the window; without it everything has one plain colour.
    class DialFace : Canvas
    {
        public const double R = 142, In = 47, Mid = 98, Edge = 26; public const int Most = 10;
        public const double Petal = 136, Root = 56, Hub = 44, Half = 3; // outer and inner end of the petals, the middle, half the gap between two
        class Piece { public ScaleTransform Size; public UIElement Lit; public Brush Ink; }
        readonly int count; readonly bool petals; readonly List<Piece> parts = new List<Piece>(); readonly List<string> names = new List<string>(); readonly TextBlock word, small; readonly string idle; readonly Brush ink, pale; int at = -1;
        public int At { get { return at; } }

        static Brush Of(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }
        static Brush Dark { get { return Of(255, 0x1C, 0x1B, 0x1A); } }
        public static Color Ground { get { return Theme.Dark ? Color.FromRgb(0x2D, 0x2D, 0x30) : Color.FromRgb(0xE9, 0xE8, 0xE5); } }
        static System.Windows.Media.Effects.Effect Shade(double blur, double deep, double by) { return new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = blur, ShadowDepth = deep, Direction = 270, Opacity = Theme.Dark ? by * 1.6 : by }; }

        // Null among the items: a part with a plus. Rest: what stands in the middle, null: the time. White: whether the writing on a part (-1: the middle) has to be white.
        public DialFace(PanelWindow owner, List<DialItem> items, string rest, Brush skin = null, Func<int, bool> white = null, double sharp = 1)
        {
            count = items.Count; idle = rest; petals = Store.C.DialShape == 1; bool glass = white != null; Width = Height = 2 * R; Background = Brushes.Transparent; double step = 360.0 / Math.Max(1, count);
            Func<int, bool> pale9 = white ?? (n => Theme.Dark); Brush fill = skin ?? new SolidColorBrush(Ground); bool mid = pale9(-1); ink = white == null ? Theme.Text : mid ? Brushes.White : Dark; pale = white == null ? Theme.Sub : mid ? Of(0xD0, 255, 255, 255) : Of(0xB8, 0x1C, 0x1B, 0x1A);
            // What never changes is drawn once and kept, with one shadow for all of it.
            var still = new Canvas { Width = 2 * R, Height = 2 * R, IsHitTestVisible = false, Effect = petals ? Shade(12, 2, 0.24) : null, CacheMode = new BitmapCache(sharp) { SnapsToDevicePixels = true } }; Children.Add(still);
            if (!petals)
            {
                still.Children.Add(new Path { Data = new EllipseGeometry(new Point(R, R), R - 1, R - 1), Fill = fill, Effect = Shade(24, 5, 0.26), IsHitTestVisible = false });
                still.Children.Add(new Path { Data = new EllipseGeometry(new Point(R, R), R - 1.5, R - 1.5), Stroke = Theme.Dark ? Of(0x20, 255, 255, 255) : glass ? Of(0x50, 255, 255, 255) : Of(0x0E, 0, 0, 0), StrokeThickness = 1, IsHitTestVisible = false });
            }
            for (int n = 0; n < count; n++)
            {
                var i = items[n]; double a = (n * step - 90) * Math.PI / 180, x = Math.Cos(a), y = Math.Sin(a); bool own = pale9(n); var q = new Piece { Size = new ScaleTransform(), Ink = white == null ? Theme.Text : own ? Brushes.White : Dark }; parts.Add(q);
                names.Add(i == null ? "添加" : i.Name == null ? "" : i.Name.StartsWith("Microsoft ", StringComparison.OrdinalIgnoreCase) && i.Name.Length > 12 ? i.Name.Substring(10) : i.Name); var all = new Canvas { Width = 2 * R, Height = 2 * R, IsHitTestVisible = false };
                var shape = petals ? Sector(n, Root, Petal, Half, 8) : Sector(n, In + 5, R - 7, 2, 9);
                if (petals) { still.Children.Add(new Path { Data = shape, Fill = fill }); still.Children.Add(new Path { Data = shape, Stroke = Theme.Dark ? Of(0x1C, 255, 255, 255) : glass ? Of(0x60, 255, 255, 255) : Of(0x0C, 0, 0, 0), StrokeThickness = 1 }); }
                // What is pointed at turns white and stands out a little, with a soft line round it for a shadow.
                var over = petals ? Sector(n, Root - 2, Petal + 5, Half - 1, 9) : shape; var lit = new Canvas { Opacity = 0 }; if (!glass) lit.Children.Add(new Path { Data = over, Stroke = Of(0x12, 0, 0, 0), StrokeThickness = 5, StrokeLineJoin = PenLineJoin.Round }); if (!glass || petals) lit.Children.Add(new Path { Data = over, Stroke = Of(0x1C, 0, 0, 0), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round });
                lit.Children.Add(new Path { Data = over, Fill = glass ? own ? Of(0x58, 255, 255, 255) : Of(0xE4, 255, 255, 255) : Theme.Dark ? Of(255, 0x58, 0x59, 0x5E) : Brushes.White }); q.Lit = lit; all.Children.Add(lit);
                double wide = petals ? 46 : 74; FrameworkElement f = i == null ? Ui.Glyph("\uE710", 17, Theme.Sub) : owner.DialPicture(i, petals ? 32 : 30, q.Ink); if (i == null) q.Ink = Theme.Sub; f.HorizontalAlignment = HorizontalAlignment.Center; f.VerticalAlignment = VerticalAlignment.Center; f.RenderTransformOrigin = new Point(0.5, 0.5); f.RenderTransform = q.Size;
                var p = new StackPanel { Width = wide }; var box = new Grid { Height = petals ? 46 : 32 }; box.Children.Add(f); p.Children.Add(box); if (!petals && i != null) { var t = Ui.Text(names[n], 11, q.Ink); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 3, 0, 0); p.Children.Add(t); }
                p.Measure(new Size(200, 200)); double far = petals ? 99 : 99; SetLeft(p, Math.Round(R + x * far - wide / 2)); SetTop(p, Math.Round(R + y * far - p.DesiredSize.Height / 2)); all.Children.Add(p); Children.Add(all);
            }
            still.Children.Add(new Path { Data = new EllipseGeometry(new Point(R, R), Hub, Hub), Fill = petals ? glass ? fill : Theme.Dark ? Of(255, 0x3C, 0x3C, 0x40) : Brushes.White : glass ? mid ? Of(0x30, 255, 255, 255) : Of(0x90, 255, 255, 255) : Theme.Dark ? Of(255, 0x3C, 0x3C, 0x40) : Brushes.White, Effect = glass || petals ? null : Shade(10, 2, 0.16), IsHitTestVisible = false });
            if (petals) still.Children.Add(new Path { Data = new EllipseGeometry(new Point(R, R), Hub - 0.5, Hub - 0.5), Stroke = Theme.Dark ? Of(0x1C, 255, 255, 255) : glass ? Of(0x60, 255, 255, 255) : Of(0x0C, 0, 0, 0), StrokeThickness = 1, IsHitTestVisible = false });
            word = Ui.Text("", 13, ink); word.TextWrapping = TextWrapping.Wrap; word.TextAlignment = TextAlignment.Center; word.MaxWidth = 2 * Hub - 10; word.MaxHeight = 40; word.HorizontalAlignment = HorizontalAlignment.Center;
            small = Ui.Text("", 11, pale); small.HorizontalAlignment = HorizontalAlignment.Center; var both = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; both.Children.Add(word); both.Children.Add(small);
            var middle = new Grid { Width = 2 * Hub, Height = 2 * Hub, IsHitTestVisible = false }; middle.Children.Add(both); SetLeft(middle, R - Hub); SetTop(middle, R - Hub); Children.Add(middle); Say(-1);
        }
        void Say(int n)
        {
            bool clock = n < 0 && idle == null; var t = DateTime.Now; word.Text = n >= 0 ? names[n] : clock ? t.ToString("HH:mm") : idle; word.FontSize = (clock ? 22 : n >= 0 ? 13 : 12) * Theme.FontScale; word.FontWeight = n >= 0 || clock ? FontWeights.SemiBold : FontWeights.Normal; word.Foreground = n >= 0 || clock ? ink : pale;
            small.Text = clock ? t.Month + "月" + t.Day + "日 周" + "日一二三四五六"[(int)t.DayOfWeek] : ""; small.Visibility = clock ? Visibility.Visible : Visibility.Collapsed;
        }

        // Which part lies in that direction from the middle; below zero: none.
        public static int Hit(double x, double y, int count)
        {
            if (count == 0 || x * x + y * y < In * In) return -1; double step = 360.0 / count, a = Math.Atan2(y, x) * 180 / Math.PI + 90 + step / 2;
            return (int)(((a % 360) + 360) % 360 / step) % count;
        }

        public void Mark(int n)
        {
            if (n == at) return; if (at >= 0) Light(at, false); at = n; if (n >= 0) Light(n, true); Say(n);
        }
        void Light(int n, bool on)
        {
            // As quick as the hand: a tenth of a second, and nothing swings or runs away.
            var q = parts[n]; bool moves = PanelWindow.Moving; q.Lit.BeginAnimation(OpacityProperty, new DoubleAnimation(on ? 1 : 0, TimeSpan.FromMilliseconds(moves ? 80 : 0)));
            var d = new DoubleAnimation(on ? 1.18 : 1, TimeSpan.FromMilliseconds(moves ? 110 : 0)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }; q.Size.BeginAnimation(ScaleTransform.ScaleXProperty, d); q.Size.BeginAnimation(ScaleTransform.ScaleYProperty, d);
        }
        // A part between two circles with round corners. The gap to its neighbours is equally wide everywhere.
        Geometry Sector(int n, double inner, double outer, double gap, double round)
        {
            double step = 360.0 / count, mid = n * step - 90, r2 = outer - round, r1 = inner + round, g1 = gap + round; Func<double, double, Point> at2 = (r, w) => new Point(R + r * Math.Cos(w * Math.PI / 180), R + r * Math.Sin(w * Math.PI / 180));
            if (count == 1) return new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(new Point(R, R), outer, outer), new EllipseGeometry(new Point(R, R), inner, inner));
            double h = Math.Min(step, 340) / 2, a2 = h - Math.Asin(g1 / r2) * 180 / Math.PI, a1 = Math.Max(0.2, h - Math.Asin(Math.Min(1, g1 / r1)) * 180 / Math.PI);
            var g = new StreamGeometry(); using (var c = g.Open())
            {
                c.BeginFigure(at2(r2, mid - a2), true, true); c.ArcTo(at2(r2, mid + a2), new Size(r2, r2), 0, a2 > 90, SweepDirection.Clockwise, true, true);
                c.LineTo(at2(r1, mid + a1), true, true); c.ArcTo(at2(r1, mid - a1), new Size(r1, r1), 0, a1 > 90, SweepDirection.Counterclockwise, true, true);
            }
            var pen = new Pen(Brushes.Black, 2 * round) { LineJoin = PenLineJoin.Round }; var all = Geometry.Combine(g, g.GetWidenedPathGeometry(pen, 0.05, ToleranceType.Absolute), GeometryCombineMode.Union, null, 0.05, ToleranceType.Absolute); all.Freeze(); return all;
        }
    }

    // Listens to the buttons of the mouse, but only while Alt is held or the dial is on the screen. It has a thread of its own, so that the
    // mouse never has to wait for the panel.
    static class DialHook
    {
        delegate IntPtr Call(int code, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct INFO { public Native.POINT At; public int Data, Flags, Time; public IntPtr Extra; }
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, Call f, IntPtr module, int thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        static readonly Call call = On; static IntPtr hook; static Dispatcher own; static DispatcherTimer end; static PanelWindow to; static bool eat, eatRight;
        public static volatile bool Mouse, Open; // the mouse may call it up; it is there, or on its way
        static volatile int cx, cy, reach;
        public static bool Listening { get { return hook != IntPtr.Zero; } }

        // These need Alt and a click themselves.
        static readonly HashSet<string> Need = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "photoshop", "illustrator", "indesign", "afterfx", "animate", "adobe premiere pro", "lightroom", "acad", "sldworks", "revit", "rhino", "sketchup", "3dsmax", "maya", "blender", "cinema 4d", "zbrush", "houdinifx", "unity", "unrealeditor", "ue4editor", "godot", "figma", "krita", "clipstudiopaint", "sai2", "coreldrw", "resolve", "code", "cursor", "devenv", "idea64", "pycharm64", "webstorm64", "clion64", "rider64", "goland64", "studio64", "sublime_text", "notepad++" };

        public static void Ready(PanelWindow panel)
        {
            to = panel; if (own != null) return; var up = new ManualResetEvent(false);
            var t = new Thread(() => { own = Dispatcher.CurrentDispatcher; end = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) }; end.Tick += (s, e) => { if (!Open && !eat && !eatRight && !Down(0x12)) Stop(); }; up.Set(); Dispatcher.Run(); });
            t.IsBackground = true; t.Priority = ThreadPriority.Highest; t.SetApartmentState(ApartmentState.STA); t.Start(); up.WaitOne(3000);
        }
        public static void Arm() { if (own != null && hook == IntPtr.Zero) own.BeginInvoke(DispatcherPriority.Send, new Action(() => { if (hook == IntPtr.Zero) hook = SetWindowsHookEx(14, call, GetModuleHandle(null), 0); end.Start(); })); }
        static void Stop() { end.Stop(); if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
        public static void Round(int x, int y, int r) { cx = x; cy = y; reach = r; }
        static bool Down(int k) { return Native.GetAsyncKeyState(k) < 0; }

        static IntPtr On(int code, IntPtr w, IntPtr l)
        {
            if (code == 0 && w.ToInt32() != 0x200) try { if (Take(w.ToInt32(), l)) return new IntPtr(1); } catch (Exception e) { Util.Log(e); }
            return CallNextHookEx(hook, code, w, l);
        }
        static void Tell(Action<PanelWindow> a) { var p = to; p.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => a(p))); }
        static bool Take(int m, IntPtr l)
        {
            if (m == 0x202) { if (!eat) return false; eat = false; Tell(p => p.DialUp()); return true; }
            if (m == 0x205) { if (!eatRight) return false; eatRight = false; Tell(p => p.DialRight()); return true; }
            if (m != 0x201 && m != 0x204 && m != 0x207) return false; var c = ((INFO)Marshal.PtrToStructure(l, typeof(INFO))).At;
            if (Open && reach > 0)
            {
                double x = c.X - cx, y = c.Y - cy; if (x * x + y * y > (double)reach * reach) { if (!eat) Tell(p => p.DialGone()); return false; } // somewhere else
                if (m == 0x204) { eatRight = true; return true; } if (m == 0x201) { eat = true; Tell(p => p.DialDown()); return true; }
                return false;
            }
            if (m != 0x201) return false; eat = false;
            if (Open || !Mouse || !Down(0x12) || Down(0x11) || Down(0x10) || Down(0x5B) || Down(0x5C)) return false;
            if (Native.ForegroundIsFullscreen(WF.Screen.FromPoint(new System.Drawing.Point(c.X, c.Y)).Bounds)) return false; // a game
            uint pid; Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid); string exe = pid == 0 ? null : Named.PathOf(pid); if (exe != null && Need.Contains(System.IO.Path.GetFileNameWithoutExtension(exe))) return false;
            reach = 0; Open = eat = true; Tell(p => p.ShowDial(c, 0)); return true;
        }
    }

    // The dial on the screen. It never takes the keyboard, so that shortcuts and text reach the window one was in.
    class DialWindow : Window
    {
        const double Edge = DialFace.Edge; readonly PanelWindow owner; readonly IntPtr hwnd, front; readonly List<DialItem> items; DialFace face; readonly Canvas all = new Canvas(); readonly DispatcherTimer watch; readonly ScaleTransform size = new ScaleTransform();
        Native.POINT start, last; double mx, my, k; int key, pressed = -1; bool held, moved, gone; DateTime since = DateTime.UtcNow;

        // key: held on the keyboard, 0: the button of the mouse.
        public DialWindow(PanelWindow panel, List<DialItem> list, int key)
        {
            owner = panel; items = list; this.key = key; held = true; front = Native.GetForegroundWindow(); WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ShowInTaskbar = ShowActivated = false; Topmost = true; ResizeMode = ResizeMode.NoResize; Focusable = false;
            Title = "Portside"; FontFamily = Theme.Font; Width = Height = 2 * (DialFace.R + Edge); Content = all;
            hwnd = new WindowInteropHelper(this).EnsureHandle(); Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x080000A0); // no keyboard, no taskbar, and the mouse goes through
            watch = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(12) }; watch.Tick += (s, e) => Look();
            Closed += (s, e) => watch.Stop();
        }

        public void Come(Native.POINT c, System.Drawing.Rectangle area, double scale)
        {
            k = scale; start = last = c; double r = DialFace.R * scale + 6, whole = Width * scale / 2; mx = Math.Max(area.Left + r, Math.Min(area.Right - r, c.X)); my = Math.Max(area.Top + r, Math.Min(area.Bottom - r, c.Y));
            int px = (int)Math.Round(mx - whole), py = (int)Math.Round(my - whole), pw = (int)Math.Ceiling(Width * scale); mx = px + whole; my = py + whole; DialHook.Round((int)mx, (int)my, (int)(DialFace.R * scale));
            ImageBrush skin = null; Func<int, bool> white = null;
            if (Store.C.DialLook != 1) try { using (var bmp = new System.Drawing.Bitmap(pw, pw, System.Drawing.Imaging.PixelFormat.Format32bppRgb)) { using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(px, py, 0, 0, bmp.Size); skin = Skin(bmp, scale, items.Count, out white); } } catch (System.ComponentModel.Win32Exception e) { Util.Log(e); }
            face = new DialFace(owner, items, null, skin, white, scale); Canvas.SetLeft(face, Edge); Canvas.SetTop(face, Edge); all.Children.Add(face);
            Native.SetWindowPos(hwnd, IntPtr.Zero, px, py, 0, 0, 0x15); Screens.Fit(this, hwnd, scale); Native.SetWindowPos(hwnd, new IntPtr(-1), px, py, 0, 0, 0x11);
            if (PanelWindow.Moving)
            {
                all.RenderTransformOrigin = new Point(0.5, 0.5); all.Width = Width; all.Height = Height; all.RenderTransform = size; all.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(90)));
                var grow = new DoubleAnimation(0.82, 1, TimeSpan.FromMilliseconds(190)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 } }; size.BeginAnimation(ScaleTransform.ScaleXProperty, grow); size.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
            }
            Show(); watch.Start();
        }

        // The material, made of what lies behind. White: whether writing on it has to be white, null: the usual colours.
        internal static ImageBrush Skin(System.Drawing.Bitmap bmp, double scale, int count, out Func<int, bool> white)
        {
            white = null; ImageBrush skin = null; int look = Store.C.DialLook, pw = bmp.Width; double full = 2 * (DialFace.R + Edge);
            if (look == 0) { skin = Glass.FromBitmap(bmp, scale).Mist(pw, pw, DialFace.Ground, Theme.Dark ? 0.80 : 0.72); Glass.Forget(); }
            else if (look == 2)
            {
                var drops = new List<Liquid.Drop>(); double c0 = pw / 2.0;
                if (Store.C.DialShape == 1) { for (int n = 0; n < count; n++) drops.Add(new Liquid.Drop { X = c0, Y = c0, W = 2 * DialFace.Petal * scale, H = 2 * DialFace.Petal * scale, In = DialFace.Root * scale, Turn = n * 360.0 / count - 90, Part = 180.0 / count, Gap = DialFace.Half * scale, Round = 8 * scale }); drops.Add(new Liquid.Drop { X = c0, Y = c0, W = 2 * DialFace.Hub * scale, H = 2 * DialFace.Hub * scale }); }
                else drops.Add(new Liquid.Drop { X = c0, Y = c0, W = 2 * DialFace.R * scale, H = 2 * DialFace.R * scale });
                skin = Liquid.FromBitmap(bmp, scale, Theme.Dark, drops.ToArray(), 9); if (skin != null) { bool low = drops.Average(q => q.Light) < 135; white = n => low; }
            }
            if (skin == null) return null; skin = skin.Clone(); skin.ViewportUnits = BrushMappingMode.Absolute; skin.Viewport = new Rect(-Edge, -Edge, full, full); skin.Freeze(); return skin;
        }

        int Over()
        {
            double x = (last.X - mx) / k, y = (last.Y - my) / k; if (!moved || !held && x * x + y * y > DialFace.R * DialFace.R) return -1; // held, the direction is enough
            return DialFace.Hit(x, y, items.Count);
        }
        void Look()
        {
            if (gone) return; Native.POINT c; Native.GetCursorPos(out c); if (c.X != last.X || c.Y != last.Y) since = DateTime.UtcNow; last = c;
            if (!moved && Math.Abs(c.X - start.X) + Math.Abs(c.Y - start.Y) > 8 * k) moved = true; face.Mark(Over());
            if (key != 0 && held && Native.GetAsyncKeyState(key) >= 0) { LetGo(); return; }
            if (Native.GetAsyncKeyState(27) < 0 || !held && Native.GetForegroundWindow() != front || (DateTime.UtcNow - since).TotalSeconds > 20) Go();
        }
        void LetGo() { int n = Over(); held = false; if (n >= 0) Do(n); else if (moved) Go(); else moved = true; } // from now on it takes a click
        public void Down() { Look(); if (!held) pressed = face.At; }
        public void Up() { if (gone) return; Look(); if (gone) return; if (held && key == 0) { LetGo(); return; } int n = Over(); if (n < 0) Go(); else if (n == pressed || held) Do(n); }
        void Do(int n) { var i = items[n]; Go(); owner.DialDo(i); }
        public void Go()
        {
            if (gone) return; gone = true; watch.Stop(); DialHook.Open = false; DialHook.Round(0, 0, 0); owner.DialClosed(this);
            if (!PanelWindow.Moving) { Close(); return; }
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(100)); fade.Completed += (s, e) => Close(); all.BeginAnimation(OpacityProperty, fade);
        }
    }

    public partial class PanelWindow
    {
        internal static bool Moving { get { return !Store.C.NoMotion && SystemParameters.ClientAreaAnimation; } }
        DialWindow dial; public bool DialKeyWorks { get; private set; }
        static bool DialMouse { get { return !Store.C.NoDialMouse && !Store.C.Light; } }
        void ReadyDial() { DialHook.Mouse = DialMouse; if (DialMouse || DialKeyWorks) DialHook.Ready(this); }

        // What Windows or the panel can do, with symbol and name.
        static readonly string[][] Doings =
        {
            new[] { "shot", "\uE722", "截图" }, new[] { "desk", "\uE7F4", "返回桌面" }, new[] { "lock", "\uE72E", "锁屏" }, new[] { "mute", "\uE74F", "静音" }, new[] { "play", "\uE768", "播放暂停" }, new[] { "next", "\uF8AD", "下一首" },
            new[] { "launch", "\uE721", "启动台" }, new[] { "stash", "\uE896", "暂存" }, new[] { "notes", "\uE73E", "待办" }, new[] { "panel", "\uE8A9", "打开面板" }, new[] { "task", "\uE9D9", "任务管理器" }, new[] { "clean", "\uE72C", "清理内存" }
        };
        static DialItem Doing(string id) { return new DialItem { Kind = "do", Value = id, Name = Doings.First(d => d[0] == id)[2] }; }

        // To begin with: the programs of the teams, else those that are pinned, and a few things that are always of use.
        List<DialItem> DialItems()
        {
            var c = Store.C; if (c.Dial != null) return c.Dial;
            var l = c.Teams.SelectMany(t => t.Items).Concat(c.Apps.Select(a => TeamItem(a))).GroupBy(Scanner.TeamKey).Select(g => g.First()).Take(5).Select(i => new DialItem { Kind = "app", Name = i.Name, App = i }).ToList();
            foreach (string id in new[] { "shot", "stash", "desk" }) l.Add(Doing(id)); c.Dial = l; Store.Save(); return l;
        }

        internal FrameworkElement DialPicture(DialItem i, double size, Brush ink = null)
        {
            if (i.Kind == "app" && i.App != null) return TeamFace(i.App, size);
            if (i.Kind == "web") { var g = new Grid { Width = size, Height = size }; var globe = Ui.Glyph("\uE774", size * 0.72, Theme.Text); var img = Ui.Img(size - 2); g.Children.Add(globe); g.Children.Add(img); Icons.Site(img, i.Value, () => globe.Visibility = Visibility.Collapsed); return g; }
            var d = i.Kind == "do" ? Doings.FirstOrDefault(x => x[0] == i.Value) : null; return Ui.Glyph(d != null ? d[1] : i.Kind == "keys" ? "\uE765" : "\uE8D2", size * 0.75, ink ?? Theme.Text);
        }

        // ---------- called up ----------

        [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, int flags, IntPtr extra);
        internal void ShowDial(Native.POINT c, int key)
        {
            tapClean = false; tapUp = DateTime.MinValue; if (Pressed(0x12)) { keybd_event(0xE8, 0, 0, IntPtr.Zero); keybd_event(0xE8, 0, 2, IntPtr.Zero); } // a key that does nothing, or the window would open its menu when Alt goes up
            if (dial != null) dial.Go(); var l = DialItems().Take(DialFace.Most).ToList(); if (l.Count == 0) { DialHook.Open = false; DialSettings(); return; }
            DialHook.Ready(this); DialHook.Open = true; DialHook.Arm(); DialWindow w = null;
            try { w = dial = new DialWindow(this, l, key); var area = WF.Screen.FromPoint(new System.Drawing.Point(c.X, c.Y)).WorkingArea; w.Come(c, area, ScaleOf(area)); }
            catch (Exception e) { Util.Log(e); DialHook.Open = false; dial = null; if (w != null) w.Close(); }
        }
        void DialByKey() { if (dial != null) { dial.Go(); return; } Native.POINT c; Native.GetCursorPos(out c); ShowDial(c, Store.C.DialKey); }
        internal void DialDown() { if (dial != null) dial.Down(); }
        internal void DialUp() { if (dial != null) dial.Up(); }
        internal void DialGone() { if (dial != null) dial.Go(); }
        internal void DialRight() { if (dial == null) return; dial.Go(); DialSettings(); }
        internal void DialClosed(DialWindow w) { if (dial == w) dial = null; }

        // The panel comes for it, wherever the mouse is.
        void Bring() { wasIn = false; if (alone) outSince = null; if (!shown) { Native.POINT c; Native.GetCursorPos(out c); ShowPanel(WF.Screen.FromPoint(new System.Drawing.Point(c.X, c.Y))); } entered = false; }
        void DialSettings() { Bring(); settingsPage = TeamsAt; settingsScroll = 0; ShowSettings(); }

        internal async void DialDo(DialItem i)
        {
            try
            {
                // Windows lets a program bring a window to the front only if it had the last input. An empty one of its own counts, and does nothing.
                if (i.Kind != "keys" && i.Kind != "text") SendInput(1, new[] { new KEYIN() }, Marshal.SizeOf(typeof(KEYIN)));
                if (i.Kind == "app")
                {
                    string lost = await scanner.Single(new Team { Items = { i.App } }, i.App, IntPtr.Zero, new Dictionary<SpaceItem, IntPtr>(), null);
                    if (lost != null) Held(() => Ui.Say("没有打开：" + lost));
                }
                else if (i.Kind == "web") OpenSite(new SiteItem { Name = i.Name, Url = i.Value });
                else if (i.Kind == "keys" || i.Kind == "text")
                {
                    for (int n = 0; n < 60 && Holding(); n++) await Task.Delay(20); // Alt is still down, and would go along with it
                    if (i.Kind == "keys") Chord(i.Mods, i.Key); else TypeOut(i.Value);
                }
                else await Doing9(i.Value);
            }
            catch (Exception e) { Util.Log(e); Held(() => Ui.Say("「" + i.Name + "」没有成功：" + e.Message)); }
        }
        async Task Doing9(string id)
        {
            switch (id)
            {
#if WIN7
                case "shot": Util.Start("SnippingTool.exe"); break;
#else
                case "shot": Util.Start("ms-screenclip:"); break;
#endif
                case "desk": ShowDesktop(); break;
                case "lock": LockWorkStation(); break;
                case "mute": await Task.Run(() => { int v; bool m; SystemState.Loud(out v, out m); SystemState.SetMute(!m); }); break;
                case "play": await media.Toggle(); break;
                case "next": await media.Next(); break;
                case "launch": if (!launchOpen) Launch(); break;
                case "stash": Bring(); if (!stashOpen) ToggleStash(); break;
                case "notes": Bring(); ShowNotes(); break;
                case "panel": Bring(); break;
                case "task": Util.Start("taskmgr.exe"); break;
                case "clean": cleanedAt = DateTime.UtcNow; await Memory.Clean(false); break;
            }
        }
        [StructLayout(LayoutKind.Sequential)] struct KEYIN { public int type, pad; public ushort key, scan; public int flags, time; public IntPtr extra; public long rest; }
        [DllImport("user32.dll", SetLastError = true)] static extern int SendInput(int n, KEYIN[] i, int size);
        static bool Holding() { return Pressed(0x10) || Pressed(0x11) || Pressed(0x12) || Pressed(0x5B) || Pressed(0x5C); }
        static KEYIN Stroke(int key, int scan, int flags) { return new KEYIN { type = 1, key = (ushort)key, scan = (ushort)scan, flags = flags }; }
        static void Chord(int mods, int key)
        {
            var with = new[] { 2, 1, 4, 8 }.Where(m => (mods & m) != 0).Select(m => m == 2 ? 0x11 : m == 1 ? 0x12 : m == 4 ? 0x10 : 0x5B).ToList(); var l = with.Select(m => Stroke(m, 0, 0)).ToList();
            int far = key >= 0x21 && key <= 0x2E || key >= 0xA6 && key <= 0xB7 || key == 0x5B || key == 0x6F ? 1 : 0; l.Add(Stroke(key, 0, far)); l.Add(Stroke(key, 0, far | 2)); with.Reverse(); l.AddRange(with.Select(m => Stroke(m, 0, 2))); SendInput(l.Count, l.ToArray(), Marshal.SizeOf(typeof(KEYIN)));
        }
        static void TypeOut(string s) { var l = s.SelectMany(c => new[] { Stroke(0, c, 4), Stroke(0, c, 6) }).ToArray(); if (l.Length > 0) SendInput(l.Length, l, Marshal.SizeOf(typeof(KEYIN))); }

        // ---------- in the settings ----------

        static double f0() { return 2 * (DialFace.R + DialFace.Edge); }
        static ImageBrush Picture(System.Drawing.Bitmap b)
        {
            var d = b.LockBits(new System.Drawing.Rectangle(0, 0, b.Width, b.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            try { var s = System.Windows.Media.Imaging.BitmapSource.Create(b.Width, b.Height, 96, 96, PixelFormats.Bgr32, null, d.Scan0, d.Stride * b.Height, d.Stride); s.Freeze(); var r = new ImageBrush(s) { Stretch = Stretch.Fill }; r.Freeze(); return r; } finally { b.UnlockBits(d); }
        }
        // Hills in quiet colours.
        static System.Drawing.Bitmap DialScene(int w)
        {
            var b = new System.Drawing.Bitmap(w, w, System.Drawing.Imaging.PixelFormat.Format32bppRgb); float u = w / 100f; Func<int, System.Drawing.Color> of = v => { var c = System.Drawing.Color.FromArgb(v); double by = Theme.Dark ? 0.55 : 1; return System.Drawing.Color.FromArgb((int)(c.R * by), (int)(c.G * by), (int)(c.B * by)); };
            using (var g = System.Drawing.Graphics.FromImage(b))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; using (var sky = new System.Drawing.Drawing2D.LinearGradientBrush(new System.Drawing.Rectangle(0, 0, w, w), of(0xDDD3C4), of(0xC9A58C), 90f)) g.FillRectangle(sky, 0, 0, w, w);
                Action<int, float, float, float, float> hill = (c, x, y, a, h) => { using (var p = new System.Drawing.SolidBrush(of(c))) g.FillEllipse(p, x * u, y * u, a * u, h * u); };
                hill(0xF1E9DC, 64, 9, 20, 20); hill(0xA9A08E, -30, 44, 95, 90); hill(0x7F8A80, 35, 55, 100, 90); hill(0x55645F, -20, 74, 110, 80);
            }
            return b;
        }
        void DialPage(Panel p)
        {
            var c = Store.C; Heading(p, "轮盘"); var g = Group(p);
            Toggle(g, "按住 Alt + 左键呼出", !c.NoDialMouse, v => { c.NoDialMouse = !v; Store.Save(); SetHotkey(); ShowSettings(); }, "滑到一格，松手就打开。原地点一下，轮盘会留着，再慢慢点。");
            var k = Pill(KeyName(c.DialMods, c.DialKey) + (c.DialKey != 0 && !DialKeyWorks ? "（被占用）" : "")); Ui.Click(k, () => AskHotkey(5)); Line(g, "自定义按键", k);
            if (!c.NoDialMouse) { var n = Note("PS、CAD、VS Code 这类自己要用 Alt + 左键的软件里不会弹出，用自定义按键就行。"); n.Margin = new Thickness(9, 0, 9, 9); g.Children.Add(n); }
            Choice(g, "形状", new[] { "圆盘", "花瓣" }, c.DialShape, i => { c.DialShape = i; Store.Save(); ShowSettings(); }); Choice(g, "材质", new[] { "磨砂", "纯净", "液态玻璃" }, c.DialLook, i => { c.DialLook = i; Store.Save(); ShowSettings(); });

            var l = DialItems(); bool more = l.Count < DialFace.Most; var show = l.Cast<DialItem>().ToList(); if (more) show.Add(null); g = Group(p); ((FrameworkElement)g.Parent).Margin = new Thickness(0, 8, 0, 0);
            // On a small picture, so that the material can be seen.
            double full = f0(); Func<int, bool> white = null; ImageBrush under, skin; using (var bmp = DialScene((int)(full * 2))) { under = Picture(bmp); skin = DialWindow.Skin(bmp, 2, show.Count, out white); }
            var f = new DialFace(this, show, "点一格来换", skin, white, 2); var all = new Border { Width = full, Height = full, Margin = new Thickness(0, 10, 0, 8), HorizontalAlignment = HorizontalAlignment.Center, CornerRadius = new CornerRadius(14), Background = under, Child = f }; f.HorizontalAlignment = HorizontalAlignment.Center; f.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(all);
            Func<MouseEventArgs, int> over = e => { var q = e.GetPosition(f); double x = q.X - DialFace.R, y = q.Y - DialFace.R; return x * x + y * y > DialFace.R * DialFace.R ? -1 : DialFace.Hit(x, y, show.Count); }; int from = -1; f.Tag = "dial";
            f.MouseMove += (s, e) => f.Mark(over(e)); f.MouseLeave += (s, e) => { if (!f.IsMouseCaptured) f.Mark(-1); };
            f.MouseLeftButtonDown += (s, e) => { from = over(e); e.Handled = true; if (from >= 0) f.CaptureMouse(); }; f.MouseLeftButtonUp += (s, e) =>
            {
                int a = from, b = over(e); from = -1; f.ReleaseMouseCapture(); e.Handled = true; if (a < 0 || b < 0) return; if (a == b) { DialMenu(f, a); return; }
                if (a >= l.Count) return; var i = l[a]; l.RemoveAt(a); l.Insert(Math.Min(b, l.Count), i); Store.Save(); ShowSettings();
            };
            f.MouseRightButtonUp += (s, e) => { e.Handled = true; int n = over(e); if (n >= 0) DialMenu(f, n); };
            var how = Note("点一格来换内容，拖动能调顺序，最多 " + DialFace.Most + " 格。"); how.TextAlignment = TextAlignment.Center; how.Margin = new Thickness(9, 0, 9, 10); g.Children.Add(how);
        }

        void DialMenu(FrameworkElement at, int n)
        {
            var l = DialItems(); var was = n < l.Count ? l[n] : null; var m = Menu(); Action<DialItem> put = i => { if (i == null) return; if (was != null && l.Contains(was)) l[l.IndexOf(was)] = i; else l.Add(i); Store.Save(); if (settingsOpen) ShowSettings(); };
            m.Items.Add(Ui.Item("软件或文件夹…", () => DialApps(was))); m.Items.Add(Ui.Item("网站…", () => Held(() => put(AskWeb(was)))));
            var sys = new MenuItem { Header = "系统和 Portside" }; foreach (var x in Doings) { var d = x; sys.Items.Add(Ui.Item(d[1], d[2], () => put(Doing(d[0])))); } m.Items.Add(sys);
            m.Items.Add(Ui.Item("按一组快捷键…", () => Held(() => put(AskChord(was))))); m.Items.Add(Ui.Item("输入一段文字…", () => Held(() => put(AskText(was)))));
            if (was != null)
            {
                m.Items.Add(Ui.Item("改名…", () => Held(() => { var r = Ui.Ask("改名", new[] { "名称" }, new[] { was.Name }); if (r == null || r[0].Length == 0) return; was.Name = r[0]; Store.Save(); ShowSettings(); })));
                m.Items.Add(Ui.Item("移除这一格", () => { l.Remove(was); Store.Save(); ShowSettings(); }));
            }
            Dress(m); m.PlacementTarget = at; m.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint; m.IsOpen = true;
        }
        // Several may be chosen: the first takes this place, the others the free ones.
        void DialApps(DialItem was)
        {
            var t = new Team(); if (was != null && was.Kind == "app") t.Items.Add(was.App);
            PickTeam(t, null, made =>
            {
                if (!made) return; var l = DialItems(); int at = was == null ? -1 : l.IndexOf(was); if (at >= 0) l.RemoveAt(at); else at = l.Count;
                foreach (var i in t.Items) { if (l.Count >= DialFace.Most) break; if (l.Any(x => x.Kind == "app" && Scanner.TeamKey(x.App) == Scanner.TeamKey(i))) continue; l.Insert(Math.Min(at++, l.Count), new DialItem { Kind = "app", Name = i.Name, App = i }); }
                Store.Save(); if (settingsOpen) ShowSettings();
            });
        }
        static DialItem AskWeb(DialItem was)
        {
            bool same = was != null && was.Kind == "web"; var r = Ui.Ask("网站", new[] { "名称", "网址" }, new[] { same ? was.Name : "", same ? was.Value : "https://" }); if (r == null) return null;
            string url = r[1]; if (url.Length > 0 && url.IndexOf("://", StringComparison.Ordinal) < 0) url = "https://" + url; Uri u; if (!Uri.TryCreate(url, UriKind.Absolute, out u) || u.Scheme != "http" && u.Scheme != "https" || u.Host.Length == 0) { Ui.Say("这个网址不对，检查一下再填。"); return null; }
            return new DialItem { Kind = "web", Value = url, Name = r[0].Length > 0 ? r[0] : u.Host };
        }
        static DialItem AskText(DialItem was)
        {
            bool same = was != null && was.Kind == "text"; var r = Ui.Ask("输入一段文字", new[] { "名称", "要输入的文字（会存在本机，别放密码）" }, new[] { same ? was.Name : "", same ? was.Value : "" }); if (r == null || r[1].Length == 0) return null;
            return new DialItem { Kind = "text", Value = r[1], Name = r[0].Length > 0 ? r[0] : r[1].Length > 8 ? r[1].Substring(0, 8) : r[1] };
        }
        static DialItem AskChord(DialItem was)
        {
            bool same = was != null && was.Kind == "keys"; int mods = same ? was.Mods : 0, key = same ? was.Key : 0; var p = new StackPanel(); p.Children.Add(Note("直接按下要用的快捷键，比如 Ctrl + C。选中这一格时，会替你按一次。"));
            var text = new TextBlock { Text = KeyName(mods, key), FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = Theme.Text, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 4) }; p.Children.Add(text);
            var ok = new Button { Content = "确定", IsDefault = true, Focusable = false }; var no = new Button { Content = "取消", Focusable = false }; var w = Ui.Dialog("按一组快捷键", p, no, ok);
            w.PreviewKeyDown += (s, e) =>
            {
                e.Handled = true; var k = e.Key == Key.System ? e.SystemKey : e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key; if (k == Key.LeftCtrl || k == Key.RightCtrl || k == Key.LeftAlt || k == Key.RightAlt || k == Key.LeftShift || k == Key.RightShift || k == Key.LWin || k == Key.RWin) return;
                var m = Keyboard.Modifiers; mods = ((m & ModifierKeys.Alt) != 0 ? 1 : 0) | ((m & ModifierKeys.Control) != 0 ? 2 : 0) | ((m & ModifierKeys.Shift) != 0 ? 4 : 0) | ((m & ModifierKeys.Windows) != 0 ? 8 : 0); key = KeyInterop.VirtualKeyFromKey(k); text.Text = KeyName(mods, key);
            };
            ok.Click += (s, e) => w.DialogResult = true; no.Click += (s, e) => w.DialogResult = false; if (w.ShowDialog() != true || key == 0) return null;
            return new DialItem { Kind = "keys", Mods = mods, Key = key, Name = same && was.Name != KeyName(was.Mods, was.Key) ? was.Name : KeyName(mods, key).Replace(" ", "") };
        }
    }
}