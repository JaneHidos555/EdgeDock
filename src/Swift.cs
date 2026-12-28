using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using WF = System.Windows.Forms;

namespace EdgeDock
{
    // What is on the shelf: a folder, and for everything else a plain tile. Drawn once per colour and size and kept.
    static class GlassIcon
    {
        static readonly Dictionary<string, BitmapSource> made = new Dictionary<string, BitmapSource>();
        static Color Mix(Color a, Color b, double t) { return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t)); }
        static Brush Down(Color a, Color b) { return new LinearGradientBrush(a, b, 90); }

        public static bool IsGlyph(string s) { return s != null && s.Length == 1 && s[0] >= '\uE000' && s[0] <= '\uF8FF'; }
        // Letters are drawn as such; signs come from the font of signs, and the small coloured pictures are pictures.
        public static bool IsText(string s) { return !string.IsNullOrEmpty(s) && !IsGlyph(s) && !char.IsSurrogate(s[0]) && !(s[0] >= '\u2190' && s[0] <= '\u2BFF'); }

        // The plain folder with its letters on it. Every edge lies on a whole pixel, and the letters are drawn at the size they are seen at.
        public static Image Plain(Color c, string sign, bool folder, double size, double k)
        {
            int p = (int)Math.Round(size * k); string key = "plain|" + c + "|" + sign + "|" + folder + "|" + p; BitmapSource b;
            if (!made.TryGetValue(key, out b)) { if (made.Count > 120) made.Clear(); made[key] = b = Flat(c, sign, folder, p); }
            var i = new Image { Width = p / k, Height = p / k, Source = b }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); return i;
        }

        static BitmapSource Flat(Color c, string sign, bool folder, int p)
        {
            Color w = Colors.White, z = Colors.Black; var v = new DrawingVisual();
            double W = Math.Round(p * 0.85), H = Math.Round(folder ? W * 0.8 : p * 0.82); if (!folder) W = H; double L = Math.Floor((p - W) / 2), T = Math.Floor((p - H) / 2), R = L + W, B = T + H, r = Math.Max(2, Math.Round(p * 0.075)), top = folder ? T + Math.Round(H * 0.27) : T;
            using (var d = v.RenderOpen())
            {
                if (folder)
                {
                    double tab = T + Math.Round(H * 0.13), a = L + Math.Round(W * 0.34), e = L + Math.Round(W * 0.46); var g = new StreamGeometry();
                    using (var x = g.Open())
                    {
                        x.BeginFigure(new Point(L, T + r), true, true); x.ArcTo(new Point(L + r, T), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false); x.LineTo(new Point(a, T), true, false);
                        x.BezierTo(new Point(a + (e - a) * 0.45, T), new Point(a + (e - a) * 0.55, tab), new Point(e, tab), true, false); x.LineTo(new Point(R - r, tab), true, false); x.ArcTo(new Point(R, tab + r), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                        x.LineTo(new Point(R, B - r), true, false); x.LineTo(new Point(L, B - r), true, false);
                    }
                    d.DrawGeometry(new SolidColorBrush(Mix(c, z, 0.2)), null, g);
                }
                double round = folder ? r : Math.Round(p * 0.2); var body = new RectangleGeometry(new Rect(L, top, W, B - top), round, round);
                d.DrawGeometry(Down(Mix(c, w, 0.22), c), null, body);
                if (sign != null)
                {
                    double x = L + W / 2, y = (top + B) / 2, room = W - 2 * Math.Max(2, Math.Round(p * 0.06)); bool glyph = IsGlyph(sign);
                    var pic = glyph || IsText(sign) ? null : Emoji.Show(sign, 20) as Image;
                    if (pic != null) { double s = Math.Round(p * (folder ? 0.44 : 0.54)); d.DrawImage(pic.Source, new Rect(Math.Round(x - s / 2), Math.Round(y - s / 2), s, s)); }
                    else
                    {
                        var ink = new SolidColorBrush(0.3 * c.R + 0.59 * c.G + 0.11 * c.B > 175 ? Mix(c, z, 0.72) : w); int n = new System.Globalization.StringInfo(sign).LengthInTextElements;
                        double em = Math.Round(p * (glyph ? folder ? 0.36 : 0.42 : n == 1 ? 0.38 : n == 2 ? 0.31 : 0.24)); FormattedText t; Rect seen;
                        for (; ; em--)
                        {
                            t = new FormattedText(sign, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(glyph ? Theme.Icons : Theme.Font, FontStyles.Normal, glyph ? FontWeights.Normal : FontWeights.Bold, FontStretches.Normal), em, ink, null, TextFormattingMode.Display);
                            seen = t.BuildGeometry(new Point()).Bounds; if (seen.IsEmpty) seen = new Rect(0, 0, t.Width, t.Height); if (seen.Width <= room || em <= 7) break;
                        }
                        var at = new Point(Math.Round(x - seen.X - seen.Width / 2), Math.Round(y - seen.Y - seen.Height / 2)); if (glyph) d.DrawGeometry(ink, new Pen(ink, p * 0.018), t.BuildGeometry(at)); else d.DrawText(t, at);
                    }
                }
            }
            TextOptions.SetTextFormattingMode(v, TextFormattingMode.Display); var o = new RenderTargetBitmap(p, p, 96, 96, PixelFormats.Pbgra32); o.Render(v); o.Freeze(); return o;
        }

    }

    public partial class PanelWindow
    {
        // ---------- ready before it is asked for ----------

        // The picture behind the glass takes longer than everything else on the way to the first movement. The mouse is seen coming, so it is taken
        // while the mouse is still on its way.
        class Early { public Glass Pic; public System.Drawing.Rectangle Of; public double Scale; public DateTime At; }
        volatile Task<Early> ahead; System.Drawing.Rectangle seenArea; double seenScale; DateTime aheadAt; int aheadFrom;

        // On the thread that watches the edge.
        void Nearing(Native.POINT c)
        {
            var now = DateTime.UtcNow; var t = ahead;
            if (t != null && (now - aheadAt).TotalSeconds > 3) { ahead = null; Glass.Forget(); }
            int at = Flat ? c.Y : c.X, near = int.MaxValue; foreach (int e in edges) near = Math.Min(near, Math.Abs(at - e));
            bool coming9 = near < aheadFrom; aheadFrom = near; var r = seenArea;
            if (!coming9 || near > 200 || !Theme.Glass || shown || r.Width == 0 || !r.Contains(c.X, c.Y) || (now - aheadAt).TotalMilliseconds < 600 || (now - hiddenAt).TotalMilliseconds < 350) return;
            var l = leaving; if (l != null && !l.Over || Native.ForegroundIsFullscreen(WF.Screen.FromPoint(new System.Drawing.Point(c.X, c.Y)).Bounds)) return;
            aheadAt = now; double s = seenScale; var old = backdrop;
            ahead = Task.Run(() => new Early { Pic = Glass.Capture(r.X, r.Y, r.Width, r.Height, s, old), Of = r, Scale = s, At = now });
        }
        Glass Behind(System.Drawing.Rectangle r)
        {
            seenArea = r; seenScale = scale; var t = ahead; ahead = null;
            if (t != null) try { var e = t.Result; if (e.Pic != null && e.Of == r && e.Scale == scale && (DateTime.UtcNow - e.At).TotalMilliseconds < 700) return e.Pic; } catch (AggregateException e) { Util.Log(e.InnerException); }
            return Glass.Capture(r.X, r.Y, r.Width, r.Height, scale, backdrop);
        }

        // The stash stays put together while the panel is away. If nothing has changed it only has to be shown again.
        UIElement restPage; string restKey;
        string StashKey() { return StashStore.Stamp + "|" + ClipStore.Stamp + "|" + clipOpen + "|" + stashOnly + "|" + viewEnd + "|" + viewCount + "|" + stashPinned + "|" + DateTime.Today.Ticks; }
        bool Again()
        {
            if (restPage == null || flyout.Child != restPage || restKey != StashKey()) return false;
            stashOpen = true; settingsOpen = centerOpen = launchOpen = notesOpen = false; flyItem = skinFor = null;
            flyout.Visibility = Visibility.Visible; flyShown = true; FitPage(); Glaze(flyout, PageAt, FlyW); flyKind = FlyKind(); return true;
        }
    }
}
