using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EdgeDock
{
    // All windows of one program next to its icon, live, to choose from.
    public partial class PeekWindow
    {
        const double CardW = 232, PicH = 136, CardH = PicH + 38, Edge = 8;
        const int Most = 9;
        public bool Choosing { get; private set; } // shows a program: takes the mouse

        public bool Under(Native.POINT c)
        {
            if (!Choosing || !IsVisible) return false;
            Native.RECT r; Native.GetWindowRect(hwnd, out r);
            return c.X >= r.L - 14 && c.X < r.R + 6 && c.Y >= r.T - 6 && c.Y < r.B + 6;
        }

        public void ShowApp(string key, List<Row> rows, int left, int middle, System.Drawing.Rectangle area, double scale, Action<Row> open, Action<Row> close)
        {
            Drop();
            if (rows.Count == 0) { Off(); return; }
            Source = key; Choosing = true; IsHitTestVisible = true;
            int n = Math.Min(Most, rows.Count), cols = n > 4 ? 3 : n > 1 ? 2 : 1, lines = (n + cols - 1) / cols; bool more = rows.Count > n;
            double w = cols * CardW + 2 * Edge, h = lines * CardH + 2 * Edge + (more ? 22 : 0);
            Background = new SolidColorBrush(Theme.Back);
            var all = new Canvas(); var live = new List<Tuple<IntPtr, Rect, Action>>();
            // What stands there when Windows has no live picture: the one seen last, or the icon with a word below it.
            Action<Grid, Row, string> still = (body, r, say) =>
            {
                var old = Shots.Get(r.Shot);
                if (old != null) { body.Children.Add(new Image { Source = old, Stretch = Stretch.Uniform, Margin = new Thickness(8, 0, 8, 2), Opacity = 0.75 }); return; }
                var big = Ui.Img(32); big.HorizontalAlignment = HorizontalAlignment.Center; big.Margin = new Thickness(0, 0, 0, 9); IntPtr of = r.Peek;
                System.Threading.Tasks.Task.Run(() => { var own = IconOf(of); big.Dispatcher.BeginInvoke(new Action(() => { if (own != null) big.Source = own; else big.Visibility = Visibility.Collapsed; })); });
                var none = Ui.Text(say, 12, Theme.Sub); none.FontFamily = Theme.Font; none.HorizontalAlignment = HorizontalAlignment.Center;
                var two = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; two.Children.Add(big); two.Children.Add(none); body.Children.Add(two);
            };
            for (int i = 0; i < n; i++)
            {
                var r = rows[i]; double x0 = Edge + i % cols * CardW, y0 = Edge + i / cols * CardH;
                var head = new DockPanel { Height = 28, Margin = new Thickness(8, 1, 3, 0) };
                if (close != null && !r.Ai)
                {
                    var x = Ui.Button("\uE711", "关闭这个窗口", () => close(r), 22, 10); x.ToolTip = null;
                    DockPanel.SetDock(x, Dock.Right); head.Children.Add(x);
                }
                var i0 = Ui.Img(16); i0.Margin = new Thickness(0, 0, 6, 0); head.Children.Add(i0); IntPtr hw = r.Peek;
                // Asking a window for its icon waits for that window. Not here: the panel would stand still as long.
                System.Threading.Tasks.Task.Run(() => { var own = IconOf(hw); i0.Dispatcher.BeginInvoke(new Action(() => { if (own != null) i0.Source = own; else i0.Visibility = Visibility.Collapsed; })); });
                var t = Ui.Text(r.Title, 12, Theme.Text, true); t.FontFamily = Theme.Font; head.Children.Add(t);
                var body = new Grid { Height = PicH };
                var card = new DockPanel(); DockPanel.SetDock(head, Dock.Top); card.Children.Add(head); card.Children.Add(body);
                var b = Ui.Hoverable(card, 8); b.Width = CardW; b.Height = CardH; b.Cursor = Cursors.Hand; Ui.Click(b, () => open(r));
                Canvas.SetLeft(b, x0); Canvas.SetTop(b, y0); all.Children.Add(b);
                if (!Native.IsIconic(r.Peek)) { live.Add(Tuple.Create(r.Peek, new Rect(x0 + 8, y0 + 30, CardW - 16, PicH - 2), (Action)(() => still(body, r, NoPicture)))); continue; }
                still(body, r, "已最小化");
            }
            if (more) { var t = Ui.Text("还有 " + (rows.Count - n) + " 个窗口", 11.5, Theme.Sub); t.FontFamily = Theme.Font; Canvas.SetLeft(t, Edge + 8); Canvas.SetTop(t, Edge + lines * CardH + 2); all.Children.Add(t); }
            Content = all;

            int W = (int)Math.Round(w * scale), H = (int)Math.Round(h * scale);
            int px = Ui.Flip ? Math.Max(area.Left + 4, left - W) : Math.Min(left, area.Right - W - 4), py = Math.Max(area.Top + 6, Math.Min(middle - H / 2, area.Bottom - H - 6)); if (Ui.Over != 0) Beyond(left, middle, W, H, area, out px, out py);
            Native.SetWindowPos(hwnd, new IntPtr(-1), px, py, W, H, 0x10);
            Screens.Fit(this, hwnd, scale);
            Width = W / scale; Height = H / scale;
            foreach (var x in live)
            {
                IntPtr id; if (Dead || DwmRegisterThumbnail(hwnd, x.Item1, out id) != 0) { x.Item3(); continue; }
                others.Add(id);
                Native.SIZE s; DwmQueryThumbnailSourceSize(id, out s); if (s.W < 1 || s.H < 1) { x.Item3(); continue; }
                double f = Math.Min(x.Item2.Width * scale / s.W, x.Item2.Height * scale / s.H); if (f > 1) f = 1;
                int tw = (int)(s.W * f), th = (int)(s.H * f), l = (int)(x.Item2.X * scale + (x.Item2.Width * scale - tw) / 2), o = (int)(x.Item2.Y * scale + (x.Item2.Height * scale - th) / 2);
                var p = new PROPS { flags = 1 | 4 | 8, opacity = 255, visible = 1, to = new Native.RECT { L = l, T = o, R = l + tw, B = o + th } };
                DwmUpdateThumbnailProperties(id, ref p);
            }
            if (!IsVisible) Show();
            Native.SetWindowPos(hwnd, new IntPtr(-1), px, py, W, H, 0x10);
        }
        readonly List<IntPtr> others = new List<IntPtr>();

        // The icon the window itself carries; it often tells the kind of document. A window that hangs is not waited for.
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, int m, IntPtr w, IntPtr l, int flags, int ms, out IntPtr r);
        [DllImport("user32.dll")] static extern IntPtr GetClassLongPtr(IntPtr h, int i);
        static ImageSource IconOf(IntPtr h)
        {
            IntPtr i = IntPtr.Zero;
            foreach (int kind in new[] { 1, 2, 0 }) if (i == IntPtr.Zero && SendMessageTimeout(h, 0x7F, new IntPtr(kind), IntPtr.Zero, 2, 40, out i) == IntPtr.Zero) { i = IntPtr.Zero; break; }
            if (i == IntPtr.Zero) i = GetClassLongPtr(h, -14);
            if (i == IntPtr.Zero) i = GetClassLongPtr(h, -34);
            if (i == IntPtr.Zero) return null;
            try { var b = Imaging.CreateBitmapSourceFromHIcon(i, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); b.Freeze(); return b; }
            catch (COMException) { return null; }
        }
    }

    public partial class PanelWindow
    {
        RunningApp peekApp; // set while the icon of a program is meant, not a row

        void AppPeekable(FrameworkElement tile, RunningApp run)
        {
            tile.ToolTip = null; // the pictures carry the names
            tile.MouseEnter += (s, e) => AimPeek(tile, null, run);
            tile.MouseLeave += (s, e) => { if (peekRow != tile) return; peekRow = null; peekLeft = DateTime.UtcNow; LaterEndPeek(); };
            tile.PreviewMouseDown += (s, e) => { EndPeek(); Native.GetCursorPos(out clicked); };
        }

        List<Row> WindowsOf(RunningApp run)
        {
            return run.Windows.Where(h => Native.IsWindow(h)).Select(h =>
            {
                var r = snap.Sections.SelectMany(x => x.Rows).FirstOrDefault(x => x.Peek == h && !x.Behind); // a browser keeps its pictures by tab
                return new Row { Title = Native.Title(h), Peek = h, Window = h, Shot = r != null ? r.Shot : "w" + h, Ai = r != null && r.Ai };
            }).ToList();
        }

        void ShowAppPeek(int left, int middle, List<Row> rows)
        {
            string key = "app:" + peekApp.Key;
            peek.ShowApp(key, rows, left, middle, area, scale, r => { EndPeek(); Scanner.Bring(r.Window); Leave(); },
                r => { CloseWindow(r); ShowAppPeek(left, middle, rows.Where(x => x != r).ToList()); });
        }
    }
}
