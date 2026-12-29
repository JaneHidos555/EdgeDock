using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WF = System.Windows.Forms;

namespace EdgeDock
{
    // The side of the screen the panel lives at. Left and right mirror each other; at the top and at the bottom it lies down, see Flat.
    public partial class PanelWindow
    {
        public const int AtLeft = 0, AtRight = 1, AtTop = 2, AtBottom = 3;
        static readonly string[] SideNames = { "左边", "右边", "上边", "下边" };
        public static int Side { get { if (Store.C.Light) return Store.C.LightX >= 0 && Store.C.LightX < 0.5 ? AtLeft : AtRight; return Store.C.Side < 0 || Store.C.Side > 3 ? 0 : Store.C.Side; } }
        static bool OnRight { get { return Side == AtRight; } }
        static bool Flat { get { return Side >= AtTop; } }
        static int Dir { get { return OnRight ? -1 : 1; } } // away from the edge

        static HorizontalAlignment Along { get { return OnRight ? HorizontalAlignment.Right : HorizontalAlignment.Left; } }
        static VerticalAlignment Upright { get { return Side == AtTop ? VerticalAlignment.Top : Side == AtBottom ? VerticalAlignment.Bottom : VerticalAlignment.Center; } }
        // So far from the edge; more: how much it reaches out above and below.
        Thickness From(double x, double more = 0, double low = double.NaN)
        {
            if (double.IsNaN(low)) low = Lower; double t = (Side == AtTop ? Gap : low) - more, b = (Side == AtBottom ? Gap : -low) - more;
            return OnRight ? new Thickness(0, t, x, b) : new Thickness(x, t, 0, b);
        }

        static double At { get { return Math.Max(0, Math.Min(1, Store.C.SideAt)); } }
        // How far below the middle the panel stands. A share of the room there is, so it always fits.
        double Lower { get { return Flat || area.Height == 0 ? 0 : NoteLower((At - 0.5) * Math.Max(0, area.Height / K - 2 * Gap - (Pole ? barLong : PanelHeight(area)))); } }
        double PageLower { get { double r = area.Height == 0 ? 0 : Math.Max(0, area.Height / K - 2 * Gap - PanelHeight(area)) / 2; return Pole ? Math.Max(-r, Math.Min(r, Lower)) : Lower; } } // a page is taller than the island
        // The upright island: its upper end stays where it is and only the lower one moves, so that nothing on it jumps from page to page.
        double PoleTop(double high)
        {
            double A = Here0.Height / K, bar = (A - barLong) / 2 + Lower; return Math.Round(Math.Max(Gap, Math.Min(bar, A - Gap - high)) * K) / K;
        }
        void SettlePole()
        {
            double top = PoleTop(panel.Height), A = Here0.Height / K; Func<double, Thickness> from = more => OnRight ? new Thickness(0, top - more, Gap - more, 0) : new Thickness(Gap - more, top - more, 0, 0);
            foreach (var e in new[] { panel, grips, panelShadow }) if (e != null) e.VerticalAlignment = VerticalAlignment.Top;
            panel.Margin = from(0); if (grips != null) grips.Margin = from(0); panelShadow.Margin = from(24);
            if (isleBar != null) { isleBar.VerticalAlignment = VerticalAlignment.Top; isleBar.Margin = new Thickness(0, 7 - panel.BorderThickness.Top + Math.Max(0, Math.Round((A - barLong) / 2 + Lower - top)), 0, 0); }
        }
        void Settle()
        {
            double at = Flat ? FlatAt : Gap; panel.Margin = grips.Margin = From(at); panelShadow.Margin = From(at - 24, 24); if (Pole) SettlePole();
            flyout.Margin = PageFrom(PageAt); flyShadow.Margin = PageFrom(PageAt - 24, 24); pageGrip.Margin = PageFrom(PageAt + FlyW - 6);
        }

        // At the right the window always has its full width: one that grew to the left would jump at every page.
        void Widen(double w) { if (Pole) w = Math.Max(w, 2 * Gap + PoleBar + PoleBody + 10 + FlyW + 60); if (Flat) { double full = Here0.Width / scale; if (Width != full) Width = full; return; } w = Math.Max(w, dockWide); Width = OnRight ? Math.Min((2 * Gap + MaxWide + MaxStash + 60) * Zoom, shown || area.Width > 0 ? area.Width / scale : 99999) : w * Zoom; }

        int SeatX(System.Drawing.Rectangle a)
        {
            if (OnRight) { Native.RECT r; Native.GetWindowRect(hwnd, out r); return a.Right - (r.R - r.L); }
            return a.Left;
        }

        static bool Beside(System.Drawing.Rectangle wa)
        {
            var next = Side == AtRight ? new System.Drawing.Rectangle(wa.Right, wa.Top, 600, wa.Height) : Side == AtTop ? new System.Drawing.Rectangle(wa.Left, wa.Top - 600, wa.Width, 600)
                : Side == AtBottom ? new System.Drawing.Rectangle(wa.Left, wa.Bottom, wa.Width, 600) : new System.Drawing.Rectangle(wa.Left - 600, wa.Top, 600, wa.Height);
            bool any = WF.Screen.AllScreens.Any(s => s.Bounds.IntersectsWith(next));
            Flight.Room = Side == AtLeft ? System.Drawing.Rectangle.Empty : wa;
            return any;
        }

