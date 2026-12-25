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
                    using (var g = Graphics.FromImage(big)) { IntPtr dc = g.GetHdc(); bool ok = PrintWindow(h, dc, 2); g.ReleaseHdc(dc); if (!ok) return; }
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
