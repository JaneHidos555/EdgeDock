using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace EdgeDock
{
    // Choosing several files of an open folder: a frame drawn from an empty spot, Ctrl or Shift and a click.
    public partial class PanelWindow
    {
        readonly HashSet<string> picked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string pickedIn;                 // the folder or group they are in
        string pickAnchor;               // where a choice with Shift starts
        Panel pickBody; Border pickBar; TextBlock pickText; DispatcherTimer pickNote;

        IEnumerable<Border> Tiles { get { return pickBody == null ? Enumerable.Empty<Border>() : pickBody.Children.OfType<Border>(); } }
        // In the order they are shown.
        string[] Picked { get { return Tiles.Select(b => (string)b.Tag).Where(picked.Contains).ToArray(); } }
        bool twice; // the press was the second of a double click
        void Choose(string p) { picked.Clear(); picked.Add(p); pickAnchor = p; ShowPicks(); }
        void Clicked(string p) { if (twice) { twice = false; ClearPicks(); OpenHere(p); } else { Choose(p); FocusFolder(); } }
        static bool Pressed(int key) { return Native.GetAsyncKeyState(key) < 0; } // the panel rarely has the keyboard, so Windows is asked

        void PaintPick(Border b)
        {
            bool on = picked.Contains((string)b.Tag);
            b.BorderBrush = on ? Theme.Accent : Brushes.Transparent;
            if (on) b.Background = Theme.Active;
            else if (b.Background == Theme.Active) b.Background = Brushes.Transparent;
        }

        void ShowPicks(string say = null)
        {
            foreach (var b in Tiles) PaintPick(b);
            if (pickBar == null) return;
            pickBar.Visibility = picked.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            pickText.Text = say ?? "已选 " + picked.Count + " 个";
            if (pickNote != null) pickNote.Stop();
            if (say == null) return;
            pickNote = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.8) };
            pickNote.Tick += (s, e) => { ((DispatcherTimer)s).Stop(); ShowPicks(); };
            pickNote.Start();
        }
        void ClearPicks() { if (picked.Count == 0) return; picked.Clear(); pickAnchor = null; ShowPicks(); }

        void CopyPicks() { CopyFiles(Picked, false); }
        void StashPicks()
        {
            var files = Picked.Where(Exists).ToArray();
            foreach (string f in files) StashStore.AddFile(f, StashStore.Chat);
            ShowPicks("已存入暂存 " + files.Length + " 个");
        }

        ContextMenu PickMenu()
        {
            var m = Menu(); var it = flyItem;
            m.Items.Add(Ui.Item("复制 " + picked.Count + " 个", CopyPicks));
            if (Here != null) m.Items.Add(Ui.Item("剪切 " + picked.Count + " 个", () => CopyFiles(Picked, true)));
            if (Here != null)
            {
                if (picked.Count == 1) { string one = picked.First(); m.Items.Add(Ui.Item("重命名…", () => RenameFile(one))); }
                m.Items.Add(Ui.Item("删除 " + picked.Count + " 个（进回收站）", () => DeleteFiles(Picked)));
            }
            if (Here != null)
            {
                int zips = Picked.Count(Zip.Is);
                if (zips > 0) m.Items.Add(Ui.Item("解压 " + zips + " 个到这里", () => UnpackFiles(Picked)));
                if (zips < picked.Count || zips > 1) m.Items.Add(Ui.Item("压缩成一个 ZIP", () => PackFiles(Picked)));
            }
            m.Items.Add(Ui.Item("复制路径", () => CopyPath(Picked)));
            m.Items.Add(Ui.Item("存入暂存", StashPicks));
            if (it.IsGroup && flyDir == null) m.Items.Add(Ui.Item("从分组移除（不删除文件）", () => { it.Items.RemoveAll(picked.Contains); picked.Clear(); SaveShelf(); }));
            else m.Items.Add(Ui.Item("放到文件架", () => { AddFiles(Picked, int.MaxValue); SaveShelf(); }));
            m.Items.Add(Ui.Item("取消选择", ClearPicks));
            return m;
        }

        Border PickBar()
        {
            var d = new DockPanel();
            var acts = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(acts, Dock.Right);
            Border more = null;
            acts.Children.Add(Ui.Button("\uE8C8", "复制", CopyPicks));
            acts.Children.Add(Ui.Button("\uE896", "存入暂存", StashPicks));
            if (Here != null) acts.Children.Add(Ui.Button("\uE74D", "删除（进回收站，可以撤销）", () => DeleteFiles(Picked)));
            acts.Children.Add(more = Ui.Button("\uE712", "更多", () => Pop(PickMenu(), more)));
            acts.Children.Add(Ui.Button("\uE711", "取消选择", ClearPicks, 30, 12));
            d.Children.Add(acts); d.Children.Add(pickText = Ui.Text("", 13, Theme.Text, true));
            return pickBar = new Border { Child = d, Background = Theme.Card, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 4, 5, 4), Margin = new Thickness(12, 6, 12, 12), Visibility = Visibility.Collapsed };
        }

        // Puts the list into a frame that listens for choosing. A press on the picture or the name still takes the file itself.
        Grid Picking(ScrollViewer sv, Panel body)
        {
            var host = new Grid { Background = Brushes.Transparent, ClipToBounds = true };
            var fill = Theme.Accent.CloneCurrentValue(); fill.Opacity = 0.16;
            var frame = new Border { BorderBrush = Theme.Accent, BorderThickness = new Thickness(1), Background = fill, CornerRadius = new CornerRadius(3), Visibility = Visibility.Collapsed };
            var top = new Canvas { IsHitTestVisible = false }; top.Children.Add(frame);
            host.Children.Add(sv); host.Children.Add(top); host.Children.Add(NoteView()); host.ContextMenu = PageMenu();

            bool down = false, drawing = false; string pressed = null; Point start = new Point(), at = new Point();
            bool ctrl = false, shift = false; HashSet<string> before = null;
            var timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };

            Action draw = () =>
            {
                var now = Mouse.GetPosition(body); var r = new Rect(start, now);
                var a = body.TranslatePoint(r.TopLeft, host);
                Canvas.SetLeft(frame, a.X); Canvas.SetTop(frame, a.Y); frame.Width = r.Width; frame.Height = r.Height;
                foreach (var b in Tiles)
                {
                    var box = new Rect(b.TranslatePoint(new Point(), body), b.RenderSize); string p = (string)b.Tag;
                    if (r.IntersectsWith(box) || before.Contains(p)) picked.Add(p); else picked.Remove(p);
                    PaintPick(b);
                }
            };
            timer.Tick += (s, e) => // past the upper or lower end the list moves along
            {
                double y = Mouse.GetPosition(host).Y, by = y < 0 ? y : Math.Max(0, y - host.ActualHeight);
                if (by == 0) return;
                sv.ScrollToVerticalOffset(sv.VerticalOffset + Math.Max(-28, Math.Min(28, by * 0.35)));
                sv.UpdateLayout(); draw();
            };

            host.PreviewMouseLeftButtonDown += (s, e) =>
            {
                Border tile = null; twice = e.ClickCount == 2;
                for (var x = e.OriginalSource as DependencyObject; x != null && x != host; x = x is Visual ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
                    if (x == noteView) return; else if (x is Border && VisualTreeHelper.GetParent(x) == body) tile = (Border)x;
                pressed = tile == null ? null : (string)tile.Tag;
                ctrl = Pressed(0x11); shift = Pressed(0x10);
                bool itself = !(e.OriginalSource is Border) && !(e.OriginalSource is Panel); // picture or name
                if (pressed != null && !ctrl && !shift && (itself || picked.Contains(pressed))) return;
                e.Handled = true;
                start = e.GetPosition(body); at = e.GetPosition(host);
                before = ctrl || shift ? new HashSet<string>(picked, picked.Comparer) : new HashSet<string>();
                if (!host.CaptureMouse()) return;
                down = true; drawing = false; held++;
            };
            host.MouseMove += (s, e) =>
            {
                if (!down) return;
                var d = e.GetPosition(host) - at;
                if (!drawing)
                {
                    if (Math.Abs(d.X) < 5 && Math.Abs(d.Y) < 5) return;
                    drawing = true; frame.Visibility = Visibility.Visible; timer.Start();
                }
                draw();
            };
            // The frame holds the mouse, so the wheel has to be passed on to the list. What was pressed first stays the corner of the frame.
            host.PreviewMouseWheel += (s, e) =>
            {
                if (!down || e.Source == sv) return;
                e.Handled = true;
                if (!drawing) { drawing = true; frame.Visibility = Visibility.Visible; timer.Start(); }
                Turn(sv, e.Delta);
            };
            sv.ScrollChanged += (s, e) => { if (drawing && e.VerticalChange != 0) draw(); };
            host.MouseLeftButtonUp += (s, e) =>
            {
                if (!down) return;
                e.Handled = true; bool drew = drawing;
                host.ReleaseMouseCapture();
                if (drew || pressed == null || ctrl || shift) { twice = false; FocusFolder(); }
                if (drew) return;
                if (pressed == null) { if (!ctrl && !shift) ClearPicks(); return; }
                if (shift)
                {
                    var all = Tiles.Select(b => (string)b.Tag).ToList();
                    int a = Math.Max(0, all.IndexOf(pickAnchor ?? pressed)), z = all.IndexOf(pressed);
                    if (!ctrl) picked.Clear();
                    for (int i = Math.Min(a, z); i <= Math.Max(a, z); i++) picked.Add(all[i]);
                    if (pickAnchor == null) pickAnchor = pressed;
                }
                else if (ctrl) { if (!picked.Remove(pressed)) picked.Add(pressed); pickAnchor = pressed; }
                else { Clicked(pressed); return; }
                ShowPicks();
            };
            host.LostMouseCapture += (s, e) =>
            {
                if (!down || e.OriginalSource != host) return;
                down = false; held--; timer.Stop(); frame.Visibility = Visibility.Collapsed;
                if (drawing) { drawing = false; if (pickBody == body) ShowPicks(); }
            };
            return host;
        }
    }
}
