using System;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PixelFormat = System.Drawing.Imaging.PixelFormat;

namespace EdgeDock
{
    // Liquid glass: the picture behind the panel, blurred in the middle, bent like a lens towards the
    // rounded rim with a little colour fringing, and finished with a light edge.
    // The picture is taken just before the panel slides in and is never stored or sent anywhere.
    public class Glass
    {
        readonly int w, h;            // half-resolution working size
        readonly float[][] soft, clear; // strongly and lightly blurred colour planes (R, G, B)

        Glass(int w, int h, float[][] soft, float[][] clear) { this.w = w; this.h = h; this.soft = soft; this.clear = clear; }

        // old is the one that is not needed any more: its planes are filled anew.
        public static Glass Capture(int x, int y, int width, int height, double scale, Glass old = null)
        {
            try
            {
                using (var bmp = new System.Drawing.Bitmap(width, height, PixelFormat.Format32bppRgb))
                {
                    using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(x, y, 0, 0, bmp.Size);
                    return FromBitmap(bmp, scale, old);
                }
            }
            catch (System.ComponentModel.Win32Exception e) { Util.Log(e); return null; } // locked screen or secure desktop
        }

        // Only needed while one is made. Kept for the next, until Forget.
        static byte[] raw; static float[][] rough;
        public static void Forget() { raw = null; rough = null; }

        static readonly object one = new object(); // it may be made ahead on another thread
        public static Glass FromBitmap(System.Drawing.Bitmap bmp, double scale, Glass old = null) { lock (one) return Make(bmp, scale, old); }
        static Glass Make(System.Drawing.Bitmap bmp, double scale, Glass old)
        {
            int width = bmp.Width, height = bmp.Height;
            var d = bmp.LockBits(new System.Drawing.Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            var px = raw != null && raw.Length == d.Stride * height ? raw : raw = new byte[d.Stride * height];
            Marshal.Copy(d.Scan0, px, 0, px.Length);
            int stride = d.Stride; bmp.UnlockBits(d);
            int w = width / 2, h = height / 2;
            bool again = old != null && old.w * old.h == w * h;
            float[][] a = again ? old.soft : Planes(w * h), b = again ? old.clear : Planes(w * h), t = rough;
            if (t == null || t[0].Length != w * h) t = rough = new[] { new float[w * h], new float[w * h], new float[w * h], new float[w * h], new float[w * h], new float[w * h] };
            Parallel.For(0, h, j =>
            {
                for (int i = 0; i < w; i++)
                {
                    int p = 2 * j * stride + 8 * i, q = p + stride;
                    for (int c = 0; c < 3; c++)
                        a[2 - c][j * w + i] = b[2 - c][j * w + i] = (px[p + c] + px[p + 4 + c] + px[q + c] + px[q + 4 + c]) / 4f;
                }
            });
            int big = Math.Max(2, (int)(6 * scale)), small = Math.Max(1, (int)(1 * scale));
            Parallel.For(0, 6, k =>
            {
                var plane = k < 3 ? a[k] : b[k - 3];
                for (int n = 0; n < (k < 3 ? 3 : 2); n++) Blur(plane, t[k], w, h, k < 3 ? big : small);
            });
            return new Glass(w, h, a, b);
        }

        static float[][] Planes(int n) { return new[] { new float[n], new float[n], new float[n] }; }

        static void Blur(float[] p, float[] t, int w, int h, int r)
        {
            float f = 1f / (2 * r + 1);
            for (int j = 0; j < h; j++)
            {
                float s = 0; int o = j * w;
                for (int i = -r; i <= r; i++) s += p[o + Clamp(i, w)];
                for (int i = 0; i < w; i++) { t[o + i] = s * f; s += p[o + Clamp(i + r + 1, w)] - p[o + Clamp(i - r, w)]; }
            }
            for (int i = 0; i < w; i++)
            {
                float s = 0;
                for (int j = -r; j <= r; j++) s += t[Clamp(j, h) * w + i];
                for (int j = 0; j < h; j++) { p[j * w + i] = s * f; s += t[Clamp(j + r + 1, h) * w + i] - t[Clamp(j - r, h) * w + i]; }
            }
        }
        static int Clamp(int v, int n) { return v < 0 ? 0 : v >= n ? n - 1 : v; }

        float Sample(float[] p, float x, float y)
        {
            x = Math.Max(0, Math.Min(w - 1.001f, x / 2 - 0.25f)); y = Math.Max(0, Math.Min(h - 1.001f, y / 2 - 0.25f));
            int i = (int)x, j = (int)y; float u = x - i, v = y - j; int o = j * w + i;
            return (p[o] * (1 - u) + p[o + 1] * u) * (1 - v) + (p[o + w] * (1 - u) + p[o + w + 1] * u) * v;
        }

        // Mist: blurred, a little more colourful, and a veil of one colour over it. No grain and no rim.
        public ImageBrush Mist(int width, int height, Color veil, double thick)
        {
            var o = new byte[width * height * 4]; var to = new float[] { veil.R, veil.G, veil.B }; float mix = (float)thick;
            Parallel.For(0, height, j =>
            {
                for (int i = 0; i < width; i++)
                {
                    float a = Sample(soft[0], i, j), b = Sample(soft[1], i, j), c = Sample(soft[2], i, j), lum = a * 0.3f + b * 0.59f + c * 0.11f; int p = (j * width + i) * 4;
                    for (int k = 0; k < 3; k++) { float v = k == 0 ? a : k == 1 ? b : c; v = lum + (v - lum) * 1.4f; v += (to[k] - v) * mix; o[p + 2 - k] = (byte)(v < 0 ? 0 : v > 255 ? 255 : v); } o[p + 3] = 255;
                }
            });
            var s = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, o, width * 4); s.Freeze(); var r = new ImageBrush(s) { Stretch = Stretch.Fill }; r.Freeze(); return r;
        }

