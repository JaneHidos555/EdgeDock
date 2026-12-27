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
        Thickness From(double x, double more = 0)
        {
            double t = (Side == AtTop ? Gap : Lower) - more, b = (Side == AtBottom ? Gap : -Lower) - more;
            return OnRight ? new Thickness(0, t, x, b) : new Thickness(x, t, 0, b);
        }

        static double At { get { return Math.Max(0, Math.Min(1, Store.C.SideAt)); } }
        // How far below the middle the panel stands. A share of the room there is, so it always fits.
        double Lower { get { return Flat || area.Height == 0 ? 0 : (At - 0.5) * Math.Max(0, area.Height / K - 2 * Gap - PanelHeight(area)); } }
        void Settle()
        {
            double at = Flat ? FlatAt : Gap; panel.Margin = grips.Margin = From(at); panelShadow.Margin = From(at - 24, 24);
            flyout.Margin = PageFrom(PageAt); flyShadow.Margin = PageFrom(PageAt - 24, 24); pageGrip.Margin = PageFrom(PageAt + FlyW - 6);
        }

        // At the right the window always has its full width: one that grew to the left would jump at every page.
        void Widen(double w) { if (Flat) { double full = Here0.Width / scale; if (Width != full) Width = full; return; } Width = OnRight ? Math.Min((2 * Gap + MaxWide + MaxStash + 60) * Zoom, shown || area.Width > 0 ? area.Width / scale : 99999) : w * Zoom; }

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
            int h = Store.C.FullEdge ? wa.Height : (int)(PanelHeight(wa) * K);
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

        // With Ctrl held the panel follows the mouse. Let go, it goes to the nearest edge and stays where along it it was dropped.
        Native.POINT heldAt; Native.RECT heldFrom; bool carried, carrying;
        void Carry()
        {
            panel.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (Keyboard.Modifiers != ModifierKeys.Control && (Native.GetAsyncKeyState(0x11) >= 0 || Native.GetAsyncKeyState(0x10) < 0) || moving || !shown) return;
                e.Handled = true; Native.GetCursorPos(out heldAt); Native.GetWindowRect(hwnd, out heldFrom); carrying = true; carried = false; held++; EndPeek();
                Mouse.OverrideCursor = Cursors.SizeAll; panel.CaptureMouse();
            };
            panel.PreviewMouseMove += (s, e) =>
            {
                if (!carrying) return;
                e.Handled = true; Native.POINT c; Native.GetCursorPos(out c); int dx = c.X - heldAt.X, dy = c.Y - heldAt.Y;
                if (!carried) { if (Math.Abs(dx) + Math.Abs(dy) < 8) return; carried = true; if (flyShown) { still = true; try { CloseFlyout(); Gone(); } finally { still = false; } } }
                Native.SetWindowPos(hwnd, IntPtr.Zero, heldFrom.L + dx, heldFrom.T + dy, 0, 0, 0x15);
            };
            panel.PreviewMouseLeftButtonUp += (s, e) => { if (!carrying) return; e.Handled = true; panel.ReleaseMouseCapture(); };
            panel.LostMouseCapture += (s, e) =>
            {
                if (!carrying || e.OriginalSource != panel) return;
                carrying = false; held--; Mouse.OverrideCursor = null; if (carried) Dispatcher.BeginInvoke(new Action(PutDown));
            };
        }
        void PutDown()
        {
            Native.POINT c; Native.GetCursorPos(out c); var sc = WF.Screen.FromPoint(new System.Drawing.Point(c.X, c.Y)); var b = sc.Bounds; var wa = sc.WorkingArea;
            var p = panel.PointToScreen(new Point(0, 0)); var q = panel.PointToScreen(new Point(panel.ActualWidth, panel.ActualHeight));
            // The edge that is nearest to the mouse, or that the panel has been pushed against.
            var far = new[] { Math.Min(c.X - b.Left, p.X - wa.Left), Math.Min(b.Right - c.X, wa.Right - q.X), Math.Min(c.Y - b.Top, p.Y - wa.Top), Math.Min(b.Bottom - c.Y, wa.Bottom - q.Y) };
            int side = Array.IndexOf(far, far.Min()), was = Side;
            double w = q.X - p.X, h = q.Y - p.Y, at = side >= AtTop ? (p.X - wa.Left) / Math.Max(1, wa.Width - w) : (p.Y - wa.Top) / Math.Max(1, wa.Height - h);
            at = Math.Max(0, Math.Min(1, at)); Store.C.SideAt = Math.Abs(at - 0.5) < 0.04 ? 0.5 : Math.Round(at, 4); // the middle is easy to find again
            bool lying = side >= AtTop; Store.C.Side = side;
            if (lying != was >= AtTop)
            {
                // It takes another shape: its middle goes where the mouse is.
                double nw = PanelW * K, nh = PanelTall(wa) * K;
                Store.C.SideAt = Math.Round(Math.Max(0, Math.Min(1, lying ? (c.X - nw / 2 - wa.Left) / Math.Max(1, wa.Width - nw) : (c.Y - nh / 2 - wa.Top) / Math.Max(1, wa.Height - nh))), 4);
                if (Math.Abs(Store.C.SideAt - 0.5) < 0.04) Store.C.SideAt = 0.5;
            }
            area = wa; Native.SetWindowPos(hwnd, IntPtr.Zero, wa.Left, wa.Top, 0, 0, 0x15);
            SetSide(side);
        }

        void SetSide(int side)
        {
            Store.C.Side = side; Store.Save(); edges = Edges(); Ui.Flip = OnRight; Ui.Over = Side == AtTop ? 1 : Side == AtBottom ? -1 : 0;
            if (!shown) { Gone(); Build(); return; }
            EndShift(); Land(); screenBeside = Beside(area);
            Relayout(); Seat(); entered = false; outSince = null; // the mouse is still where the panel was
            if (alertWindow != null) { alertWindow.Close(); alertWindow = null; }
        }
    }
}