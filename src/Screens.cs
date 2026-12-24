using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace EdgeDock
{
    // Every screen has its own scaling, and plugging one in or out changes it while the program runs.
    public static class Screens
    {
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Native.POINT p, int flags);
#if !WIN7
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int kind, out uint x, out uint y);
#endif
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, ref Native.RECT r);

        public static double ScaleAt(System.Drawing.Rectangle area)
        {
#if WIN7
            using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96.0; // one scaling for all screens
#else
            uint x, y;
            var p = new Native.POINT { X = area.Left + area.Width / 2, Y = area.Top + area.Height / 2 };
            return GetDpiForMonitor(MonitorFromPoint(p, 2), 0, out x, out y) == 0 && x > 0 ? x / 96.0 : 1;
#endif
        }

        // Windows tells a window about new scaling when it moves over. A hidden one may miss that, so make sure.
        public static void Fit(Window w, IntPtr hwnd, double scale)
        {
            double old = VisualTreeHelper.GetDpi(w).DpiScaleX;
            if (Math.Abs(old - scale) < 0.01) return;
            int dpi = (int)Math.Round(scale * 96);
            Native.RECT r; Native.GetWindowRect(hwnd, out r);
            r.R = r.L + (int)Math.Ceiling((r.R - r.L) * scale / old); r.B = r.T + (int)Math.Ceiling((r.B - r.T) * scale / old); // it takes the size from here; the old one would cut the page off
            SendMessage(hwnd, 0x02E0, new IntPtr(dpi | dpi << 16), ref r);
        }
    }

    // Lets the wheel glide instead of jumping line by line.
    public class Glider
    {
        readonly ScrollViewer v; readonly Func<double> pixels;
        readonly Stopwatch clock = new Stopwatch();
        double to, at, last; bool running; DateTime wheeled;

        public Glider(ScrollViewer viewer, Func<double> pixelsPerUnit)
        {
            v = viewer; pixels = pixelsPerUnit;
            v.PreviewMouseWheel += (s, e) =>
            {
                if (e.Handled || v.ScrollableHeight <= 0) return;
                // Over a slider the wheel turns that, unless the page is just being scrolled and the slider only came along.
                var bar = e.OriginalSource as Slide;
                if (bar != null && bar.Step > 0 && (DateTime.UtcNow - wheeled).TotalMilliseconds > 400) return;
                wheeled = DateTime.UtcNow;
                e.Handled = true;
                int lines = SystemParameters.WheelScrollLines;
                double step = lines < 0 ? v.ViewportHeight * 0.9 : Math.Max(1, lines) * 32;
                By(-e.Delta / 120.0 * step);
            };
            v.Unloaded += (s, e) => Stop();
        }

        public void By(double d)
        {
            if (!running) { to = at = last = v.VerticalOffset; clock.Restart(); running = true; CompositionTarget.Rendering += Step; }
            to = Math.Max(0, Math.Min(v.ScrollableHeight, to + d));
        }

        void Step(object s, EventArgs e)
        {
            if (Math.Abs(v.VerticalOffset - last) > 2) { Stop(); return; } // something else has moved the list
            double dt = Math.Min(0.05, clock.Elapsed.TotalSeconds); clock.Restart();
            to = Math.Min(to, v.ScrollableHeight);
            at += (to - at) * (1 - Math.Exp(-dt / 0.06));
            if (Math.Abs(to - at) < 0.4) { at = to; Stop(); }
            double k = pixels();
            last = Math.Round(at * k) / k; // whole pixels keep the text sharp
            v.ScrollToVerticalOffset(last);
            v.UpdateLayout(); // only then it counts; otherwise a second step before the next layout takes it for somebody else's doing
        }
        void Stop() { if (!running) return; running = false; CompositionTarget.Rendering -= Step; }
    }
}