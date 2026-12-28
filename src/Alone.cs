using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace EdgeDock
{
    // The stash can stay by itself: the panel beside it goes away and only comes back while the mouse is at the edge of the screen.
    // Closing the stash ends that. And its width can be pulled.
    public partial class PanelWindow
    {
        bool stashPinned;    // wanted to stay
        volatile bool alone; // it is there without the panel now
        FrameworkElement grips; Border pageGrip;

        double PageAt { get { return Flat ? FlatPageAt : alone ? LightAt : 2 * Gap + PanelW; } }

        public const int MinStash = 340, MaxStash = 900, StashDefault = 372;
        double StashW
        {
            get
            {
                double room = shown && area.Width > 0 ? area.Width / K - (Flat ? 0 : PageAt) - 40 : MaxStash;
                return Math.Max(MinStash, Math.Min(Store.C.StashWidth, Math.Min(MaxStash, room)));
            }
        }

        void PinStash()
        {
            stashPinned = !stashPinned; if (stashPinned) pinned = false;
            outSince = null; Stay(); ShowStash(); // nothing moves away from under the mouse: that waits until it has left, see Poll
        }

        // Instead of hiding: whatever was opened meanwhile gives way to the stash again.
        void FoldIn()
        {
            if (!stashOpen) { Latest(); still = true; try { ShowStash(); } finally { still = false; } }
            Shift(true);
        }
        void Unfold() { Shift(false); entered = visited = true; outSince = null; }

        // Everything where it belongs, with or without the panel.
        void Arrange()
        {
            var v = alone ? Visibility.Collapsed : Visibility.Visible;
            panel.Visibility = v; grips.Visibility = v; // the shadow goes with it
            Settle();
            FitPage(); PlaceNotes();
            if (flyShown) Glaze(flyout, PageAt, FlyW);
            scanner.Active = shown && !alone; if (scanner.Active) scanner.Wake(); // nobody sees the list
        }
        void FitPage()
        {
            if (flyout.Width != FlyW) { flyout.Width = FlyW; flyShadow.Width = FlyW + 48; }
            if (Flat) { flyout.Height = PageTall(Here0); Settle(); } else pageGrip.Margin = PageFrom(PageAt + FlyW - 6);
            pageGrip.Visibility = stashOpen && flyShown && !Isle ? Visibility.Visible : Visibility.Collapsed;
            PlaceNotes();
            Widen(Math.Max(2 * Gap + PanelW, PageAt) + FlyW + 60);
        }

        // The page glides to its new place while the panel goes out or comes in. Both are pictures; the real things are there already.
        Flight[] shift;
        void Shift(bool on)
        {
            if (alone == on) return;
            EndShift();
            if (!Moves || !shown || !IsVisible || moving || !flyShown) { alone = on; Arrange(); ShowAlerts(); return; }
            Land();
            UIElement[] page = { flyShadow, flyout }, main = { panelShadow, panel };
            var root = (UIElement)Content; double way = (Flat ? panel.Height + Gap : PanelW + Gap) * K * (on ? -1 : 1) * Dir; var to = Flat ? new Flight.Pose(0, Side == AtTop ? way : -way, 1, 1) : new Flight.Pose(way, 0, 1, 1); int x, y, w, h;
            var p1 = Picture(page, out x, out y, out w, out h); if (p1 == null) { alone = on; Arrange(); ShowAlerts(); return; }
            int px = 0, py = 0, pw = 0, ph = 0; var p2 = on ? Picture(main, out px, out py, out pw, out ph) : null;
            Flight a = null, b = null; Flight[] both = null; Action rest = () => { };
            Action landed = () => Dispatcher.BeginInvoke(new Action(() => { if (shift == both) EndShift(); }), DispatcherPriority.Send);
            if (on)
            {
                if (p2 != null) b = new Flight(p2, px, py, pw, ph, hwnd, true, Home, Outside, Off1, Look == Slides || Look == Springs ? Light : Dim, null, Wall, null, true) { Sole = true };
            }
            a = new Flight(p1, x, y, w, h, hwnd, true, Home, to, Swing, Light, landed, Wall, null, true) { Sole = true };
            if (b != null) b.Begin(true, false); a.Begin(true, false);
            root.Opacity = 0.01; alone = on; Arrange();
            if (!on)
            {
                p2 = Picture(main, out px, out py, out pw, out ph);
                if (p2 != null) { b = new Flight(p2, px, py, pw, ph, hwnd, true, Outside, Home, Swing, Light, rest, Wall, null, true) { Sole = true }; b.Begin(true, false); }
            }
            DrawNow(); moving = true; both = shift = b == null ? new[] { a } : new[] { a, b };
            foreach (var f in both) f.Fly();
            ShowAlerts();
        }

        // Also called when something else is wanted before they have arrived.
        void EndShift()
        {
            if (shift == null) return;
            var all = shift; shift = null; moving = false;
            ((UIElement)Content).ClearValue(OpacityProperty);
            foreach (var f in all) f.Clear();
            bool done = DrawNow();
            foreach (var f in all) { var g = f; if (done) g.Vanish(); else Drawn(g.Leave); g.Stop(); }
            Dispatcher.BeginInvoke(new Action(() => { if (shown && !moving) { Apply(snap); RefreshMedia(); } }), DispatcherPriority.Background);
        }

        // ---------- width of the stash ----------

        Border PageGrip()
        {
            var mark = new Border { Background = Theme.Track, CornerRadius = new CornerRadius(2), Width = 4, Height = 44, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            var g = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), Width = 9, Cursor = Cursors.SizeWE, Child = mark, Tag = "pagegrip",
                HorizontalAlignment = Along, VerticalAlignment = Upright, Visibility = Visibility.Collapsed
            };
            g.SetBinding(HeightProperty, new System.Windows.Data.Binding("Height") { Source = flyout });
            Native.POINT from = new Native.POINT(); double w0 = 0; bool on = false;
            g.MouseEnter += (s, e) => mark.Visibility = Visibility.Visible;
            g.MouseLeave += (s, e) => { if (!on) mark.Visibility = Visibility.Collapsed; };
            g.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                if (e.ClickCount == 2) { Store.C.StashWidth = StashDefault; Store.Save(); Relayout(); return; }
                Native.GetCursorPos(out from); w0 = StashW; on = true; held++; Stay();
                Widen(2 * Gap + PanelW + MaxStash + 60); // room to grow, once instead of at every step
                g.CaptureMouse();
            };
            g.MouseMove += (s, e) =>
            {
                if (!on) return;
                Native.POINT c; Native.GetCursorPos(out c); PullStash(w0 + Dir * (c.X - from.X) / K);
            };
            g.MouseLeftButtonUp += (s, e) => { e.Handled = true; g.ReleaseMouseCapture(); };
            g.LostMouseCapture += (s, e) =>
            {
                if (!on) return;
                on = false; held--; Store.C.StashWidth = (int)Math.Round(StashW); Store.Save();
                Dispatcher.BeginInvoke(new Action(Relayout)); // the glass for the new size
            };
            return g;
        }
        void PullStash(double w)
        {
            Store.C.StashWidth = (int)Math.Round(Math.Max(MinStash, Math.Min(MaxStash, w)));
            flyout.Width = FlyW; flyShadow.Width = FlyW + 48; pageGrip.Margin = PageFrom(PageAt + FlyW - 6);
        }
    }
}
