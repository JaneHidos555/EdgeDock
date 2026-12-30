using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media.Imaging;

namespace EdgeDock
{
    // Small pictures of tabs and windows as they were last seen, for the time when Windows has none: a tab in the background
    // or a minimized window. They are kept in memory only, never written to disk, and are gone when the program ends.
    static class Shots
    {
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, int flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int max);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out Native.RECT r, int size);

        class Shot { public byte[] Data; public DateTime At; }
        const int Max = 40, W = 570, H = 375;
        static readonly Dictionary<string, Shot> all = new Dictionary<string, Shot>();

        // Called while the windows are looked through; name is what the title must contain, or the tab has changed meanwhile.
        public static void Take(IntPtr h, string key, string name)
        {
            if (Store.C.NoPeek && Store.C.NoAppPeek) { lock (all) all.Clear(); return; }
            lock (all) { Shot s; if (all.TryGetValue(key, out s) && (DateTime.UtcNow - s.At).TotalSeconds < 30) return; }
            if (Native.IsIconic(h) || Native.IsHungAppWindow(h) || !Named(h, name)) return;
            Native.RECT win, seen; Native.GetWindowRect(h, out win);
            if (DwmGetWindowAttribute(h, 9, out seen, 16) != 0) seen = win; // without the unseen edge for resizing
            int w = win.R - win.L, t = win.B - win.T, sw = seen.R - seen.L, sh = seen.B - seen.T;
            if (sw < 80 || sh < 80 || w > 8000 || t > 8000) return;
            try
            {
                using (var big = new Bitmap(w, t, PixelFormat.Format32bppRgb))
                {
#if WIN7
                    // Windows 7 cannot be asked for all that a window shows: many come back as an empty frame. So it is taken from the screen, where it can be seen.
                    bool own; lock (all) { own = front != null && frontOf == h && (DateTime.UtcNow - frontAt).TotalSeconds < 5 && front.Width == w && front.Height == t; if (own) using (var g = Graphics.FromImage(big)) g.DrawImageUnscaled(front, 0, 0); }
                    if (!own && Uncovered(h, seen)) { using (var g = Graphics.FromImage(big)) g.CopyFromScreen(win.L, win.T, 0, 0, big.Size); own = true; }
                    if (!own) { using (var g = Graphics.FromImage(big)) { IntPtr dc = g.GetHdc(); bool ok = PrintWindow(h, dc, 0); g.ReleaseHdc(dc); if (!ok) return; } if (Hollow(big)) return; }
#else
                    using (var g = Graphics.FromImage(big)) { IntPtr dc = g.GetHdc(); bool ok = PrintWindow(h, dc, 2); g.ReleaseHdc(dc); if (!ok) return; }
#endif
                    double f = Math.Min(1, Math.Min(W / (double)sw, H / (double)sh));
                    using (var small = new Bitmap(Math.Max(1, (int)(sw * f)), Math.Max(1, (int)(sh * f)), PixelFormat.Format24bppRgb))
                    {
                        using (var g = Graphics.FromImage(small))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(big, new Rectangle(0, 0, small.Width, small.Height), new Rectangle(seen.L - win.L, seen.T - win.T, sw, sh), GraphicsUnit.Pixel);
                        }
                        if (Empty(small) || !Named(h, name)) return;
                        using (var m = new MemoryStream())
                        {
                            small.Save(m, ImageFormat.Jpeg);
                            lock (all)
                            {
                                all[key] = new Shot { Data = m.ToArray(), At = DateTime.UtcNow };
                                if (all.Count > Max) all.Remove(all.OrderBy(x => x.Value.At).First().Key);
                            }
                        }
                    }
                }
            }
            catch (ArgumentException e) { Util.Log(e); } // no memory for a picture of that size
            catch (ExternalException e) { Util.Log(e); }
        }

#if WIN7
        static Bitmap front; static IntPtr frontOf; static DateTime frontAt;
        // Right before the panel covers a part of it.
        public static void Front()
        {
            if (Store.C.NoPeek && Store.C.NoAppPeek) return; IntPtr h = Native.GetForegroundWindow(); Native.RECT r;
            if (h == IntPtr.Zero || Native.IsIconic(h) || !Native.GetWindowRect(h, out r) || r.R - r.L < 80 || r.B - r.T < 80 || r.R - r.L > 8000 || r.B - r.T > 8000 || !Uncovered(h, r)) return;
            try
            {
                var b = new Bitmap(r.R - r.L, r.B - r.T, PixelFormat.Format32bppRgb); using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.L, r.T, 0, 0, b.Size);
                lock (all) { if (front != null) front.Dispose(); front = b; frontOf = h; frontAt = DateTime.UtcNow; }
            }
            catch (ArgumentException e) { Util.Log(e); } catch (System.ComponentModel.Win32Exception) { } // the screen is locked
            System.Threading.Tasks.Task.Delay(8000).ContinueWith(x => { lock (all) if (front != null && (DateTime.UtcNow - frontAt).TotalSeconds > 7) { front.Dispose(); front = null; } });
        }
        [DllImport("user32.dll", EntryPoint = "WindowFromPoint")] static extern IntPtr WindowAt(Native.POINT p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint kind);
        static bool Uncovered(IntPtr h, Native.RECT r)
        {
            var all = System.Windows.Forms.SystemInformation.VirtualScreen;
            for (int y = 0; y < 6; y++) for (int x = 0; x < 6; x++)
            {
                var p = new Native.POINT { X = r.L + 12 + (r.R - r.L - 24) * x / 5, Y = r.T + 12 + (r.B - r.T - 24) * y / 5 };
                if (!all.Contains(p.X, p.Y) || GetAncestor(WindowAt(p), 2) != h) return false;
            }
            return true;
        }
        // Nothing but one colour inside the frame.
        static bool Hollow(Bitmap b)
        {
            int first = b.GetPixel(b.Width / 2, b.Height / 2).ToArgb(), other = 0;
            for (int y = 0; y < 30; y++) for (int x = 0; x < 30; x++) if (b.GetPixel(b.Width / 10 + b.Width * 8 / 10 * x / 30, b.Height / 7 + b.Height * 7 / 10 * y / 30).ToArgb() != first) other++;
            return other < 9;
        }
#endif

        static bool Named(IntPtr h, string name)
        {
            if (string.IsNullOrEmpty(name)) return true;
            var s = new StringBuilder(600); GetWindowText(h, s, 600);
            return s.ToString().Contains(name);
        }

        // Some programs hand out a picture of one single colour.
        static bool Empty(Bitmap b)
        {
            int first = b.GetPixel(b.Width / 2, b.Height / 2).ToArgb();
            for (int y = 1; y < 20; y++) for (int x = 1; x < 20; x++) if (b.GetPixel(b.Width * x / 20, b.Height * y / 20).ToArgb() != first) return false;
            return true;
        }

        public static BitmapSource Get(string key)
        {
            Shot s; lock (all) if (key == null || !all.TryGetValue(key, out s)) return null;
            var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.StreamSource = new MemoryStream(s.Data); i.EndInit(); i.Freeze();
            return i;
        }
    }
}
