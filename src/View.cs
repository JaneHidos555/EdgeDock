using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using D = System.Drawing;
using WF = System.Windows.Forms;

namespace EdgeDock
{
    // A picture, large, on the screen the panel is on. The wheel makes it larger or smaller, dragging moves it, a click or Esc closes it.
    public partial class PanelWindow
    {
        bool viewing;

        async void ViewPicture(string file)
        {
            if (viewing) return;
            if (!Exists(file)) { Toast("文件已被移动或删除"); return; }
            viewing = true; held++; // the panel stays meanwhile
            try
            {
                List<Layer> pic = null;
                try { pic = await Task.Run(() => LoadPicture(file)); } catch (Exception e) { Util.Log(e); }
                if (pic == null) { OpenPath(file); return; } // a kind only another program can show
                if (shown) using (var v = new Viewer(pic, WF.Screen.FromHandle(hwnd).Bounds, Moves, scale)) v.ShowDialog();
            }
            catch (Exception e) { Util.Log(e); Ui.Say("没能打开图片：" + e.Message); }
            finally { viewing = false; held--; entered = visited = true; outSince = null; Cleaning(); }
        }

        class Layer { public uint[] P; public int W, H; }

        // The picture, and each time half as large, so that even a very large one is quickly made small.
        static List<Layer> LoadPicture(string file)
        {
            BitmapSource s;
            using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                var h = BitmapFrame.Create(f, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                int w = h.PixelWidth, t = h.PixelHeight; var turn = Rotation.Rotate0;
                try // photos say which way is up
                {
                    var m = h.Metadata as BitmapMetadata; object o = m == null ? null : m.GetQuery("/app1/ifd/{ushort=274}");
                    if (o is ushort) turn = (ushort)o == 6 ? Rotation.Rotate90 : (ushort)o == 3 ? Rotation.Rotate180 : (ushort)o == 8 ? Rotation.Rotate270 : Rotation.Rotate0;
                }
                catch (Exception) { } // not every kind carries this
                f.Position = 0;
                var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; b.Rotation = turn;
                double all = (double)w * t; if (all > 24e6) b.DecodePixelWidth = (int)(w * Math.Sqrt(24e6 / all)); // more than a screen can show, and it would take hundreds of megabytes
                b.StreamSource = f; b.EndInit(); b.Freeze(); s = b;
            }
            if (s.Format != PixelFormats.Pbgra32) { s = new FormatConvertedBitmap(s, PixelFormats.Pbgra32, null, 0); s.Freeze(); }
            var l = new Layer { W = s.PixelWidth, H = s.PixelHeight }; l.P = new uint[l.W * l.H]; s.CopyPixels(l.P, l.W * 4, 0);
            var p = l.P;
            Parallel.For(0, l.H, y => // white shows through: most drawings without a ground are dark
            {
                for (int i = y * l.W, end = i + l.W; i < end; i++) { uint c = p[i], a = 255 - (c >> 24); if (a != 0) p[i] = (c & 0xFFFFFF) + a * 0x010101; }
            });
            var list = new List<Layer> { l };
            while (l.W > 400 && l.H > 400) // halves
            {
                var o = l; var n = new Layer { W = o.W / 2, H = o.H / 2 }; n.P = new uint[n.W * n.H];
                Parallel.For(0, n.H, y =>
                {
                    for (int x = 0, i = y * n.W, j = y * 2 * o.W; x < n.W; x++, i++, j += 2)
                    {
                        uint a = o.P[j], b = o.P[j + 1], c = o.P[j + o.W], d = o.P[j + o.W + 1];
                        n.P[i] = ((a & 0xFF00FF) + (b & 0xFF00FF) + (c & 0xFF00FF) + (d & 0xFF00FF) + 0x020002) >> 2 & 0xFF00FF | ((a & 0xFF00) + (b & 0xFF00) + (c & 0xFF00) + (d & 0xFF00) + 0x0200) >> 2 & 0xFF00;
                    }
                });
                list.Add(n); l = n;
            }
            return list;
        }

