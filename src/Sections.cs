using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace EdgeDock
{
    // The list of open things: built-in sections, the user's own groups, and dragging between them.
    public partial class PanelWindow
    {
        const string RowFormat = "EdgeDockRow";

        public class ViewSec
        {
            public string App; public string Id, Title, Icon, Glyph; public OwnGroup Own; public List<Row> Rows = new List<Row>();
        }
        class RowDrag { public ViewSec From; public Row Row; }
        class SecDrag { public ViewSec Sec; }
        class Place { public ViewSec Sec; public int Index; } // Index -1: title, int.MaxValue: "more" line or hint
        class DropSpot { public ViewSec Sec; public int Index; public bool After, Into; public double Line, Tall; }

        List<ViewSec> views = new List<ViewSec>();
        readonly Dictionary<string, string> lastKeys = new Dictionary<string, string>();
        Border dropLine; TextBlock noWindows; ScrollViewer sectionScroll;

        // ---------- arranging ----------

        public static List<ViewSec> Arrange(Snapshot s)
        {
            var c = Store.C;
            var res = new List<ViewSec>();
            var owned = new HashSet<string>(c.Groups.SelectMany(g => g.Items));
            var found = new Dictionary<string, Row>(); bool grouped = WinLook == 2, one = grouped && c.OneBlock; var stray = new List<Row>(); ViewSec rest = null; int place = -1;
            foreach (var sec in s.Sections.Concat(Plugins.Sections()))
            {
                bool plug = sec.Kind != null && sec.Kind.StartsWith("plugin:"), loose = grouped && !plug && sec.Title != Other && (one || c.Loose.Contains(sec.Title));
                if (plug && place < 0) place = res.Count;
                var shown = loose && sec.Wins.Count > 0 && !(one && c.OneTabs) ? sec.Wins : sec.Rows;
                foreach (var r in shown == sec.Rows ? sec.Wins : sec.Rows) if (owned.Contains(r.Key)) { var q = r.Copy(); q.Icon = r.Icon ?? sec.Icon; found[r.Key] = q; }
                var v = new ViewSec { Id = sec.Kind != null && sec.Kind.StartsWith("plugin:") ? sec.Kind : sec.Title, Title = sec.Title, Icon = sec.Icon, Glyph = sec.Glyph, App = sec.App };
                foreach (var r in shown)
                    if (IsDismissed(r.Key)) continue;
                    else if (owned.Contains(r.Key))
                        { var q = r.Key.StartsWith("plugin:") ? r : r.Copy(); /* those get new values while they are shown */ if (q != r) q.Icon = r.Icon ?? sec.Icon; found[r.Key] = q; }
                    else if (loose || grouped && !plug && sec.Title != Other && c.LooseRows.Contains(r.Key)) { if (c.Hidden.Contains(sec.Kind)) continue; var q = r.Copy(); q.Icon = r.Icon ?? sec.Icon; q.App = r.App ?? sec.App; stray.Add(q); }
                    else v.Rows.Add(r);
                if (sec.Title == Other) { if (c.Hidden.Contains(sec.Kind)) v.Rows.Clear(); rest = v; continue; }
                List<string> order;
                if (c.Orders.TryGetValue(v.Id, out order)) v.Rows = Sort(v.Rows, r => r.Key, order);
                if (v.Rows.Count > 0 && !c.Hidden.Contains(sec.Kind)) res.Add(v);
            }
            if (rest == null) rest = new ViewSec { Id = Other, Title = Other }; if (one) { rest.Title = "窗口"; rest.Rows.InsertRange(0, stray); } else rest.Rows.AddRange(stray);
            List<string> way; if (c.Orders.TryGetValue(Other, out way)) rest.Rows = Sort(rest.Rows, r => r.Key, way); if (rest.Rows.Count > 0) res.Insert(place < 0 ? res.Count : place, rest);
            foreach (var g in c.Groups)
            {
                var v = new ViewSec { Id = g.Id, Title = g.Name, Own = g };
                foreach (string k in g.Items) { Row r; if (found.TryGetValue(k, out r) || (r = Scanner.FileRow(k)) != null) v.Rows.Add(r); }
                res.Add(v);
            }
            return Sort(res, v => v.Id, c.SectionOrder);
        }

        // A group of a program can be given up: its windows then stand among the others, a line for each.
        const string Other = "其他窗口";
        static bool CanLoosen(ViewSec v) { return v.Own == null && v.Id != Other && !v.Id.StartsWith("plugin:"); }
        void Loosen(string id, bool on) { Store.C.Loose.Remove(id); if (on) Store.C.Loose.Add(id); Store.Save(); Glide(Redraw); }
        void OneBlock(bool on) { Store.C.OneBlock = on; Store.Save(); Glide(Redraw); }

        // Listed keys first in their order, everything else behind them as it came.
        static List<T> Sort<T>(List<T> items, Func<T, string> key, List<string> order)
        {
            return items.OrderBy(x => { int i = order.IndexOf(key(x)); return i < 0 ? int.MaxValue : i; }).ToList();
        }

        // A tab or window whose title changed keeps its place.
        void FollowRenames(Snapshot s)
        {
            var c = Store.C; bool changed = false;
            var now = new HashSet<string>(s.Sections.SelectMany(x => x.Rows.Concat(x.Wins)).Select(r => r.Key));
            var alive = new HashSet<string>();
            foreach (var r in s.Sections.SelectMany(x => x.Rows.Concat(x.Wins)))
            {
                if (r.Id == null) continue;
                alive.Add(r.Id);
                string old;
                if (lastKeys.TryGetValue(r.Id, out old) && old != r.Key && !now.Contains(old))
                    foreach (var l in c.Groups.Select(g => g.Items).Concat(c.Orders.Values).Concat(new[] { c.LooseRows }))
                    {
                        int i = l.IndexOf(old);
                        if (i < 0) continue;
                        l.RemoveAll(k => k == r.Key); i = l.IndexOf(old); l[i] = r.Key; changed = true;
                    }
                lastKeys[r.Id] = r.Key;
            }
            foreach (string id in lastKeys.Keys.Where(k => !alive.Contains(k)).ToList()) lastKeys.Remove(id);
            if (changed) Store.Save();
        }

        static List<string> OrderOf(string id)
        {
            List<string> l;
            return Store.C.Orders.TryGetValue(id, out l) ? l : new List<string>();
        }

        static bool CanDrop(RowDrag d, ViewSec to)
        {
            // Into a group of one's own, within the same section, or back to where it came from.
            return to.Own != null || to == d.From || ((d.From.Own != null || d.From.Id == Other) && to.Id == d.Row.Home) || to.Id == Other && !d.Row.Key.StartsWith("plugin:") && !d.Row.Key.StartsWith("file:");
        }

        void MoveRow(RowDrag d, ViewSec to, int index)
        {
            string key = d.Row.Key;
            var cur = to.Rows.Select(r => r.Key).ToList();
            int from = cur.IndexOf(key);
            index = Math.Min(index, cur.Count);
            if (from >= 0) { cur.RemoveAt(from); if (index > from) index--; }
            cur.Insert(index, key);

            foreach (var g in Store.C.Groups) if (g != to.Own) g.Items.Remove(key);
            var away = Store.C.LooseRows; away.Remove(key);
            if (to.Id == Other && d.Row.Home != Other && !Store.C.OneBlock && !Store.C.Loose.Contains(d.Row.Home)) { away.Add(key); if (away.Count > 200) away.RemoveAt(0); }
            if (to.Own != null)
                to.Own.Items = cur.Concat(to.Own.Items.Except(cur)).ToList(); // things not open now keep their membership
            else
            {
                // Fix only the part the user arranged, so new conversations still appear right behind it.
                var old = OrderOf(to.Id);
                int keep = Math.Max(index + 1, cur.FindLastIndex(k => old.Contains(k)) + 1);
                var top = cur.Take(keep).ToList();
                Store.C.Orders[to.Id] = top.Concat(old.Except(top)).Take(200).ToList();
            }
            Store.Save();
        }

        void MoveSection(ViewSec s, ViewSec target, bool after)
        {
            if (s == target) return;
            var l = Store.C.SectionOrder.Union(views.Select(v => v.Id)).ToList();
            l.Remove(s.Id);
            l.Insert(l.IndexOf(target.Id) + (after ? 1 : 0), s.Id);
            Store.C.SectionOrder = l;
            Store.Save();
        }

        void Redraw() { signature = null; Apply(snap); }

        void NewGroup()
        {
            Held(() =>
            {
                var r = Ui.Ask("新建分组", new[] { "名称" }, new[] { "我的分组" });
                if (r == null || r[0].Length == 0) return;
                AddGroup(r[0]);
            });
        }
        void AddGroup(string name)
        {
            var g = new OwnGroup { Id = "own:" + Guid.NewGuid().ToString("N"), Name = name };
            Store.C.Groups.Add(g);
            Store.C.SectionOrder = new[] { g.Id }.Concat(Store.C.SectionOrder.Union(views.Select(v => v.Id))).ToList(); // new ones start at the top
            var c = Store.C;
            if (!Listed) { c.FlatWins = true; if (c.FlatWidth > 0) c.FlatWidth = Math.Min(MaxFlat, c.FlatWidth + 10 + (int)Math.Max(232, Math.Round(c.FlatWidth * (FlatLook == 2 ? 0.38 : 0.3)))); Store.Save(); Relayout(); } // the list it belongs to was switched off
            Store.Save(); Redraw(); if (Slender && isle != "wins") ShowIsle("wins"); sectionScroll.ScrollToTop();
        }

        // ---------- drawing ----------

        FrameworkElement BuildSections()
        {
            sections = new Flow { Least = Flat ? 220 : 0, Key = e => ((Place)((FrameworkElement)e).Tag).Sec };
            dropLine = new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Background = Theme.Accent, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
            var layer = new Grid(); layer.Children.Add(sections); layer.Children.Add(dropLine); noWindows = Ui.Text("没有打开的窗口", 12, Theme.Sub); noWindows.HorizontalAlignment = HorizontalAlignment.Center; noWindows.Margin = new Thickness(0, 14, 0, 14); noWindows.Visibility = Visibility.Collapsed; layer.Children.Add(noWindows);
            double at = sectionScroll == null ? 0 : sectionScroll.VerticalOffset;
            var list = sectionScroll = Scroll(layer); if (Flat) Fade(list); RoutedEventHandler back = null;
            back = (s, e) => { list.Loaded -= back; Dispatcher.BeginInvoke(new Action(() => list.ScrollToVerticalOffset(at)), System.Windows.Threading.DispatcherPriority.Background); };
            if (at > 0) list.Loaded += back; // a rebuilt panel stays where it was

            var add = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var plus = Ui.Glyph("\uE710", 11, Theme.Sub); plus.Margin = new Thickness(0, 0, 7, 0);
            add.Children.Add(plus); add.Children.Add(Ui.Text("新建分组", 12, Theme.Sub));
            var button = Ui.Hoverable(add, 8); button.Padding = new Thickness(0, 6, 0, 7); button.Margin = new Thickness(0, 4, 0, 0);
            Ui.Click(button, NewGroup); var foot = new StackPanel(); foot.Children.Add(SpaceFoot());
            if (Flat && !Isle) { } // elsewhere
            else if (Store.C.Hidden.Contains("spaces")) foot.Children.Add(button);
            else
            {
                var set = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                var mark = Ui.Glyph("\uE737", 12, Theme.Sub); mark.Margin = new Thickness(0, 0, 7, 0); set.Children.Add(mark); set.Children.Add(Ui.Text("工作区", 12, Theme.Sub));
                var door = Ui.Hoverable(set, 8); door.Padding = button.Padding; door.Margin = button.Margin; Ui.Tip(door, "保存一组窗口，一键恢复", PlacementMode.Top); Ui.Click(door, ToggleSpaces);
                var two = new UniformGrid { Columns = 2 }; two.Children.Add(button); two.Children.Add(door);
                 foot.Children.Add(two);
            }

            var dock = new DockPanel();
            DockPanel.SetDock(foot, Dock.Bottom); dock.Children.Add(foot); dock.Children.Add(sectionScroll);
            var area = new Border { Background = Brushes.Transparent, AllowDrop = true, Child = dock };
            area.DragOver += (s, e) => { DragOverSections(e); e.Handled = true; };
            area.DragLeave += (s, e) => EndDragOver();
            area.Drop += (s, e) => { DropOnSections(e); e.Handled = true; };
            return area;
        }

        void AddSection(ViewSec sec)
        {
            bool folded = Store.C.Collapsed.Contains(sec.Id);
            var head = new StackPanel { Orientation = Orientation.Horizontal };
            if (sec.Icon != null) { var i = AppFace(sec.App, sec.Icon, 15); i.Margin = new Thickness(0, 0, 6, 0); head.Children.Add(i); }
            else if (sec.Glyph != null) { var i = Ui.Glyph(sec.Glyph, 13, Theme.Sub); i.Margin = new Thickness(0, 0, 7, 0); head.Children.Add(i); }
            head.Children.Add(Ui.Text(sec.Title, 12, sec.Own != null ? Plain ? Theme.Text : Theme.Accent : Theme.Sub, true));
            var chip = new Border { Child = head, Padding = new Thickness(5, 3, 9, 4), HorizontalAlignment = HorizontalAlignment.Left };
            var fold = Ui.Hoverable(Ui.Glyph(folded ? "\uE76C" : "\uE70D", 10, Theme.Sub), 7);
            fold.Width = 30; fold.Height = 24;
            var bar = new DockPanel { Background = Brushes.Transparent, Margin = new Thickness(0, Flat ? 0 : sections.Children.Count == 0 ? 6 : folded ? 8 : 14, 0, 4), Tag = new Place { Sec = sec, Index = -1 } };
            DockPanel.SetDock(fold, Dock.Right); bar.Children.Add(fold);
            if (folded)
            {
                var n = Ui.Text(sec.Rows.Count.ToString(), 11.5, Theme.Sub); n.Margin = new Thickness(0, 0, 4, 0);
                DockPanel.SetDock(n, Dock.Right); bar.Children.Add(n);
            }
            bar.Children.Add(chip);
            Ui.Tip(fold, folded ? "展开" : "折叠", PlacementMode.Bottom);
            Draggable(bar, new SecDrag { Sec = sec }, () => new DataObject(RowFormat, "1"), DragDropEffects.Move, () =>
            {
                if (!Store.C.Collapsed.Remove(sec.Id)) Store.C.Collapsed.Add(sec.Id);
                Store.Save(); Glide(Redraw);
            });
            bar.ContextMenu = SectionMenu(sec);
            sections.Children.Add(bar);
            if (folded) return;

            int limit = Split || Dialled(sec) || sec.Id == Other && Store.C.OneBlock ? 999 : Store.C.Rows; // a page of their own has room for all
            bool all = expanded.Contains(sec.Id);
            int shown = all ? sec.Rows.Count : Math.Min(limit, sec.Rows.Count);
            for (int k = 0; k < shown; k++) AddRow(sec, k, k == 0, k == shown - 1 && sec.Rows.Count <= limit);
            if (sec.Rows.Count == 0)
                sections.Children.Add(new Border
                {
                    BorderBrush = Theme.Track, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 8, 9, 9), Tag = new Place { Sec = sec, Index = int.MaxValue },
                    Child = new TextBlock { Text = "把窗口、标签页、对话或文件拖到这里", FontSize = 12 * Theme.FontScale, Foreground = Theme.Sub, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap }
                });
            if (sec.Rows.Count > limit)
            {
                var b = Ui.Hoverable(Ui.Text(all ? "收起" : "还有 " + (sec.Rows.Count - limit) + " 个", 12, Theme.Sub), 8);
                b.Padding = new Thickness(33, 5, 9, 6);
                Ui.Click(b, () => { if (!expanded.Remove(sec.Id)) expanded.Add(sec.Id); Glide(Redraw); });
                sections.Children.Add(Slab(b, new Place { Sec = sec, Index = int.MaxValue }, false, true));
            }
        }

        // One slice of the card around a group. Every row stays a child of the list, which is what dragging counts on.
        static Border Slab(Border row, Place place, bool first, bool last)
        {
            double a = first ? 13 : 0, b = last ? 13 : 0;
            row.Margin = new Thickness(3, first ? 3 : 0, 3, last ? 3 : 0);
            if (Flat && !Isle || Deck) return new Border { Tag = place, Child = row }; // is on a card already
            return new Border { Background = Theme.Card, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1, first ? 1 : 0, 1, last ? 1 : 0), CornerRadius = new CornerRadius(a, a, b, b), Tag = place, Child = row };
        }

        void AddRow(ViewSec sec, int index, bool first, bool last)
        {
            var r = sec.Rows[index]; var plug = r.Key.StartsWith("plugin:") ? Plugins.All.FirstOrDefault(p => p.Sec == r.Home) : null;
            if (r.Kind != null && plug != null)
            {
                var dial = Dial(plug, r, listMoves); if (r.Kind == "number") dial.Margin = new Thickness(0, 0, 0, -3);
                sections.Children.Add(Slab(new Border { Child = dial, Padding = new Thickness(8, 6, 8, 7), Background = Brushes.Transparent, ContextMenu = RowMenu(sec, r) }, new Place { Sec = sec, Index = index }, first, last)); return;
            }
            var d = new DockPanel();
            FrameworkElement ic;
            if (r.Icon != null) ic = AppFace(r.App, r.Icon, 16); else ic = Ui.Glyph(r.Glyph, 13, Theme.Sub);
            ic.Width = 16; ic.Margin = new Thickness(0, 0, 9, 0); d.Children.Add(ic);
            Border x = null; TextBlock t = null; string tip; Action close = Closer(sec, r, out tip);
            if (close != null)
            {
                x = Ui.Button("\uE711", tip, close, 20, 10);
                x.Margin = new Thickness(6, -2, -3, -2); x.Visibility = Visibility.Collapsed;
                DockPanel.SetDock(x, Dock.Right); d.Children.Add(x);
            }
            if (r.Time != null) { t = Ui.Text(r.Time, 11, SubInk(r)); if (plug != null) { var said = t; listMoves.Add(new KeyValuePair<Plugin, Action>(plug, () => said.Text = r.Time ?? "")); } t.Margin = new Thickness(6, 0, 0, 0); DockPanel.SetDock(t, Dock.Right); d.Children.Add(t); }
            d.Children.Add(Ui.Text(r.Title, 13, Ink(r), r.Active));
            var b = Ui.Hoverable(d, 10, r.Active ? Theme.Active : null);
            if (x != null)
            {
                Action<bool> over = on => { x.Visibility = on ? Visibility.Visible : Visibility.Collapsed; if (t != null) t.Visibility = on ? Visibility.Collapsed : Visibility.Visible; };
                b.MouseEnter += (s, e) => over(true); b.MouseLeave += (s, e) => over(false);
            }
            b.Padding = new Thickness(8, 7, 8, 8);
            if (r.Peek != IntPtr.Zero && !Store.C.NoPeek) Peekable(b, r); else Ui.Tip(b, r.Title, PlacementMode.Right);
            Draggable(b, new RowDrag { From = sec, Row = r }, () => new DataObject(RowFormat, "1"), DragDropEffects.Move, () => { Shrink.To(r.Peek, b); if (!PutAway(r.Peek, r.Shot, r.Active)) r.Open(); if (!r.Stay) Leave(); });
            b.ContextMenu = RowMenu(sec, r);
            sections.Children.Add(Slab(b, new Place { Sec = sec, Index = index }, first, last));
        }

        // Like the taskbar: one click shows a window, the next one puts it away. The list may be a moment old, so for the pages of a
        // browser the last click here counts more than what the list says. Returns true when there is nothing left to open.
        string lastRow; DateTime lastRowAt;
        bool PutAway(IntPtr h, string row, bool active)
        {
            if (h == IntPtr.Zero) return false;
            double ago = (DateTime.UtcNow - lastRowAt).TotalMilliseconds; bool same = lastRow == row;
            if (same && ago < 300) return true; // a double click is meant as one
            bool tab = row != null && row.StartsWith("t"), mine = lastRow != null && lastRow.StartsWith("t" + h + "|") && ago < 3000;
            lastRow = row; lastRowAt = DateTime.UtcNow;
            IntPtr front = Native.GetForegroundWindow();
            if (front == hwnd) front = scanner.Front; // the panel itself is being typed in
            if (front != h || Native.IsIconic(h) || !Native.IsWindowEnabled(h) || tab && !(mine ? same : active)) return false;
            if (!Scanner.OnScreen(h) || (Native.GetWindowLong(h, -20) & 8) != 0 && (Native.GetWindowLong(h, -16) & 0x20000) == 0) return false; // not to be seen although in front, or a note that always stays on top: show it
            Native.Minimize(h); scanner.Wake(); return true;
        }

        // What the X of a row does, or null when it has none. Files are never deleted.
        Action Closer(ViewSec sec, Row r, out string tip)
        {
            tip = "关闭这个窗口";
            if (r.Window != IntPtr.Zero) return r.Ai ? (Action)null : () => CloseWindow(r);
            tip = "关闭标签页";
            if (r.Close != null) return r.Close;
            bool note = r.Key.StartsWith("note:");
            tip = note ? "从列表移除（不删笔记）" : "移出分组（不删文件）";
            if (!note && (sec.Own == null || !r.Key.StartsWith("file:"))) return null;
            return () =>
            {
                if (sec.Own != null) sec.Own.Items.Remove(r.Key);
                if (note)
                {
                    var d = Store.C.Dismissed;
                    d[r.Key] = File.GetLastWriteTime(r.Key.Substring(5)).Ticks;
                    foreach (string k in d.Keys.Where(k => !File.Exists(k.Substring(5))).ToList()) d.Remove(k);
                }
                Store.Save(); Redraw();
            };
        }

        // A note taken off the list comes back once it has been changed.
        static bool IsDismissed(string key)
        {
            long at;
            return Store.C.Dismissed.TryGetValue(key, out at) && File.GetLastWriteTime(key.Substring(5)).Ticks <= at;
        }

        // Asks the window to close, exactly as its own X does (a bare WM_CLOSE makes some programs skip the question about unsaved work).
        async void CloseWindow(Row r)
        {
            IntPtr h = r.Window;
            if (!Native.IsWindow(h)) return;
            if (!Native.PostMessage(h, 0x112, new IntPtr(0xF060), IntPtr.Zero))
            {
                Held(() => Ui.Say("Windows 不允许 Portside 关闭「" + r.Title + "」，它多半是以管理员身份运行的，请到窗口里关闭。"));
                return;
            }
            for (int i = 0; i < 10; i++)
            {
                await System.Threading.Tasks.Task.Delay(150);
                if (!Native.IsWindow(h) || !Native.IsWindowVisible(h)) return;
                if (Native.IsWindowEnabled(h)) continue;
                Native.Activate(h); Native.SetForegroundWindow(Native.GetLastActivePopup(h)); // it is asking something: show it
                Leave(); return;
            }
        }

        ContextMenu RowMenu(ViewSec sec, Row r)
        {
            var m = Menu();
            if (r.Window != IntPtr.Zero) m.Items.Add(Ui.Item("关闭窗口", () => CloseWindow(r)));
            var d = new RowDrag { From = sec, Row = r };
            m.Items.Add(Ui.Item("移到最前", () => { MoveRow(d, sec, 0); Redraw(); }));
            foreach (var x in views.Where(v => v.Own != null && v != sec))
            {
                var v = x;
                m.Items.Add(Ui.Item("移到「" + v.Title + "」", () => { MoveRow(d, v, int.MaxValue); Redraw(); }));
            }
            if (CanLoosen(sec)) m.Items.Add(Ui.Item("移到「" + Other + "」", () => { MoveRow(d, new ViewSec { Id = Other }, 0); Redraw(); }));
            if (sec.Id == Other && Store.C.LooseRows.Contains(r.Key)) m.Items.Add(Ui.Item("放回「" + r.Home + "」", () => { Store.C.LooseRows.Remove(r.Key); Store.Save(); Redraw(); }));
            if (sec.Own != null) m.Items.Add(Ui.Item("移出分组", () => { sec.Own.Items.Remove(r.Key); Store.Save(); Redraw(); }));
            return m;
        }

        ContextMenu SectionMenu(ViewSec sec)
        {
            var m = Menu();
            if (sec.Own == null)
            {
                if (sec.Id == "Obsidian" && Store.C.Dismissed.Count > 0) m.Items.Add(Ui.Item("找回移除的笔记", () => { Store.C.Dismissed.Clear(); Store.Save(); Redraw(); }));
                if (sec.Id.StartsWith("plugin:")) m.Items.Add(Ui.Item("插件设置…", () => { settingsPage = PluginsAt; settingsScroll = 0; plugOpen = sec.Id.Substring(7); ShowSettings(); }));
                if (CanLoosen(sec)) m.Items.Add(Ui.Item("删除分组（归到「" + Other + "」）", () => Loosen(sec.Id, true)));
                if (!sec.Id.StartsWith("plugin:")) m.Items.Add(Store.C.OneBlock ? Ui.Item("按软件分组", () => OneBlock(false)) : Ui.Item("不分组，合成一整块", () => OneBlock(true)));
                if (sec.Id == Other && !Store.C.OneBlock) foreach (var x in Store.C.Loose.ToList()) { string id = x; m.Items.Add(Ui.Item("恢复分组「" + id + "」", () => Loosen(id, false))); }
                m.Items.Add(Ui.Item("恢复默认顺序", () => { Store.C.Orders.Remove(sec.Id); Store.Save(); Redraw(); }));
                return m;
            }
            m.Items.Add(Ui.Item("重命名…", () => Held(() =>
            {
                var r = Ui.Ask("重命名分组", new[] { "名称" }, new[] { sec.Own.Name });
                if (r != null && r[0].Length > 0) { sec.Own.Name = r[0]; Store.Save(); Redraw(); }
            })));
            m.Items.Add(Ui.Item("删除分组（内容回到原处）", () => { Store.C.Groups.Remove(sec.Own); Store.C.SectionOrder.Remove(sec.Id); Store.Save(); Redraw(); }));
            return m;
        }

        // ---------- dragging ----------

        // What stands in the same column as x.
        List<FrameworkElement> Column(double x)
        {
            var all = sections.Children.OfType<FrameworkElement>().ToList(); if (!Flat) return all;
            var own = all.Where(f => { double l = f.TranslatePoint(new Point(), sections).X - f.Margin.Left; return x >= l - 6 && x < l + f.ActualWidth + 6; }).ToList();
            return own.Count > 0 ? own : all;
        }
        DropSpot FindDrop(Point at)
        {
            double y = at.Y; var items = Column(at.X);
            if (items.Count == 0) return null;
            Func<FrameworkElement, double> top = f => f.TranslatePoint(new Point(), sections).Y;
            var e = items.LastOrDefault(f => top(f) <= y) ?? items[0];
            var p = (Place)e.Tag;
            if (dragItem is SecDrag)
            {
                var own = items.Where(f => ((Place)f.Tag).Sec == p.Sec).ToList();
                double a = top(own[0]), b = top(own.Last()) + own.Last().ActualHeight;
                if (p.Sec.Id == Other && CanLoosen(((SecDrag)dragItem).Sec) && y > a + 14 && y < b - 3) return new DropSpot { Sec = p.Sec, Into = true, Line = a, Tall = b - a };
                bool after = y > (a + b) / 2;
                return new DropSpot { Sec = p.Sec, After = after, Line = after ? b + 3 : a - 6 };
            }
            double t = top(e), h = e.ActualHeight;
            if (p.Index == -1)
                return new DropSpot { Sec = p.Sec, Index = Store.C.Collapsed.Contains(p.Sec.Id) ? int.MaxValue : 0, Line = t + h };
            if (p.Index == int.MaxValue)
                return new DropSpot { Sec = p.Sec, Index = Math.Min(expanded.Contains(p.Sec.Id) ? int.MaxValue : Store.C.Rows, p.Sec.Rows.Count), Line = t - 2 };
            bool below = y > t + h / 2;
            return new DropSpot { Sec = p.Sec, Index = p.Index + (below ? 1 : 0), Line = below ? t + h - 1 : t - 2 };
        }

        DropSpot Allowed(DragEventArgs e)
        {
            var d = FindDrop(e.GetPosition(sections));
            if (d != null && d.Sec.Id == "tiles") return null; // only the groups above them take something
            if (d == null || dragItem is SecDrag) return d;
            var row = dragItem as RowDrag;
            if (row != null) return CanDrop(row, d.Sec) ? d : null;
            return d.Sec.Own != null && e.Data.GetDataPresent(DataFormats.FileDrop) ? d : null; // files from Explorer or the shelf
        }

        void DragOverSections(DragEventArgs e)
        {
            double y = e.GetPosition(sectionScroll).Y;
            if (y < 26) sectionScroll.ScrollToVerticalOffset(sectionScroll.VerticalOffset - 9);
            else if (y > sectionScroll.ActualHeight - 26) sectionScroll.ScrollToVerticalOffset(sectionScroll.VerticalOffset + 9);
            if (DragOverRow(e)) return;
            var d = Allowed(e);
            dropLine.Visibility = d == null ? Visibility.Collapsed : Visibility.Visible;
            if (d == null) { e.Effects = DragDropEffects.None; return; }
            var col = Flat ? Column(e.GetPosition(sections).X)[0] : null; double from = col == null ? 0 : col.TranslatePoint(new Point(), sections).X;
            dropLine.Height = d.Into ? d.Tall + 3 : 3; dropLine.Opacity = d.Into ? 0.16 : 1; dropLine.CornerRadius = new CornerRadius(d.Into ? 13 : 1.5);
            dropLine.Margin = new Thickness(from + 6, Math.Max(0, d.Line), 6 + (col == null ? 0 : Math.Max(0, sections.ActualWidth - from - col.ActualWidth)), 0);
            e.Effects = dragItem is SecDrag || dragItem is RowDrag ? DragDropEffects.Move : DropEffect(e);
        }

        void DropOnSections(DragEventArgs e)
        {
            if (DropOnRow(e)) return;
            var d = Allowed(e);
            if (d == null) return;
            var sec = dragItem as SecDrag; var row = dragItem as RowDrag;
            if (sec != null && d.Into) { string id = sec.Sec.Id; Dispatcher.BeginInvoke(new Action(() => Loosen(id, true))); return; }
            if (sec != null) MoveSection(sec.Sec, d.Sec, d.After);
            else if (row != null) MoveRow(row, d.Sec, d.Index);
            else
            {
                int at = d.Index;
                foreach (string f in (string[])e.Data.GetData(DataFormats.FileDrop))
                {
                    var r = Scanner.FileRow("file:" + f);
                    if (r == null) continue;
                    MoveRow(new RowDrag { Row = r }, d.Sec, at);
                    if (!d.Sec.Rows.Any(x => x.Key == r.Key)) d.Sec.Rows.Insert(Math.Min(at, d.Sec.Rows.Count), r);
                    if (at != int.MaxValue) at++;
                }
            }
            Dispatcher.BeginInvoke(new Action(Redraw));
        }
    }
}
