using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace EdgeDock
{
    // From one page to the next, inside the panel's own window. A second window laid over it can never be exchanged for the real page
    // in the same picture of the screen for certain: for a moment both are there and everything looks bold, or neither is.
    // Here the picture takes the place of the page within one drawing, and gives it back the same way.
    public partial class PanelWindow
    {
        Canvas over; Image sheet;
        bool mine; // shown0 may be given back
        bool blending; // the picture stands for the page
        Flight mixer; int[] shown0; int sx, sy, sw, sh; double began, ended; TimeSpan lastTick; EventHandler ticking;
        readonly List<Action> afterwards = new List<Action>();

        // What would hold up the movement waits until it is over.
        void Later(Action a) { if (blending) afterwards.Add(a); else a(); }

        void Paper(int[] pic, int x, int y, int w, int h)
        {
            if (over == null || over.Parent != flyHost)
            {
                sheet = new Image { Stretch = Stretch.Fill, SnapsToDevicePixels = true }; RenderOptions.SetBitmapScalingMode(sheet, BitmapScalingMode.NearestNeighbor);
                over = new Canvas { IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Width = 0, Height = 0 }; over.Children.Add(sheet); flyHost.Children.Add(over);
            }
            Native.RECT win; Native.GetWindowRect(hwnd, out win);
            var at = ((Visual)Content).TransformToDescendant(flyHost).Transform(new Point((x - win.L) / K, (y - win.T) / K));
            sheet.Source = Print(pic, w, h); sheet.Width = w / K; sheet.Height = h / K; Canvas.SetLeft(sheet, at.X); Canvas.SetTop(sheet, at.Y);
            over.Opacity = 1; sx = x; sy = y; sw = w; sh = h;
        }

        // A new one for every step. One that is written over again and again is now and then read by Windows while it is being changed, and the page is empty for a moment.
        BitmapSource Print(int[] pic, int w, int h) { var b = BitmapSource.Create(w, h, 96 * K, 96 * K, PixelFormats.Pbgra32, null, pic, w * 4); b.Freeze(); return b; }

        // The old page as a picture, exactly over it. Called just before the page is exchanged.
        // This is handed to the screen before anything else happens. When a tip closes along with the old page, WPF passes on at once that the
        // page is gone, but not yet that the picture is there, and the page would be empty for a moment.
        void HoldOld()
        {
            if (former == null) return;
            blending = true; shown0 = former.Pic; Paper(former.Pic, former.X, former.Y, former.W, former.H);
            Unseen(former.Parts); DrawNow(false);
        }

        // What can be seen in the middle of it, for the next one to go on from.
        Former Halfway() { var s = new int[sw * sh]; Buffer.BlockCopy(shown0, 0, s, 0, s.Length * 4); return new Former { Parts = flying ?? new UIElement[0], Pic = s, X = sx, Y = sy, W = sw, H = sh }; }

        void EndBlend()
        {
            if (ticking != null) { CompositionTarget.Rendering -= ticking; ticking = null; }
            if (!blending) return;
            blending = false; mixer = null; if (mine) Flight.Give(shown0); mine = false; shown0 = null;
            over.Opacity = 0; // stays in place: a picture taken out and put back is now and then drawn empty the first time
            if (flying != null) { Veil(flying, false); flying = null; }
            var all = afterwards.ToArray(); afterwards.Clear(); foreach (var a in all) Dispatcher.BeginInvoke(a, DispatcherPriority.Background);
        }

        static void Unseen(UIElement[] parts) { foreach (var p in parts.Select(e => VisualTreeHelper.GetParent(e) as UIElement).Where(p => p != null).Distinct()) p.Opacity = 0; } // clicks still reach it

        void Cross(UIElement[] parts, Former old, double dx, double dy)
        {
            flying = parts; Unseen(parts);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (flying != parts || !blending) return;
                if (!shown || !flyShown || !parts.All(e => ((Visual)Content).IsAncestorOf(e))) { Land(); return; }
                int bx, by, bw, bh; var pic = Picture(parts, out bx, out by, out bw, out bh); if (pic == null) { Land(); return; }
                int x = Math.Min(bx, old.X), y = Math.Min(by, old.Y), w = Math.Max(bx + bw, old.X + old.W) - x, h = Math.Max(by + bh, old.Y + old.H) - y;
                double px = Look == Springs ? dx * 1.4 : dx, py = Look == Springs ? dy * 1.4 : dy;
                if (Look == Fades) px = py = 0; else if (Look == Rises || Look == Grows) { py = Math.Max(Math.Abs(px), Math.Abs(py)); px = 0; }
                px = Math.Max(-14, Math.Min(14, px)); py = Math.Max(-10, Math.Min(10, py)); // only a small way
                var pieces = new List<Flight.Piece> { new Flight.Piece { Pic = old.Pic, Wide = old.W, W = old.W, H = old.H, X = old.X - x, Y = old.Y - y, Out = true, Sum = true } };
                var cut = Halves(pic, bw, bh, bx - x, by - y, parts);
                foreach (var c in cut) { c.Sum = true; c.Dx = px * K; c.Dy = py * K; }
                if (cut.Count > 1) cut[0].Dx = cut[0].Dy = 0; // title and buttons stay where they are
                pieces.AddRange(cut);
                mixer = new Flight(w, h, Swing, new Coil(0.24 * Pace, 1), pieces); ended = mixer.Ends; began = 0.02; lastTick = TimeSpan.MinValue;
                shown0 = Flight.Take(w * h); mine = true; mixer.Draw(shown0, began, false); Paper(shown0, x, y, w, h);
                ticking = (s, e) =>
                {
                    var now = ((System.Windows.Media.RenderingEventArgs)e).RenderingTime; if (now == lastTick) return;
                    // A picture that comes late does not make the movement leap.
                    if (lastTick != TimeSpan.MinValue) began += Math.Min(0.034, (now - lastTick).TotalSeconds); else began += 0.012;
                    lastTick = now;
                    if (began >= ended) { EndBlend(); return; } // the page itself, in the same drawing
                    mixer.Draw(shown0, began, false); sheet.Source = Print(shown0, w, h);
                };
                // The new page still has some work of its own to finish; begun before that, the first pictures would come late.
                var mineTick = ticking; Dispatcher.BeginInvoke(new Action(() => { if (ticking == mineTick) CompositionTarget.Rendering += mineTick; }), DispatcherPriority.Background);
            }), DispatcherPriority.Loaded);
        }
    }
}
