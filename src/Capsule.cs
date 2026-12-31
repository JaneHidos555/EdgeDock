using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace EdgeDock
{
    // What stays when the panel has gone: a small capsule with the time. While music plays it carries the cover, and something new comes out
    // of it instead of a card. It may be put anywhere; the panel comes from its own edge all the same.
    class CapsuleWindow : Window
    {
        const double High = 40, Pad = 14, Wide = 380; readonly PanelWindow owner; readonly IntPtr hwnd; readonly DispatcherTimer beat; readonly OnTop upper = new OnTop();
        readonly Border body = new Border { Height = High, CornerRadius = new CornerRadius(High / 2), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Pad, 0, Pad, 0), Cursor = Cursors.Hand };
        readonly Border shade = new Border { Height = High, CornerRadius = new CornerRadius(High / 2), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Pad, 0, Pad, 0), IsHitTestVisible = false };
        readonly Grid room = new Grid { ClipToBounds = true }; readonly ScaleTransform size = new ScaleTransform();
        FrameworkElement now; TextBlock clock; string key; Alert newest; string song; DateTime wideUntil; int beats, side; double k = 1; Color worn; Brush ink, pale; bool low; readonly Border veil = new Border { IsHitTestVisible = false, CornerRadius = new CornerRadius(High / 2) }; bool over, back; int drag, offX, offY; Native.POINT from; FrameworkElement keys;
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetMessagePos();
        public bool Gone { get; private set; }

        public CapsuleWindow(PanelWindow panel)
        {
            owner = panel; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ShowInTaskbar = ShowActivated = false; Topmost = true; ResizeMode = ResizeMode.NoResize; Focusable = false; Title = "Portside"; UseLayoutRounding = true;
            Width = Wide; Height = High + 2 * Pad; var all = new Grid { RenderTransform = size, RenderTransformOrigin = new Point(0.5, 0.5) }; all.Children.Add(shade); all.Children.Add(body); Content = all; { var both = new Grid(); both.Children.Add(veil); both.Children.Add(room); body.Child = both; } body.SizeChanged += (s, e) => { was = null; Edge(); if (Glassy) Paint(); };
            hwnd = new WindowInteropHelper(this).EnsureHandle(); Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x08000000 | 0x80); // never takes the keyboard, not in Alt+Tab
            shade.SetBinding(WidthProperty, new System.Windows.Data.Binding("ActualWidth") { Source = body });
            beat = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) }; beat.Tick += (s, e) => Beat();
            body.MouseEnter += (s, e) => { over = true; Look(); }; body.MouseLeave += (s, e) => { over = false; Look(); };
            body.PreviewMouseLeftButtonDown += (s, e) => { if (keys != null && keys.IsMouseOver) return; Native.RECT r; Native.GetWindowRect(hwnd, out r); int at = GetMessagePos(); from = new Native.POINT { X = (short)(at & 0xFFFF), Y = (short)(at >> 16) }; /* where it was pressed, the mouse may be further already */ offX = from.X - r.L; offY = from.Y - r.T; drag = 1; body.CaptureMouse(); e.Handled = true; };
            body.PreviewMouseMove += (s, e) => { if (drag > 0) Drag(); };
            body.PreviewMouseLeftButtonUp += (s, e) => { if (drag == 0) return; if (drag == 2) Drag(); int was = drag; drag = 0; body.ReleaseMouseCapture(); e.Handled = true; if (was == 2) { Stay(); return; } var a = Newest(); if (a != null) owner.Answer(a); else owner.FromCapsule(Screen()); };
            body.LostMouseCapture += (s, e) => { if (drag == 2) { drag = 0; Stay(); } drag = 0; };
            body.MouseRightButtonUp += (s, e) => { e.Handled = true; Native.SetForegroundWindow(hwnd); var a = Newest(); var m = a != null ? owner.AlertMenu(a) : owner.CapsuleMenu(); m.PlacementTarget = body; m.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint; m.IsOpen = true; };
            sight = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) }; sight.Tick += (s, e) => See(); IsVisibleChanged += (s, e) => { if (!IsVisible) sight.Stop(); };
            body.MouseWheel += (s, e) => { if ((Keyboard.Modifiers & ModifierKeys.Control) == 0 && Native.GetAsyncKeyState(0x11) >= 0) return; e.Handled = true; Store.C.CapZoom = Math.Max(70, Math.Min(200, Zoom + (e.Delta > 0 ? 5 : -5))); Store.Save(); Place(); Under(); };
            Closed += (s, e) => { beat.Stop(); sight.Stop(); Gone = true; }; Dress();
        }

        // After a change of colours or size.
        public void Dress()
        {
            FontFamily = Theme.Font; var c = worn = Theme.Back; bool glass = Glassy; ink = Theme.Text; pale = Theme.Sub; low = Theme.Dark; if (Store.C.CapLook == 2) Inks(low); body.BorderThickness = new Thickness(glass ? 0 : 1); body.BorderBrush = Theme.Stroke; veil.Background = null;
            body.Background = new SolidColorBrush(Color.FromArgb((byte)(Store.C.CapPlain * 2.55), c.R, c.G, c.B)); if (glass) { if (behind != null) Paint(); if (IsVisible) sight.Start(); } else { sight.Stop(); was = null; }
            shade.Background = new SolidColorBrush(c); shade.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Direction = 270, Opacity = Theme.Dark ? 0.4 : 0.2 }; key = null; if (IsVisible) { Look(); Place(); if (glass) Under(); }
        }

        // ---------- the glass ----------

        // It stays on the screen, so what lies behind it changes. A window can be left out of pictures of the screen for a moment; that shows what is behind.
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, int a);
        System.Drawing.Bitmap behind; int[] was; bool dirty, busy, blind; readonly DispatcherTimer sight;
        static bool Glassy { get { return Store.C.CapLook > 0; } }
        internal static int Zoom { get { var c = Store.C; return c.CapZoom > 0 ? c.CapZoom : new[] { 85, 100, 120 }[Math.Max(0, Math.Min(2, c.CapSize))]; } }
        System.Drawing.Rectangle Room { get { Native.RECT r; Native.GetWindowRect(hwnd, out r); return new System.Drawing.Rectangle(r.L, r.T, r.R - r.L, r.B - r.T); } }
        static System.Drawing.Bitmap Grab(System.Drawing.Rectangle r)
        {
            if (r.Width < 8 || r.Height < 8) return null; var b = new System.Drawing.Bitmap(r.Width, r.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            try { using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(r.X, r.Y, 0, 0, b.Size); return b; } catch (System.ComponentModel.Win32Exception) { b.Dispose(); return null; } // locked screen
        }
        void Take(System.Drawing.Bitmap b) { if (b == null) return; if (behind != null) behind.Dispose(); behind = b; Paint(); }
        // Looks behind once more. Where Windows cannot leave the window out, the last picture stays.
        async Task Fresh()
        {
            var r = Room; var b = await Clean(r); if (b != null && drag != 2 && Room == r) Take(b); else if (b != null) b.Dispose();
        }
        // It is left out only as long as the picture takes, so that it does not vanish from what others record of the screen.
        async Task<System.Drawing.Bitmap> Clean(System.Drawing.Rectangle r)
        {
            if (!SetWindowDisplayAffinity(hwnd, 0x11)) { blind = true; return null; } try { return await Task.Run(() => Grab(r)); } finally { SetWindowDisplayAffinity(hwnd, 0); }
        }
        async void Under()
        {
            if (!Glassy || busy) return; busy = true; try { await Fresh(); } catch (Exception e) { Util.Log(e); } busy = false; was = null;
        }
        // A quick look at what is around it. Only when that has changed it looks behind, and once more after it has come to rest.
        async void See()
        {
            if (busy || blind || drag == 2 || !IsVisible || !Glassy) return; busy = true;
            try
            {
                var r = Room; int l = (int)(Left9 * k) - 2, w = (int)(body.ActualWidth * k) + 4, t = (int)(Pad * k) - 2, h = (int)(High * k) + 4;
                var now = await Task.Run(() => { using (var b = Grab(r)) return b == null ? null : Around(b, l, t, w, h); }); if (now == null || drag == 2) return;
                bool other = was == null || was.Length != now.Length; if (!other) { int n = 0; for (int i = 0; i < now.Length; i++) if (Math.Abs(now[i] - was[i]) > 10) n++; other = n > now.Length / 200; }
                was = now; if (other || dirty) { dirty = other; await Fresh(); }
            }
            catch (Exception e) { Util.Log(e); } finally { busy = false; }
        }
        static int[] Around(System.Drawing.Bitmap b, int l, int t, int w, int h)
        {
            var d = b.LockBits(new System.Drawing.Rectangle(0, 0, b.Width, b.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb); var a = new int[d.Stride / 4 * d.Height]; System.Runtime.InteropServices.Marshal.Copy(d.Scan0, a, 0, a.Length); b.UnlockBits(d);
            var o = new List<int>(); for (int y = 0; y < b.Height; y += 2) for (int x = 0; x < b.Width; x += 2) { if (x >= l && x < l + w && y >= t && y < t + h) continue; int p = a[y * b.Width + x]; o.Add(((p >> 16 & 255) * 3 + (p >> 8 & 255) * 6 + (p & 255)) / 10); } return o.ToArray();
        }
        double Left9 { get { double w = body.ActualWidth; return side == 0 ? Pad : side == 1 ? (Wide - w) / 2 : Wide - Pad - w; } }
        void Paint()
        {
            double w = body.ActualWidth; if (behind == null || w < High) return; double light; body.Background = Skin(behind, k, new Rect(Left9, Pad, w, High), out light); veil.Background = Veil(); if (Store.C.CapLook != 2) return;
            bool dark = low ? light < 150 : light < 120; if (dark != low) { low = dark; Inks(low); key = null; Look(); }
        }
        void Inks(bool white) { ink = white ? Brushes.White : new SolidColorBrush(Color.FromRgb(0x1C, 0x1B, 0x1A)); pale = new SolidColorBrush(white ? Color.FromArgb(0xD4, 255, 255, 255) : Color.FromArgb(0xC0, 0x1C, 0x1B, 0x1A)); }
        // The shadow lies round it, not under it: it could be seen through.
        void Edge() { double w = body.ActualWidth; if (w >= High) shade.Clip = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(-30, -30, w + 60, High + 60)), new RectangleGeometry(new Rect(0.5, 0.5, w - 1, High - 1), High / 2 - 0.5, High / 2 - 0.5)); }
        internal static Brush Veil() { var c = Theme.Back; return Store.C.CapLook == 2 && Store.C.CapMilk > 0 ? new SolidColorBrush(Color.FromArgb((byte)(Store.C.CapMilk * 2.55), c.R, c.G, c.B)) : null; }
        // A brush for the body at that place in the picture. Light: how bright it is under the writing.
        internal static Brush Skin(System.Drawing.Bitmap b, double k, Rect at, out double light)
        {
            var c = Theme.Back; light = 0; ImageBrush s; if (Store.C.CapLook == 1) { s = Glass.FromBitmap(b, k).Mist(b.Width, b.Height, c, Store.C.CapMist / 100.0); Glass.Forget(); }
            else { var d = new Liquid.Drop { X = (at.X + at.Width / 2) * k, Y = (at.Y + at.Height / 2) * k, W = at.Width * k, H = at.Height * k }; s = Liquid.FromBitmap(b, k, Theme.Dark, new[] { d }, 3); double m = Store.C.CapMilk / 100.0; light = d.Light * (1 - m) + (c.R * 0.3 + c.G * 0.59 + c.B * 0.11) * m; }
            s = s.Clone(); s.ViewportUnits = BrushMappingMode.Absolute; s.Viewport = new Rect(-at.X, -at.Y, b.Width / k, b.Height / k); s.Freeze(); return s;
        }

        WF.Screen Screen() { return WF.Screen.AllScreens.FirstOrDefault(s => s.DeviceName == Store.C.CapScreen) ?? WF.Screen.PrimaryScreen; }
        bool Covered { get { return Native.ForegroundIsFullscreen(Screen().Bounds); } }
        Alert Newest() { return owner.CapCalls.LastOrDefault(); }

        // The panel has gone, or something is new. It comes when the panel is out of the way.
        public async void Come()
        {
            if (IsVisible) { Look(); return; } if (back || Gone) return; back = true; await System.Threading.Tasks.Task.Delay(PanelWindow.Moving ? 240 : 30); back = false;
            if (Gone || IsVisible || !owner.CapsuleTime || Covered) { if (!Gone) beat.Start(); return; }
            over = false; Dress(); Look(); Place(); if (Glassy) { UpdateLayout(); Take(Grab(Room)); } Show(); Place(); beat.Start(); if (Glassy) sight.Start();
            if (PanelWindow.Moving)
            {
                var grow = new DoubleAnimation(0.7, 1, TimeSpan.FromMilliseconds(320)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 } }; size.BeginAnimation(ScaleTransform.ScaleXProperty, grow); size.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
                ((UIElement)Content).BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
            }
        }
        public void Away() { beat.Stop(); drag = 0; SetWindowDisplayAffinity(hwnd, 0); if (IsVisible) Hide(); }

        void Beat()
        {
            beats++; if (drag == 2) return; if (worn != Theme.Back) Dress(); if (!owner.CapsuleTime) { Away(); return; }
            if (Covered) { if (IsVisible) Hide(); return; } if (!IsVisible) { Come(); return; }
            if (beats % 2 == 0) upper.Keep(hwnd); if (beats % 3 == 0 && Store.C.CapSong) owner.CapsuleSong(); Look();
        }
        public void Woken() { if (IsVisible) { Place(); upper.Keep(hwnd, true); } }

        // ---------- what it shows ----------

        public void Look()
        {
            if (Gone) return; var a = Newest(); var m = Store.C.CapSong ? owner.Song : null; if (m != null && !m.Playing) m = null; var t = DateTime.UtcNow;
            if (a != newest) { newest = a; if (a != null) wideUntil = t.AddSeconds(6); }
            string s = m == null ? null : m.Title + "|" + m.Artist; if (s != song) { song = s; if (s != null && a == null) wideUntil = t.AddSeconds(5); else if (a == null) wideUntil = t; }
            bool wide = over || t < wideUntil; if (clock != null) clock.Text = DateTime.Now.ToString("HH:mm");
            string k2 = (a != null ? "a" + a.GetHashCode() + "," + owner.CapCalls.Count + a.Say : m != null ? "m" + s + (m.Art == null ? 0 : m.Art.GetHashCode()) : "t") + (wide ? "+" : "-") + (over ? "o" : "") + DateTime.Now.Day; if (k2 == key) return; bool first = key == null; key = k2;
            clock = null; keys = null; var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            if (a != null) Calls(p, a, wide); else if (m != null) Plays(p, m, wide); else Tells(p, wide);
            TextBlock.SetFontFamily(p, Theme.Font); // it is measured before it is in the window, and has to know its font by then
            p.Measure(new Size(double.PositiveInfinity, High)); double to = Math.Min(Wide - 2 * Pad, Math.Ceiling(p.DesiredSize.Width) + 2 * body.BorderThickness.Left); var old = now; now = p; room.Children.Add(p); bool moves = PanelWindow.Moving && !first && IsVisible;
            if (!moves) { room.Children.Clear(); room.Children.Add(p); body.BeginAnimation(WidthProperty, null); body.Width = to; return; }
            // The shape changes first, with a little swing; what is in it follows.
            foreach (var x in room.Children.Cast<UIElement>().Where(x => x != p).ToList()) { var gone = x; var f = new DoubleAnimation(0, TimeSpan.FromMilliseconds(90)); f.Completed += (q, e) => room.Children.Remove(gone); x.BeginAnimation(OpacityProperty, f); }
            double at = body.ActualWidth; body.BeginAnimation(WidthProperty, new DoubleAnimation(at, to, TimeSpan.FromMilliseconds(to > at ? 420 : 320)) { EasingFunction = to > at ? (IEasingFunction)new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 } : new CubicEase { EasingMode = EasingMode.EaseOut } });
            p.Opacity = 0; p.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)) { BeginTime = TimeSpan.FromMilliseconds(90) });
        }
        void Clock(Panel p, double left, double right) { clock = Ui.Text(DateTime.Now.ToString("HH:mm"), 16, ink, true); clock.VerticalAlignment = VerticalAlignment.Center; clock.Margin = new Thickness(left, -1, right, 0); p.Children.Add(clock); }
        void Tells(Panel p, bool wide)
        {
            Clock(p, 14, wide ? 9 : 14); if (!wide) return; var n = DateTime.Now; var d = Ui.Text(n.Month + "月" + n.Day + "日 周" + "日一二三四五六"[(int)n.DayOfWeek], 12.5, pale); d.VerticalAlignment = VerticalAlignment.Center; d.Margin = new Thickness(0, 0, 15, 0); p.Children.Add(d);
        }
        void Plays(Panel p, NowPlaying m, bool wide)
        {
            var art = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Margin = new Thickness(5, 0, 9, 0), Background = m.Art == null ? Theme.Well : new ImageBrush(m.Art) { Stretch = Stretch.UniformToFill } }; if (m.Art == null) art.Child = Ui.Glyph("\uE8D6", 13, ink); p.Children.Add(art);
            if (wide)
            {
                var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) }; var one = Ui.Text(m.Title, 12.5, ink, true); one.MaxWidth = 150; t.Children.Add(one);
                if (!string.IsNullOrEmpty(m.Artist)) { var two = Ui.Text(m.Artist, 11, pale); two.MaxWidth = 150; t.Children.Add(two); } p.Children.Add(t);
            }
            if (over) { var l = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(-4, 0, 7, 0) }; foreach (var b in owner.SongKeys()) { var sign = b.Child as TextBlock; if (sign != null) sign.Foreground = ink; l.Children.Add(b); } keys = l; p.Children.Add(l); } else Clock(p, 0, 14);
        }
        void Calls(Panel p, Alert a, bool wide)
        {
            var f = owner.FaceFor(a, 24); f.Margin = new Thickness(9, 0, 9, 0); f.VerticalAlignment = VerticalAlignment.Center; p.Children.Add(f);
            if (!wide)
            {
                int n = owner.CapCalls.Count; if (n > 1) { var c = new Border { MinWidth = 17, Height = 17, CornerRadius = new CornerRadius(8.5), Background = new SolidColorBrush(Color.FromRgb(0xE5, 0x48, 0x3A)), Margin = new Thickness(-3, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }; var x = Ui.Text(n.ToString(), 11, Brushes.White, true); x.HorizontalAlignment = HorizontalAlignment.Center; x.VerticalAlignment = VerticalAlignment.Center; c.Child = x; p.Children.Add(c); }
                else p.Children.Add(new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(Color.FromRgb(0xE5, 0x48, 0x3A)), Margin = new Thickness(-3, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }); Clock(p, 0, 14); return;
            }
            var name = Ui.Text(a.Name, 13, ink, true); name.MaxWidth = 130; name.VerticalAlignment = VerticalAlignment.Center; var says = Ui.Text(a.Say ?? (a.Tray != null ? "有新消息" : "有新提醒"), 12.5, pale); says.MaxWidth = 150; says.VerticalAlignment = VerticalAlignment.Center; says.Margin = new Thickness(8, 0, 16, 0); p.Children.Add(name); p.Children.Add(says);
        }

        // ---------- where it is ----------

        void Hold(int s) { side = s; body.HorizontalAlignment = shade.HorizontalAlignment = s == 0 ? HorizontalAlignment.Left : s == 1 ? HorizontalAlignment.Center : HorizontalAlignment.Right; }
        // In a third of the screen at the side it keeps that end and grows to the other, elsewhere it grows to both.
        public void Place()
        {
            var a = Screen().WorkingArea; var c = Store.C; k = PanelWindow.ScaleAtScreen(a) * Zoom / 100; double x, y;
            if (c.CapX < 0) owner.CapsuleHome(a, k, High, out side, out x, out y); else { x = a.Left + c.CapX * a.Width; y = a.Top + c.CapY * a.Height; side = c.CapX < 0.34 ? 0 : c.CapX > 0.66 ? 2 : 1; }
            Hold(side); int w = (int)Math.Round(Wide * k), h = (int)Math.Round((High + 2 * Pad) * k), left = (int)(side == 0 ? x - Pad * k : side == 1 ? x - w / 2.0 : x + Pad * k - w); y = Math.Max(a.Top + (High / 2 + 4) * k, Math.Min(a.Bottom - (High / 2 + 4) * k, y));
            Screens.Fit(this, hwnd, k); Native.SetWindowPos(hwnd, new IntPtr(-1), left, (int)Math.Round(y - h / 2.0), w, h, 0x10);
        }
        void Drag()
        {
            Native.POINT c; Native.GetCursorPos(out c); if (drag == 1 && Math.Abs(c.X - from.X) <= 4 * k && Math.Abs(c.Y - from.Y) <= 4 * k) return; drag = 2; Native.SetWindowPos(hwnd, IntPtr.Zero, c.X - offX, c.Y - offY, 0, 0, 0x15); if (Glassy && !blind) Along();
        }
        // While it is dragged the glass goes along, cut out of one picture of all screens.
        System.Drawing.Bitmap whole; System.Drawing.Rectangle wholeAt;
        async void Along()
        {
            if (whole == null)
            {
                if (busy) return; busy = true; try { var r = WF.SystemInformation.VirtualScreen; var b = await Clean(r); if (drag == 2) { whole = b; wholeAt = r; } else if (b != null) b.Dispose(); } catch (Exception e) { Util.Log(e); } finally { busy = false; }
            }
            if (whole == null || drag != 2) return; var at = Room; var part = new System.Drawing.Bitmap(at.Width, at.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            using (var g = System.Drawing.Graphics.FromImage(part)) g.DrawImage(whole, new System.Drawing.Rectangle(0, 0, at.Width, at.Height), at.X - wholeAt.X, at.Y - wholeAt.Y, at.Width, at.Height, System.Drawing.GraphicsUnit.Pixel); Take(part);
        }
        void Stay()
        {
            if (whole != null) { whole.Dispose(); whole = null; }
            var p = body.PointToScreen(new Point()); double w = body.ActualWidth * k, h = High * k; var s = WF.Screen.FromPoint(new System.Drawing.Point((int)(p.X + w / 2), (int)(p.Y + h / 2))); var a = s.WorkingArea; double rim = 4 * k;
            double l = Math.Max(a.Left + rim, Math.Min(a.Right - w - rim, p.X)), mid = (l + w / 2 - a.Left) / a.Width; var c = Store.C; c.CapScreen = s.DeviceName;
            // The anchor has to lie in the same third as the end it stands for, or it would jump the next time.
            c.CapX = mid < 0.34 ? Math.Min(0.339, (l - a.Left) / a.Width) : mid > 0.66 ? Math.Max(0.661, (l + w - a.Left) / a.Width) : mid; c.CapY = Math.Max(0, Math.Min(1, (p.Y + h / 2 - a.Top) / a.Height)); Store.Save(); Place(); Look(); if (Glassy && blind) { Hide(); Come(); } else Under();
        }
    }

    public partial class PanelWindow
    {
        CapsuleWindow capsule;
        // By itself only with the taskbar hidden: otherwise the time is there already.
        static bool CapsuleOn { get { return !Lean && (Store.C.CapMode == 1 || Store.C.CapMode == 0 && Store.C.HideTaskbar); } }
        internal bool CapsuleTime { get { return CapsuleOn && !shown; } }
        internal List<Alert> CapCalls { get { return alerts; } }
        internal NowPlaying Song { get { return playing; } }
        internal void CapsuleSong() { if (!moving && !blending) RefreshMedia(); }
        // True: it takes care of what is new, so no cards are needed.
        bool Capsuled()
        {
            if (!CapsuleOn) { if (capsule != null) { var c = capsule; capsule = null; c.Close(); } return false; }
            if (shown) { if (capsule != null) capsule.Away(); return false; }
            if (capsule == null) { capsule = new CapsuleWindow(this); if (Store.C.CapSong) CapsuleSong(); } capsule.Come(); return true;
        }
        void Recapsule() { if (capsule != null) capsule.Dress(); ShowAlerts(); }
        internal void FromCapsule(WF.Screen s) { if (shown) return; wasIn = false; ShowPanel(s); entered = false; lure = 2500; }
        internal IEnumerable<Border> SongKeys()
        {
            var m = playing; yield return Ui.Button("\uF8AC", "上一首", async () => { await media.Previous(); }, 28, 13);
            yield return Ui.Button(m != null && m.Playing ? "\uF8AE" : "\uF5B0", m != null && m.Playing ? "暂停" : "播放", async () => { await media.Toggle(); RefreshMedia(); }, 28, 13); yield return Ui.Button("\uF8AD", "下一首", async () => { await media.Next(); }, 28, 13);
        }
        // Where it is as long as nobody has put it elsewhere: at the edge of the panel, in the middle of where that comes out.
        internal void CapsuleHome(System.Drawing.Rectangle a, double k, double high, out int side, out double x, out double y)
        {
            double gap = 10 * k; side = OnRight ? 2 : Flat ? 1 : 0; x = OnRight ? a.Right - gap : a.Left + gap; y = a.Top + a.Height * (0.5 + (At - 0.5) * 0.5);
            if (Flat) { double w = PanelW * k; x = a.Left + w / 2 + (a.Width - w) * At; y = Side == AtTop ? a.Top + gap + high * k / 2 : a.Bottom - gap - high * k / 2; }
        }
        internal ContextMenu CapsuleMenu()
        {
            var m = Menu(); m.Items.Add(Ui.Item("打开面板", () => FromCapsule(WF.Screen.PrimaryScreen))); if (Store.C.CapX >= 0) m.Items.Add(Ui.Item("放回原位", () => { Store.C.CapX = -1; Store.C.CapScreen = null; Store.Save(); if (capsule != null) capsule.Place(); }));
            m.Items.Add(Ui.Item("胶囊设置…", () => { Bring(); settingsPage = 3; settingsScroll = 0; ShowSettings(); })); m.Items.Add(Ui.Item("不显示胶囊", () => { Store.C.CapMode = 2; Store.Save(); ShowAlerts(); })); Dress(m); return m;
        }
        // As it will look, on a small picture.
        FrameworkElement CapsuleSample()
        {
            const double W = 336, H = 108; double z = CapsuleWindow.Zoom / 100.0, k = 2 * z; var t = DateTime.Now; var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; var one = Ui.Text(t.ToString("HH:mm"), 16, Theme.Text, true); one.Margin = new Thickness(14, -1, 9, 0); one.VerticalAlignment = VerticalAlignment.Center; var two = Ui.Text(t.Month + "月" + t.Day + "日", 12.5, Theme.Sub); two.Margin = new Thickness(0, 0, 15, 0); two.VerticalAlignment = VerticalAlignment.Center; line.Children.Add(one); line.Children.Add(two);
            TextBlock.SetFontFamily(line, Theme.Font); line.Measure(new Size(500, 40)); double w = Math.Ceiling(line.DesiredSize.Width); var c = Theme.Back; Brush scene, skin = null; double light = 255;
            using (var all = DialScene((int)(W * 2))) using (var part = all.Clone(new System.Drawing.Rectangle(0, (int)(W * 2 * 0.36), (int)(W * 2), (int)(H * 2)), System.Drawing.Imaging.PixelFormat.Format32bppRgb)) { scene = Picture(part); if (Store.C.CapLook > 0) skin = CapsuleWindow.Skin(part, k, new Rect((W / z - w) / 2, (H / z - 40) / 2, w, 40), out light); }
            if (Store.C.CapLook == 2) { bool low = light < 135; one.Foreground = low ? Brushes.White : new SolidColorBrush(Color.FromRgb(0x1C, 0x1B, 0x1A)); two.Foreground = one.Foreground; }
            var veil = new Border { CornerRadius = new CornerRadius(20), Background = CapsuleWindow.Veil(), Child = line }; var body = new Border { Width = w, Height = 40, CornerRadius = new CornerRadius(20), Background = skin ?? new SolidColorBrush(Color.FromArgb((byte)(Store.C.CapPlain * 2.55), c.R, c.G, c.B)), Child = veil, LayoutTransform = new ScaleTransform(z, z), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            return new Border { Width = W, Height = H, CornerRadius = new CornerRadius(14), Background = scene, Child = body, Margin = new Thickness(0, 4, 0, 8), HorizontalAlignment = HorizontalAlignment.Center };
        }
        void CapsuleSettings(Panel p)
        {
            var c = Store.C; Heading(p, "收起后的小胶囊"); var g = Group(p);
            Toggle(g, "面板收起后留一颗小胶囊", CapsuleOn, v => { c.CapMode = v ? 1 : 2; Store.Save(); ShowAlerts(); ShowSettings(); }, "平时显示时间，有新消息时从它里面弹出来。点一下打开面板，按住能拖到任意位置。"); if (!CapsuleOn) return;
            Toggle(g, "放歌时显示封面和歌名", c.CapSong, v => { c.CapSong = v; Store.Save(); ShowSettings(); });
            var ways = new[] { 1, 0, 2 }; Choice(g, "材质", new[] { "磨砂", "纯净", "液态玻璃" }, Math.Max(0, Array.IndexOf(ways, c.CapLook)), i => { c.CapLook = ways[i]; Store.Save(); ShowSettings(); });
            Range(g, "大小", CapsuleWindow.Zoom, 70, 200, 100, v => v + "%", v => { c.CapZoom = v; Store.Save(); ShowSettings(); });
            if (c.CapLook == 0) Range(g, "不透明度", c.CapPlain, 30, 100, 97, v => v + "%", v => { c.CapPlain = v; Store.Save(); ShowSettings(); });
            else if (c.CapLook == 1) Range(g, "不透明度", c.CapMist, 20, 95, 70, v => v + "%", v => { c.CapMist = v; Store.Save(); ShowSettings(); });
            else Range(g, "玻璃浓淡", c.CapMilk, 0, 80, 0, v => v == 0 ? "最透" : v + "%", v => { c.CapMilk = v; Store.Save(); ShowSettings(); });
            g.Children.Add(CapsuleSample()); var tip = Note("在胶囊上按住 Ctrl 滚动滚轮，也能放大缩小。"); tip.Margin = new Thickness(9, 0, 9, 9); g.Children.Add(tip);
            if (c.CapX >= 0) { var b = Pill("放回原位"); Ui.Click(b, () => { c.CapX = -1; c.CapScreen = null; Store.Save(); ShowSettings(); }); Line(g, "位置", b, "已经拖到别处。"); }
        }
    }
}