        // Every pixel is worked out here, on all processors, and handed to Windows. WPF without a graphics card manages some twenty pictures a second at this size.
        class Viewer : WF.Form
        {
            [DllImport("gdi32.dll")] static extern int SetDIBitsToDevice(IntPtr dc, int x, int y, int w, int h, int sx, int sy, int first, int lines, uint[] bits, ref HEAD i, int use);
            [DllImport("dwmapi.dll")] static extern int DwmFlush();
            [StructLayout(LayoutKind.Sequential)] struct HEAD { public int Size, W, H; public short Planes, Bits; public int Pack, Bytes, Px, Py, Used, Main; }

            const double Dark = 0.78;
            readonly List<Layer> pic; readonly D.Rectangle at; readonly bool moves; readonly double most;
            readonly int W, H; readonly uint[] behind, dark, shot; uint[] tip; int tipW, tipH;
            double z, x, y, tz, tx, ty, fit;     // how large and where, now and in the end
            double light, tipLight; bool down, dragged, leaving, moving, closed; D.Point from; double fx, fy;
            readonly Stopwatch clock = Stopwatch.StartNew(); double last, begun; int pending; readonly AutoResetEvent go = new AutoResetEvent(false); volatile bool run;

            public Viewer(List<Layer> picture, D.Rectangle screen, bool animate, double scale)
            {
                pic = picture; at = screen; moves = animate; W = at.Width; H = at.Height; most = Math.Max(1, scale);
                Text = "Portside"; FormBorderStyle = WF.FormBorderStyle.None; StartPosition = WF.FormStartPosition.Manual; ShowInTaskbar = false; AutoScaleMode = WF.AutoScaleMode.None; TopMost = true; KeyPreview = true; Cursor = WF.Cursors.Hand; Bounds = at;
                SetStyle(WF.ControlStyles.Opaque | WF.ControlStyles.UserPaint | WF.ControlStyles.AllPaintingInWmPaint, true);
                shot = new uint[W * H]; dark = new uint[W * H];
                using (var b = new D.Bitmap(W, H, D.Imaging.PixelFormat.Format32bppRgb))
                {
                    using (var g = D.Graphics.FromImage(b)) g.CopyFromScreen(at.Left, at.Top, 0, 0, b.Size);
                    behind = Bits(b);
                }
                uint keep = (uint)((1 - Dark) * 256); Parallel.For(0, H, r => { for (int i = r * W, end = i + W; i < end; i++) dark[i] = Dim(behind[i], keep); });
                Tip(scale); First();
            }

            static uint[] Bits(D.Bitmap b)
            {
                var a = new int[b.Width * b.Height]; var l = b.LockBits(new D.Rectangle(0, 0, b.Width, b.Height), D.Imaging.ImageLockMode.ReadOnly, b.PixelFormat);
                try { Marshal.Copy(l.Scan0, a, 0, a.Length); } finally { b.UnlockBits(l); }
                return (uint[])(object)a;
            }
            static uint Dim(uint c, uint k) { return ((c & 0xFF00FF) * k >> 8 & 0xFF00FF) | ((c >> 8 & 0xFF) * k & 0xFF00); }
            static uint Mix(uint a, uint b, uint f) { uint g = 256 - f; return ((a & 0xFF00FF) * g + (b & 0xFF00FF) * f) >> 8 & 0xFF00FF | ((a >> 8 & 0xFF) * g + (b >> 8 & 0xFF) * f) & 0xFF00; }

