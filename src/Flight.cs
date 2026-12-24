using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace EdgeDock
{
    // Moves a finished picture over the screen. Drawing a whole page anew for every frame takes longer than one frame on a
    // large screen; here Windows only puts the picture somewhere else, once per refresh of the screen, whatever its rate is.
    public class Flight
    {
        public struct Pose { public double X, Y, Size, Alpha; public Pose(double x, double y, double size, double alpha) { X = x; Y = y; Size = size; Alpha = alpha; } }

        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)] struct INFO { public int size, w, h; public short planes, bits; public int compression, image, x, y, used, important, colour; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr screen, ref Native.POINT at, ref SIZE size, IntPtr src, ref Native.POINT from, int key, ref BLEND b, int flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref INFO i, int usage, out IntPtr bits, IntPtr section, int offset);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();

        readonly int[] pic; readonly int left, top, w, h; readonly IntPtr owner; readonly bool above;
        readonly Pose from, to; readonly int ms; readonly Func<double, double> way; readonly Action landed;
        volatile bool stop; Pose now; readonly object gate = new object();
        readonly ManualResetEvent up = new ManualResetEvent(false), may = new ManualResetEvent(false);
        public int Frames; public double Took; // for measuring

        // owner is the window it flies right above or right below; landed is called on the flight's own thread.
        public Flight(int[] pic, int left, int top, int w, int h, IntPtr owner, bool above, Pose from, Pose to, int ms, Func<double, double> way, Action landed)
        {
            this.pic = pic; this.left = left; this.top = top; this.w = w; this.h = h; this.owner = owner; this.above = above;
            this.from = now = from; this.to = to; this.ms = ms; this.way = way; this.landed = landed;
            new Thread(Run) { IsBackground = true, Priority = ThreadPriority.AboveNormal }.Start();
            up.WaitOne(200); // its first picture is on the screen, so that the real thing may go
        }

        public Pose Now { get { lock (gate) return now; } }
        public void Stop() { stop = true; may.Set(); }
        public void Leave() { may.Set(); } // the real thing is back in its place

        void Run()
        {
            IntPtr win = IntPtr.Zero, dc = IntPtr.Zero, bmp = IntPtr.Zero, was = IntPtr.Zero;
            try
            {
                win = CreateWindowEx(0x80000 | 0x20 | 0x80 | 0x8000000 | 8, "Static", "", unchecked((int)0x80000000), left, top, w, h, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); // clicks go through it
                dc = CreateCompatibleDC(IntPtr.Zero);
                var info = new INFO { size = 40, w = w, h = -h, planes = 1, bits = 32 }; IntPtr bits;
                bmp = CreateDIBSection(dc, ref info, 0, out bits, IntPtr.Zero, 0);
                if (win == IntPtr.Zero || bmp == IntPtr.Zero) return;
                was = SelectObject(dc, bmp);
                bool grows = from.Size != to.Size; int[] small = grows ? new int[w * h] : null;
                if (!grows) Marshal.Copy(pic, 0, bits, pic.Length);
                bool first = true;
                Action<Pose> show = p =>
                {
                    if (grows) { Shrink(pic, small, w, h, p.Size); Marshal.Copy(small, 0, bits, small.Length); }
                    var at = new Native.POINT { X = left + (int)Math.Round(p.X), Y = top + (int)Math.Round(p.Y) }; var size = new SIZE { W = w, H = h }; var zero = new Native.POINT();
                    var b = new BLEND { Alpha = (byte)Math.Round(255 * Math.Max(0, Math.Min(1, p.Alpha))), Format = 1 };
                    UpdateLayeredWindow(win, IntPtr.Zero, ref at, ref size, dc, ref zero, 0, ref b, 2);
                    lock (gate) now = p;
                    if (first) { first = false; Native.SetWindowPos(win, above ? new IntPtr(-1) : owner, 0, 0, 0, 0, 0x53); }
                };
                show(from); Frame(); up.Set();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                for (double t = 0; t < 1 && !stop; )
                {
                    t = Math.Min(1, clock.Elapsed.TotalMilliseconds / ms);
                    double e = way(t), a = to.Alpha > from.Alpha ? 1 - Math.Pow(1 - t, 3) : t;
                    show(new Pose(from.X + (to.X - from.X) * e, from.Y + (to.Y - from.Y) * e, from.Size + (to.Size - from.Size) * e, from.Alpha + (to.Alpha - from.Alpha) * a));
                    Frame(); Frames++;
                }
                Took = clock.Elapsed.TotalMilliseconds;
                if (landed != null && !stop) { landed(); may.WaitOne(300); Frame(); }
            }
            finally
            {
                up.Set();
                if (win != IntPtr.Zero) DestroyWindow(win);
                if (was != IntPtr.Zero) SelectObject(dc, was);
                if (bmp != IntPtr.Zero) DeleteObject(bmp);
                if (dc != IntPtr.Zero) DeleteDC(dc);
            }
        }

        // Until the screen has shown what was given to it.
        static void Frame() { if (DwmFlush() != 0) Thread.Sleep(8); }

        // The picture around its middle at a smaller size, smoothly.
        static void Shrink(int[] s, int[] d, int w, int h, double size)
        {
            if (size >= 0.9999) { Buffer.BlockCopy(s, 0, d, 0, s.Length * 4); return; }
            int step = (int)(65536 / size); long x0 = (long)((w / 2.0 - w / 2.0 / size) * 65536), y0 = (long)((h / 2.0 - h / 2.0 / size) * 65536);
            Parallel.For(0, h, y =>
            {
                int o = y * w; long sy = y0 + (long)y * step; int yi = (int)(sy >> 16); uint fy = (uint)(sy >> 8) & 255;
                if (sy < 0 || yi >= h - 1) { Array.Clear(d, o, w); return; }
                int row = yi * w; long sx = x0;
                for (int x = 0; x < w; x++, sx += step)
                {
                    int xi = (int)(sx >> 16);
                    if (sx < 0 || xi >= w - 1) { d[o + x] = 0; continue; }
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
