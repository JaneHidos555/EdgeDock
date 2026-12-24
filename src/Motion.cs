using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace EdgeDock
{
    // How things come and go: a short fade together with a short way, fast at first and slow at the end.
    public partial class PanelWindow
    {
        // Off by choice here, or for all of Windows (Settings, Accessibility, Visual effects).
        static bool Moves { get { return !Store.C.NoMotion && SystemParameters.ClientAreaAnimation; } }

        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, IntPtr at, IntPtr size, IntPtr src, IntPtr from, int key, ref BLEND b, int flags);
        double seen = 1;
        // Windows itself makes the whole window see-through; nothing has to be drawn again for it.
        void Fade(double to)
        {
            seen = to;
            var b = new BLEND { Alpha = (byte)Math.Round(255 * Math.Max(0, Math.Min(1, to))), Format = 1 };
            UpdateLayeredWindow(hwnd, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref b, 2);
        }

        // ---------- the looks to choose from ----------

        public static readonly string[] MotionNames = { "滑动", "淡入", "缩放", "回弹", "上浮" }, PaceNames = { "快", "标准", "慢" };
        const int Slides = 0, Fades = 1, Grows = 2, Springs = 3, Rises = 4;
        static int Look { get { return Math.Max(0, Math.Min(MotionNames.Length - 1, Store.C.Motion)); } }
        static int Ms(int ms) { return (int)(ms * (Store.C.Pace == 0 ? 0.6 : Store.C.Pace == 2 ? 1.7 : 1)); }
        static double Back(double t, double much) { t -= 1; return 1 + (much + 1) * t * t * t + much * t * t; } // a little too far, then back

        // Where something starts from, or goes to, in the chosen way; dx and dy say from which side.
        Flight.Pose Off(double dx, double dy, double size)
        {
            if (Look == Fades || Look == Grows) dx = dy = 0;
            else if (Look == Rises) { dy = Math.Max(Math.Abs(dx), Math.Abs(dy)); dx = 0; }
            return new Flight.Pose(dx * K, dy * K, Look == Grows ? size : 1, 0);
        }
        static readonly Flight.Pose Home = new Flight.Pose(0, 0, 1, 1);

        Flight flight; UIElement[] flying;

        // The parts as one picture, in the pixels of the screen, and where on the screen it is.
        int[] Picture(UIElement[] parts, out int x, out int y, out int w, out int h)
        {
            var root = (FrameworkElement)Content; root.UpdateLayout();
            var all = Rect.Empty; var spots = new Point[parts.Length];
            for (int i = 0; i < parts.Length; i++) { var b = parts[i].TransformToAncestor(root).TransformBounds(new Rect(parts[i].RenderSize)); spots[i] = b.TopLeft; all.Union(b); }
            all.Intersect(new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            x = y = w = h = 0;
            if (all.IsEmpty) return null;
            double l = Math.Floor(all.X * K), o = Math.Floor(all.Y * K);
            w = (int)(Math.Ceiling(all.Right * K) - l); h = (int)(Math.Ceiling(all.Bottom * K) - o);
            if (w < 1 || h < 1) return null;
            var r = new RenderTargetBitmap(w, h, 96 * K, 96 * K, PixelFormats.Pbgra32);
            for (int i = 0; i < parts.Length; i++)
            {
                var e = parts[i]; var off = VisualTreeHelper.GetOffset(e);
                e.RenderTransform = new TranslateTransform(spots[i].X - l / K - off.X, spots[i].Y - o / K - off.Y); root.UpdateLayout(); // only then does it count
                r.Render(e);
                e.ClearValue(RenderTransformProperty);
            }
            root.UpdateLayout();
            var pic = new int[w * h]; r.CopyPixels(pic, w * 4, 0);
            Native.RECT win; Native.GetWindowRect(hwnd, out win); x = win.L + (int)l; y = win.T + (int)o;
            return pic;
        }

        // Ends what is on its way at once, with everything in its place.
        void Land()
        {
            if (flight != null) flight.Stop();
            if (flying != null) foreach (var e in flying) e.ClearValue(OpacityProperty);
            flight = null; flying = null;
        }

        void Enter(UIElement[] parts, double dx, double dy, int ms, bool above)
        {
            Land();
            flying = parts; foreach (var e in parts) e.Opacity = 0.01; // all but unseen, but it can be clicked already
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (flying != parts) return;
                if (!shown || !flyShown) { Land(); return; }
                foreach (var e in parts) e.ClearValue(OpacityProperty);
                int x, y, w, h; var pic = Picture(parts, out x, out y, out w, out h);
                if (pic == null) { Land(); return; }
                foreach (var e in parts) e.Opacity = 0.01;
                bool springs = Look == Springs; Flight f = null;
                f = flight = new Flight(pic, x, y, w, h, hwnd, above, Off(dx, dy, 0.93), Home, Ms(springs ? ms * 3 / 2 : ms), t => springs ? Back(t, 1.2) : 1 - Math.Pow(1 - t, 4), () =>
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (flight != f) return;
                        foreach (var e in parts) e.ClearValue(OpacityProperty);
                        flight = null; flying = null;
                        Dispatcher.BeginInvoke(new Action(f.Leave), DispatcherPriority.Background); // once the real page has been drawn
                    }), DispatcherPriority.Send));
            }), DispatcherPriority.Loaded);
        }

        // Moves e from a little way off to its place. Nothing is left behind on it, so that it is sharp afterwards.
        static void Arrive(UIElement e, double dy, bool fade, int ms)
        {
            var t = new TranslateTransform(0, dy); e.RenderTransform = t;
            e.BeginAnimation(OpacityProperty, null); e.Opacity = fade ? 0.01 : 1; // it is drawn once now, and only then the clock starts
            e.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (e.RenderTransform != t) return;
                var time = TimeSpan.FromMilliseconds(Ms(ms));
                var ease = Look == Springs ? (IEasingFunction)new BackEase { Amplitude = 0.4, EasingMode = EasingMode.EaseOut } : new QuarticEase { EasingMode = EasingMode.EaseOut };
                if (dy != 0) t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(dy, 0, time) { EasingFunction = ease });
                var o = new DoubleAnimation(1, time) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                o.Completed += (s, x) =>
                {
                    if (e.RenderTransform != t) return; // on its way again
                    e.ClearValue(RenderTransformProperty); e.BeginAnimation(OpacityProperty, null); e.ClearValue(OpacityProperty);
                };
                e.BeginAnimation(OpacityProperty, o);
            }), DispatcherPriority.Loaded);
        }

        // The whole panel: how far it comes from, seen from the edge, and how much from below.
        double Reach { get { return Look == Slides || Look == Springs ? Away : Look == Grows ? -56 : 0; } }
        double Rise { get { return Look == Rises ? 36 : 0; } }
        void Pose(bool open, double t)
        {
            if (!Moves || t >= 1) { MoveTo(slideTo); Fade(open ? 1 : 0); return; }
            double from = open ? Math.Max(slideFrom, Reach) : slideFrom, to = open ? 0 : Math.Min(slideFrom, Reach);
            double e = !open ? t * t : Look == Springs ? Back(t, 0.9) : 1 - Math.Pow(1 - t, 4);
            MoveTo(from + (to - from) * e, Rise * (open ? 1 - e : e));
            Fade(open ? fadeFrom + (1 - fadeFrom) * Math.Min(1, t * 1.8) : fadeFrom * (1 - t));
        }

        // Shows the page once more in the way just chosen.
        void Rehearse() { ShowSettings(); if (flyShown) Turn(true, null); }

        // ---------- the page beside the panel ----------

        string flyKind; // what it shows
        string FlyKind()
        {
            if (settingsOpen) return "settings|" + settingsPage;
            if (stashOpen) return "stash|" + StashStore.Chats.IndexOf(StashStore.Chat);
            if (centerOpen) return "center|"; if (launchOpen) return "launch|"; if (skinFor != null) return "skin|";
            return flyItem == null ? null : "fly" + Store.C.Shelf.IndexOf(flyItem) + "|" + (flyDir ?? flyItem.Path);
        }

        // Called with the new content in place. Redrawing the same page after a change stays still.
        void Turn(bool opening, Panel box)
        {
            string was = flyKind; flyKind = FlyKind();
            if (!Moves || !shown || coming) return; // while the panel slides out, the page is simply part of it
            if (opening) { Enter(new UIElement[] { flyShadow, flyout }, -36, 0, 240, false); return; }
            if (was == flyKind || was == null || flyKind == null) return;
            string[] a = was.Split('|'), b = flyKind.Split('|');
            if (a[0] != b[0]) { Enter(new UIElement[] { box }, 14, 0, 200, true); return; }
            if (settingsOpen) { Enter(box.Children.Cast<UIElement>().Where(e => !(e is Border)).ToArray(), 0, 12, 200, true); return; } // the categories stay where they are
            if (stashOpen) { int x, y; int.TryParse(a[1], out x); int.TryParse(b[1], out y); Enter(new UIElement[] { box }, y < x ? -18 : 18, 0, 200, true); return; }
            Enter(new UIElement[] { box }, b[1].Length < a[1].Length ? -18 : 18, 0, 200, true); // up comes from the left, down from the right
        }

        bool flyShown; // open for everything that asks; what is still fading away no longer counts

        void Gone() { if (!flyShown) { Land(); flyout.Visibility = Visibility.Collapsed; } }

        // What fades away is only a picture; the page itself is gone at once.
        void Depart()
        {
            flyShown = false;
            if (!shown) { Land(); return; } // goes with the whole window, see HidePanel
            if (!Moves || !IsVisible || slideClock != null || flyout.Visibility != Visibility.Visible) { Gone(); return; }
            var from = flight != null && flying != null && flying.Contains(flyout) ? flight.Now : Home; // still coming in: turns round where it is
            Land();
            int x, y, w, h; var pic = Picture(new UIElement[] { flyShadow, flyout }, out x, out y, out w, out h);
            if (pic != null) new Flight(pic, x, y, w, h, hwnd, false, from, Off(-24, 0, 0.95), Ms(150), t => t * t, null);
            Gone();
        }

        // ---------- folding ----------

        // Does the change, then lets everything glide from where it was to where it is now; what is new fades in.
        void Glide(Action change)
        {
            var main = sections == null ? null : ((FrameworkElement)gridCard).Parent as Panel;
            if (!Moves || !shown || slideClock != null || main == null) { change(); return; }
            var before = Places(main);
            change();
            if (gridCard.Parent != main) return; // built anew altogether
            main.UpdateLayout();
            foreach (var n in Places(main))
            {
                double was; double dy = before.TryGetValue(n.Key, out was) ? was - n.Value.Item1 : 0; bool fresh = !before.ContainsKey(n.Key);
                if (fresh) Arrive(n.Value.Item2, -8, true, 220);
                else if (Math.Abs(dy) >= 1) Arrive(n.Value.Item2, dy, false, 220);
            }
        }
        class Spots : Dictionary<object, Tuple<double, UIElement>>
        {
            public bool TryGetValue(object k, out double y) { Tuple<double, UIElement> t; bool ok = TryGetValue(k, out t); y = ok ? t.Item1 : 0; return ok; }
        }
        Spots Places(Panel main)
        {
            var d = new Spots();
            foreach (UIElement e in main.Children) if (e.IsVisible) d[e] = Tuple.Create(e.TranslatePoint(new Point(), main).Y, e);
            foreach (var e in sections.Children.OfType<FrameworkElement>())
            {
                var p = e.Tag as Place; if (p == null) continue;
                string key = p.Sec.Id + "|" + (p.Index < 0 ? "head" : p.Index < p.Sec.Rows.Count ? p.Sec.Rows[p.Index].Key : "end");
                d[key] = Tuple.Create(e.TranslatePoint(new Point(), sections).Y, (UIElement)e);
            }
            return d;
        }
    }
}