            void Tip(double scale)
            {
                const string text = "滚轮缩放 · 拖动移动 · 点一下关闭";
                using (var font = new D.Font("Microsoft YaHei UI", (float)(12.5 * scale), D.GraphicsUnit.Pixel))
                {
                    var size = WF.TextRenderer.MeasureText(text, font); tipW = size.Width + (int)(26 * scale); tipH = size.Height + (int)(13 * scale);
                    using (var b = new D.Bitmap(tipW, tipH, D.Imaging.PixelFormat.Format32bppPArgb))
                    {
                        using (var g = D.Graphics.FromImage(b)) using (var path = new D.Drawing2D.GraphicsPath()) using (var fill = new D.SolidBrush(D.Color.FromArgb(205, 32, 34, 38)))
                        {
                            g.SmoothingMode = D.Drawing2D.SmoothingMode.AntiAlias; g.TextRenderingHint = D.Text.TextRenderingHint.AntiAliasGridFit; int r = tipH - 1;
                            path.AddArc(0, 0, r, r, 90, 180); path.AddArc(tipW - 1 - r, 0, r, r, 270, 180); path.CloseFigure(); g.FillPath(fill, path);
                            using (var f = new D.StringFormat { Alignment = D.StringAlignment.Center, LineAlignment = D.StringAlignment.Center }) g.DrawString(text, font, D.Brushes.White, new D.RectangleF(0, 0, tipW, tipH), f);
                        }
                        tip = Bits(b);
                    }
                }
            }

            // As a whole, but never larger than it is. A long one, such as a scrolling screenshot, would be a thin strip then: it starts at the top, wide enough to read.
            void First()
            {
                double w = pic[0].W, h = pic[0].H; fit = Math.Min(most, Math.Min(W * 0.92 / w, H * 0.92 / h)); tz = fit;
                if (h / w > 2 && fit < most) tz = Math.Max(fit, Math.Min(most, W * 0.45 / w));
                tx = (W - w * tz) / 2; ty = h * tz > H ? H * 0.04 : (H - h * tz) / 2; z = tz; x = tx; y = ty;
            }

            // Smaller than the screen it stands in the middle, larger it can be moved until a little room is left at its edge.
            void Bound()
            {
                double w = pic[0].W * tz, h = pic[0].H * tz, room = H * 0.04;
                tx = w <= W ? (W - w) / 2 : Math.Min(room, Math.Max(W - w - room, tx)); ty = h <= H ? (H - h) / 2 : Math.Min(room, Math.Max(H - h - room, ty));
            }

            // ---------- drawing ----------

            void Draw(bool fine)
            {
                int w = Math.Max(1, (int)Math.Round(pic[0].W * z)), h = Math.Max(1, (int)Math.Round(pic[0].H * z)), l = (int)Math.Round(x), t = (int)Math.Round(y);
                int x0 = Math.Max(0, l), x1 = Math.Min(W, l + w), y0 = Math.Max(0, t), y1 = Math.Min(H, t + h), n = Math.Max(0, x1 - x0);
                int k = 0; while (k + 1 < pic.Count && pic[k + 1].W >= w) k++; // the smallest that is still large enough
                var s = pic[k]; bool same = s.W == w && s.H == h, area = fine && !same && w < s.W;
                uint show = (uint)Math.Round(light * 256), dim = (uint)Math.Round((1 - Dark * light) * 256); bool full = show >= 256;
                double ax = (double)s.W / w, ay = (double)s.H / h; int[] at0 = new int[n]; uint[] part = new uint[n]; double[] edge = area ? new double[n + 1] : null;
                for (int i = 0; i < n; i++)
                {
                    double u = Math.Max(0, Math.Min(s.W - 1, (x0 + i - l + 0.5) * ax - 0.5)); int c = same ? x0 + i - l : (int)u; if (!same && c > s.W - 2) c = Math.Max(0, s.W - 2);
                    at0[i] = c; part[i] = same || s.W < 2 ? 0 : (uint)((u - c) * 256);
                }
                if (area) for (int i = 0; i <= n; i++) edge[i] = Math.Min(s.W, (x0 + i - l) * ax);
                Parallel.For(0, H, r =>
                {
                    int o = r * W;
                    if (full) Buffer.BlockCopy(dark, o * 4, shot, o * 4, W * 4); else for (int i = o, end = o + W; i < end; i++) shot[i] = Dim(behind[i], dim);
                    if (r < y0 || r >= y1 || n == 0) return;
                    int d = o + x0;
                    if (area) { Average(s, edge, (r - t) * ay, Math.Min(s.H, (r - t + 1) * ay), d, n, full, show); return; }
                    double v = Math.Max(0, Math.Min(s.H - 1, (r - t + 0.5) * ay - 0.5)); int q = same ? r - t : (int)v; if (!same && q > s.H - 2) q = Math.Max(0, s.H - 2); uint f = same || s.H < 2 ? 0 : (uint)((v - q) * 256);
                    int a = q * s.W, b = s.H < 2 ? a : Math.Min(s.H - 1, q + 1) * s.W; var p = s.P; int right = s.W < 2 ? 0 : 1;
                    for (int i = 0; i < n; i++, d++)
                    {
                        int c = at0[i]; uint e = part[i], m = p[a + c];
                        if (!same) { m = Mix(m, p[a + c + right], e); m = Mix(m, Mix(p[b + c], p[b + c + right], e), f); }
                        shot[d] = full ? m : Mix(shot[d], m, show);
                    }
                });
                if (tipLight > 0.01)
                {
                    int tl = (W - tipW) / 2, tt = H - tipH - (int)(tipH * 1.2); if (tl < 0 || tt < 0) return; uint f = (uint)(tipLight * 256);
                    for (int r = 0; r < tipH; r++) for (int i = 0; i < tipW; i++)
                    {
                        uint c = tip[r * tipW + i], a = (c >> 24) * f >> 8; if (a == 0) continue; int d = (tt + r) * W + tl + i;
                        shot[d] = Dim(shot[d], 256 - a) + Dim(c, f);
                    }
                }
            }

