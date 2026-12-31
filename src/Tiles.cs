using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace EdgeDock
{
    // Two more ways to show what is open, so that nothing has to be looked for by scrolling. Tiles: one for every program, side by
    // side; one with several windows changes into the list of them. Icons: a line of programs, and below it the windows of one.
    public partial class PanelWindow
    {
        class Prog { public string Key, Name, Icon, Glyph, App; public List<Tuple<ViewSec, Row>> Rows = new List<Tuple<ViewSec, Row>>(); }

        public static readonly string[] WinNames = { "两列平铺", "软件一排", "分组列表" };
        // The island has its own choice: it is low and wide, the others mostly are not.
        static int WinLook { get { int n = Isle ? Store.C.IsleWins : Store.C.ListWins; return n < 0 || n > 2 ? 0 : n; } set { if (Isle) Store.C.IsleWins = value; else Store.C.ListWins = value; } }
        static bool Tiled { get { return WinLook != 2; } }

        string tileApp; double tileLow; DateTime tileSwapped; DispatcherTimer tileRest; // tileApp: the program whose windows are shown

        List<Prog> Programs()
        {
            var homes = new Dictionary<string, Section>(); foreach (var s in snap.Sections) homes[s.Title] = s;
            var all = new List<Prog>();
            foreach (var v in views.Where(x => x.Own == null && !Dialled(x))) // the groups are lists of their own, above
                foreach (var r in v.Rows)
                {
                    Section home; if (r.Home == null || !homes.TryGetValue(r.Home, out home)) home = null;
                    string app = r.App ?? (home == null ? v.App : home.App), key = app ?? (r.Key.StartsWith("file:") ? v.Id : "home:" + (r.Home ?? v.Id));
                    var p = all.FirstOrDefault(x => x.Key == key);
                    if (p == null)
                    {
                        var run = app == null ? null : snap.Apps.FirstOrDefault(a => a.Key == app);
                        all.Add(p = new Prog
                        {
                            Key = key, App = app, Icon = r.App != null ? r.Icon : home != null ? home.Icon : v.Icon, Glyph = home != null && home.Glyph != null ? home.Glyph : v.Glyph ?? (r.Key.StartsWith("file:") ? "\uE8B7" : r.Glyph),
                            Name = run != null ? Named.Of(run.Exe, 0, run.Aumid) : r.Key.StartsWith("file:") || r.Key.StartsWith("plugin:") ? v.Title : r.Home ?? v.Title
                        });
                    }
                    p.Rows.Add(Tuple.Create(v, r));
                }
            // Everything keeps its place, so that the hand finds it again.
            var order = Store.C.TileOrder; var added = all.Where(p => !order.Contains(p.Key)).Select(p => p.Key).ToList();
            if (added.Count > 0)
            {
                order.AddRange(added);
                for (int n = 0; n < order.Count && order.Count > 80; ) if (all.Any(p => p.Key == order[n])) n++; else order.RemoveAt(n);
                Store.Save();
            }
            return all.OrderBy(p => p.Rows.Any(x => x.Item1.Own != null) ? 0 : 1).ThenBy(p => p.Rows.Any(x => x.Item1.Own != null) ? 0 : order.IndexOf(p.Key)).ToList();
        }

        // A tile is too low for a slider: what can be set is listed line by line.
        static bool Dialled(ViewSec v) { return v.Rows.Any(r => r.Kind != null); }

        // Fills the list. Called with every new state, so whatever is shown stays shown.
        void DrawTiles()
        {
            sections.Children.Clear(); listMoves.Clear(); foreach (var v in views) if (v.Own != null || Dialled(v)) AddSection(v);
            var all = Programs(); if (all.Count == 0) { tileApp = null; return; }
            var box = new StackPanel { Margin = new Thickness(0, Flat ? 2 : 10, 0, 2), Tag = new Place { Sec = new ViewSec { Id = "tiles" }, Index = -1 } };
            var one = all.FirstOrDefault(p => p.Key == tileApp);
            if (WinLook == 0)
            {
                if (one == null || one.Rows.Count < 2)
                {
                    tileApp = null; var g = new TileGrid();
                    foreach (var p in all) g.Children.Add(p.Rows.Count > 1 ? Heap(p) : Cell(p.Rows[0], p, true));
                    box.Children.Add(g);
                }
                else { box.Children.Add(TileHead(one)); box.Children.Add(Windows(one)); box.MinHeight = tileLow; }
            }
            else
            {
                if (one == null) one = all.FirstOrDefault(p => p.Rows.Any(x => x.Item2.Active)) ?? all[0];
                tileApp = one.Key; var line = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
                foreach (var p in all) line.Children.Add(Badge(p, p == one));
                // Room for three lines if any program needs them: going along the icons does not make the panel jump.
                var body = Windows(one); int n = Math.Min(3, (all.Max(p => p.Rows.Count) + 1) / 2); body.MinHeight = n * (TileGrid.High + TileGrid.Gap) - TileGrid.Gap;
                box.Children.Add(line); if (Isle && Store.C.IsleHeight == 0) { body.MinHeight = 0; var some = Scroll(body); some.Height = n * (TileGrid.High + TileGrid.Gap) - TileGrid.Gap; box.Children.Add(Fade(some)); } else box.Children.Add(body);
            }
            sections.Children.Add(box);
        }

        Panel Windows(Prog p) { var g = new TileGrid(); foreach (var x in p.Rows) g.Children.Add(Cell(x, p, false)); return g; }

        void ShowApp(string key)
        {
            if (key == tileApp && WinLook == 1) return;
            if (tileRest != null) tileRest.Stop(); EndPeek();
            if (WinLook == 0 && tileApp == null && sections.Children.Count > 0) tileLow = Math.Min(160, sections.Children.OfType<FrameworkElement>().Last().ActualHeight);
            tileApp = key; tileSwapped = DateTime.UtcNow;
            Swell(() => { DrawTiles(); sectionScroll.ScrollToTop(); if (Slender) Refit(); });
        }

        // Resting on it is enough, passing by is not.
        void RestOn(Border b, int ms, Action then)
        {
            b.MouseEnter += (s, e) =>
            {
                if (tileRest != null) tileRest.Stop();
                var t = tileRest = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
                t.Tick += (x, y) => { t.Stop(); if (b.IsMouseOver && b.IsVisible && shown && !moving && hold == 0 && Mouse.LeftButton != MouseButtonState.Pressed) then(); };
                t.Start();
            };
        }

        FrameworkElement ProgFace(Prog p, double size) { return p.Icon != null ? AppFace(p.App, p.Icon, size) : Ui.Glyph(p.Glyph ?? "\uE7C4", size - 3, Theme.Sub); }
        static Border Count(int n)
        {
            var t = Ui.Text(n.ToString(), 11, Theme.Sub, true); t.HorizontalAlignment = HorizontalAlignment.Center;
            return new Border { Child = t, Background = Theme.Well, CornerRadius = new CornerRadius(8), MinWidth = 20, Padding = new Thickness(5, 0, 5, 1), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        }
        static Border TileBox(UIElement c, bool on)
        {
            var b = Ui.Hoverable(c, 10, on ? Theme.Active : Theme.Card);
            b.BorderBrush = Theme.Stroke; b.BorderThickness = new Thickness(1); b.Padding = new Thickness(8, 0, 7, 0); return b;
        }

        // A program with several windows.
        Border Heap(Prog p)
        {
            var d = new DockPanel(); var i = ProgFace(p, 17); i.Width = 17; i.Margin = new Thickness(0, 0, 8, 0); d.Children.Add(i);
            var n = Count(p.Rows.Count); DockPanel.SetDock(n, Dock.Right); d.Children.Add(n); d.Children.Add(Ui.Text(p.Name, 12.5, Theme.Text, p.Rows.Any(x => x.Item2.Active)));
            var b = TileBox(d, p.Rows.Any(x => x.Item2.Active)); b.Tag = "tile:" + p.Key; b.ContextMenu = ProgMenu(p);
            Ui.Click(b, () => ShowApp(p.Key)); RestOn(b, 260, () => ShowApp(p.Key)); SpringTo(b, "tile:" + p.Key, () => ShowApp(p.Key)); return b;
        }

        // One icon of the line.
        Border Badge(Prog p, bool on)
        {
            var g = new Grid(); g.Children.Add(ProgFace(p, 22));
            if (p.Rows.Count > 1) { var n = Ui.Text(p.Rows.Count.ToString(), 10.5, Theme.Sub, true); n.HorizontalAlignment = HorizontalAlignment.Right; n.VerticalAlignment = VerticalAlignment.Top; n.Margin = new Thickness(0, 0, 3, 0); g.Children.Add(n); }
            if (p.Rows.Any(x => x.Item2.Active)) g.Children.Add(new Border { Width = 12, Height = 3, CornerRadius = new CornerRadius(1.5), Background = Theme.Accent, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 1) });
            var b = Ui.Hoverable(g, 10, on ? Theme.Active : null); b.Width = 42; b.Height = 38; b.Margin = new Thickness(0, 0, 2, 2); b.Tag = "tile:" + p.Key; b.ContextMenu = ProgMenu(p);
            if (!on) Ui.Tip(b, p.Name, PlacementMode.Top);
            Ui.Click(b, () => { if (p.Rows.Count == 1) UseRow(p.Rows[0].Item2, b); else ShowApp(p.Key); });
            if (!on) RestOn(b, 110, () => ShowApp(p.Key)); SpringTo(b, "tile:" + p.Key, () => ShowApp(p.Key)); return b;
        }

        // Back to all programs. The mouse is often over it when it appears, so resting counts only after it has been away.
        Border TileHead(Prog p)
        {
            var d = new DockPanel(); var a = Ui.Glyph("\uE72B", 11, Theme.Sub); a.Margin = new Thickness(0, 0, 9, 0); d.Children.Add(a);
            var i = ProgFace(p, 16); i.Width = 16; i.Margin = new Thickness(0, 0, 7, 0); d.Children.Add(i);
            var n = Count(p.Rows.Count); DockPanel.SetDock(n, Dock.Right); d.Children.Add(n); d.Children.Add(Ui.Text(p.Name, 12.5, Theme.Text, true));
            var b = Ui.Hoverable(d, 9); b.Height = 30; b.Padding = new Thickness(8, 0, 8, 0); b.Margin = new Thickness(0, 0, 0, 4); b.Tag = "tile:back"; Ui.Tip(b, "返回全部软件", PlacementMode.Top);
            Action back = () => ShowApp(null); Ui.Click(b, () => { if (Fresh) return; back(); });
            b.Loaded += (s, e) => { if (!b.IsMouseOver) RestOn(b, 420, back); else b.MouseLeave += Away; };
            return b;
        }
        void Away(object s, MouseEventArgs e) { var b = (Border)s; b.MouseLeave -= Away; RestOn(b, 420, () => ShowApp(null)); }

        // The click that was meant for the tile must not hit the window that came up in its place.
        bool Fresh { get { return WinLook == 0 && (DateTime.UtcNow - tileSwapped).TotalMilliseconds < 380; } }

        Border Cell(Tuple<ViewSec, Row> x, Prog p, bool alone)
        {
            var r = x.Item2; var d = new DockPanel(); double size = alone ? 17 : 14;
            var i = alone ? ProgFace(p, 17) : r.Icon != null ? AppFace(r.App, r.Icon, 15) : Ui.Glyph(r.Glyph ?? "\uE7C4", 13, Theme.Sub); i.Width = size + 1; i.Margin = new Thickness(0, 0, 8, 0); d.Children.Add(i);
            string tip; Action close = Closer(x.Item1, r, out tip); Border off = null;
            if (close != null) { off = Ui.Button("\uE711", tip, close, 20, 10); off.Margin = new Thickness(4, 0, -2, 0); off.Visibility = Visibility.Collapsed; DockPanel.SetDock(off, Dock.Right); d.Children.Add(off); }
            d.Children.Add(Ui.Text(r.Title, 12.5, Ink(r), r.Active));
            var b = TileBox(d, r.Active); b.Tag = "cell:" + r.Key;
            if (off != null) { b.MouseEnter += (s, e) => off.Visibility = Visibility.Visible; b.MouseLeave += (s, e) => off.Visibility = Visibility.Collapsed; }
            if (r.Peek != IntPtr.Zero && !Store.C.NoPeek) Peekable(b, r); else Ui.Tip(b, r.Title, PlacementMode.Top);
            Draggable(b, new RowDrag { From = x.Item1, Row = r }, () => new DataObject(RowFormat, "1"), DragDropEffects.Move, () => { if (!Fresh) UseRow(r, b); }); b.ContextMenu = alone ? ProgMenu(p) : RowMenu(x.Item1, r);
            if (r.Window != IntPtr.Zero || r.Close != null || r.Key.StartsWith("chat:")) SpringTo(b, r.Key, r.Open);
            return b;
        }

        void UseRow(Row r, FrameworkElement b) { Shrink.To(r.Peek, b); if (!PutAway(r.Peek, r.Shot, r.Active)) r.Open(); if (!r.Stay) Leave(); }

        // Something dragged that rests there brings the window up, to be let go in it.
        void SpringTo(Border b, string key, Action open)
        {
            b.AllowDrop = true; b.DragOver += (s, e) => { e.Effects = DragDropEffects.None; e.Handled = true; if (!(dragItem is RowDrag || dragItem is SecDrag)) Spring(key, open); }; b.DragLeave += (s, e) => Spring(null, null);
        }

        ContextMenu ProgMenu(Prog p)
        {
            var m = Menu(); var first = p.Rows[0];
            if (p.Rows.Count == 1 && first.Item2.Window != IntPtr.Zero) m.Items.Add(Ui.Item("关闭窗口", () => CloseWindow(first.Item2)));
            m.Items.Add(Ui.Item("排到最前", () =>
            {
                var own = p.Rows.Select(x => x.Item1).FirstOrDefault(v => v.Own != null);
                if (own != null) { foreach (var x in p.Rows.Where(x => x.Item1 == own).Reverse()) MoveRow(new RowDrag { From = own, Row = x.Item2 }, own, 0); var top = views.First(v => v.Own != null); if (top != own) MoveSection(own, top, false); }
                else { Store.C.TileOrder.Remove(p.Key); Store.C.TileOrder.Insert(0, p.Key); Store.Save(); }
                Redraw();
            }));
            if (p.Rows.Count == 1)
            {
                foreach (var x in views.Where(v => v.Own != null && v != first.Item1)) { var v = x; m.Items.Add(Ui.Item("移到「" + v.Title + "」", () => { MoveRow(new RowDrag { From = first.Item1, Row = first.Item2 }, v, int.MaxValue); Redraw(); })); }
                if (first.Item1.Own != null) m.Items.Add(Ui.Item("移出分组", () => { first.Item1.Own.Items.Remove(first.Item2.Key); Store.Save(); Redraw(); }));
            }
            return m;
        }

        void WindowsPage(Panel p)
        {
            var c = Store.C;
            Heading(p, "窗口怎么排"); var g = Group(p);
            if (!Laid) Toggle(g, "应用和窗口分成两页", Store.C.Split, v => { Store.C.Split = v; Store.Save(); Relayout(); }, "面板上方多一个切换，一次只看应用或只看窗口。");
            if (Flat && !Isle) Toggle(g, "在应用右边列出窗口", c.FlatWins, v => { c.FlatWins = v; c.FlatWidth = 0; Store.Save(); Relayout(); }, c.FlatWins ? null : "关着时，鼠标停在应用图标上就能选它的窗口。");
            if (Listed) { Choice(g, Isle ? "小岛里的窗口" : "窗口", WinNames, WinLook, i => { WinLook = i; tileApp = null; Store.Save(); Relayout(); });
            var how = Note(WinLook == 0 ? "每个软件占一格。窗口多的合成一格，鼠标停上去就换成它的窗口。" : WinLook == 1 ? "上面一排软件图标，鼠标停在哪个上，下面就显示它的窗口。" : "按软件和你建的分组一组一组往下排，可以拖动排序。");
            how.Margin = new Thickness(9, 0, 9, 9); g.Children.Add(how);
            if (!Tiled)
            {
                Toggle(g, "不分组，合成一整块", c.OneBlock, v => { c.OneBlock = v; Changed(); Redraw(); ShowSettings(); }, c.OneBlock ? null : "也可以右键某个软件的名字，只删掉它那一组。");
                if (c.OneBlock) Toggle(g, "标签页和对话也一条条列出", c.OneTabs, v => { c.OneTabs = v; Changed(); Redraw(); }, "关着时，一个窗口一行。");
                else if (c.Loose.Count + c.LooseRows.Count > 0) Link(g, "\uE72C", "恢复删掉的分组", () => { c.Loose.Clear(); c.LooseRows.Clear(); Changed(); Redraw(); ShowSettings(); });
            }
            if (!Tiled && !c.OneBlock) Stepper(g, "每组显示几条", c.Rows, 1, 20, v => { c.Rows = v; Changed(); }); }

            Heading(p, "预览"); g = Group(p);
            Toggle(g, "悬停窗口时预览", !c.NoPeek, v => { c.NoPeek = !v; Store.Save(); Relayout(); });
            Toggle(g, "悬停应用图标时预览", !c.NoAppPeek, v => { c.NoAppPeek = !v; Store.Save(); Relayout(); });

            if (!Listed) return;
            Heading(p, "列出哪些"); g = Group(p);
            Part(g, "浏览器标签页", "browser");
            Part(g, "ChatGPT 对话", "chat");
            Part(g, "Obsidian 笔记", "note");
            Part(g, "其他窗口", "other");
        }
    }

    // Tiles of one size in at least two columns, more when there is room.
    public class TileGrid : Panel
    {
        public const double High = 34, Gap = 5; const double Least = 196;
        int Across(double w) { return Math.Max(2, (int)((w + Gap) / (Least + Gap))); }
        protected override Size MeasureOverride(Size s)
        {
            double w = double.IsInfinity(s.Width) ? 400 : s.Width; int n = Across(w); double one = Math.Floor((w - Gap * (n - 1)) / n);
            foreach (UIElement e in Children) e.Measure(new Size(one, High));
            int lines = (Children.Count + n - 1) / n; return new Size(w, Math.Max(0, lines * (High + Gap) - Gap));
        }
        protected override Size ArrangeOverride(Size s)
        {
            int n = Across(s.Width); double one = Math.Floor((s.Width - Gap * (n - 1)) / n);
            for (int k = 0; k < Children.Count; k++) Children[k].Arrange(new Rect(k % n * (one + Gap), k / n * (High + Gap), one, High));
            return s;
        }
    }
}