        // Position and size are physical pixels inside the captured picture.
        public Brush Render(double left, double top, int width, int height, double radius, double scale, bool dark, bool frosted, double opacity, Color? own)
        {
            var o = new byte[width * height * 4];
            float band = (float)(30 * scale), bend = (float)(52 * scale), r = (float)radius, rim = (float)(1.5 * scale), glow = (float)(14 * scale);
            float cx = width / 2f, cy = height / 2f, x0 = (float)left, y0 = (float)top;
            float[] tint = dark ? new float[] { 29, 30, 34 } : new float[] { 228, 231, 240 };
            if (own != null) tint = new float[] { own.Value.R, own.Value.G, own.Value.B };
            if (frosted) bend = 0;
            // 0.7 is the look as designed; above it closes up, below it gets clearer.
            float more = (float)Math.Max(0, (opacity - 0.7) / 0.3), less = (float)Math.Min(1, 0.4 + 0.6 * opacity / 0.7); if (own != null) less = Math.Max(less, dark ? 0.94f : 0.88f); // a chosen colour is meant to be seen, and to be read on
            Parallel.For(0, height, j =>
            {
                var c = new float[3];
                for (int i = 0; i < width; i++)
                {
                    // Distance to the rounded edge and the direction pointing out of it.
                    float px = i + 0.5f - cx, py = j + 0.5f - cy;
                    float qx = Math.Abs(px) - (cx - r), qy = Math.Abs(py) - (cy - r), nx, ny, depth;
                    if (qx > 0 && qy > 0) { float l = (float)Math.Sqrt(qx * qx + qy * qy); depth = r - l; nx = qx / l; ny = qy / l; }
                    else if (qx > qy) { depth = r - qx; nx = 1; ny = 0; }
                    else { depth = r - qy; nx = 0; ny = 1; }
                    if (px < 0) nx = -nx; if (py < 0) ny = -ny;
                    if (depth < 0) depth = 0;

                    float t = Math.Min(1, depth / band), e = 1 - t;
                    float lens = 1 - (float)Math.Sqrt(Math.Max(0, 1 - e * e)); // profile of a round glass edge
                    float sharp = frosted ? 0 : e * 0.75f;
                    for (int k = 0; k < 3; k++)
                    {
                        float m = lens * bend * (1.10f - 0.10f * k); // red bends more than blue
                        float sx = x0 + i - nx * m, sy = y0 + j - ny * m;
                        c[k] = Sample(soft[k], sx, sy);
                        if (sharp > 0.01f) c[k] += (Sample(clear[k], sx, sy) - c[k]) * sharp;
                    }
                    float lum = c[0] * 0.3f + c[1] * 0.59f + c[2] * 0.11f;
                    // More tint where the background would fight with the text, less where it helps.
                    float bright = Math.Max(0, Math.Min(1, lum / 255));
                    float mix = (dark ? 0.60f + 0.345f * (float)Math.Sqrt(bright) : 0.78f - 0.24f * bright) - (frosted ? 0 : (dark ? 0.16f * (1 - bright) * (1 - bright) + 0.02f : 0.18f) * e); // a white page behind must not turn dark glass into grey fog
                    mix = more > 0 ? mix + (1 - mix) * more : mix * less;
                    // Fine grain, the same on every redraw.
                    float grain = frosted ? (((i * 7919 + j * 104729 + (i * j) % 251 * 31) & 15) - 7.5f) * 0.45f : 0;
                    float facing = Math.Abs(nx * 0.55f + ny * 0.83f); // light from the top left, leaving at the bottom right
                    float edge = depth < rim ? 1 - depth / rim * 0.5f : 0;
                    float light = edge * (0.18f + 0.62f * facing * facing) * (dark ? 0.42f : 1f);
                    if (frosted) light *= 0.35f;
                    else if (depth < glow) { float g = 1 - depth / glow; light += g * g * (dark ? 0.025f : 0.14f); }
                    if (light > 1) light = 1;
                    int p = (j * width + i) * 4;
                    for (int k = 0; k < 3; k++)
                    {
                        float v = lum + (c[k] - lum) * 1.5f;
                        v += (tint[k] - v) * mix;
                        v += (255 - v) * light + grain;
                        o[p + 2 - k] = (byte)(v < 0 ? 0 : v > 255 ? 255 : v);
                    }
                    o[p + 3] = 255;
                }
            });
            var s = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, o, width * 4);
            s.Freeze();
            var brush = new ImageBrush(s) { Stretch = Stretch.Fill };
            brush.Freeze();
            return brush;
        }
    }
}
