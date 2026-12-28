using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EdgeDock
{
    // Icons of the taskbar come in the size of an ordinary screen, 16 pixels. On a finer one they would be blown up and blur. Most
    // programs carry the same picture in larger sizes: that one is taken. Where there is none, it is enlarged with care.
    static class Crisp
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern uint ExtractIconEx(string file, int index, IntPtr big, IntPtr small, uint n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint PrivateExtractIcons(string file, int index, int w, int h, out IntPtr icon, out uint id, uint n, uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        static readonly Dictionary<string, BitmapSource> done = new Dictionary<string, BitmapSource>(); static readonly Dictionary<string, int> misses = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        // k: pixels of the screen per unit.
        public static void Show(Image img, BitmapSource s, string exe, double units, double k)
        {
            img.Tag = s; int px = (int)Math.Round(units * k);
            if (Math.Abs(s.PixelWidth - px) <= 1 && s.PixelWidth == s.PixelHeight) { img.Width = img.Height = s.PixelWidth / k; img.Source = s; return; } // exactly as it is
            img.Width = img.Height = px / k; string key = px + "|" + exe + "|" + Sum(s); BitmapSource r;
            lock (done) done.TryGetValue(key, out r); if (r != null) { img.Source = r; return; }
            if (img.Source == null) img.Source = s;
            Task.Run(() =>
            {
                BitmapSource b; try { b = Make(s, exe, px); } catch (Exception e) { Util.Log(e); return; }
                lock (done) { if (done.Count > 120) done.Clear(); done[key] = b; } // thermometers and the like bring a new one all the time
                img.Dispatcher.BeginInvoke(new Action(() => { if (img.Tag == s) img.Source = b; }));
            });
        }

        static byte[] Bytes(BitmapSource s) { var c = new FormatConvertedBitmap(s, PixelFormats.Pbgra32, null, 0); var a = new byte[c.PixelWidth * c.PixelHeight * 4]; c.CopyPixels(a, c.PixelWidth * 4, 0); return a; }
        static long Sum(BitmapSource s) { long h = s.PixelWidth; foreach (byte b in Bytes(s)) h = h * 31 + b; return h; }

        public static BitmapSource Make(BitmapSource s, string exe, int px)
        {
            if (s.PixelWidth < px && exe != null) { var m = Match(exe, s, px); if (m != null) return m; }
            return Fit(s, px);
        }

        static BitmapSource Take(string exe, int index, int px)
        {
            IntPtr h; uint id; if (PrivateExtractIcons(exe, index, px, px, out h, out id, 1, 0) != 1 || h == IntPtr.Zero) return null;
            try { var b = Imaging.CreateBitmapSourceFromHIcon(h, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); b.Freeze(); return b; } finally { DestroyIcon(h); }
        }
        // Which of its pictures is it?
        static BitmapSource Match(string exe, BitmapSource s, int px)
        {
            int n; lock (misses) { misses.TryGetValue(exe, out n); if (n >= 4) return null; } // draws its own
            int best = -1, all = (int)Math.Min(60, ExtractIconEx(exe, -1, IntPtr.Zero, IntPtr.Zero, 0)), w = s.PixelWidth; double least = 16; var a = Bytes(s);
            for (int i = 0; i < all && least > 1; i++) { var t = Take(exe, i, w); if (t == null || t.PixelWidth != w) continue; double d = Apart(a, Bytes(t)); if (d < least) { least = d; best = i; } }
            if (best < 0) { lock (misses) misses[exe] = n + 1; return null; }
            foreach (int size in new[] { 16, 20, 24, 32, 40, 48, 64, 128, 256 }) if (size == px || size >= px * 1.25) { var t = Take(exe, best, size); return t == null ? null : size == px ? t : Fit(t, px); }
            return Take(exe, best, px);
        }
        public static double Apart(byte[] a, byte[] b) { if (a.Length != b.Length || a.Length == 0) return 255; long d = 0; for (int i = 0; i < a.Length; i++) d += Math.Abs(a[i] - b[i]); return (double)d / a.Length; }

        static double Curve(double x) { x = Math.Abs(x); return x < 1 ? (1.5 * x - 2.5) * x * x + 1 : x < 2 ? ((-0.5 * x + 2.5) * x - 4) * x + 2 : 0; }
        // To any size, smooth and without steps.
        public static BitmapSource Fit(BitmapSource s, int px)
        {
            int w = s.PixelWidth, h = s.PixelHeight; double f = (double)px / Math.Max(w, h); int W = Math.Max(1, (int)Math.Round(w * f)), H = Math.Max(1, (int)Math.Round(h * f)); if (W == w && H == h) return s;
            var a = Bytes(s); var mid = new double[W * h * 4]; var o = new byte[W * H * 4];
            for (int x = 0; x < W; x++)
            {
                double at = (x + 0.5) * w / W - 0.5, wide = Math.Max(1, (double)w / W), sum = 0; int l = (int)Math.Ceiling(at - 2 * wide), r = (int)Math.Floor(at + 2 * wide);
                for (int i = l; i <= r; i++) { double c = Curve((i - at) / wide); if (c == 0) continue; sum += c; int k = Math.Max(0, Math.Min(w - 1, i)); for (int y = 0; y < h; y++) for (int z = 0; z < 4; z++) mid[(y * W + x) * 4 + z] += a[(y * w + k) * 4 + z] * c; }
                for (int y = 0; y < h; y++) for (int z = 0; z < 4; z++) mid[(y * W + x) * 4 + z] /= sum;
            }
            var v = new double[4];
            for (int y = 0; y < H; y++)
            {
                double at = (y + 0.5) * h / H - 0.5, tall = Math.Max(1, (double)h / H); int t = (int)Math.Ceiling(at - 2 * tall), u = (int)Math.Floor(at + 2 * tall);
                for (int x = 0; x < W; x++)
                {
                    double sum = 0; v[0] = v[1] = v[2] = v[3] = 0;
                    for (int i = t; i <= u; i++) { double c = Curve((i - at) / tall); if (c == 0) continue; sum += c; int k = Math.Max(0, Math.Min(h - 1, i)); for (int z = 0; z < 4; z++) v[z] += mid[(k * W + x) * 4 + z] * c; }
                    int q = (y * W + x) * 4; double top = Math.Max(0, Math.Min(255, Math.Round(v[3] / sum))); o[q + 3] = (byte)top;
                    for (int z = 0; z < 3; z++) o[q + z] = (byte)Math.Max(0, Math.Min(top, Math.Round(v[z] / sum))); // a colour never exceeds its opacity
                }
            }
            var b = BitmapSource.Create(W, H, 96, 96, PixelFormats.Pbgra32, null, o, W * 4); b.Freeze(); return b;
        }
    }

    // How letters are drawn. Fitted to the pixels they are sharp on an ordinary screen and look jagged on a fine one, where there
    // are enough pixels to draw them as they were designed.
    static class Letters
    {
        public static readonly string[] Names = { "自动", "柔和", "锐利" };
        public static bool Soft(double k) { int n = Store.C.Letters; return n == 1 || n != 2 && k >= 1.2; }
        public static void Apply(DependencyObject w, double k)
        {
            bool soft = Soft(k); TextOptions.SetTextFormattingMode(w, soft ? TextFormattingMode.Ideal : TextFormattingMode.Display);
            // Without this WPF draws text that has moved once more a little later, line by line.
            TextOptions.SetTextHintingMode(w, soft ? TextHintingMode.Animated : TextHintingMode.Auto);
        }
    }
}
