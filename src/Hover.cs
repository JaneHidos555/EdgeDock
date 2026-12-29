using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace EdgeDock
{
    // The pages change when the mouse rests on their tabs, and the shelf is sorted by dragging: the others make room at once.
    public partial class PanelWindow
    {
        DispatcherTimer restTimer;

        // Only a mouse that has come to rest counts, not one that passes by on its way to something else.
        void RestOn(FrameworkElement b, Func<bool> open, Action go)
        {
            b.MouseEnter += (s, e) =>
            {
                if (restTimer != null) restTimer.Stop(); if (Store.C.IsleClick || open()) return;
                var since = DateTime.UtcNow; Native.POINT was; Native.GetCursorPos(out was);
                var t = restTimer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(30) };
                t.Tick += (x, y) =>
                {
                    if (!b.IsMouseOver || b.Parent == null || !shown || open() || Store.C.IsleClick || Mouse.LeftButton == MouseButtonState.Pressed || Mouse.RightButton == MouseButtonState.Pressed) { t.Stop(); return; }
                    Native.POINT c; Native.GetCursorPos(out c); if (Math.Abs(c.X - was.X) + Math.Abs(c.Y - was.Y) > 3) { was = c; since = DateTime.UtcNow; }
                    if (moving || blending || hold > 0 || dragItem != null || (DateTime.UtcNow - since).TotalMilliseconds < (flyShown ? 230 : 130)) return;
                    t.Stop(); go();
                };
                t.Start();
            };
        }
        // ---------- sorting the shelf ----------

        const string BinFormat = "Portside.Bin"; bool railMoved;
        bool OfShelf { get { return dragItem is ShelfItem || ReferenceEquals(dragItem, BinPart); } }

        // The middle of a group takes a folder in; its rims let it pass by.
        bool IntoGroup(Border b, ShelfItem it, DragEventArgs e)
        {
            if (!it.IsGroup || ReferenceEquals(dragItem, it)) return false; if (!OfShelf) return true;
            var own = dragItem as ShelfItem; if (own == null || own.IsGroup) return false; double y = Part(b, e); return y > 0.25 && y < 0.75;
        }
        static double Part(FrameworkElement b, DragEventArgs e) { var p = e.GetPosition(b); return Lies ? p.X / b.ActualWidth : p.Y / b.ActualHeight; }

        void SortRail(DragEventArgs e)
        {
            var kids = rail.Children; var t = kids.OfType<Border>().FirstOrDefault(x => ReferenceEquals(x.Tag, dragItem)); if (t == null) return; int from = kids.IndexOf(t);
            t.Opacity = 0.45; var p = e.GetPosition(rail); int to = from; double best = double.MaxValue;
            for (int i = 0; i < kids.Count; i++)
            {
                var x = kids[i] as Border; if (x == null) continue; var o = VisualTreeHelper.GetOffset(x); double dx = p.X - o.X - x.ActualWidth / 2, dy = p.Y - o.Y - x.ActualHeight / 2, d = Slender ? dx * dx + dy * dy : Board ? Math.Abs(dx) : Math.Abs(dy);
                if (d < best) { best = d; to = i; }
            }
            if (to == from) return; var other = (Border)kids[to]; var at = VisualTreeHelper.GetOffset(other); var it = other.Tag as ShelfItem; var own = dragItem as ShelfItem;
            if (it != null && it.IsGroup && own != null && !own.IsGroup) { double y = Part(other, e); if (to > from ? y < 0.75 : y > 0.25) return; }
            // Names differ in length there: only when it would lie under the mouse afterwards, or the two would change places back and forth.
            if (Board && (to > from ? p.X < at.X + other.ActualWidth - t.ActualWidth : p.X > at.X + t.ActualWidth)) return;
            var was = kids.OfType<FrameworkElement>().ToDictionary(x => x, x => x.TranslatePoint(new Point(), rail));
            kids.RemoveAt(from); kids.Insert(to, t); rail.UpdateLayout(); railMoved = true;
            foreach (var x in was) { var o = VisualTreeHelper.GetOffset(x.Key); Slide(x.Key, x.Value.X - o.X, x.Value.Y - o.Y); }
        }
        // As it lies now, so it stays.
        void KeepRail()
        {
            railMoved = false; var c = Store.C; var tags = rail.Children.OfType<Border>().Select(x => x.Tag).Where(x => x is ShelfItem || ReferenceEquals(x, BinPart)).ToList();
            var order = tags.OfType<ShelfItem>().Where(x => c.Shelf.Contains(x)).ToList(); order.AddRange(c.Shelf.Where(x => !order.Contains(x)).ToList());
            c.Shelf.Clear(); c.Shelf.AddRange(order); int bin = tags.IndexOf(BinPart); if (bin >= 0) c.BinAt = bin >= order.Count ? -1 : bin;
            SaveShelf();
        }
        // Let go somewhere else: back to how it was.
        void RailBack() { foreach (var x in rail.Children.OfType<Border>()) if (x.Opacity == 0.45) railMoved = true; if (railMoved) { railMoved = false; RebuildRail(); } }
    }
}
