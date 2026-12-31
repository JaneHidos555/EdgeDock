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
using WF = System.Windows.Forms;

namespace EdgeDock
{
    // How things come and go: on springs, what is inside a page a moment after the page, the old while the new is already coming.
    public partial class PanelWindow
    {
        // Off by choice here, or for all of Windows (Settings, Accessibility, Visual effects).
        static bool Moves { get { return !Store.C.NoMotion && SystemParameters.ClientAreaAnimation; } }

        // ---------- the looks to choose from ----------

        public static readonly string[] MotionNames = { "滑动", "淡入", "缩放", "回弹", "上浮" }, PaceNames = { "快", "标准", "慢" };
        const int Slides = 0, Fades = 1, Grows = 2, Springs = 3, Rises = 4;
        static int Look { get { return Math.Max(0, Math.Min(MotionNames.Length - 1, Store.C.Motion)); } }
        static double Pace { get { return Store.C.Pace == 0 ? 0.75 : Store.C.Pace == 2 ? 1.6 : 1; } }
        static int Ms(int ms) { return (int)(ms * Pace); }
        // The spring of the chosen look, the one something leaves with, and those of the fading.
        static Coil Swing { get { return Look == Springs ? new Coil(0.42 * Pace, 0.62) : new Coil(0.25 * Pace, 1); } } // only the bouncy one goes too far and comes back
        static Coil Off1 { get { return new Coil(0.22 * Pace, 1); } }
        static Coil Light { get { return new Coil(0.18 * Pace, 1); } }
        static Coil Dim { get { return new Coil(0.17 * Pace, 1); } }

        // The same spring for what WPF moves itself.
        class Springy : EasingFunctionBase
        {
            readonly Coil coil; readonly double time;
            public Springy(Coil c, double seconds) { coil = c; time = seconds; EasingMode = EasingMode.EaseIn; }
            protected override double EaseInCore(double t) { return t >= 1 ? 1 : coil.At(t * time); }
            protected override Freezable CreateInstanceCore() { return new Springy(coil, time); }
        }

        // Where something starts from, or goes to, in the chosen way; dx and dy say from which side.
        Flight.Pose Off(double dx, double dy, double size)
        {
            if (Look == Fades || Look == Grows) dx = dy = 0;
            else if (Look == Rises) { dy = Math.Max(Math.Abs(dx), Math.Abs(dy)); dx = 0; }
            return new Flight.Pose(dx * K, dy * K, Look == Grows ? size : 1, 0);
        }
        static readonly Flight.Pose Home = new Flight.Pose(0, 0, 1, 1);

        // A hidden window keeps the picture it had, and Windows shows that for a moment when it comes back. So it stays cloaked,
        // there but unseen, until it has been drawn anew. (Windows 7 does not know this and does without.)
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);
        void Cloak(bool on) { int v = on ? 1 : 0; DwmSetWindowAttribute(hwnd, 13, ref v, 4); }
        int veil;
        void Unveil() { int n = ++veil; Drawn(() => { if (n == veil) Cloak(false); }); }

        // Draws what has changed right now and returns when it has been handed to the screen. WPF does this itself when a window is
        // resized, but offers no way to ask for it; without it, what is needed is only drawn some pictures later.
        static System.Reflection.MethodInfo drawNow, drawn, channel, flush; static object drawer; static bool noDraw;
        bool DrawNow(bool wait = true)
        {
            if (noDraw) return false;
            try
            {
                if (drawNow == null)
                {
                    var all = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;
                    var t = typeof(Visual).Assembly.GetType("System.Windows.Media.MediaContext");
                    drawer = t.GetMethod("From", all).Invoke(null, new object[] { Dispatcher }); drawNow = t.GetMethod("Resize", all);
                    drawn = t.GetMethod("CompleteRender", all); channel = t.GetProperty("Channel", all).GetGetMethod(true); flush = channel.ReturnType.GetMethod("SyncFlush", all);
                }
                ((UIElement)Content).UpdateLayout();
                drawNow.Invoke(drawer, new object[] { PresentationSource.FromVisual(this).CompositionTarget });
                if (!wait) return true;
                drawn.Invoke(drawer, null); var c = channel.Invoke(drawer, null); if (c != null) flush.Invoke(c, null); // it is drawn on another thread: until that is through
                return true;
            }
            catch (Exception e) { noDraw = true; Util.Log(e); return false; }
        }
        // The real thing is there again and the picture gone, in one go.
        void Swap(Flight f) { f.Clear(); if (DrawNow()) f.Vanish(); else Drawn(f.Leave); }

