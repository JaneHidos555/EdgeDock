using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace EdgeDock
{
    // A spring instead of a fixed curve: it has a pace and a bounce, and when it is turned round on its way it keeps its speed.
    // (The two numbers mean the same as in SwiftUI; the idea to describe it so is from MacDock, MIT.)
    // Worked out from the time that has passed, so that it moves the same at 60 and at 240 pictures a second.
    public struct Coil
    {
        readonly double w, z, v0;
        public Coil(double response, double damping, double start = 0) { w = 2 * Math.PI / Math.Max(0.01, response); z = Math.Min(0.999, damping); v0 = start; }
        public Coil Pushed(double v) { return new Coil(2 * Math.PI / w, z, v); }
        // From 0 to 1, t in seconds.
        public double At(double t)
        {
            if (t <= 0) return 0;
            // Without bouncing it would creep up to its place for as long again as the way there took, and nothing under it could
            // be used meanwhile. The last tenth brakes evenly instead and then stands.
            if (z > 0.99 && v0 == 0 && w * t > Brake) { double x = Math.Max(0, 1 - (w * t - Brake) / (2 * Left / Pull)); return 1 - Left * x * x; }
            double d = w * Math.Sqrt(1 - z * z);
            return 1 + Math.Exp(-z * w * t) * (-Math.Cos(d * t) + (v0 - z * w) / d * Math.Sin(d * t));
        }
        const double Brake = 3.9; static readonly double Left = (1 + Brake) * Math.Exp(-Brake), Pull = Brake * Math.Exp(-Brake);
        public double Speed(double t) { return (At(t + 0.0005) - At(Math.Max(0, t - 0.0005))) / (t > 0.0005 ? 0.001 : t + 0.0005); }
        // When it is nearer than that for good.
        public double Rests(double near)
        {
            double t = Math.Log(Math.Max(2, (2 + Math.Abs(v0) / w) / near)) / (z * w);
            return z > 0.99 && v0 == 0 ? Math.Min(t, (Brake + 2 * Left / Pull) / w) : t;
        }
    }

    // Moves finished pictures over the screen. Drawing a whole page anew for every frame takes longer than one frame on a
    // large screen; here ready-made pictures are put together, once per refresh of the screen, whatever its rate is.
    public class Flight
    {
        public struct Pose { public double X, Y, Size, Alpha, Vx, Vy; public Pose(double x, double y, double size, double alpha) { X = x; Y = y; Size = size; Alpha = alpha; Vx = Vy = 0; } }

        // A piece of a picture that comes a little later than the rest, or goes before it.
        public class Piece
        {
            public int[] Pic; public int Wide; // the picture it is cut from
            public int Sx, Sy, W, H, X, Y; // where in there, how large, and where in the frame
            public double Dx, Dy, Wait; public bool Out;
            public bool Sum; // old and new add up: what one loses the other gains, so that nothing gets paler in between
        }

        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)] struct INFO { public int size, w, h; public short planes, bits; public int compression, image, x, y, used, important, colour; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr screen, ref Native.POINT at, ref SIZE size, IntPtr src, ref Native.POINT from, int key, ref BLEND b, int flags);
        [DllImport("user32.dll", EntryPoint = "UpdateLayeredWindow")] static extern bool MoveLayeredWindow(IntPtr h, IntPtr screen, ref Native.POINT at, IntPtr size, IntPtr src, IntPtr from, int key, ref BLEND b, int flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref INFO i, int usage, out IntPtr bits, IntPtr section, int offset);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();

        readonly int[] pic; readonly int left, top, w, h; readonly IntPtr owner; readonly bool above;
        readonly Pose from, to; readonly Coil coil, light; readonly Piece[] pieces; readonly Action landed;
        public static System.Drawing.Rectangle Room; readonly System.Drawing.Rectangle room = Room; // the part of the screen it may be seen in, when it does not come from the left
        readonly int wall; volatile bool stop, still, raise; Pose now; public volatile bool Over; readonly object gate = new object();
        readonly ManualResetEvent up = new ManualResetEvent(false), may = new ManualResetEvent(false), go = new ManualResetEvent(false);
        readonly bool waits; IntPtr window; Native.POINT spot; readonly object life = new object();
        public int Frames; public double Took, Worst; // for measuring

        // pic may be missing when there are only pieces. owner is the window it flies right above or right below;
        // landed is called on the flight's own thread. light is the spring of the fading.
        public Flight(int[] pic, int left, int top, int w, int h, IntPtr owner, bool above, Pose from, Pose to, Coil coil, Coil light, Action landed, int wall = int.MinValue, IEnumerable<Piece> pieces = null, bool waits = false)
        {
            this.waits = waits; // ready but unseen until Begin
            this.wall = wall; // nothing is shown to the left of it: another screen begins there
            this.pic = pic; this.left = left; this.top = top; this.w = w; this.h = h; this.owner = owner; this.above = above;
            this.from = now = from; this.to = to; this.landed = landed; this.light = light;
            this.pieces = pieces == null ? new Piece[0] : pieces.ToArray();
            double dx = to.X - from.X, dy = to.Y - from.Y, far = dx * dx + dy * dy;
            this.coil = far > 1 ? coil.Pushed((from.Vx * dx + from.Vy * dy) / far) : coil; // goes on with the speed it had
            new Thread(Run) { IsBackground = true, Priority = ThreadPriority.AboveNormal }.Start();
            up.WaitOne(200); // its first picture is on the screen, so that the real thing may go
        }

        // Only puts the pieces together; no window and no clock of its own.
        public Flight(int w, int h, Coil coil, Coil light, IEnumerable<Piece> pieces) { this.w = w; this.h = h; this.coil = coil; this.light = light; this.pieces = pieces.ToArray(); }
        public void Draw(int[] d, double time, bool last) { Mix(d, time, last); }
        public double Ends { get { return pieces.Max(p => p.Out ? light.Rests(0.012) : p.Wait + Math.Max(light.Rests(0.012), coil.Rests(0.25 / Math.Max(1, Math.Abs(p.Dx) + Math.Abs(p.Dy))))); } }

        // What it shows at this moment, for the next one to go on from. It stands still from here on.
        public int[] Shown(out int x, out int y, out int wide, out int high)
        {
            still = true; x = left; y = top; wide = w; high = h;
            lock (drawing) lock (life)
            {
                if (window == IntPtr.Zero || clear) return null;
                var s = Take(w * h); Marshal.Copy(sheet, s, 0, s.Length); return s;
            }
        }
        readonly object drawing = new object();
        public Pose Now { get { lock (gate) return now; } }
        public Pose Hold() { still = true; return Now; } // stays where it is until it is stopped
        public void Raise() { raise = true; } // the real panel has just been put on top
        // Seen, or no longer seen, from this moment. Called right after the real window was drawn, so that both change in the same
        // picture of the screen: together they would be too dark for a moment, and without either there would be a hole.
        // It has been there all the time, too faint to be seen, so that a change of its opacity is enough: that is the quickest of all.
        // With sure it returns when the picture can really be seen, so that what it stands for can be taken away without a hole.
        // Without run it stands still until Fly, so that no time is lost while the real thing is being taken away.
        public void Begin(bool sure = false, bool run = true)
        {
            if (!begun) { begun = true; Shine(from.Alpha); if (sure) Frame(); }
            if (run) Fly();
        }
        public void Fly() { go.Set(); }
        bool begun;
        // Against a window that is drawn anew its picture is taken away instead (Clear before the drawing, so that nothing is left to do
        // but hand it over): Windows shows both kinds of change after the same time only when they are of the same kind.
        public void Vanish(bool drawn = true) { if (drawn) Paint(); else Shine(0); may.Set(); }
        IntPtr paper, sheet; bool clear;
        public void Clear() { lock (life) if (window != IntPtr.Zero && !clear) { clear = true; RtlZeroMemory(sheet, new IntPtr(4L * w * h)); } }
        [DllImport("kernel32.dll")] static extern void RtlZeroMemory(IntPtr p, IntPtr n);
        void Paint()
        {
            Clear();
            lock (life)
            {
                if (window == IntPtr.Zero) return;
                var b = new BLEND { Alpha = 255, Format = 1 }; var size = new SIZE { W = w, H = h }; var zero = new Native.POINT();
                UpdateLayeredWindow(window, IntPtr.Zero, ref spot, ref size, paper, ref zero, 0, ref b, 2);
            }
        }
        void Shine(double alpha)
        {
            lock (life)
            {
                if (window == IntPtr.Zero) return;
                var b = new BLEND { Alpha = (byte)Math.Round(255 * Clamp(alpha)), Format = 1 };
                MoveLayeredWindow(window, IntPtr.Zero, ref spot, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref b, 2);
            }
        }
        public void Stop() { stop = true; go.Set(); may.Set(); }
        public void Leave() { may.Set(); } // the real thing is back in its place

        static double Clamp(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }

        void Run()
        {
            int[] small = null, own = null, moved = null;
            IntPtr win = IntPtr.Zero, dc = IntPtr.Zero, bmp = IntPtr.Zero, was = IntPtr.Zero;
            try
            {
                win = CreateWindowEx(0x80000 | 0x20 | 0x80 | 0x8000000 | 8, "Static", "", unchecked((int)0x80000000), left, top, w, h, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); // clicks go through it
                dc = CreateCompatibleDC(IntPtr.Zero);
                var info = new INFO { size = 40, w = w, h = -h, planes = 1, bits = 32 }; IntPtr bits;
                bmp = CreateDIBSection(dc, ref info, 0, out bits, IntPtr.Zero, 0);
                if (win == IntPtr.Zero || bmp == IntPtr.Zero) return;
                was = SelectObject(dc, bmp); window = win; paper = dc; sheet = bits;
                bool grows = from.Size != to.Size, mixes = pieces.Length > 0;
                if (grows) small = Take(w * h); if (mixes) own = Take(w * h);
                int[] mixed = mixes ? own : pic;
                if (!grows && !mixes) Marshal.Copy(pic, 0, bits, pic.Length);
                bool first = true, shifted = false, whole = grows || wall != int.MinValue;
                // How long everything takes, up to the last piece.
                double way = Math.Max(Math.Abs(to.X - from.X), Math.Max(Math.Abs(to.Y - from.Y), Math.Abs(to.Size - from.Size) * Math.Max(w, h)));
                double end = Math.Max(way > 0 ? coil.Rests(0.25 / Math.Max(1, way)) : 0, from.Alpha != to.Alpha ? light.Rests(0.012) : 0), mixing = 0;
                foreach (var p in pieces) mixing = Math.Max(mixing, p.Out ? light.Rests(0.012) : p.Wait + Math.Max(light.Rests(0.012), coil.Rests(0.25 / Math.Max(1, Math.Abs(p.Dx) + Math.Abs(p.Dy)))));
                end = Math.Max(end, mixing); bool done = false; double before = 0;
                Action<double> show = t =>
                {
                    bool last = t >= end; double e = last ? 1 : coil.At(t), a = last ? 1 : Clamp(light.At(t)), v = last ? 0 : coil.Speed(t);
                    var p = new Pose(from.X + (to.X - from.X) * e, from.Y + (to.Y - from.Y) * e, from.Size + (to.Size - from.Size) * e, from.Alpha + (to.Alpha - from.Alpha) * a) { Vx = (to.X - from.X) * v, Vy = (to.Y - from.Y) * v };
                    bool fresh = mixes && !done; if (fresh) { Mix(mixed, t, t >= mixing); done = t >= mixing; }
                    if (grows) { Shrink(mixed, small, w, h, p.Size); Marshal.Copy(small, 0, bits, small.Length); }
                    // While it moves slowly, whole pixels would show as small jerks: it is drawn in between them.
                    double nx = Math.Round(p.X), ny = Math.Round(p.Y); uint fx = 0, fy = 0;
                    if (!grows && !last && Math.Abs(p.Vx) + Math.Abs(p.Vy) < 260)
                    {
                        nx = Math.Floor(p.X); ny = Math.Floor(p.Y); fx = (uint)((p.X - nx) * 256); fy = (uint)((p.Y - ny) * 256);
                    }
                    if (!grows)
                    {
                        if (fx + fy > 0) { if (moved == null) moved = Take(w * h); Nudge(mixed, moved, w, h, fx, fy); Marshal.Copy(moved, 0, bits, moved.Length); fresh = shifted = true; }
                        else if (fresh || shifted) { Marshal.Copy(mixed, 0, bits, mixed.Length); fresh = true; shifted = false; }
                    }
                    var at = new Native.POINT { X = left + (int)nx, Y = top + (int)ny }; var size = new SIZE { W = w, H = h }; var zero = new Native.POINT();
                    var b = new BLEND { Alpha = (byte)Math.Round(first && waits ? 1 : 255 * Clamp(p.Alpha)), Format = 1 };
                    if (at.X < wall) { zero.X = Math.Min(w - 1, wall - at.X); at.X = wall; size.W = w - zero.X; }
                    if (wall != int.MinValue && !room.IsEmpty) // the same for the other sides
                    {
                        if (at.X + size.W > room.Right) size.W = Math.Max(1, room.Right - at.X);
                        if (at.Y < room.Top) { zero.Y = Math.Min(h - 1, room.Top - at.Y); at.Y = room.Top; size.H = h - zero.Y; }
                        if (at.Y + size.H > room.Bottom) size.H = Math.Max(1, room.Bottom - at.Y);
                    }
                    if (first || whole || fresh) UpdateLayeredWindow(win, IntPtr.Zero, ref at, ref size, dc, ref zero, 0, ref b, 2);
                    else MoveLayeredWindow(win, IntPtr.Zero, ref at, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref b, 2); // the picture is there already
                    lock (gate) now = p; spot = at;
                    if (raise) { raise = false; Native.SetWindowPos(win, new IntPtr(-1), 0, 0, 0, 0, 0x13); }
                    if (first) { first = false; Native.SetWindowPos(win, above ? new IntPtr(-1) : owner, 0, 0, 0, 0, 0x53); }
                };
                show(0); if (from.Alpha > 0 && !waits) Frame(); up.Set(); // nothing to wait for while nothing can be seen
                if (waits) go.WaitOne(1500);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                double lost = 0, last0 = 0;
                for (double t = 0; t < end && !stop; )
                {
                    if (still) { Frame(); continue; }
                    // A picture that comes late does not make the movement leap: it goes on from where it was.
                    double at0 = clock.Elapsed.TotalSeconds; lost += Math.Max(0, at0 - last0 - 0.034); last0 = at0;
                    t = Math.Min(end, at0 - lost + 0.012); // what the next refresh will show
                    lock (drawing) if (!still) show(t);
                    Frame(); Frames++;
                    double ms = clock.Elapsed.TotalMilliseconds; Worst = Math.Max(Worst, ms - before); before = ms;
                }
                Took = clock.Elapsed.TotalMilliseconds;
                if (landed != null && !stop) { landed(); may.WaitOne(300); Frame(); }
            }
            finally
            {
                up.Set(); Over = true; Give(small); Give(own); Give(moved); if (Sole) Give(pic);
                lock (life) { window = IntPtr.Zero; if (win != IntPtr.Zero) DestroyWindow(win); }
                if (was != IntPtr.Zero) SelectObject(dc, was);
                if (bmp != IntPtr.Zero) DeleteObject(bmp);
                if (dc != IntPtr.Zero) DeleteDC(dc);
            }
        }

        // Every flight needs a few sheets as large as its picture. They are used again instead of leaving some megabytes behind each time.
        static readonly List<int[]> sheets = new List<int[]>();
        public volatile bool Sole; // nobody else needs the picture afterwards
        public static int[] Take(int n)
        {
            lock (sheets)
            {
                int i = sheets.FindIndex(s => s.Length == n);
                if (i >= 0) { var s = sheets[i]; sheets.RemoveAt(i); return s; }
            }
            return new int[n]; // whoever takes one fills all of it
        }
        public static void Give(int[] s) { if (s != null) lock (sheets) { sheets.Add(s); if (sheets.Count > 6) sheets.RemoveAt(0); } }
        public static void Forget() { lock (sheets) sheets.Clear(); }

        // Until the screen has shown what was given to it.
        static void Frame() { if (DwmFlush() != 0) Thread.Sleep(8); }

        // The picture moved by a part of a pixel to the right and down.
        static void Nudge(int[] s, int[] d, int w, int h, uint fx, uint fy)
        {
            Parallel.For(0, h, y =>
            {
                int o = y * w, u = y > 0 ? o - w : -1; uint left0 = 0, left1 = 0;
                for (int x = 0; x < w; x++)
                {
                    uint a = (uint)s[o + x], b = u >= 0 ? (uint)s[u + x] : 0;
                    if ((a | b | left0 | left1) == 0) { d[o + x] = 0; continue; }
                    uint p = fx == 0 || a == left0 ? a : Mix(a, left0, fx);
                    if (fy > 0) { uint q = fx == 0 || b == left1 ? b : Mix(b, left1, fx); if (p != q) p = Mix(p, q, fy); }
                    d[o + x] = (int)p; left0 = a; left1 = b;
                }
            });
        }

        // The still part with every piece where it is at that time.
        void Mix(int[] d, double time, bool last)
        {
            int n = pieces.Length; var ox = new int[n]; var oy = new int[n]; var al = new int[n]; var gx = new uint[n]; var gy = new uint[n];
            for (int i = 0; i < n; i++)
            {
                var p = pieces[i]; double t = time - p.Wait, e = last ? 1 : t <= 0 ? 0 : coil.At(t), a = last ? 1 : t <= 0 ? 0 : Clamp(light.At(t));
                if (p.Out) a = 1 - a; else e = 1 - e;
                double px = p.Dx * e, py = p.Dy * e, vx = Math.Round(px), vy = Math.Round(py);
                if (!last && t > 0 && !p.Out && coil.Speed(t) * (Math.Abs(p.Dx) + Math.Abs(p.Dy)) < 260) { vx = Math.Floor(px); vy = Math.Floor(py); gx[i] = (uint)((px - vx) * 256); gy[i] = (uint)((py - vy) * 256); }
                ox[i] = p.X + (int)vx; oy[i] = p.Y + (int)vy; al[i] = (int)Math.Round(256 * a);
            }
            Parallel.For(0, h, y =>
            {
                int o = y * w;
                if (pic != null) Buffer.BlockCopy(pic, o * 4, d, o * 4, w * 4); else Array.Clear(d, o, w);
                for (int i = 0; i < n; i++)
                {
                    var p = pieces[i]; int sy = y - oy[i]; uint a = (uint)al[i];
                    uint fx = gx[i], fy = gy[i]; bool part = fx + fy > 0;
                    if (a == 0 || sy < 0 || sy >= p.H + (fy > 0 ? 1 : 0)) continue;
                    int x0 = Math.Max(0, ox[i]), x1 = Math.Min(w, ox[i] + p.W + (fx > 0 ? 1 : 0)), s = (p.Sy + sy) * p.Wide + p.Sx - ox[i];
                    for (int x = x0; x < x1; x++)
                    {
                        uint c;
                        if (part)
                        {
                            int q = x - ox[i]; bool here = q < p.W && q >= 0, row = sy < p.H;
                            uint c0 = here && row ? (uint)p.Pic[s + x] : 0, c1 = q > 0 && row ? (uint)p.Pic[s + x - 1] : 0;
                            c = fx == 0 || c0 == c1 ? c0 : Mix(c0, c1, fx);
                            if (fy > 0)
                            {
                                c0 = here && sy > 0 ? (uint)p.Pic[s + x - p.Wide] : 0; c1 = q > 0 && sy > 0 ? (uint)p.Pic[s + x - p.Wide - 1] : 0;
                                c0 = fx == 0 || c0 == c1 ? c0 : Mix(c0, c1, fx); if (c != c0) c = Mix(c, c0, fy);
                            }
                        }
                        else c = (uint)p.Pic[s + x];
                        if (c == 0) continue;
                        if (a < 256) c = (((c & 0xFF00FF) * a >> 8) & 0xFF00FF) | ((c >> 8 & 0xFF00FF) * a & 0xFF00FF00);
                        if (p.Sum)
                        {
                            uint b0 = (uint)d[o + x]; if (b0 == 0) { d[o + x] = (int)c; continue; }
                            uint m = (b0 & 0xFF00FF) + (c & 0xFF00FF), g = (b0 >> 8 & 0xFF00FF) + (c >> 8 & 0xFF00FF), m1 = m & 0x1000100, g1 = g & 0x1000100;
                            d[o + x] = (int)((m | m1 - (m1 >> 8)) & 0xFF00FF | ((g | g1 - (g1 >> 8)) & 0xFF00FF) << 8); continue;
                        }
                        uint k = 256 - (c >> 24) - (c >> 31); // 255 counts as all of it
                        if (k > 0) { uint b = (uint)d[o + x]; c += (((b & 0xFF00FF) * k >> 8) & 0xFF00FF) | ((b >> 8 & 0xFF00FF) * k & 0xFF00FF00); }
                        d[o + x] = (int)c;
                    }
                }
            });
        }

        // Cuts a picture along its empty rows, and before that along a wide empty column, into the pieces that belong together.
        public static List<Piece> Cut(int[] pic, int w, int h, int x, int y, int gap)
        {
            var list = new List<Piece>(); var used = new bool[w];
            for (int r = 0; r < h; r++) for (int c = 0, o = r * w; c < w; c++) if (pic[o + c] != 0) used[c] = true;
            foreach (var col in Runs(used, gap * 2))
            {
                var rows = new bool[h]; int c0 = col.Item1, c1 = col.Item2;
                for (int r = 0; r < h; r++) for (int c = c0, o = r * w; c < c1; c++) if (pic[o + c] != 0) { rows[r] = true; break; }
                foreach (var row in Runs(rows, gap)) list.Add(new Piece { Pic = pic, Wide = w, Sx = c0, Sy = row.Item1, W = c1 - c0, H = row.Item2 - row.Item1, X = x + c0, Y = y + row.Item1 });
            }
            return list;
        }
        static List<Tuple<int, int>> Runs(bool[] used, int gap)
        {
            var l = new List<Tuple<int, int>>(); int from = -1, last = -1;
            for (int i = 0; i < used.Length; i++)
            {
                if (!used[i]) continue;
                if (from >= 0 && i - last > gap) { l.Add(Tuple.Create(from, last + 1)); from = i; }
                if (from < 0) from = i;
                last = i;
            }
            if (from >= 0) l.Add(Tuple.Create(from, last + 1));
            return l;
        }

        // The picture at a smaller size, smoothly, from the middle of its left side, where the edge of the screen is.
        static void Shrink(int[] s, int[] d, int w, int h, double size)
        {
            if (Math.Abs(size - 1) < 0.0001) { Buffer.BlockCopy(s, 0, d, 0, s.Length * 4); return; }
            int step = (int)(65536 / size); long y0 = (long)((h / 2.0 - h / 2.0 / size) * 65536);
            Parallel.For(0, h, y =>
            {
                int o = y * w; long sy = y0 + (long)y * step; int yi = (int)(sy >> 16); uint fy = (uint)(sy >> 8) & 255;
                if (sy < 0 || yi >= h - 1) { Array.Clear(d, o, w); return; }
                int row = yi * w; long sx = 0;
                for (int x = 0; x < w; x++, sx += step)
                {
                    int xi = (int)(sx >> 16);
                    if (xi >= w - 1) { d[o + x] = 0; continue; }
                    uint fx = (uint)(sx >> 8) & 255; int i = row + xi;
                    uint a = (uint)s[i], b = (uint)s[i + 1], c = (uint)s[i + w], e = (uint)s[i + w + 1];
                    if ((a | b | c | e) == 0) { d[o + x] = 0; continue; }
                    d[o + x] = (int)Mix(Mix(a, b, fx), Mix(c, e, fx), fy);
                }
            });
        }
        static uint Mix(uint a, uint b, uint f)
        {
            return ((a & 0xFF00FF) * (256 - f) + (b & 0xFF00FF) * f >> 8 & 0xFF00FF) | ((a >> 8 & 0xFF00FF) * (256 - f) + (b >> 8 & 0xFF00FF) * f & 0xFF00FF00);
        }
    }
}