        // Where the mouse has to go. Above and below it is the very edge of the screen, or one would touch it on every way to the taskbar.
        System.Drawing.Rectangle Zone(WF.Screen sc)
        {
            var wa = sc.WorkingArea;
            if (Flat)
            {
                int w = Store.C.FullEdge ? sc.Bounds.Width : (int)(PanelW * K);
                return new System.Drawing.Rectangle(sc.Bounds.Left + (int)((sc.Bounds.Width - w) * At), Side == AtTop ? sc.Bounds.Top : sc.Bounds.Bottom - 2, w, 2);
            }
            int h = Store.C.FullEdge ? wa.Height : (int)((Pole ? barLong : PanelHeight(wa)) * K);
            return new System.Drawing.Rectangle(OnRight ? wa.Right - 2 : wa.Left, wa.Top + (int)((wa.Height - h) * At), 2, h);
        }
        static HashSet<int> Edges()
        {
            return new HashSet<int>(WF.Screen.AllScreens.Select(s => Side == AtRight ? s.WorkingArea.Right - 1 : Side == AtTop ? s.Bounds.Top : Side == AtBottom ? s.Bounds.Bottom - 1 : s.WorkingArea.Left));
        }
        bool Touches(Native.POINT c)
        {
            int at = Flat ? c.Y : c.X, back = Side == AtRight || Side == AtBottom ? 1 : -1;
            var e = edges; return e.Contains(at) || e.Contains(at + back);
        }

        // ---------- taken by hand ----------

        // Taken at an empty place or at the time, or anywhere with Ctrl held, the panel follows the mouse. Let go, it goes to the nearest edge and stays where along it it was dropped.
        Native.POINT heldAt; Native.RECT heldFrom; bool carried, carrying, loose; Border clockBox; LandingMark mark; int landSide; double landAt; WF.Screen landOn; // loose: pressed, but it may still become a click
        void Carry()
        {
            Action take = () => { Native.GetCursorPos(out heldAt); Native.GetWindowRect(hwnd, out heldFrom); loose = true; Mouse.Capture(panel, CaptureMode.SubTree); };
            panel.MouseLeftButtonDown += (s, e) => { if (!e.Handled && !carrying && !loose && !moving && shown && !alone) take(); };
            panel.PreviewMouseLeftButtonDown += (s, e) =>
            {
                loose = false; bool ctrl = Keyboard.Modifiers == ModifierKeys.Control || (Native.GetAsyncKeyState(0x11) < 0 && Native.GetAsyncKeyState(0x10) >= 0);
                if (!ctrl && clockBox != null && clockBox.IsMouseOver && !moving && shown && !alone) { take(); return; } // only clicked, it opens the control centre
                if (!ctrl || moving || !shown) return;
                e.Handled = true; Native.GetCursorPos(out heldAt); Native.GetWindowRect(hwnd, out heldFrom); carrying = true; carried = false; held++; EndPeek();
                Mouse.OverrideCursor = Cursors.SizeAll; panel.CaptureMouse();
            };
            panel.PreviewMouseMove += (s, e) =>
            {
                if (loose)
                {
                    Native.POINT n; Native.GetCursorPos(out n); if (Math.Abs(n.X - heldAt.X) + Math.Abs(n.Y - heldAt.Y) < 8) return;
                    loose = false; if (moving || !shown) { panel.ReleaseMouseCapture(); return; }
                    carrying = true; carried = false; held++; EndPeek(); Mouse.OverrideCursor = Cursors.SizeAll;
                }
                if (!carrying) return;
                e.Handled = true; Native.POINT c; Native.GetCursorPos(out c); int dx = c.X - heldAt.X, dy = c.Y - heldAt.Y;
                if (!carried) { if (Math.Abs(dx) + Math.Abs(dy) < 8) return; carried = true; if (flyShown) { still = true; try { CloseFlyout(); Gone(); } finally { still = false; } } }
                Native.SetWindowPos(hwnd, IntPtr.Zero, heldFrom.L + dx, heldFrom.T + dy, 0, 0, 0x15);
                var to = Landing(c, out landSide, out landAt, out landOn); var sc = landOn;
                if (mark == null) mark = new LandingMark(); mark.Put(to, hwnd, ScaleOf(sc.WorkingArea));
            };
            panel.PreviewMouseLeftButtonUp += (s, e) => { if (loose) { loose = false; panel.ReleaseMouseCapture(); return; } if (!carrying) return; e.Handled = true; panel.ReleaseMouseCapture(); };
            panel.LostMouseCapture += (s, e) =>
            {
                if (e.OriginalSource != panel) return; loose = false; if (!carrying) return;
                if (mark != null) { mark.Close(); mark = null; }
                carrying = false; held--; Mouse.OverrideCursor = null; if (carried) Dispatcher.BeginInvoke(new Action(PutDown));
            };
        }
        // Where it would go from here, and how large it is there.
        System.Drawing.Rectangle Landing(Native.POINT c, out int side, out double share, out WF.Screen sc)
        {
            sc = WF.Screen.FromPoint(new System.Drawing.Point(c.X, c.Y)); var b = sc.Bounds; var wa = sc.WorkingArea;
            var p = panel.PointToScreen(new Point(0, 0)); var q = panel.PointToScreen(new Point(panel.ActualWidth, panel.ActualHeight));
            // The edge that is nearest to the mouse, or that the panel has been pushed against.
            var far = new[] { Math.Min(c.X - b.Left, p.X - wa.Left), Math.Min(b.Right - c.X, wa.Right - q.X), Math.Min(c.Y - b.Top, p.Y - wa.Top), Math.Min(b.Bottom - c.Y, wa.Bottom - q.Y) };
            side = Array.IndexOf(far, far.Min()); int was = Side; string open = isle; bool lying = side >= AtTop, turns = lying != was >= AtTop; double w = q.X - p.X, h = q.Y - p.Y;
            if (turns || open != "") 
            {
                int look = Store.C.SideLook, flat = Store.C.FlatLook, fw = Store.C.FlatWidth, fh = Store.C.FlatHeight; double bar = barLong;
                try { KeepLook(side); Store.C.Side = side; isle = ""; if (turns) barLong = barLongs[lying ? 1 : 0]; w = PanelW * K; h = PanelTall(wa) * K; }
                finally { Store.C.Side = was; Store.C.SideLook = look; Store.C.FlatLook = flat; Store.C.FlatWidth = fw; Store.C.FlatHeight = fh; barLong = bar; isle = open; }
            }
            // In another shape its middle goes where the mouse is.
            double g = Gap * K, across = Math.Max(0, wa.Width - 2 * g - w), down = Math.Max(0, wa.Height - 2 * g - h), at = lying ? ((turns ? c.X - w / 2 : p.X) - wa.Left - g) / Math.Max(1, across) : ((turns ? c.Y - h / 2 : p.Y) - wa.Top - g) / Math.Max(1, down);
            at = Math.Max(0, Math.Min(1, at)); share = Math.Abs(at - 0.5) < 0.04 ? 0.5 : Math.Round(at, 4); // the middle is easy to find again
            double x = lying ? wa.Left + g + across * share : side == AtLeft ? wa.Left + g : wa.Right - g - w, y = !lying ? wa.Top + g + down * share : side == AtTop ? wa.Top + g : wa.Bottom - g - h;
            return new System.Drawing.Rectangle((int)x, (int)y, (int)w, (int)h);
        }