            // At rest every pixel is the average of all that lies under it, so that small writing stays readable.
            void Average(Layer s, double[] edge, double top, double end, int d, int n, bool full, uint show)
            {
                int r0 = (int)top, r1 = Math.Min(s.H - 1, (int)Math.Ceiling(end) - 1);
                for (int i = 0; i < n; i++, d++)
                {
                    double l = edge[i], r = edge[i + 1], R = 0, G = 0, B = 0, sum = 0; int c0 = (int)l, c1 = Math.Min(s.W - 1, (int)Math.Ceiling(r) - 1);
                    for (int v = r0; v <= r1; v++)
                    {
                        double wy = Math.Min(end, v + 1) - Math.Max(top, v); int o = v * s.W;
                        for (int u = c0; u <= c1; u++) { double k = wy * (Math.Min(r, u + 1) - Math.Max(l, u)); uint c = s.P[o + u]; R += (c >> 16 & 255) * k; G += (c >> 8 & 255) * k; B += (c & 255) * k; sum += k; }
                    }
                    if (sum <= 0) continue; uint m = (uint)(R / sum + 0.5) << 16 | (uint)(G / sum + 0.5) << 8 | (uint)(B / sum + 0.5);
                    shot[d] = full ? m : Mix(shot[d], m, show);
                }
            }

            protected override void OnPaintBackground(WF.PaintEventArgs e) { }
            protected override void OnPaint(WF.PaintEventArgs e) { var dc = e.Graphics.GetHdc(); try { Put(dc); } finally { e.Graphics.ReleaseHdc(dc); } base.OnPaint(e); }
            void Put(IntPtr dc) { var i = new HEAD { Size = 40, W = W, H = -H, Planes = 1, Bits = 32 }; SetDIBitsToDevice(dc, 0, 0, W, H, 0, 0, 0, H, shot, ref i, 0); }
            void Now(bool fine) { Draw(fine); Invalidate(); Update(); }

            // ---------- moving ----------

            // Waits for the screen on a thread of its own, so that the mouse is never kept waiting.
            void Pace() { while (go.WaitOne() && !closed) while (run && !closed) { if (DwmFlush() != 0) Thread.Sleep(8); if (Interlocked.Exchange(ref pending, 1) == 0) try { BeginInvoke(new Action(Step)); } catch (InvalidOperationException) { return; } } }
            void Go() { if (moving) return; moving = true; last = clock.Elapsed.TotalSeconds; run = true; go.Set(); }

