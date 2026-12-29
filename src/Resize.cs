using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace EdgeDock
{
    // Dragging the edges of the panel, and the small load meter that opens the task manager.
    public partial class PanelWindow
    {
        public const int MinWide = 270, MaxWide = 640, MinHigh = 360;
        double PanelW { get { return Flat ? Wide(Here0) : Pole ? PoleW : SideW; } }
        static double SideW { get { return Math.Max(MinWide, Math.Min(MaxWide, Store.C.PanelWidth)); } }
        double MainW { get { return PanelW - RailW; } }
        int MaxHigh { get { return (int)((shown ? area.Height : System.Windows.Forms.Screen.PrimaryScreen.WorkingArea.Height) / K - 40 - NoteRoom); } }
        FrameworkElement panelShadow, flyShadow;

        // The panel stays centred, so its height grows on both sides at once.
        FrameworkElement Grips()
        {
            var frame = new Grid { HorizontalAlignment = Along, VerticalAlignment = Upright, Margin = panel.Margin };
            foreach (var p in new[] { WidthProperty, HeightProperty }) frame.SetBinding(p, new System.Windows.Data.Binding(p.Name) { Source = panel });
            var outer = OnRight ? HorizontalAlignment.Left : HorizontalAlignment.Right; bool top = Side == AtBottom; lowGrips.Clear();
            if (Pole) { var g = Grip(1, 0, outer, VerticalAlignment.Stretch, Cursors.SizeWE); g.Visibility = isle == "" ? Visibility.Collapsed : Visibility.Visible; lowGrips.Add(g); frame.Children.Add(g); return frame; }
            if (Flat)
            {
                int away = top ? -1 : 1; var edge = top ? VerticalAlignment.Top : VerticalAlignment.Bottom;
                frame.Children.Add(Grip(1, 0, HorizontalAlignment.Right, VerticalAlignment.Stretch, Cursors.SizeWE)); frame.Children.Add(Grip(-1, 0, HorizontalAlignment.Left, VerticalAlignment.Stretch, Cursors.SizeWE));
                lowGrips.Add(Grip(0, away, HorizontalAlignment.Stretch, edge, Cursors.SizeNS)); lowGrips.Add(Grip(1, away, HorizontalAlignment.Right, edge, top ? Cursors.SizeNESW : Cursors.SizeNWSE)); lowGrips.Add(Grip(-1, away, HorizontalAlignment.Left, edge, top ? Cursors.SizeNWSE : Cursors.SizeNESW));
                foreach (var x in lowGrips) { x.Visibility = Isle && isle == "" ? Visibility.Collapsed : Visibility.Visible; frame.Children.Add(x); }
                return frame;
            }
            frame.Children.Add(Grip(1, 0, outer, VerticalAlignment.Stretch, Cursors.SizeWE));
            if (Side != AtTop) frame.Children.Add(Grip(0, -1, HorizontalAlignment.Stretch, VerticalAlignment.Top, Cursors.SizeNS));
            if (Side != AtBottom) frame.Children.Add(Grip(0, 1, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, Cursors.SizeNS));
            frame.Children.Add(Grip(1, top ? -1 : 1, outer, top ? VerticalAlignment.Top : VerticalAlignment.Bottom, OnRight || top ? Cursors.SizeNESW : Cursors.SizeNWSE));
            return frame;
        }

        FrameworkElement Grip(int dx, int dy, HorizontalAlignment h, VerticalAlignment v, Cursor cursor)
        {
            bool corner = dx != 0 && dy != 0;
            var mark = new Border { Background = Theme.Track, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            if (dx != 0) { mark.Width = 4; mark.Height = Isle ? 22 : 44; } else { mark.Width = 44; mark.Height = 4; }
            var g = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), // not quite invisible, or Windows lets the mouse through
                HorizontalAlignment = h, VerticalAlignment = v, Cursor = cursor, Child = corner ? null : mark, Tag = "grip" + dx + dy
            };
            if (dx != 0) { g.Width = corner ? 18 : 9; double low = corner ? -3 : 0; bool l = Flat ? dx < 0 : OnRight; g.Margin = new Thickness(l ? -3 : 0, dy < 0 ? low : 0, l ? 0 : -3, dy < 0 ? 0 : low); }
            if (dy != 0) { g.Height = corner ? 18 : 8; if (!corner) g.Margin = new Thickness(24, dy < 0 ? -3 : 0, 24, dy > 0 ? -3 : 0); }
            Native.POINT from = new Native.POINT(); double w0 = 0, h0 = 0; bool on = false, pulled = false;
            g.MouseEnter += (s, e) => mark.Visibility = Visibility.Visible;
            g.MouseLeave += (s, e) => { if (!on) mark.Visibility = Visibility.Collapsed; };
            g.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                if (e.ClickCount == 2) { if (Isle) { if (dx != 0) Store.C.IsleWidth = 0; if (dy != 0) Store.C.IsleHeight = 0; } else if (Flat) { if (dx != 0) Store.C.FlatWidth = 0; if (dy != 0) Store.C.FlatHeight = 0; } else { if (dx != 0) Store.C.PanelWidth = 340; if (dy != 0) Store.C.PanelHeight = 780; } Store.Save(); Relayout(); return; }
                Native.GetCursorPos(out from); w0 = PanelW; h0 = panel.Height; on = true; pulled = false; held++;
                g.CaptureMouse();
            };
            g.MouseMove += (s, e) =>
            {
                if (!on) return;
                Native.POINT c; Native.GetCursorPos(out c); if (!pulled && Math.Abs(c.X - from.X) < 3 && Math.Abs(c.Y - from.Y) < 3) return;
                if (!pulled) { pulled = true; Widen(MaxWide + FlyW + 60); } // room to grow, once instead of at every step
                Resize(dx == 0 ? w0 : w0 + (Flat ? dx * (c.X - from.X) / K / Math.Max(0.25, dx > 0 ? 1 - At : At) : Dir * (c.X - from.X) / K), dy == 0 ? h0 : h0 + (Flat ? 1 : 2) * dy * (c.Y - from.Y) / K);
            };
            g.MouseLeftButtonUp += (s, e) => { e.Handled = true; g.ReleaseMouseCapture(); };
            g.LostMouseCapture += (s, e) =>
            {
                if (!on) return;
                on = false; held--; if (!pulled) return; Store.Save();
                Dispatcher.BeginInvoke(new Action(Relayout)); // glass and everything else for the new size
            };
            return g;
        }

        // Cheap enough to follow the mouse.
        void Resize(double w, double h)
        {
            if (Isle)
            {
                if (Math.Abs(w - PanelW) >= 1) Store.C.IsleWidth = (int)Math.Round(Math.Max(MinIsle, Math.Min(MaxIsle, w))); if (Math.Abs(h - panel.Height) >= 1) Store.C.IsleHeight = (int)Math.Round(Math.Max(IsleLow, Math.Min(IsleTop, h - BarH - 2)));
                Sizes(area); Refit(); return;
            }
            if (Flat)
            {
                if (Math.Abs(w - PanelW) >= 1) Store.C.FlatWidth = (int)Math.Round(Math.Max(MinFlat, Math.Min(MaxFlat, w))); if (Math.Abs(h - panel.Height) >= 1) Store.C.FlatHeight = (int)Math.Round(Math.Max(MinLow, Math.Min(MaxLow, h)));
                Sizes(area); PlaceNotes(); return;
            }
            if (Pole) { Store.C.PanelWidth = (int)Math.Round(Math.Max(PoleBody > 230 || w > PanelW ? 302 : MinWide, Math.Min(MaxWide, w - PoleBar - 10 + RailW))); Sizes(area); Refit(); return; }
            Store.C.PanelWidth = (int)Math.Round(Math.Max(MinWide, Math.Min(MaxWide, w)));
            if (Math.Abs(h - panel.Height) >= 1)
            {
                int max = MaxHigh, now = (int)Math.Round(Math.Max(MinHigh, h));
                Store.C.PanelHeight = now >= max ? 9999 : now; // as high as the screen allows, on any screen
                panel.Height = flyout.Height = Math.Min(now, max);
            }
            panel.Width = PanelW;
            flyout.Margin = From(Gap + PanelW + Gap);
            panelShadow.Width = PanelW + 48;
            flyShadow.Margin = From(Gap + PanelW + Gap - 24, 24); pageGrip.Margin = From(PageAt + FlyW - 6);
            FitTiles(); Settle(); PlaceNotes();
        }

        // Spreads the symbols over the whole width.
        void FitTiles()
        {
            double w = (Laid ? AppsW - 16 : Deck ? PanelW - 2 - 16 - 64 - 8 - 12 : MainW - 24) - 2;
            double t = w - 2 * TilePad - 2;
            // In whole pixels, or rounding would push the last one into the next line.
            double n = Math.Max(1, Math.Floor(t / (TilePx + TileGap))), one = TrayPx + TrayGap + 0.5;
            if (Laid && grid.Children.Count > 0) { int all = grid.Children.Count, lines = (int)Math.Ceiling(all / n); n = Math.Ceiling((double)all / lines); } // even lines instead of a full one and a rest
            grid.ItemWidth = Math.Min(Laid ? TilePx + TileGap + 18 : 999, Math.Floor((t * K - 2) / n) / K); grid.MaxWidth = Laid ? n * grid.ItemWidth + 1 : double.PositiveInfinity;
            trayRow.ItemWidth = Math.Floor(((w - 12) * K - 2) / Math.Floor((w - 12) / one)) / K;
        }

        // ---------- load meter ----------

        [StructLayout(LayoutKind.Sequential)] struct MEMORY { public int size, load; public ulong a, b, c, d, e, f, g; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORY m);
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        long idle0, busy0; DateTime loadAt;
        TextBlock cpuText, memText; Border cpuBar, memBar;
        const double MeterW = 46, TilePad = 5;

        FrameworkElement Meter()
        {
            var p = new StackPanel(); if (Slender) p.Orientation = Orientation.Horizontal; else p.Width = MeterW; meterLong = Isle ? 112 : Pole ? Math.Min(112, (PoleBody - 60) / 2) : MeterW; // side by side there
            Action<string, bool> line = (name, cpu) =>
            {
                var d = new DockPanel(); var n = Ui.Text("–", 10.5, Theme.Text, true); DockPanel.SetDock(n, Dock.Right);
                d.Children.Add(n); d.Children.Add(Ui.Text(name, 10.5, Theme.Sub));
                var bar = new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Background = Theme.Accent, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
                Panel to = p; if (Slender) { to = new StackPanel { Width = meterLong, Margin = new Thickness(0, 0, cpu ? 18 : 0, 0) }; p.Children.Add(to); }
                to.Children.Add(d);
                to.Children.Add(new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Background = Theme.Track, Margin = new Thickness(0, 3, 0, cpu && !Slender ? (Board ? 3 : 7) : 1), Child = bar });
                if (cpu) { cpuText = n; cpuBar = bar; } else { memText = n; memBar = bar; }
            };
            line("CPU", true); line("内存", false); plugMeter = new StackPanel { Visibility = Visibility.Collapsed }; if (!Laid) p.Children.Add(plugMeter);
            if (Board) { plugMeter.Width = MeterW; plugMeter.Margin = new Thickness(12, 0, 0, 0); var both = new StackPanel { Orientation = Orientation.Horizontal }; both.Children.Add(p); both.Children.Add(plugMeter); p = both; }
            var b = Ui.Hoverable(p, 11);
            b.Padding = Board ? new Thickness(6, 1, 6, 1) : new Thickness(6, 6, 6, 7); b.HorizontalAlignment = HorizontalAlignment.Center; b.Margin = new Thickness(0, 4, 0, 4);
            Ui.Tip(b, "点一下打开任务管理器，右键清理内存", PlacementMode.Right); b.MouseRightButtonUp += (s, e) => { e.Handled = true; MemoryMenu(b); };
            Ui.Click(b, () => { Util.Start("taskmgr.exe"); Leave(); });
            if (Store.C.Hidden.Contains("perf")) b.Visibility = Visibility.Collapsed;
            loadAt = DateTime.MinValue; ReadLoad();
            return b;
        }

        // Once a second while the panel is open.
        void ReadLoad()
        {
            if (Store.C.Hidden.Contains("perf")) return;
            long idle, kernel, user;
            if (GetSystemTimes(out idle, out kernel, out user))
            {
                long all = kernel + user; // kernel time includes idle time
                if ((DateTime.Now - loadAt).TotalSeconds < 5 && all > busy0) Show(cpuText, cpuBar, 100.0 * (1 - (idle - idle0) / (double)(all - busy0)));
                idle0 = idle; busy0 = all; loadAt = DateTime.Now;
            }
            var m = new MEMORY { size = Marshal.SizeOf(typeof(MEMORY)) };
            if (GlobalMemoryStatusEx(ref m)) Show(memText, memBar, m.load);
        }
        double meterLong = MeterW;
        void Show(TextBlock t, Border b, double v)
        {
            v = Math.Max(0, Math.Min(100, v)); string s = Math.Round(v) + "%";
            if (t.Text == s) return;
            t.Text = s; b.Width = meterLong * v / 100;
        }
    }
}