        void PutDown()
        {
            int side = landSide; var wa = landOn.WorkingArea; Store.C.SideAt = landAt; // where the mark was; an island may be opening by now
            area = wa; Native.SetWindowPos(hwnd, IntPtr.Zero, wa.Left, wa.Top, 0, 0, 0x15);
            SetSide(side);
        }

        // The panel looks the same at every edge: cards stay cards, an island stays an island.
        static void KeepLook(int side)
        {
            var c = Store.C; if (c.Light || side >= AtTop == Flat) return;
            if (Flat) c.SideLook = FlatLook; else if (c.FlatLook != SideLook) { c.FlatLook = SideLook; c.FlatWidth = c.FlatHeight = 0; }
        }

        void SetSide(int side)
        {
            KeepLook(side); isle = ""; Store.C.Side = side; Store.Save(); edges = Edges(); Ui.Flip = OnRight; Ui.Over = Side == AtTop ? 1 : Side == AtBottom ? -1 : 0;
            if (!shown) { Gone(); Build(); return; }
            EndShift(); Land(); screenBeside = Beside(area);
            Relayout(); Seat(); entered = false; outSince = null; // the mouse is still where the panel was
            if (alertWindow != null) { alertWindow.Close(); alertWindow = null; }
        }
    }

    // Shows, while the panel is carried, the place it will take.
    class LandingMark : Window
    {
        readonly IntPtr hwnd; System.Drawing.Rectangle at;
        public LandingMark()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ShowInTaskbar = false; ShowActivated = false; Topmost = true; ResizeMode = ResizeMode.NoResize; IsHitTestVisible = false; Title = "Portside"; Width = Height = 10;
            byte v = Theme.Dark ? (byte)255 : (byte)60;
            Content = new Border { CornerRadius = new CornerRadius(Store.C.Radius), Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(46, v, v, v)), BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(150, v, v, v)), BorderThickness = new Thickness(1.5) };
            hwnd = new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle(); Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x08000000 | 0x80 | 0x20);
        }
        public void Put(System.Drawing.Rectangle r, IntPtr under, double scale)
        {
            if (r == at) return; at = r; Native.SetWindowPos(hwnd, under, r.X, r.Y, r.Width, r.Height, 0x10); Screens.Fit(this, hwnd, scale); Width = r.Width / scale; Height = r.Height / scale;
            if (!IsVisible) Show(); Native.SetWindowPos(hwnd, under, r.X, r.Y, r.Width, r.Height, 0x10);
        }
    }
}