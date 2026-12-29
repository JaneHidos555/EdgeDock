using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace EdgeDock
{
    // The cards around the panel: things to do, the memo, and the plugins that have a card of their own. They stand beside the panel,
    // above it or below it; with the panel at the top or bottom, on its right or left. With Ctrl held they are pulled to another place.
    public partial class PanelWindow
    {
        Grid dockLayer; double roomUp, roomDown, dockWide; // what the cards above and below take from the panel, gaps included
        static string Lay { get { return Flat ? "f:" : "s:"; } } // both ways to stand have places of their own
        static int ZoneOf(string key, int own) { int z; return Pole ? 0 : Store.C.CardAt.TryGetValue(Lay + key, out z) && z >= 0 && z <= (Flat ? 1 : 2) ? z : own; }
        static bool HandPlaced { get { return !Pole && new[] { "note0", "note1", "note2" }.Any(k => Store.C.CardAt.ContainsKey(Lay + k)); } }
        IEnumerable<NoteCard> Docks { get { return noteViews.Where(v => v.Card != null); } }
        static int Rank(NoteCard v)
        {
            var o = Store.C.CardOrder; int n = v.What == 2 ? Math.Min((uint)o.IndexOf("note0") < 9999 ? o.IndexOf("note0") : 9999, (uint)o.IndexOf("note1") < 9999 ? o.IndexOf("note1") : 9999) : o.IndexOf(v.Key);
            return n >= 0 && n < 9999 ? n : 10000 + (v.Plug == null ? v.What : 10 + Plugins.All.IndexOf(v.Plug));
        }

        // Built anew together with the panel.
        void FloatNotes(Grid root)
        {
            root.Children.Add(dockLayer = new Grid());
            if (NoteAt >= 0 && NoteAt <= NoteBoth)
            {
                int own0 = NoteAt == NoteBoth ? 1 : NoteAt, own1 = NoteAt == NoteBoth ? 2 : NoteAt, z;
                bool one = !Pole && Store.C.CardAt.TryGetValue(Lay + "note2", out z) || !HandPlaced && own0 == own1 && (own0 != 0 || Flat);
                if (one) { int at = ZoneOf("note2", own0); Float(View(2, at != 0 && !Flat), "note2", at); }
                else { int a = ZoneOf("note0", own0), b = ZoneOf("note1", own1); Float(View(0, a != 0 && !Flat), "note0", a); Float(View(1, b != 0 && !Flat), "note1", b); }
            }
            Bands();
        }
        void Float(NoteCard v, string key, int zone)
        {
            bool band = zone != 0 && !Flat; v.Key = key; v.Zone = v.Eff = zone;
            v.Card = new Border { CornerRadius = new CornerRadius(Store.C.Radius), Background = Theme.Panel, BorderBrush = Theme.Line, BorderThickness = new Thickness(1), HorizontalAlignment = Along, VerticalAlignment = VerticalAlignment.Top, Width = NoteWide, Height = 164, Tag = "notecard" + v.What, Visibility = Visibility.Collapsed };
            v.Shade = Shadow(v.Card); v.Shade.VerticalAlignment = VerticalAlignment.Top; RenderOptions.SetBitmapScalingMode(v.Root, BitmapScalingMode.Linear); dockLayer.Children.Add(v.Shade); dockLayer.Children.Add(v.Card);
            // Edges to pull at: the ones that are free.
            var g = new Grid(); g.Children.Add(new Border { Child = v.Root, Background = Theme.Sheet, CornerRadius = new CornerRadius(Math.Max(0, Store.C.Radius - 1)) }); v.Card.Child = g; int side = band ? 0 : Flat ? zone == 1 ? -1 : 1 : Dir, end = band ? zone == 2 ? 1 : -1 : Side == AtBottom ? -1 : 1;
            if (side != 0) g.Children.Add(NoteGrip(v, side, 0));
            if (v.Plug == null) { g.Children.Add(NoteGrip(v, 0, end)); if (band) g.Children.Add(NoteGrip(v, 0, -end)); /* towards the panel too: at the edge of the screen there is no way out */ if (side != 0) g.Children.Add(NoteGrip(v, side, end)); }
            Pullable(v);
        }

        // ---------- plugins ----------

        void DrawDocks()
        {
            if (dockLayer == null) return; var want = PlugsAt("dock").Where(p => p.Rows.Count > 0).ToList();
            foreach (var v in noteViews.Where(x => x.Plug != null && !want.Contains(x.Plug)).ToList()) { if (dockHeld == v) v.Card.ReleaseMouseCapture(); dockLayer.Children.Remove(v.Card); dockLayer.Children.Remove(v.Shade); noteViews.Remove(v); }
            foreach (var p in want)
            {
                var v = noteViews.FirstOrDefault(x => x.Plug == p); if (v == null) { v = new NoteCard { What = 3, Plug = p, Root = new Border { Padding = new Thickness(11, 10, 10, 11), Background = Brushes.Transparent } }; noteViews.Add(v); Float(v, p.Sec, ZoneOf(p.Sec, 0)); }
                double w = v.Zone != 0 && !Flat ? PanelW : NoteWide; var made = PlugCard(p, w - 23); var inner = made.Child; made.Child = null; ((Border)v.Root).Child = inner; v.Card.ContextMenu = PlugMenu(p);
                v.Need = Tall(v, 60, w);
            }
            double was = roomUp + roomDown; Bands(); if (panel == null || panel.Child == null || panelShadow == null) return;
            if (Math.Abs(was - roomUp - roomDown) >= 1) { Sizes(Here0); if (shown && !moving) Glaze(); else PlaceNotes(); } else PlaceNotes();
        }

        // ---------- where they are ----------

        // Above and below the panel there is only so much room. What does not fit goes beside it.
        void Bands()
        {
            double up = 0, down = 0, left = NoteFree;
            foreach (var v in Docks.OrderBy(Rank))
            {
                v.Eff = v.Zone; if (v.Zone == 0 || Flat || Pole) continue;
                double h = v.Plug != null ? v.Need : Pulled(v.What == 1 ? Store.C.NoteHeight2 : Store.C.NoteHeight, v.What == 2 ? 164 : 146, NoteLow, NoteTop);
                if (h > left) { if (v.Plug == null && left >= NoteLow) h = left; else { v.Eff = 0; continue; } }
                v.High = Math.Round(h); left -= h + Gap; if (v.Zone == 1) up += v.High + Gap; else down += v.High + Gap;
            }
            roomUp = up; roomDown = down;
        }
        double NoteRoom { get { return roomUp + roomDown; } }
        double NoteLower(double low)
        {
            if (roomUp + roomDown == 0) return low; double slack = (area.Height / K - PanelHeight(area)) / 2 - Gap;
            if (roomUp > 0) low = Math.Max(low, roomUp - slack); if (roomDown > 0) low = Math.Min(low, slack - roomDown); return low;
        }

        void PlaceNotes()
        {
            if (dockHeld != null || panel == null || panel.Child == null || double.IsNaN(panel.Height)) return; var all = Docks.OrderBy(Rank).ToList(); if (all.Count == 0) { dockWide = 0; return; }
            double W = Width / Zoom, A = Here0.Height / K, high = panel.Height, top = Side == AtTop ? Gap : Side == AtBottom ? A - Gap - high : Pole ? PoleTop(high) : (A - high) / 2 + Lower;
            Predicate<NoteCard> away = v => alone || v.Plug != null && Slender && isle == "" || v.Eff == 0 && !Flat && flyShown; // a page takes the place beside the panel; around a small island there is nothing yet
            foreach (var v in all.Where(x => away(x))) v.Card.Visibility = Visibility.Collapsed; all.RemoveAll(away);
            if (Flat) { PlaceFlat(all, W, A, high); return; }

            double y = top - roomUp; foreach (var v in all.Where(x => x.Eff == 1)) { PutNote(v, Gap, y, PanelW, v.High); y += v.High + Gap; }
            y = top + high + Gap; foreach (var v in all.Where(x => x.Eff == 2)) { PutNote(v, Gap, y, PanelW, v.High); y += v.High + Gap; }
            // One below the other, as high as what is on them.
            var l = all.Where(x => x.Eff == 0).ToList(); if (l.Count == 0) { dockWide = 0; return; }
            double most = Math.Min(Math.Max(high, 440), A - 2 * Gap); var memo = l.FirstOrDefault(x => x.What == 1); double under = 0;
            if (memo != null) under = (memo.High = Pulled(Store.C.NoteHeight2, Math.Min(230, Tall(memo, 96)), NoteLow, NoteTop)) + Gap;
            foreach (var v in l) if (v.Plug != null) v.High = Math.Min(v.Need, A - 2 * Gap); else if (v.What != 1) v.High = Math.Min(A - 2 * Gap - under, Pulled(Store.C.NoteHeight, Math.Min(Math.Max(NoteLow, most - under), Tall(v, v.What == 2 ? 164 : 120)), NoteLow, NoteTop));
            var cols = Columns(l, A - 2 * Gap); double need = 2 * Gap + PanelW + cols.Count * (NoteWide + Gap) + 24; if (Math.Abs(need - dockWide) >= 1) { dockWide = need; if (Width / Zoom < need) Widen(Width / Zoom); }
            for (int c = 0; c < cols.Count; c++)
            {
                y = Math.Max(Gap, Math.Min(top, A - Gap - High(cols[c]))); foreach (var v in cols[c]) { PutNote(v, 2 * Gap + PanelW + c * (NoteWide + Gap), y, NoteWide, v.High); y += v.High + Gap; }
            }
        }
        static double High(List<NoteCard> l) { return l.Sum(v => v.High) + (l.Count - 1) * Gap; }
        static List<List<NoteCard>> Columns(List<NoteCard> l, double most)
        {
            var res = new List<List<NoteCard>>(); foreach (var v in l) { if (res.Count == 0 || High(res.Last()) + Gap + v.High > most) res.Add(new List<NoteCard>()); res.Last().Add(v); } return res;
        }
        // The panel lies at the top or bottom: columns on its right and left, from the edge of the screen on.
        void PlaceFlat(List<NoteCard> all, double W, double A, double high)
        {
            double w = NoteWide, left = FlatAt - Gap - w, right = FlatAt + PanelW + Gap; bool l = left >= Gap, r = right + w <= W - Gap, under = !l && !r;
            foreach (var v in all) v.High = v.Plug != null ? v.Need : Math.Min(A - 2 * Gap, Pulled(v.What == 1 ? Store.C.NoteHeight2 : Store.C.NoteHeight, Isle ? Math.Max(200, high) : high, NoteLow, NoteTop));
            for (int side = 0; side < 2; side++)
            {
                var some = all.Where(v => under ? side == 0 : (v.Eff == 1 ? l : !r) == (side == 1)).ToList(); if (some.Count == 0) continue; if (under && flyShown) { foreach (var v in some) v.Card.Visibility = Visibility.Collapsed; continue; }
                double x = under ? FlatAt + (PanelW - w) / 2 : side == 1 ? left : right, inn = under ? 2 * Gap + high : Gap;
                foreach (var col in Columns(some, A - inn - Gap))
                {
                    bool fits = x >= Gap && x + w <= W - Gap; double y = Side == AtTop ? inn : A - inn - High(col);
                    foreach (var v in col) { if (fits) PutNote(v, x, y, w, v.High); else v.Card.Visibility = Visibility.Collapsed; y += v.High + Gap; } x += side == 1 ? -(w + Gap) : w + Gap;
                }
            }
        }

        // ---------- pulled by hand ----------

        NoteCard dockHeld; bool dockPulled; Border dockMark; int dockZone, dockIndex;
        void Pullable(NoteCard v)
        {
            Native.POINT from = new Native.POINT(); var b = v.Card;
            b.PreviewMouseLeftButtonDown += (s, e) =>
            {
                bool ctrl = Keyboard.Modifiers == ModifierKeys.Control || Native.GetAsyncKeyState(0x11) < 0 && Native.GetAsyncKeyState(0x10) >= 0; if (!ctrl || moving || !shown || dockHeld != null) return;
                e.Handled = true; Native.GetCursorPos(out from); dockHeld = v; dockPulled = false; held++; Mouse.OverrideCursor = Cursors.SizeAll; if (!b.CaptureMouse()) Drop(v);
            };
            b.PreviewMouseMove += (s, e) =>
            {
                if (dockHeld != v) return; e.Handled = true; Native.POINT c; Native.GetCursorPos(out c); double dx = (c.X - from.X) / K, dy = (c.Y - from.Y) / K;
                if (!dockPulled) { if (Math.Abs(dx) + Math.Abs(dy) < 5) return; dockPulled = true; Panel.SetZIndex(dockLayer, 50); Panel.SetZIndex(v.Shade, 8); Panel.SetZIndex(b, 9); b.Opacity = 0.92; }
                b.RenderTransform = v.Shade.RenderTransform = new TranslateTransform(dx, dy); Aim(v, c);
            };
            b.PreviewMouseLeftButtonUp += (s, e) => { if (dockHeld != v) return; e.Handled = true; b.ReleaseMouseCapture(); };
            b.LostMouseCapture += (s, e) => { if (dockHeld == v && !b.IsMouseCaptured) Drop(v); };
        }
        // Shows with a line where it would go.
        void Aim(NoteCard v, Native.POINT c)
        {
            var root = dockLayer; var p = root.PointFromScreen(new Point(c.X, c.Y)); var at = panel.TranslatePoint(new Point(0, 0), root); double r = at.X + panel.ActualWidth, low = at.Y + panel.ActualHeight, w = Flat ? NoteWide : PanelW;
            int zone = Pole ? 0 : Flat ? p.X < (at.X + r) / 2 ? 1 : 0 : (OnRight ? p.X < at.X : p.X > r) ? 0 : p.Y < (at.Y + low) / 2 ? 1 : 2;
            var l = Docks.Where(x => x != v && x.Eff == zone && x.Card.Visibility == Visibility.Visible).OrderBy(Rank).ToList(); var tops = l.Select(x => x.Card.TranslatePoint(new Point(0, 0), root)).ToList();
            int i = 0; while (i < l.Count && p.Y > tops[i].Y + l[i].Card.ActualHeight / 2) i++;
            double x0, y0; if (l.Count > 0) { int k = Math.Min(i, l.Count - 1); x0 = tops[k].X; w = l[k].Card.ActualWidth; y0 = i < l.Count ? tops[i].Y - Gap / 2.0 - 2 : tops[k].Y + l[k].Card.ActualHeight + Gap / 2.0 - 2; }
            else if (Flat) { x0 = zone == 1 ? at.X - Gap - w : r + Gap; y0 = Side == AtTop ? at.Y : low - 4; }
            else if (zone == 0) { w = NoteWide; x0 = OnRight ? at.X - Gap - w : r + Gap; y0 = Math.Max(Gap, at.Y); }
            else { x0 = at.X; y0 = zone == 1 ? at.Y - Gap / 2.0 - 2 : low + Gap / 2.0 - 2; }
            dockZone = zone; dockIndex = i; if (dockMark == null) { dockMark = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Theme.Accent, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Tag = "dockmark" }; root.Children.Add(dockMark); }
            dockMark.Width = Math.Max(20, w - 16); dockMark.Margin = new Thickness(x0 + 8, Math.Max(1, y0), 0, 0);
        }
        void Drop(NoteCard v)
        {
            bool went = dockPulled; dockHeld = null; dockPulled = false; held--; Mouse.OverrideCursor = null; if (dockMark != null) { var p = dockMark.Parent as Panel; if (p != null) p.Children.Remove(dockMark); dockMark = null; }
            if (went) MoveCard(v, dockZone, dockIndex);
        }
        void MoveCard(NoteCard v, int zone, int index)
        {
            var c = Store.C; var l = Docks.Where(x => x != v && x.Eff == zone).OrderBy(Rank).ToList(); l.Insert(Math.Max(0, Math.Min(l.Count, index)), v);
            var keys = l.SelectMany(x => x.What == 2 ? new[] { "note0", "note1" } : new[] { x.Key }).ToList(); c.CardOrder.RemoveAll(keys.Contains); c.CardOrder.AddRange(keys);
            // The other sheet stays where it is now, also when only one of the two was moved.
            if (v.Plug == null) foreach (var x in Docks.Where(y => y.Plug == null)) c.CardAt[Lay + x.Key] = x.Zone;
            if (!Pole) c.CardAt[Lay + v.Key] = zone; Store.Save(); Dispatcher.BeginInvoke(new Action(Relayout));
        }
        // The same without pulling.
        MenuItem DockMenu(Plugin p)
        {
            var to = new MenuItem { Header = "移到面板的" }; var names = Flat ? new[] { "右边", "左边" } : new[] { "旁边", "上面", "下面" }; var v = noteViews.FirstOrDefault(x => x.Plug == p); if (v == null || Pole) return null;
            for (int k = 0; k < names.Length; k++) { int i = k; to.Items.Add(Ui.Item(names[i], () => MoveCard(v, i, 999), v.Zone == i)); } return to;
        }
    }
}