        // Runs a once what has changed until now is really on the screen.
        static void Drawn(Action a)
        {
            int n = 0; TimeSpan seen = TimeSpan.MinValue; EventHandler h = null;
            h = (s, e) =>
            {
                var t = ((RenderingEventArgs)e).RenderingTime; if (t == seen) return;
                seen = t; if (++n < 3) return;
                CompositionTarget.Rendering -= h; a();
            };
            CompositionTarget.Rendering += h;
        }

        Flight flight; UIElement[] flying;

        // The parts as one picture, in the pixels of the screen, and where on the screen it is.
        // Nothing is drawn on the screen while this runs, so moving the parts about for it is not seen.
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
            var r = Blank(w, h); Cleaning();
            for (int i = 0; i < parts.Length; i++)
            {
                var e = parts[i]; var off = VisualTreeHelper.GetOffset(e);
                e.RenderTransform = new TranslateTransform(spots[i].X - l / K - off.X, spots[i].Y - o / K - off.Y); root.UpdateLayout(); // only then does it count
                r.Render(e);
                e.ClearValue(RenderTransformProperty);
            }
            root.UpdateLayout();
            var pic = Flight.Take(w * h); r.CopyPixels(pic, w * 4, 0);
            Native.RECT win; Native.GetWindowRect(hwnd, out win); x = win.L + (int)l; y = win.T + (int)o;
            return pic;
        }

        // The same few sizes come again and again.
        readonly List<Tuple<double, RenderTargetBitmap>> canvases = new List<Tuple<double, RenderTargetBitmap>>();
        RenderTargetBitmap Blank(int w, int h)
        {
            int i = canvases.FindIndex(c => c.Item1 == K && c.Item2.PixelWidth == w && c.Item2.PixelHeight == h);
            var t = i < 0 ? Tuple.Create(K, new RenderTargetBitmap(w, h, 96 * K, 96 * K, PixelFormats.Pbgra32)) : canvases[i];
            if (i >= 0) { canvases.RemoveAt(i); t.Item2.Clear(); }
            canvases.Add(t); if (canvases.Count > 3) canvases.RemoveAt(0);
            return t.Item2;
        }

        // The pictures of a movement are of no use afterwards. They are cleared away as soon as nothing has moved for a moment:
        // beside everything else while the panel is open, thoroughly once it is closed.
        DispatcherTimer cleaner;
        void Cleaning()
        {
            if (cleaner == null) { cleaner = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1.5) }; cleaner.Tick += (s, e) => Clean(); }
            cleaner.Stop(); cleaner.Start();
        }
        void Clean()
        {
            if (moving || flight != null || ride != null || blending) return; // looks again after the next interval
            cleaner.Stop(); bool closed = !shown;
            canvases.Clear(); Flight.Forget(); Glass.Forget();
            var since = hiddenAt;
            System.Threading.Tasks.Task.Run(async () =>
            {
                if (!closed || shown) { GC.Collect(2, GCCollectionMode.Forced, false); return; }
                GiveBack();
                // .NET keeps some thirty megabytes of empty room for itself. Windows gets them, unless the panel is wanted again at once.
                await System.Threading.Tasks.Task.Delay(TrimAfter);
                if (!shown && hiddenAt == since) Native.SetProcessWorkingSetSize(new IntPtr(-1), new IntPtr(-1), new IntPtr(-1));
            });
        }
        static int TrimAfter = 4000;
        static void GiveBack()
        {
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            try { var i = new HEAPS { Version = 1 }; HeapSetInformation(IntPtr.Zero, 3, ref i, new IntPtr(8)); } catch (EntryPointNotFoundException) { } // Windows 7 only refuses it
        }
        struct HEAPS { public int Version, Flags; }
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool HeapSetInformation(IntPtr heap, int what, ref HEAPS i, IntPtr size);

        // What is above an element hides it without being part of its picture.
        Grid flyHost;
        static void Veil(UIElement[] parts, bool on)
        {
            foreach (var p in parts.Select(e => VisualTreeHelper.GetParent(e) as UIElement).Where(p => p != null).Distinct()) if (on) p.Opacity = 0.01; else p.ClearValue(OpacityProperty);
        }

        // Ends what is on its way at once, with everything in its place.
        void Land()
        {
            EndBlend(); if (flight != null) flight.Stop();
            if (flying != null) Veil(flying, false);
            flight = null; flying = null;
        }

        // What was shown until now, as a picture, while it is still there.
        class Former { public UIElement[] Parts; public int[] Pic; public int X, Y, W, H; }
        Former former;
        void Remember()
        {
            former = null;
            var old = flyout.Child as Border; var box = old == null ? null : old.Child as Panel;
            if (box == null || !Moves || !shown || !flyShown || coming || moving || still || flyKind == null || flyKind == FlyKind()) return;
            if (blending) { former = Halfway(); EndBlend(); return; } // clicked on before the last page had quite arrived
            if (flight != null)
            {
                var f0 = flight; if (flying != null) Veil(flying, false);
                flight = null; flying = null; Swap(f0); f0.Stop();
            }
            bool same = settingsOpen && flyKind.StartsWith("settings|"); var parts = Inside(box, same); if (parts.Length == 0) return;
            var f = new Former { Parts = parts }; f.Pic = Picture(parts, out f.X, out f.Y, out f.W, out f.H); if (f.Pic != null) former = f;
        }
        // While moving about in the settings the categories stay where they are.
        static UIElement[] Inside(Panel box, bool settings) { return settings ? box.Children.OfType<Grid>().SelectMany(g => g.Children.Cast<UIElement>()).ToArray() : new UIElement[] { box }; }

        // parts is all that comes. With a box given it is a whole page: its card comes first, and what is in the box follows piece by piece.
        void Enter(UIElement[] parts, Panel box, double dx, double dy, bool above)
        {
            var old = former; former = null;
            if (old != null) { Cross(parts, old, dx, dy); return; }
            Land();
            flying = parts; Veil(parts, true); // all but unseen, but it can be clicked already
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (flying != parts) return;
                if (!shown || !flyShown || !parts.All(e => ((Visual)Content).IsAncestorOf(e)) || (box != null && !((Visual)Content).IsAncestorOf(box))) { Land(); return; }
                int x, y, w, h, bx, by, bw, bh; int[] card = null; var pieces = new List<Flight.Piece>();
                int[] pic = Picture(box != null ? new UIElement[] { box } : parts, out bx, out by, out bw, out bh);
                if (pic == null) { Land(); return; }
                if (box != null)
                {
                    box.Opacity = 0; card = Picture(parts, out x, out y, out w, out h); box.ClearValue(OpacityProperty);
                    if (card == null) { Land(); return; }
                }
                else
                {
                    x = bx; y = by; w = bw; h = bh;
                }
                // Every piece a moment after the one above it; a long page does not take longer for that.
                var cut = Flight.Cut(pic, bw, bh, bx - x, by - y, (int)Math.Round(5 * K)); double each = Math.Min(0.022, 0.16 / Math.Max(1, cut.Count)) * Pace;
                double px = box != null ? 0 : dx, py = box != null ? 16 : dy; if (Look == Fades) px = py = 0; else if (Look == Rises || Look == Grows) { py = Math.Max(Math.Abs(px), Math.Abs(py)); px = 0; } else if (Look == Springs) { px *= 1.4; py *= 1.4; }
                double start = box != null ? 0.03 * Pace : 0;
                foreach (var c in cut) { c.Dx = px * K; c.Dy = py * K; }
                int n = 0; foreach (var c in cut.OrderBy(q => q.Y)) c.Wait = start + each * n++;
                pieces.AddRange(cut);
                Flight f = null;
                f = flight = new Flight(card, x, y, w, h, hwnd, above, box != null ? Off(dx, dy, 0.92) : Home, Home, Swing, Light, () =>
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (flight != f) return;
                        Veil(parts, false);
                        flight = null; flying = null; Swap(f);
                    }), DispatcherPriority.Send), int.MinValue, pieces);
            }), DispatcherPriority.Loaded);
        }

        // The head of a page and what is below it.
        static List<Flight.Piece> Halves(int[] pic, int w, int h, int x, int y, UIElement[] parts)
        {
            double head = 0; var page = parts.Length == 1 ? parts[0] as DockPanel : null;
            if (page != null) foreach (UIElement e in page.Children) { if (DockPanel.GetDock(e) != Dock.Top || e == page.Children[page.Children.Count - 1]) break; head += e.DesiredSize.Height; }
            int cut = Math.Min(h, (int)Math.Round(head * h / Math.Max(1, page == null ? h : page.ActualHeight))); var l = new List<Flight.Piece>();
            if (cut > 0) l.Add(new Flight.Piece { Pic = pic, Wide = w, W = w, H = cut, X = x, Y = y });
            if (cut < h) l.Add(new Flight.Piece { Pic = pic, Wide = w, Sy = cut, W = w, H = h - cut, X = x, Y = y + cut });
            return l;
        }

        // Moves e from a little way off to its place. Nothing is left behind on it, so that it is sharp afterwards.
        static void Arrive(UIElement e, double dy, bool fade, int ms)
        {
            var t = new TranslateTransform(0, dy); e.RenderTransform = t;
            e.BeginAnimation(OpacityProperty, null); e.Opacity = fade ? 0.01 : 1; // it is drawn once now, and only then the clock starts
            e.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (e.RenderTransform != t) return;
                double rest = Swing.Rests(0.6 / Math.Max(1, Math.Abs(dy))); var time = TimeSpan.FromSeconds(Math.Max(rest, Ms(ms) / 1000.0));
                var ease = new Springy(Swing, time.TotalSeconds);
                if (dy != 0) t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(dy, 0, time) { EasingFunction = ease });
                var o = new DoubleAnimation(1, time) { EasingFunction = new Springy(Light, time.TotalSeconds) };
                o.Completed += (s, x) =>
                {
                    if (e.RenderTransform != t) return; // on its way again
                    e.ClearValue(RenderTransformProperty); e.BeginAnimation(OpacityProperty, null); e.ClearValue(OpacityProperty);
                };
                e.BeginAnimation(OpacityProperty, o);
            }), DispatcherPriority.Loaded);
        }

        // ---------- the panel itself ----------

        // The real window stands in its place from the start, all but unseen, and takes clicks; what comes and goes is its picture.
        Flight ride, leaving;
        Flight.Pose Outside
        {
            get
            {
                bool slides = Look == Slides || Look == Springs; double x = slides && !Flat ? -Dir * (PanelW + 40) : 0;
                double y = slides && Flat ? (Side == AtTop ? -1 : 1) * (panel.Height + 40 + (flyShown ? flyout.Height + Gap : 0)) : Look == Rises ? 36 : 0;
                return new Flight.Pose(x * K, y * K, Look == Grows ? 0.92 : 1, 0);
            }
        }
        int Wall { get { return screenBeside ? area.Left : int.MinValue; } }
        int[] Whole(out int x, out int y, out int w, out int h)
        {
            var all = flyHost.Children.Cast<UIElement>().Concat(((Panel)Content).Children.Cast<UIElement>().Where(e => e != flyHost));
            return Picture(all.Where(e => e.Visibility == Visibility.Visible).ToArray(), out x, out y, out w, out h);
        }

        void Come()
        {
            if (!shown) return;
            int x, y, w, h; var pic = Whole(out x, out y, out w, out h); Flight f = null;
            var from = leaving != null && !leaving.Over ? leaving.Hold() : Outside; // turns round where it is
            if (pic == null) { if (leaving != null) leaving.Stop(); leaving = null; Stand(null); return; }
            f = ride = new Flight(pic, x, y, w, h, hwnd, true, from, Home, Swing, Light, () =>
                Dispatcher.BeginInvoke(new Action(() => { if (ride == f) Stand(f); }), DispatcherPriority.Send), Wall);
            if (leaving != null) leaving.Stop();
            leaving = null;
        }

        // It has arrived: the real panel shows, and what was held back meanwhile is drawn.
        void Stand(Flight f)
        {
            ((UIElement)Content).ClearValue(OpacityProperty); ride = null;
            if (f != null) Swap(f);
            Drawn(() =>
            {
                if (!shown || ride != null || !moving) return;
                moving = coming = false; settled = true; Feel();
                // What is under the mouse answers first; the list is brought up to date after that.
                Dispatcher.BeginInvoke(new Action(() => { if (!shown || moving) return; Apply(snap); RefreshMedia(); if (launchOpen) FillApps(); }), DispatcherPriority.Background);
            });
        }

        [DllImport("user32.dll", EntryPoint = "WindowFromPoint")] static extern IntPtr Under9(Native.POINT p);
        [DllImport("user32.dll", EntryPoint = "PostMessageW")] static extern bool Tell(IntPtr h, int m, IntPtr w, IntPtr l);
        void Feel()
        {
            Native.POINT c; Native.RECT r; if (!Native.GetCursorPos(out c) || Under9(c) != hwnd || !Native.GetWindowRect(hwnd, out r)) return;
            Tell(hwnd, 0x200, IntPtr.Zero, new IntPtr((c.Y - r.T) << 16 | (c.X - r.L) & 0xFFFF));
        }

        void Go()
        {
            moving = false;
            if (Moves && IsVisible)
            {
                var from = ride != null ? ride.Hold() : Home;
                int x, y, w, h; var pic = Whole(out x, out y, out w, out h);
                if (pic != null) leaving = new Flight(pic, x, y, w, h, hwnd, true, from, Outside, Off1, Look == Slides || Look == Springs ? Light : Dim, null, Wall, null, true) { Sole = true };
            }
            veil++; if (leaving != null) leaving.Begin(true, false);
            Cloak(true); if (ride != null) { ride.Vanish(false); ride.Stop(); }
            if (leaving != null) leaving.Fly();
            ride = null; Gone();
            // Emptied before it is hidden. A busy computer may uncover it before it is drawn anew, and then there is nothing old to see.
            ((UIElement)Content).Opacity = 0.01; if (IsVisible) DrawNow();
            Hide();
        }

        // Does everything once out of sight, so that the first opening does not have to wait for it.
        void Warm()
        {
            if (shown || IsVisible) return;
            try
            {
                area = WF.Screen.PrimaryScreen.WorkingArea; Sizes(area);
                Screens.Fit(this, hwnd, scale); Height = area.Height / scale;
                ((UIElement)Content).Opacity = 0; Native.SetWindowPos(hwnd, IntPtr.Zero, -30000, area.Top, 0, 0, 0x15);
                RebuildRail(); Tick(); Show(); warmed = true; ShowSettings();
                int x, y, w, h; var pic = Whole(out x, out y, out w, out h);
                if (pic != null) new Flight(pic, -30000, y, w, h, hwnd, true, Outside, Outside, Off1, Dim, null) { Sole = true };
                MakePeek(); CloseFlyout(); if (Store.C.OpenStash) { ShowStash(); Whole(out x, out y, out w, out h); CloseFlyout(); }
            }
            finally { Gone(); Hide(); ((UIElement)Content).ClearValue(OpacityProperty); }
            Cloak(true); hiddenAt = DateTime.UtcNow; Rest();
        }

        // Shows the page once more in the way just chosen.
        void Rehearse()
        {
            ShowSettings();
            if (!flyShown || !Moves) return;
            Land();
            int x, y, w, h; var pic = Picture(new UIElement[] { flyShadow, flyout }, out x, out y, out w, out h);
            var f = pic == null ? null : new Flight(pic, x, y, w, h, hwnd, false, Home, Aside(-24, 0.95), Off1, Dim, null, int.MinValue, null, true) { Sole = true }; // goes while the next one is made ready
            var frame = flyout.Child as Border; Turn(true, frame == null ? null : frame.Child as Panel);
            if (f != null) f.Begin(true); DrawNow();
        }

        // ---------- the page beside the panel ----------

        string flyKind; // what it shows
        bool still; // put back after everything was built anew
        string FlyKind()
        {
            if (settingsOpen) return plugUi != null ? "pluginui|" + plugUi.Id : "settings|" + settingsPage;
            if (stashOpen) return "stash|" + (clipOpen ? -1 : StashStore.Chats.IndexOf(StashStore.Chat));
            if (centerOpen) return "center|" + centerPage; if (launchOpen) return "launch|"; if (notesOpen) return "notes|"; if (skinFor != null) return "skin|";
            return flyItem == null ? null : "fly" + Store.C.Shelf.IndexOf(flyItem) + "|" + (flyDir ?? flyItem.Path);
        }

        // Called with the new content in place. Redrawing the same page after a change stays still.
        void Turn(bool opening, Panel box)
        {
            string was = flyKind; flyKind = FlyKind();
            if (!Moves || !shown || coming || still) return; // while the panel slides out, the page is simply part of it
            if (opening) { Enter(new UIElement[] { flyShadow, flyout }, box, Flat ? 0 : -44 * Dir, Flat ? (Side == AtTop ? -44 : 44) : 0, false); return; }
            if (was == flyKind || was == null || flyKind == null) return;
            string[] a = was.Split('|'), b = flyKind.Split('|');
            if (a[0] != b[0]) { Enter(Inside(box, false), null, 0, 18, true); return; }
            if (settingsOpen) { Enter(Inside(box, true), null, 0, 18, true); return; } // the categories stay where they are
            if (stashOpen) { int x, y; int.TryParse(a[1], out x); int.TryParse(b[1], out y); Enter(Inside(box, false), null, y < x ? -30 : 30, 0, true); return; }
            Enter(Inside(box, false), null, b[1].Length < a[1].Length ? -30 : 30, 0, true); // up comes from the left, down from the right
        }

        bool flyShown; // open for everything that asks; what is still fading away no longer counts

        void Gone() { if (!flyShown) { Land(); flyout.Visibility = Visibility.Collapsed; } }

        // What fades away is only a picture; the page itself is gone at once.
        void Depart()
        {
            flyShown = false;
            if (!shown) { Land(); return; } // goes with the whole window, see HidePanel
            if (!Moves || !IsVisible || moving || flyout.Visibility != Visibility.Visible) { Gone(); return; }
            var from = flight != null && flying != null && flying.Contains(flyout) ? flight.Now : Home; // still coming in: turns round where it is
            Land();
            int x, y, w, h; var pic = Picture(new UIElement[] { flyShadow, flyout }, out x, out y, out w, out h);
            var f = pic == null ? null : new Flight(pic, x, y, w, h, hwnd, false, from, Aside(-24, 0.95), Off1, Dim, null, int.MinValue, null, true) { Sole = true };
            if (f != null) f.Begin(true, false); // first: for a moment both is hardly seen, neither would be
            Gone(); DrawNow(); if (f != null) f.Fly(); // fading starts when nothing is behind it any more
        }

        // ---------- folding ----------

        // Does the change, then lets everything glide from where it was to where it is now; what is new fades in.
        void Glide(Action change)
        {
            var main = sections == null ? null : ((FrameworkElement)gridCard).Parent as Panel;
            if (!Moves || !shown || moving || main == null) { change(); return; }
            var before = Places(main);
            change();
            if (gridCard.Parent != main) return; // built anew altogether
            main.UpdateLayout(); if (Laid || Deck) sections.UpdateLayout();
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
