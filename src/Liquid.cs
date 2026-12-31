using System;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PixelFormat = System.Drawing.Imaging.PixelFormat;

namespace EdgeDock
{
    // Clear liquid glass for the small shapes beside the mouse: what is behind stays sharp, is pulled together towards the rim like in
    // a drop, splits into a little colour there, and light runs along the edge. Like the other glass it is taken from the screen right
    // before, and never stored or sent anywhere.
    static class Liquid
    {
        // The middle, the size and the turn (degrees) of a shape, in pixels of the picture. Light comes back: how bright it is in there.
        public class Drop { public double X, Y, W, H, Turn, Light; public double In, Part, Gap, Round; } // In above zero: a petal round that point, from In to half of W, Part degrees to each side of Turn, with a gap and round corners

        public static ImageBrush Make(int x, int y, int w, int h, double scale, bool dark, Drop[] drops, double soft = 2)
        {
            try
            {
                using (var bmp = new System.Drawing.Bitmap(w, h, PixelFormat.Format32bppRgb))
                {
                    using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(x, y, 0, 0, bmp.Size);
                    return FromBitmap(bmp, scale, dark, drops, soft);
                }
            }
            catch (System.ComponentModel.Win32Exception e) { Util.Log(e); return null; } // locked screen or secure desktop
        }

        public static ImageBrush FromBitmap(System.Drawing.Bitmap bmp, double scale, bool dark, Drop[] drops, double soft = 2)
        {
            int w = bmp.Width, h = bmp.Height; var d = bmp.LockBits(new System.Drawing.Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            int stride = d.Stride; var a = new byte[stride * h]; Marshal.Copy(d.Scan0, a, 0, a.Length); bmp.UnlockBits(d);
            // Quiet in the middle, so that the icons are easy to see; clearer towards the rim, where it bends.
            float s = (float)scale; var calm = Blur(a, stride, w, h, Math.Max(1, (int)Math.Round(soft * s))); var clear = Blur(a, stride, w, h, Math.Max(1, (int)Math.Round(0.7 * s)));
            var o = new byte[w * h * 4];
            foreach (var one in drops)
            {
                var p = one; double turn = p.Turn * Math.PI / 180; float cos = (float)Math.Cos(turn), sin = (float)Math.Sin(turn), hw = (float)p.W / 2, hh = (float)p.H / 2, r = hh;
                int reach = (int)Math.Ceiling(Math.Sqrt(hw * hw + hh * hh)) + 2, x0 = Math.Max(0, (int)p.X - reach), x1 = Math.Min(w, (int)p.X + reach), y0 = Math.Max(0, (int)p.Y - reach), y1 = Math.Min(h, (int)p.Y + reach);
                // How bright it is in there decides once for the whole shape how much milk goes in.
                double all = 0; int n = 0;
                for (int j = y0; j < y1; j += 2) for (int i = x0; i < x1; i += 2)
                {
                    float dx = i - (float)p.X, dy = j - (float)p.Y, u = dx * cos + dy * sin, v = dy * cos - dx * sin; if (p.In > 0) { float q1, q2; if (Leaf(p, dx, dy, u, v, out q1, out q2) < 2) continue; } else if (Math.Abs(u) > hw - 2 || Math.Abs(v) > hh - 2) continue;
                    int q = j * stride + i * 4; all += calm[q] * 0.11 + calm[q + 1] * 0.59 + calm[q + 2] * 0.3; n++;
                }
                p.Light = n == 0 ? 0 : all / n; float bright = (float)p.Light / 255, milk = 0.09f + 0.20f * bright, band = p.In > 0 ? 20 * s : Math.Min(r * 0.62f, 36 * s), bend = p.In > 0 ? 26 * s : Math.Min(r * 1.25f, 60 * s); // on a large shape only the rim bends
                Parallel.For(y0, y1, j =>
                {
                    for (int i = x0; i < x1; i++)
                    {
                        float dx = i + 0.5f - (float)p.X, dy = j + 0.5f - (float)p.Y, u = dx * cos + dy * sin, v = dy * cos - dx * sin; // lying straight
                        float along = Math.Abs(u) - (hw - r), nu, nv, depth;
                        if (p.In > 0) { depth = Leaf(p, dx, dy, u, v, out nu, out nv); v = dy; }
                        else if (along > 0) { float l = (float)Math.Sqrt(along * along + v * v); depth = r - l; nu = l < 0.01f ? 0 : (u < 0 ? -along : along) / l; nv = l < 0.01f ? 0 : v / l; }
                        else { depth = r - Math.Abs(v); nu = 0; nv = v < 0 ? -1 : 1; }
                        if (depth < -2) continue; if (depth < 0) depth = 0;
                        float nx = nu * cos - nv * sin, ny = nu * sin + nv * cos;

                        float e = 1 - Math.Min(1, depth / band), lens = 1 - (float)Math.Sqrt(Math.Max(0, 1 - e * e)), sharp = e * e * 0.7f; float c0 = 0, c1 = 0, c2 = 0;
                        for (int k = 0; k < 3; k++)
                        {
                            float m = lens * bend * (1.12f - 0.12f * k), sx = i - nx * m, sy = j - ny * m, z = At(calm, stride, w, h, sx, sy, 2 - k); z += (At(clear, stride, w, h, sx, sy, 2 - k) - z) * sharp;
                            if (k == 0) c0 = z; else if (k == 1) c1 = z; else c2 = z;
                        }
                        float lum = c0 * 0.3f + c1 * 0.59f + c2 * 0.11f;

                        // One soft line of light along the rim, gathered above left and below right and fading away between. No dark ring.
                        float facing = nx * 0.5f + ny * 0.866f, lit = facing * facing, line = Bell(depth, 0.6f * s, 0.85f * s), glow = (float)Math.Exp(-depth / (3.2f * s));
                        float light = milk + line * (0.10f + 0.62f * lit) * (1.1f - 0.35f * bright) + glow * (0.05f + 0.16f * lit) + 0.10f * Math.Max(0, -v / hh);
                        // On something bright the light cannot be seen. There the thickness of the glass shows: it darkens softly towards the rim, most
                        // below, and the light that comes through splits a trace into colours.
                        float thick = (float)Math.Exp(-depth / (4.2f * s)), dim = bright * (0.02f + thick * (0.17f + 0.13f * Math.Max(0, ny)) * (1 - 0.75f * line * lit)), split = bright * thick * 0.012f * facing; if (light > 1) light = 1;
                        int q = (j * w + i) * 4;
                        for (int k = 0; k < 3; k++)
                        {
                            float z = k == 0 ? c0 : k == 1 ? c1 : c2; z = lum + (z - lum) * 1.45f; z += (255 - z) * light; z -= z * (dim + (k == 0 ? split : k == 2 ? -split : 0)); o[q + 2 - k] = (byte)(z < 0 ? 0 : z > 255 ? 255 : z);
                        }
                        o[q + 3] = 255;
                    }
                });
            }
            var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, o, w * 4); b.Freeze(); var brush = new ImageBrush(b) { Stretch = Stretch.Fill }; brush.Freeze(); return brush;
        }