            void Step()
            {
                pending = 0; if (closed || !moving) return;
                double now = clock.Elapsed.TotalSeconds, dt = Math.Min(0.05, now - last), k = moves ? 1 - Math.Exp(-dt / 0.045) : 1; last = now;
                z += (tz - z) * k; x += (tx - x) * k; y += (ty - y) * k;
                bool there = Math.Abs(tz - z) * Math.Max(pic[0].W, pic[0].H) < 0.6 && Math.Abs(tx - x) < 0.6 && Math.Abs(ty - y) < 0.6; if (there) { z = tz; x = tx; y = ty; }
                double full = leaving ? 0 : 1, tipFull = leaving || now - begun > 2.6 ? 0 : 1;
                light = To(light, full, moves ? dt / (leaving ? 0.13 : 0.16) : 1); tipLight = To(tipLight, tipFull, moves ? dt / 0.3 : 1);
                if (leaving && light <= 0) { Close(); return; }
                bool done = there && light == full && (tipLight == tipFull); if (done) { moving = run = false; }
                Now(done);
            }
            static double To(double a, double b, double by) { return a < b ? Math.Min(b, a + by) : Math.Max(b, a - by); }

            protected override void OnShown(EventArgs e)
            {
                base.OnShown(e); Bounds = at; Now(false); int n = 0; if (cloaked) DwmSetWindowAttribute(Handle, 13, ref n, 4);
                Native.Activate(Handle); Activate(); begun = clock.Elapsed.TotalSeconds;
                new Thread(Pace) { IsBackground = true }.Start(); Go();
                tipEnd = new WF.Timer { Interval = 2700 }; tipEnd.Tick += (s, x) => { tipEnd.Stop(); Go(); }; tipEnd.Start();
            }
            WF.Timer tipEnd; bool cloaked;
            // Unseen until it is drawn, or it would begin with a black flash.
            protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); int v = 1; try { cloaked = DwmSetWindowAttribute(Handle, 13, ref v, 4) == 0; } catch (DllNotFoundException) { } }
            protected override void OnFormClosed(WF.FormClosedEventArgs e) { closed = true; run = false; go.Set(); if (tipEnd != null) tipEnd.Dispose(); base.OnFormClosed(e); }
            protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (Visible) Leave1(); } // it would lie over the other program

            protected override void OnMouseWheel(WF.MouseEventArgs e)
            {
                if (leaving) return;
                double to = Math.Max(Math.Min(fit, 1) * 0.5, Math.Min(Math.Max(8, fit), tz * Math.Pow(1.18, e.Delta / 120.0)));
                tx = e.X - (e.X - tx) * to / tz; ty = e.Y - (e.Y - ty) * to / tz; tz = to; // what is under the mouse stays there
                Bound(); Go(); if (down) { from = e.Location; fx = tx; fy = ty; dragged = true; }
            }
            protected override void OnMouseDown(WF.MouseEventArgs e) { if (leaving || e.Button != WF.MouseButtons.Left) return; down = true; dragged = false; from = e.Location; fx = tx; fy = ty; }
            protected override void OnMouseMove(WF.MouseEventArgs e)
            {
                if (!down || leaving || !dragged && Math.Abs(e.X - from.X) < 5 && Math.Abs(e.Y - from.Y) < 5) return;
                dragged = true; tx = fx + e.X - from.X; ty = fy + e.Y - from.Y; Bound(); Go();
            }
            protected override void OnMouseUp(WF.MouseEventArgs e) { if (e.Button == WF.MouseButtons.Right) { Leave1(); return; } if (!down) return; down = false; if (!dragged) Leave1(); }
            protected override void OnKeyDown(WF.KeyEventArgs e) { if (e.KeyCode == WF.Keys.Escape || e.KeyCode == WF.Keys.Space || e.KeyCode == WF.Keys.Enter) { e.Handled = true; Leave1(); } }
            void Leave1() { if (leaving) return; leaving = true; Go(); }
        }
    }
}
