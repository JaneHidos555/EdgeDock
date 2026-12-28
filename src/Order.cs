using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace EdgeDock
{
    // The sites and the programs are put into any order by dragging their icons. The others make room at once.
    public partial class PanelWindow
    {
        class Spot { public object Item; public Action Click; } // Tag of an icon that can be moved
        FrameworkElement gridHeld; Point gridFrom, gridGrip; bool gridPulled; const string GridMark = "grid";

        void Sortable(FrameworkElement tile, Border b, object item, Action click)
        {
            tile.Tag = new Spot { Item = item, Click = click };
            b.MouseLeftButtonDown += (s, e) => { e.Handled = true; gridHeld = tile; gridFrom = e.GetPosition(grid); gridGrip = e.GetPosition(tile); gridPulled = false; dragItem = GridMark; grid.CaptureMouse(); };
        }

        // Called once for every new grid. The grid itself holds the mouse: an icon would lose it when it changes its place.
        void WatchGrid()
        {
            var g = grid;
            g.MouseMove += (s, e) =>
            {
                if (gridHeld == null || g != grid || !g.IsMouseCaptured) return; var p = e.GetPosition(g);
                if (!gridPulled) { if (Math.Abs(p.X - gridFrom.X) < 6 && Math.Abs(p.Y - gridFrom.Y) < 6) return; gridPulled = true; held++; EndPeek(); Panel.SetZIndex(gridHeld, 9); gridHeld.Opacity = 0.85; }
                Carry(p);
            };
            g.MouseLeftButtonUp += (s, e) =>
            {
                if (gridHeld == null) return; e.Handled = true; var t = gridHeld; bool pulled = gridPulled, over = new Rect(t.RenderSize).Contains(e.GetPosition(t)); g.ReleaseMouseCapture();
                if (!pulled && over) ((Spot)t.Tag).Click();
            };
            g.LostMouseCapture += (s, e) => DropGrid(g);
        }

        void DropGrid(WrapPanel g)
        {
            var t = gridHeld; if (t == null) return; gridHeld = null; if ((dragItem as string) == GridMark) dragItem = null; if (!gridPulled) return;
            gridPulled = false; held--; t.Opacity = 1; Panel.SetZIndex(t, 0); t.RenderTransform = null;
            var all = g.Children.OfType<FrameworkElement>().Select(x => x.Tag as Spot).Where(x => x != null).Select(x => x.Item).ToList();
            var apps = all.OfType<AppItem>().ToList(); var sites = all.OfType<SiteItem>().ToList(); var c = Store.C;
            // Whatever is not shown just now keeps its place at the end.
            if (apps.Count > 0) c.Apps = apps.Concat(c.Apps.Where(x => !apps.Contains(x))).ToList(); if (sites.Count > 0) c.Sites = sites.Concat(c.Sites.Where(x => !sites.Contains(x))).ToList();
            var keys = all.Where(x => !(x is SiteItem)).Select(x => x is AppItem ? ((AppItem)x).Key : (string)x).ToList();
            if (keys.Count > 0 && !(t.Tag is Spot && ((Spot)t.Tag).Item is SiteItem))
            {
                // One that is closed just now stays behind the one it stood behind.
                var old = c.AppOrder; for (int i = 0; i < old.Count; i++) if (!keys.Contains(old[i])) keys.Insert(i == 0 ? 0 : keys.IndexOf(old[i - 1]) + 1, old[i]);
                c.AppOrder = keys.Take(300).ToList();
            }
            Store.Save(); signature = null; Apply(snap);
        }

        void Carry(Point p)
        {
            var t = gridHeld; var kids = grid.Children; int from = kids.IndexOf(t); if (from < 0) return;
            double w = grid.ItemWidth, h = t.ActualHeight; int across = Math.Max(1, (int)Math.Floor(grid.ActualWidth / w + 0.01));
            // Only among its own kind: sites with sites, programs with programs.
            bool site = ((Spot)t.Tag).Item is SiteItem; int first = -1, last = -1;
            for (int i = 0; i < kids.Count; i++) { var s = ((FrameworkElement)kids[i]).Tag as Spot; if (s == null || s.Item is SiteItem != site) continue; if (first < 0) first = i; last = i; }
            int to = Math.Max(0, (int)Math.Floor(p.Y / h)) * across + Math.Max(0, Math.Min(across - 1, (int)Math.Floor(p.X / w))); to = Math.Max(first, Math.Min(last, to));
            if (to != from)
            {
                var was = kids.OfType<FrameworkElement>().ToDictionary(x => x, x => x.TranslatePoint(new Point(), grid));
                kids.RemoveAt(from); kids.Insert(to, t); grid.UpdateLayout();
                foreach (var x in was) { if (x.Key == t) continue; var o = VisualTreeHelper.GetOffset(x.Key); Slide(x.Key, x.Value.X - o.X, x.Value.Y - o.Y); }
            }
            var at = VisualTreeHelper.GetOffset(t); t.RenderTransform = new TranslateTransform(p.X - gridGrip.X - at.X, p.Y - gridGrip.Y - at.Y);
        }

        void Slide(FrameworkElement e, double x, double y)
        {
            if (Math.Abs(x) < 0.5 && Math.Abs(y) < 0.5) return; if (!Moves) { e.RenderTransform = null; return; }
            var t = new TranslateTransform(x, y); e.RenderTransform = t; var ease = new CubicEase { EasingMode = EasingMode.EaseOut }; var time = TimeSpan.FromMilliseconds(130);
            t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, 0, time) { EasingFunction = ease }); t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, 0, time) { EasingFunction = ease });
        }

        void ShowDesktop()
        {
            try { dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); shell.ToggleDesktop(); } catch (System.Runtime.InteropServices.COMException e) { Util.Log(e); }
            Leave();
        }
    }
}