        // How deep inside the petal, and the way out from there, lying straight. Near a corner both sides count, which makes it round.
        static float Leaf(Drop p, float dx, float dy, float u, float v, out float nu, out float nv)
        {
            float d = (float)Math.Sqrt(u * u + v * v), c = (float)p.Round; nu = 1; nv = 0; if (d < 0.01f || d > p.W / 2 + 3 || d < p.In - 3) return -9;
            float ru = u / d, rv = v / d, h = (float)(p.Part * Math.PI / 180), sn = (float)Math.Sin(h), cs = (float)Math.Cos(h); if (u < 0 && h < 1.5f) return -9;
            float outer = (float)p.W / 2 - d, inner = d - (float)p.In, sd = u * sn - Math.Abs(v) * cs - (float)p.Gap, su = -sn, sv = v < 0 ? -cs : cs;
            bool far = outer < inner; float e = far ? outer : inner, eu = far ? ru : -ru, ev = far ? rv : -rv; if (e < c && sd < c)
            {
                float x = c - e, y = c - sd, l = (float)Math.Sqrt(x * x + y * y); nu = (eu * x + su * y) / l; nv = (ev * x + sv * y) / l; float m = (float)Math.Sqrt(nu * nu + nv * nv); if (m > 0.01f) { nu /= m; nv /= m; } return c - l;
            }
            if (e < sd) { nu = eu; nv = ev; return e; } nu = su; nv = sv; return sd;
        }

        // Three times the average of what lies around is as good as a round blur.
        static byte[] Blur(byte[] a, int stride, int w, int h, int r)
        {
            var p = (byte[])a.Clone(); var t = new byte[a.Length]; int f = 2 * r + 1;
            for (int n = 0; n < 3; n++)
            {
                Parallel.For(0, h, j =>
                {
                    for (int c = 0; c < 3; c++)
                    {
                        int sum = 0, o = j * stride + c; for (int i = -r; i <= r; i++) sum += p[o + 4 * Math.Max(0, Math.Min(w - 1, i))];
                        for (int i = 0; i < w; i++) { t[o + 4 * i] = (byte)((sum + r) / f); sum += p[o + 4 * Math.Min(w - 1, i + r + 1)] - p[o + 4 * Math.Max(0, i - r)]; }
                    }
                });
                Parallel.For(0, w, i =>
                {
                    for (int c = 0; c < 3; c++)
                    {
                        int sum = 0, o = i * 4 + c; for (int j = -r; j <= r; j++) sum += t[o + stride * Math.Max(0, Math.Min(h - 1, j))];
                        for (int j = 0; j < h; j++) { p[o + stride * j] = (byte)((sum + r) / f); sum += t[o + stride * Math.Min(h - 1, j + r + 1)] - t[o + stride * Math.Max(0, j - r)]; }
                    }
                });
            }
            return p;
        }

        static float Bell(float x, float at, float wide) { x = (x - at) / wide; return (float)Math.Exp(-x * x); }
        static float At(byte[] a, int stride, int w, int h, float x, float y, int c)
        {
            x = Math.Max(0, Math.Min(w - 1.001f, x)); y = Math.Max(0, Math.Min(h - 1.001f, y)); int i = (int)x, j = (int)y; float u = x - i, v = y - j; int o = j * stride + i * 4 + c;
            return (a[o] * (1 - u) + a[o + 4] * u) * (1 - v) + (a[o + stride] * (1 - u) + a[o + stride + 4] * u) * v;
        }
    }
}
