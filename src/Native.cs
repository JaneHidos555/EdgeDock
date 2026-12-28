using System;
using System.Text.RegularExpressions;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EdgeDock
{
    public static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public int biSize, biWidth, biHeight; public short biPlanes, biBitCount;
            public int biCompression, biSizeImage, biX, biY, biClrUsed, biClrImportant, pad0, pad1, pad2;
        }
        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAP { public int type, w, h, stride; public short planes, bpp; public IntPtr bits; }

        public delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetLastActivePopup(IntPtr h);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool f);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int k);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll")] public static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);
        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint a, bool i, uint pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr h, int f, StringBuilder s, ref int n);
#if WIN7
        public static int GetApplicationUserModelId(IntPtr h, ref int n, StringBuilder s) { return 1; } // no apps from the Store there
#else
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern int GetApplicationUserModelId(IntPtr h, ref int n, StringBuilder s);
#endif
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int s);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32.dll")] public static extern int GetObject(IntPtr h, int n, out BITMAP b);
        [DllImport("gdi32.dll")] public static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER bi, uint usage);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr hbm); }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        [return: MarshalAs(UnmanagedType.Interface)]
        public static extern object SHCreateItemFromParsingName(string p, IntPtr ctx, [MarshalAs(UnmanagedType.LPStruct)] Guid iid);

        [StructLayout(LayoutKind.Sequential)] public struct PROPERTYKEY { public Guid fmt; public int pid; }
        [StructLayout(LayoutKind.Sequential)] public struct PROPVARIANT { public short vt, r1, r2, r3; public IntPtr p, p2; }
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IPropertyStore
        {
            [PreserveSig] int GetCount(out int n);
            [PreserveSig] int GetAt(int i, out PROPERTYKEY k);
            [PreserveSig] int GetValue(ref PROPERTYKEY k, out PROPVARIANT v);
        }
        [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, [MarshalAs(UnmanagedType.LPStruct)] Guid iid, out IPropertyStore s);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT v);

        // Store apps share one host process; the window itself says which app it is.
        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem { void Bind(); void GetParent(); [PreserveSig] int GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name); }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHCreateItemFromParsingName")]
        static extern int ItemFromName(string path, IntPtr bind, ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object item);
        // The name an installed app shows in the Start menu.
        public static string AppTitle(string aumid)
        {
            object o; string s; var id = typeof(IShellItem).GUID;
            if (ItemFromName("shell:AppsFolder\\" + aumid, IntPtr.Zero, ref id, out o) != 0) return null;
            int hr = ((IShellItem)o).GetDisplayName(0, out s); Marshal.ReleaseComObject(o);
            return hr == 0 && !string.IsNullOrWhiteSpace(s) ? s : null;
        }

        public static string WindowAumid(IntPtr h)
        {
            IPropertyStore s;
            if (SHGetPropertyStoreForWindow(h, typeof(IPropertyStore).GUID, out s) != 0) return null;
            var k = new PROPERTYKEY { fmt = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 };
            PROPVARIANT v; string r = null;
            if (s.GetValue(ref k, out v) == 0) { if (v.vt == 31) r = Marshal.PtrToStringUni(v.p); PropVariantClear(ref v); }
            Marshal.ReleaseComObject(s);
            return r;
        }

        public static string Title(IntPtr h) { var s = new StringBuilder(512); GetWindowText(h, s, 512); return s.ToString(); }
        public static string Class(IntPtr h) { var s = new StringBuilder(256); GetClassName(h, s, 256); return s.ToString(); }

        public static void Activate(IntPtr h)
        {
            if (!IsWindow(h)) return;
            if (IsIconic(h)) ShowWindow(h, 9);
            Alerts.Expect(h);
            if (SetForegroundWindow(h) && GetForegroundWindow() == h) return;
            uint pid, me = GetCurrentThreadId(), other = GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            if (other == 0 || other == me) return;
            AttachThreadInput(me, other, true);
            SetForegroundWindow(h);
            AttachThreadInput(me, other, false);
        }

        // As its own button would do it. Some programs draw their frame themselves and do not listen to that.
        public static async void Minimize(IntPtr h)
        {
            PostMessage(h, 0x112, new IntPtr(0xF020), IntPtr.Zero);
            await System.Threading.Tasks.Task.Delay(300);
            if (IsWindow(h) && IsWindowVisible(h) && !IsIconic(h) && GetForegroundWindow() == h) ShowWindowAsync(h, 6);
        }
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int c);

        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);

        [DllImport("user32.dll", EntryPoint = "WindowFromPoint")] static extern IntPtr WindowAt(POINT p);
        public static bool IsOwn(POINT p)
        {
            uint pid; GetWindowThreadProcessId(WindowAt(p), out pid);
            return pid == System.Diagnostics.Process.GetCurrentProcess().Id;
        }

        // A game, video or slideshow covering the whole monitor: do not pop up over it.
        public static bool ForegroundIsFullscreen(System.Drawing.Rectangle monitor)
        {
            IntPtr h = GetForegroundWindow();
            if (h == IntPtr.Zero) return false;
            string c = Class(h);
            if (c == "Progman" || c == "WorkerW") return false;
            // Without a taskbar a normal maximized window covers the screen too, but it keeps its resizable frame.
            if (IsZoomed(h) && (GetWindowLong(h, -16) & 0x40000) != 0) return false;
            RECT r; GetWindowRect(h, out r);
            return r.L <= monitor.Left && r.T <= monitor.Top && r.R >= monitor.Right && r.B >= monitor.Bottom;
        }
    }

    // Icons and thumbnails come from the shell on one STA thread; site icons from the site itself.
    public static class Icons
    {
        static readonly ConcurrentDictionary<string, ImageSource> cache = new ConcurrentDictionary<string, ImageSource>();
        static readonly BlockingCollection<Action> queue = new BlockingCollection<Action>();
        static readonly ConcurrentDictionary<string, bool> siteFailed = new ConcurrentDictionary<string, bool>();

        static Icons()
        {
            var t = new Thread(() => { foreach (var a in queue.GetConsumingEnumerable()) try { a(); } catch (Exception e) { Util.Log(e); } });
            t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start();
        }

        public static double Scale = 1; // screen pixels per unit
        // Made in exactly the pixels it takes on the screen, so that nothing has to be stretched. The small ones are kept, see Trim.
        public static void Shell(Image img, string path) { Shell(img, path, Math.Max(8, (int)Math.Round(img.Width * Scale)), img.Width <= 48 ? "s" : "m"); }
        public static void Shell(Image img, string path, int px, string kind = "")
        {
            string key = kind + px + "|" + path;
            try { if (File.Exists(path)) key += "|" + File.GetLastWriteTimeUtc(path).Ticks; } catch { }
            ImageSource s;
            if (cache.TryGetValue(key, out s)) { img.Source = s; return; }
            queue.Add(() =>
            {
                ImageSource r;
                if (!cache.TryGetValue(key, out r)) { r = kind == "" ? Extract(path, px) : Fine(path, px); if (r != null) cache[key] = r; }
                if (r != null) img.Dispatcher.BeginInvoke(new Action(() => img.Source = r));
            });
        }

        // How much of the picture's side is really filled.
        // (Windows puts a very faint frame round small old pictures; it does not count.)
        static double Span(BitmapSource s)
        {
            int w = s.PixelWidth, h = s.PixelHeight, l = w, r = -1, t = h, u = -1;
            var a = new byte[w * h * 4]; s.CopyPixels(a, w * 4, 0);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (a[(y * w + x) * 4 + 3] > 70) { l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); u = y; }
            return r < 0 ? 1 : Math.Max((r - l + 1.0) / w, (u - t + 1.0) / h);
        }
        // Windows itself makes odd sizes such as 28 pixels badly: thin lines run together. So a large one is fetched and every
        // pixel becomes the average of what lies under it.
        static ImageSource Fine(string path, int px)
        {
            int big = px <= 32 ? 64 : px <= 64 ? 128 : 256;
            var s = Extract(path, Math.Max(big, px)) as BitmapSource;
            if (s == null || px >= big) return s;
            var own = Extract(path, px) as BitmapSource; // a program with only a small picture gets it lost in a large empty one
            if (Math.Max(s.PixelWidth, s.PixelHeight) < big) return own ?? s; // it came smaller than asked for
            double full = Span(s), mine = own == null ? 0 : Span(own);
            int inner = (int)Math.Ceiling(full * s.PixelWidth) + 2;
            if (full < 0.7 && s.PixelWidth == big && s.PixelHeight == big && inner >= px * 0.75 && inner > mine * px * 1.15 && Regex.IsMatch(path, @"^shell:AppsFolder|\.(lnk|exe)$", RegexOptions.IgnoreCase))
            {
                // An old picture of 48 pixels in the middle of a large empty one: only the middle is taken.
                if (inner < px) inner = px;
                s = new CroppedBitmap(s, new System.Windows.Int32Rect((big - inner) / 2, (big - inner) / 2, inner, inner)); s.Freeze();
                if (inner == px) return s;
                big = inner;
            }
            else if (own != null && full < mine * 0.88) return own;
            int w = s.PixelWidth, h = s.PixelHeight, W = Math.Max(1, (int)Math.Round((double)w * px / big)), H = Math.Max(1, (int)Math.Round((double)h * px / big));
            if (W >= w || H >= h) return s;
            var a = new byte[w * h * 4]; s.CopyPixels(a, w * 4, 0);
            var b = new byte[W * H * 4]; double fx = (double)w / W, fy = (double)h / H; var sum = new double[4];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    double l = x * fx, r = l + fx, t = y * fy, u = t + fy; Array.Clear(sum, 0, 4);
                    for (int j = (int)t; j < h && j < u - 1e-9; j++)
                    {
                        double part = Math.Min(u, j + 1) - Math.Max(t, j);
                        for (int i = (int)l; i < w && i < r - 1e-9; i++)
                        {
                            double much = part * (Math.Min(r, i + 1) - Math.Max(l, i)); int o = (j * w + i) * 4;
                            for (int c = 0; c < 4; c++) sum[c] += a[o + c] * much;
                        }
                    }
                    for (int c = 0; c < 4; c++) b[(y * W + x) * 4 + c] = (byte)Math.Min(255, Math.Round(sum[c] / (fx * fy)));
                }
            // Averaging softens, so the edges are brought back a little. On a fine screen hardly: there it shows as jagged edges.
            var e = (byte[])b.Clone();
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int o = (y * W + x) * 4, top = 255;
                    for (int c = 3; c >= 0; c--)
                    {
                        int near = b[(y > 0 ? o - W * 4 : o) + c] + b[(y < H - 1 ? o + W * 4 : o) + c] + b[(x > 0 ? o - 4 : o) + c] + b[(x < W - 1 ? o + 4 : o) + c];
                        e[o + c] = (byte)Math.Max(0, Math.Min(top, Math.Round(b[o + c] + (Scale >= 1.2 ? 0.2 : 0.6) * (b[o + c] - near / 4.0))));
                        if (c == 3 && s.Format == PixelFormats.Pbgra32) top = e[o + 3]; // a colour never exceeds its opacity
                    }
                }
            var d = BitmapSource.Create(W, H, 96, 96, s.Format, null, e, W * 4); d.Freeze();
            return d;
        }

        // Forget the large thumbnails; the small icons stay so the panel opens complete.
        public static void Trim(string[] keep = null)
        {
            ImageSource s;
            foreach (string k in cache.Keys) if (!k.StartsWith("s") && !(keep != null && k.StartsWith("k") && keep.Any(f => k.Contains("|" + f + "|")))) cache.TryRemove(k, out s);
        }

        // Nothing but black, whatever the opacity says.
        static readonly string Plain = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "rundll32.exe"); // has the picture Windows uses for any program
        static readonly System.Collections.Concurrent.ConcurrentDictionary<int, byte[]> usual = new System.Collections.Concurrent.ConcurrentDictionary<int, byte[]>();
        static byte[] Bytes(BitmapSource s) { var b = new byte[s.PixelWidth * s.PixelHeight * 4]; s.CopyPixels(b, s.PixelWidth * 4, 0); return b; }
        // The picture Windows gives a program that has none.
        static bool Usual(BitmapSource s, int px)
        {
            var b = usual.GetOrAdd(px, n => { var p = Extract(Plain, n, 4) as BitmapSource; return p == null ? new byte[0] : Bytes(p); });
            var a = Bytes(s); if (a.Length != b.Length || a.Length == 0) return false;
            long d = 0; for (int i = 0; i < a.Length; i++) d += Math.Abs(a[i] - b[i]);
            return d < a.Length * 3L;
        }
        static bool Blank(byte[] b)
        {
            for (int i = 0; i < b.Length; i += 4) if (b[i] != 0 || b[i + 1] != 0 || b[i + 2] != 0) return false;
            return true;
        }
        // Windows draws some folders onto solid black.
        static bool Boxed(byte[] b, int w, int h)
        {
            foreach (int i in new[] { 0, w - 1, (h - 1) * w, h * w - 1 }) if (b[i * 4] != 0 || b[i * 4 + 1] != 0 || b[i * 4 + 2] != 0 || b[i * 4 + 3] != 255) return false;
            return true;
        }
        // Some programs from the Store bring only a white symbol, meant for a dark taskbar.
        static bool White(byte[] b)
        {
            int solid = 0, white = 0;
            for (int i = 0; i < b.Length; i += 4) if (b[i + 3] > 200) { solid++; if (b[i] > 225 && b[i + 1] > 225 && b[i + 2] > 225) white++; }
            return solid > 0 && white > solid * 0.95 && solid < b.Length / 4 * 0.6;
        }
        static ImageSource Plate(ImageSource s, int px)
        {
            var v = new DrawingVisual();
            using (var d = v.RenderOpen())
            {
                d.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0x2E, 0x32, 0x38)), null, new System.Windows.Rect(0, 0, px, px), px * 0.22, px * 0.22);
                d.DrawImage(s, new System.Windows.Rect(px * 0.13, px * 0.13, px * 0.74, px * 0.74));
            }
            var r = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze();
            return r;
        }

        static ImageSource Extract(string path, int px, int how = 0)
        {
            // Without this, what comes with Windows has a small picture with a wide empty rim.
            if (how == 0 && path.StartsWith("shell:AppsFolder", StringComparison.OrdinalIgnoreCase))
            {
                var whole = Extract(path, px, 4) as BitmapSource;
                if (whole != null && !Usual(whole, px)) return whole; // for a few, only the other way knows the picture
            }
            object o;
            try { o = Native.SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(Native.IShellItemImageFactory).GUID); }
            catch (Exception) { return null; } // the file is gone
            IntPtr hbm;
            int hr = ((Native.IShellItemImageFactory)o).GetImage(new Native.SIZE { W = px, H = px }, how, out hbm);
            Marshal.ReleaseComObject(o);
            if (hr != 0) return null;
            IntPtr dc = Native.GetDC(IntPtr.Zero);
            try
            {
                Native.BITMAP b; Native.GetObject(hbm, Marshal.SizeOf(typeof(Native.BITMAP)), out b);
                var bi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = b.w, biHeight = -b.h, biPlanes = 1, biBitCount = 32 };
                var bits = new byte[b.w * b.h * 4];
                Native.GetDIBits(dc, hbm, 0, (uint)b.h, bits, ref bi, 0);
                if (how == 0 && Boxed(bits, b.w, b.h) && Directory.Exists(path)) return Extract(path, px, 4);
                if (Blank(bits)) return how == 0 ? Extract(path, px, 4) : path == Plain ? null : Extract(Plain, px); // a broken thumbnail: ask for the plain icon
                bool alpha = false;
                for (int i = 3; i < bits.Length; i += 4) if (bits[i] != 0) { alpha = true; break; }
                var s = BitmapSource.Create(b.w, b.h, 96, 96, alpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, bits, b.w * 4);
                s.Freeze();
                return alpha && path.StartsWith("shell:AppsFolder") && White(bits) ? Plate(s, px) : s;
            }
            finally { Native.ReleaseDC(IntPtr.Zero, dc); Native.DeleteObject(hbm); }
        }

        public static void Site(Image img, string url, Action loaded)
        {
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u) || !u.Scheme.StartsWith("http")) return;
            string key = "site|" + u.Host;
            ImageSource s;
            if (cache.TryGetValue(key, out s)) { img.Source = s; loaded(); return; }
            if (siteFailed.ContainsKey(key)) return;
            Task.Run(() =>
            {
                string dir = Path.Combine(Store.Dir, "icons"), file = Path.Combine(dir, u.Host + ".img");
                ImageSource r = null;
                if (File.Exists(file)) r = Decode(File.ReadAllBytes(file));
                foreach (string p in new[] { "/apple-touch-icon.png", "/favicon.ico" })
                {
                    if (r != null) break;
                    try
                    {
                        using (var w = new WebClient())
                        {
                            w.Headers["User-Agent"] = "Mozilla/5.0";
                            byte[] d = w.DownloadData(u.GetLeftPart(UriPartial.Authority) + p);
                            r = Decode(d);
                            if (r != null) { Directory.CreateDirectory(dir); File.WriteAllBytes(file, d); }
                        }
                    }
                    catch (WebException) { }
                    catch (IOException) { }
                }
                if (r == null) { siteFailed[key] = true; return; }
                cache[key] = r;
                img.Dispatcher.BeginInvoke(new Action(() => { img.Source = r; loaded(); }));
            });
        }

        public static ImageSource Decode(byte[] d)
        {
            try
            {
                var dec = BitmapDecoder.Create(new MemoryStream(d), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                var f = dec.Frames.OrderByDescending(x => x.PixelWidth).First();
                f.Freeze();
                return f;
            }
            catch (Exception) { return null; } // not an image (for example an HTML error page)
        }
    }
}
