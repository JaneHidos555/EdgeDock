using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace EdgeDock
{
    public class Todo { public string Text; public bool Done; }
    public class NoteBook { public List<Todo> Todos = new List<Todo>(); public string Memo = ""; }
    public class NoteInput : TextBox { }

    // Kept in a file of its own: things to do, and one sheet to write on.
    public static class NoteStore
    {
        static NoteBook book; static string FilePath { get { return Path.Combine(Store.Dir, "notes.json"); } }
        public static NoteBook Book
        {
            get
            {
                if (book != null) return book;
                book = Store.Read<NoteBook>(FilePath) ?? new NoteBook(); book.Todos = (book.Todos ?? new List<Todo>()).Where(t => t != null && !string.IsNullOrEmpty(t.Text)).ToList(); book.Memo = book.Memo ?? ""; return book;
            }
        }
        public static void Save() { Store.Write(FilePath, Book); }
    }

    // Things to do and a memo, on small cards that float beside the panel, above it or below it; or on a page of their own,
    // or as one line under the time. In the island they are one of its parts.
    public partial class PanelWindow
    {
        public const int NoteBeside = 0, NoteAbove = 1, NoteBelow = 2, NoteBoth = 3, NotePage = 4, NoteUnder = 5;
        // The place as it can be had with the present look; -1: not wanted.
        public static int NoteAt
        {
            get
            {
                if (!Store.C.Notes || Store.C.Light) return -1; int p = Store.C.NotePlace < 0 || Store.C.NotePlace > 5 ? NoteAbove : Store.C.NotePlace;
                return p == NoteUnder && (Flat || Pole) ? NotePage : Pole && p < NotePage ? NoteBeside : Flat && p < NotePage ? p == NoteAbove ? NoteAbove : NoteBeside : p;
            }
        }
        static bool NoteStacked { get { return !Flat && !Pole && (NoteAt == NoteAbove || NoteAt == NoteBelow || NoteAt == NoteBoth); } }
        // Their sizes, as pulled by the user or left to the program.
        const int NoteLow = 104, NoteTop = 520, NoteThin = 200, NoteBroad = 420;
        static double Pulled(int v, double own, int low, int top) { return v > 0 ? Math.Max(low, Math.Min(top, v)) : own; }
        static double NoteWide { get { return Pulled(Store.C.NoteWidth, 252, NoteThin, NoteBroad); } }
        double NoteFree { get { return Math.Max(180, Here0.Height / K - 40 - 2 * Gap - 484); } } // the panel keeps something for itself
        double BandUp { get { return NoteAt == NoteBelow ? 0 : Math.Min(Pulled(Store.C.NoteHeight, NoteAt == NoteBoth ? 146 : 164, NoteLow, NoteTop), NoteFree - (NoteAt == NoteBoth ? 90 : 0)); } }
        double BandDown { get { return NoteAt == NoteAbove ? 0 : NoteAt == NoteBoth ? Math.Min(Pulled(Store.C.NoteHeight2, 146, NoteLow, NoteTop), NoteFree - BandUp) : Math.Min(Pulled(Store.C.NoteHeight, 164, NoteLow, NoteTop), NoteFree); } }
        // What the panel leaves free for them.
        double NoteRoom { get { return !NoteStacked ? 0 : BandUp + BandDown + (NoteAt == NoteBoth ? 2 : 1) * Gap; } }
        double NoteLower(double low)
        {
            if (!NoteStacked) return low; double slack = (area.Height / K - PanelHeight(area)) / 2 - Gap;
            if (NoteAt != NoteBelow) low = Math.Max(low, BandUp + Gap - slack);
            if (NoteAt != NoteAbove) low = Math.Min(low, slack - BandDown - Gap); return low;
        }

        class NoteCard
        {
            public DockPanel Body; public Action Put;
            public int What; public bool Wide, Folds; public Border Card; public FrameworkElement Shade, Root, Add, Memo; public Panel Head; public StackPanel List; public ScrollViewer Scroll; public NoteInput Box; public TextBlock Count; public string Seen; public object Behind; public double X = double.NaN;
        }
        readonly List<NoteCard> noteViews = new List<NoteCard>(); string noteDraft = ""; bool noteDone, notesOpen; DispatcherTimer noteSaver;
        static Brush NoteRed { get { return Theme.Dark ? noteRedDark : noteRed; } }
        static Brush Paint(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        static readonly Brush noteRed = Paint(Color.FromRgb(0xE2, 0x4F, 0x38)), noteRedDark = Paint(Color.FromRgb(0xFF, 0x7B, 0x62));

        static Brush NoteFaint { get { return Paint(Theme.Dark ? Color.FromArgb(120, 255, 255, 255) : Color.FromArgb(105, 40, 45, 60)); } }
        static Brush NoteHair { get { return Paint(Theme.Dark ? Color.FromArgb(26, 255, 255, 255) : Color.FromArgb(24, 30, 35, 50)); } }

        bool NoteTyping
        {
            get
            {
                var b = Keyboard.FocusedElement as NoteInput; if (b == null) return false;
                return Native.GetForegroundWindow() == hwnd && (DateTime.UtcNow - wrote).TotalSeconds < (b.Text.Length > 0 && !b.AcceptsReturn ? 30 : 6);
            }
        }
        bool NoteHit(Native.POINT c) { return noteViews.Any(v => v.Card != null && v.Card.Visibility == Visibility.Visible && Hit(v.Card, c)); }

        // ---------- where they are ----------

        // Built anew together with the panel.
        void FloatNotes(Grid root)
        {
            if (NoteAt < 0 || NoteAt > NoteBoth) return;
            if (NoteStacked && NoteAt != NoteBoth || Flat) { var v = View(2, !Flat); Float(v, root); }
            else { Float(View(0, NoteStacked), root); Float(View(1, NoteStacked), root); }
        }
        void Float(NoteCard v, Grid root)
        {
            v.Card = new Border { CornerRadius = new CornerRadius(Store.C.Radius), Background = Theme.Panel, BorderBrush = Theme.Line, BorderThickness = new Thickness(1), HorizontalAlignment = Along, VerticalAlignment = VerticalAlignment.Top, Width = NoteWide, Height = 164, Child = new Border { Child = v.Root, Background = Theme.Card, CornerRadius = new CornerRadius(Math.Max(0, Store.C.Radius - 1)) }, Tag = "notecard" + v.What };
            v.Shade = Shadow(v.Card); v.Shade.VerticalAlignment = VerticalAlignment.Top; RenderOptions.SetBitmapScalingMode(v.Root, BitmapScalingMode.Linear); root.Children.Add(v.Shade); root.Children.Add(v.Card);
            // Edges to pull at: the ones that are free.
            var inner = v.Card.Child; v.Card.Child = null; var g = new Grid(); g.Children.Add(inner); v.Card.Child = g; int side = NoteStacked ? 0 : Flat ? NoteAt == NoteAbove ? -1 : 1 : Dir, end = NoteStacked ? NoteAt == NoteBelow || v.What == 1 ? 1 : -1 : Side == AtBottom ? -1 : 1;
            if (side != 0) { g.Children.Add(NoteGrip(v, side, 0)); } g.Children.Add(NoteGrip(v, 0, end)); if (NoteStacked) g.Children.Add(NoteGrip(v, 0, -end)); /* towards the panel too: at the edge of the screen there is no way out */ if (side != 0) g.Children.Add(NoteGrip(v, side, end));
        }
        FrameworkElement NoteGrip(NoteCard v, int dx, int dy)
        {
            bool corner = dx != 0 && dy != 0, second = v.What == 1; var mark = new Border { Background = Theme.Track, CornerRadius = new CornerRadius(2), Width = dx != 0 ? 4 : 44, Height = dx != 0 ? 44 : 4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            var b = new Border { Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), Child = corner ? null : mark, Tag = "notegrip" + dx + dy, Cursor = corner ? dx == dy ? Cursors.SizeNWSE : Cursors.SizeNESW : dx != 0 ? Cursors.SizeWE : Cursors.SizeNS,
                HorizontalAlignment = dx < 0 ? HorizontalAlignment.Left : dx > 0 ? HorizontalAlignment.Right : HorizontalAlignment.Stretch, VerticalAlignment = dy < 0 ? VerticalAlignment.Top : dy > 0 ? VerticalAlignment.Bottom : VerticalAlignment.Stretch };
            if (dx != 0) b.Width = corner ? 14 : 7; if (dy != 0) b.Height = corner ? 14 : 7; Native.POINT from = new Native.POINT(); double w0 = 0, h0 = 0; bool on = false, moved = false; var c = Store.C;
            b.MouseEnter += (s, e) => mark.Visibility = Visibility.Visible; b.MouseLeave += (s, e) => { if (!on) mark.Visibility = Visibility.Collapsed; };
            b.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true; if (e.ClickCount == 2) { if (dx != 0) c.NoteWidth = 0; if (dy != 0) { if (second) c.NoteHeight2 = 0; else c.NoteHeight = 0; } Store.Save(); Relayout(); return; }
                Native.GetCursorPos(out from); w0 = v.Card.Width; h0 = v.Card.Height; on = true; moved = false; held++; b.CaptureMouse();
            };
            b.MouseMove += (s, e) =>
            {
                if (!on) return; Native.POINT m; Native.GetCursorPos(out m); if (!moved && Math.Abs(m.X - from.X) + Math.Abs(m.Y - from.Y) < 3) return; moved = true;
                if (dx != 0) c.NoteWidth = (int)Math.Round(Math.Max(NoteThin, Math.Min(NoteBroad, w0 + dx * (m.X - from.X) / K)));
                if (dy != 0) { int h = (int)Math.Round(Math.Max(NoteLow, Math.Min(NoteTop, h0 + dy * (m.Y - from.Y) / K))); if (second) c.NoteHeight2 = h; else c.NoteHeight = h; }
                if (NoteStacked) { Sizes(area); Glaze(); } else PlaceNotes();
            };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; b.ReleaseMouseCapture(); };
            b.LostMouseCapture += (s, e) => { if (!on) return; on = false; held--; if (!moved) return; Store.Save(); Dispatcher.BeginInvoke(new Action(Relayout)); }; return b;
        }

        void PlaceNotes()
        {
            var all = noteViews.Where(v => v.Card != null).ToList(); if (all.Count == 0 || panel == null || panel.Child == null) return;
            double W = Width / Zoom, A = Here0.Height / K, high = panel.Height, top = Side == AtTop ? Gap : Side == AtBottom ? A - Gap - high : (A - high) / 2 + Lower;
            bool away = alone || NoteAt == NoteBeside && !Flat && flyShown; // a page takes the place beside the panel
            if (away) { foreach (var v in all) v.Card.Visibility = Visibility.Collapsed; return; }
            if (NoteStacked)
            {
                if (NoteAt == NoteBelow) PutNote(all[0], Gap, top + high + Gap, PanelW, BandDown); else PutNote(all[0], Gap, top - Gap - BandUp, PanelW, BandUp);
                if (all.Count > 1) PutNote(all[1], Gap, top + high + Gap, PanelW, BandDown); return;
            }
            if (Flat)
            {
                double w = NoteWide, left = FlatAt - Gap - w, right = FlatAt + PanelW + Gap, h = Math.Min(A - 2 * Gap, Pulled(Store.C.NoteHeight, Isle ? Math.Max(200, high) : high, NoteLow, NoteTop)); bool l = left >= Gap, r = right + w <= W - Gap, under = !l && !r;
                if (under && flyShown) { all[0].Card.Visibility = Visibility.Collapsed; return; }
                double x = under ? FlatAt + (PanelW - w) / 2 : NoteAt == NoteAbove ? l ? left : right : r ? right : left, inn = under ? 2 * Gap + high : Gap;
                PutNote(all[0], x, Side == AtTop ? inn : A - inn - h, w, h); return;
            }
            // Two cards one below the other, as high as what is on them.
            double most = Math.Min(Math.Max(high, 440), A - 2 * Gap), memo = Pulled(Store.C.NoteHeight2, Math.Min(230, Tall(all[1], 96)), NoteLow, NoteTop), todo = Math.Min(A - 3 * Gap - memo, Pulled(Store.C.NoteHeight, Math.Min(Math.Max(NoteLow, most - Gap - memo), Tall(all[0], 120)), NoteLow, NoteTop)), y = Math.Max(Gap, Math.Min(top, A - Gap - todo - Gap - memo));
            PutNote(all[0], 2 * Gap + PanelW, y, NoteWide, todo); PutNote(all[1], 2 * Gap + PanelW, y + todo + Gap, NoteWide, memo);
        }
        static double Tall(NoteCard v, double least) { v.Root.InvalidateMeasure(); v.Root.Measure(new Size(NoteWide - 2, 4000)); double h = v.Root.DesiredSize.Height + 2; v.Root.InvalidateMeasure(); return Math.Max(least, Math.Ceiling(h)); }

        void PutNote(NoteCard v, double x, double y, double w, double h)
        {
            x = Math.Round(x); y = Math.Round(y); h = Math.Round(h); var b = v.Card; bool fresh = b.Visibility != Visibility.Visible; double was = v.X; v.X = x;
            b.Width = w; b.Height = h; v.Shade.Width = w + 48; b.Margin = OnRight ? new Thickness(0, y, x, 0) : new Thickness(x, y, 0, 0); v.Shade.Margin = OnRight ? new Thickness(0, y - 24, x - 24, 0) : new Thickness(x - 24, y - 24, 0, 0);
            b.Visibility = Visibility.Visible; bool on = Theme.Glass && backdrop != null; string key = x + "|" + y + "|" + w + "|" + h + "|" + Width;
            if (key != v.Seen || v.Behind != (object)backdrop)
            {
                v.Seen = key; v.Behind = backdrop; b.BorderThickness = new Thickness(on ? 0 : 1);
                b.Background = on ? backdrop.Render((OnRight ? Width / Zoom - x - w : x) * K, y * K, (int)(w * K), (int)(h * K), Store.C.Radius * K, K, Theme.Dark, Store.C.Style == 2, Store.C.GlassOpacity / 100.0, Store.C.Back.Length > 0 ? Theme.Back : (Color?)null) : Theme.Panel;
            }
            if (!Moves || !shown || moving || !IsVisible) return;
            var time = TimeSpan.FromMilliseconds(Ms(fresh ? 180 : 300));
            foreach (var e in new FrameworkElement[] { v.Shade, b })
                if (fresh) e.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, time) { FillBehavior = FillBehavior.Stop });
                else if (Slender && Math.Abs(was - x) >= 1)
                {
                    // Keeps to the side of the island while that grows.
                    var t = new TranslateTransform(); e.RenderTransform = t; t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation((was - x) * Dir, 0, time) { EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
                }
        }

        // On a page of its own, like the stash.
        FrameworkElement NoteIcon()
        {
            var tile = GlassIcon.Plain(((SolidColorBrush)noteRed).Color, "\uE73E", false, Lies ? 36 : 42, K); var g = new Grid { Width = 44, Height = 44 }; g.Children.Add(tile);
            int n = NoteStore.Book.Todos.Count(t => !t.Done); noteBadge = Ui.Text(n.ToString(), 10.5, Theme.Text, true); noteBadge.Margin = new Thickness(4, 0, 4, 1); noteBadge.HorizontalAlignment = HorizontalAlignment.Center;
            var badge = noteBadgeBox = new Border { Child = noteBadge, MinWidth = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = Theme.Raised, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed }; g.Children.Add(badge);
            var b = Ui.Hoverable(g, 12); b.Width = b.Height = 46; b.Margin = new Thickness(0, 0, 0, 4); b.Tag = "noteicon"; Ui.Tip(b, "待办和备忘录", PlacementMode.Right); Ui.Click(b, () => { if (notesOpen) CloseFlyout(); else ShowNotes(); }); return b;
        }
        TextBlock noteBadge; Border noteBadgeBox;
        void ShowNotes()
        {
            bool opening = !flyShown; notesOpen = true; settingsOpen = stashOpen = centerOpen = launchOpen = false; flyItem = skinFor = null; noteViews.RemoveAll(v => v.Folds);
            var head = new DockPanel { Margin = new Thickness(18, 14, 12, 8) }; var close = Ui.Button("\uE711", "关闭", CloseFlyout, 30, 12); DockPanel.SetDock(close, Dock.Right); head.Children.Add(close); head.Children.Add(Ui.Text("待办和备忘录", 15, Theme.Text, true));
            var a = View(0, false); var b = View(1, false); a.Folds = b.Folds = true;
            var memo = Sheet(b.Root); memo.Height = Flat ? 120 : 190; memo.Margin = new Thickness(14, 8, 14, 14); var todo = Sheet(a.Root); todo.Margin = new Thickness(14, 0, 14, 0);
            var all = new DockPanel(); DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(memo, Dock.Bottom); all.Children.Add(head); all.Children.Add(memo); all.Children.Add(todo); OpenFlyout(all, opening);
        }

        // One line under the time. Resting on it brings out the rest.
        Border noteStrip; NoteCard stripView; bool stripOpen; DispatcherTimer lineWatch; DateTime stripSince;
        Border NoteStrip()
        {
            stripView = View(2, false); stripView.Scroll.MaxHeight = 170; stripOpen = false; noteStrip = Sheet(null); noteStrip.CornerRadius = new CornerRadius(Deck ? 16 : 14); noteStrip.Tag = "notestrip"; FillStrip();
            var strip = noteStrip; strip.MouseEnter += (s, e) => WatchStrip(); return strip;
        }
        void FillStrip()
        {
            if (noteStrip == null) return; if (stripOpen) { noteStrip.Child = stripView.Root; return; }
            var open = NoteStore.Book.Todos.Where(t => !t.Done).ToList(); var d = new DockPanel { Background = Brushes.Transparent, Margin = new Thickness(4, 0, 10, 0) };
            var n = Ui.Text(open.Count > 1 ? "还有 " + (open.Count - 1) : "", 11.5, Theme.Sub); n.Margin = new Thickness(6, 0, 0, 0); DockPanel.SetDock(n, Dock.Right); d.Children.Add(n);
            if (open.Count > 0) { var ring = NoteRing(open[0]); DockPanel.SetDock(ring, Dock.Left); d.Children.Add(ring); } else d.Margin = new Thickness(12, 0, 10, 0);
            var t1 = NoteText(open.Count > 0 ? open[0].Text : NoteStore.Book.Todos.Count > 0 ? "都做完了" : "添加待办", open.Count == 0); t1.TextWrapping = TextWrapping.NoWrap; t1.Margin = new Thickness(0, 7, 0, 8); d.Children.Add(t1); noteStrip.Child = d;
        }
        void WatchStrip()
        {
            if (lineWatch == null) { lineWatch = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(40) }; lineWatch.Tick += (s, e) => StripTick(); }
            stripSince = DateTime.UtcNow; lineWatch.Start();
        }
        void StripTick()
        {
            if (noteStrip == null || !shown || !noteStrip.IsVisible) { lineWatch.Stop(); return; }
            bool over = noteStrip.IsMouseOver; if (over == stripOpen || stripOpen && (hold > 0 || NoteTyping) || moving || Mouse.LeftButton == MouseButtonState.Pressed) { stripSince = DateTime.UtcNow; if (!over && !stripOpen) lineWatch.Stop(); return; }
            if ((DateTime.UtcNow - stripSince).TotalMilliseconds < (over ? 140 : 350)) return;
            Glide(() => { stripOpen = over; FillStrip(); DrawNotes(); }); if (stripOpen && Moves) Arrive(stripView.Root, -8, true, 220); stripSince = DateTime.UtcNow;
        }

        // ---------- what is on them ----------

        // Everything that shows them is drawn anew. The boxes one writes in stay.
        void NotesChanged(bool save = true) { if (save) NoteStore.Save(); if (stripView != null && !Laid) Glide(DrawNotes); else DrawNotes(); if (Slender && isle == "notes") Refit(); }
        void DrawNotes()
        {
            foreach (var v in noteViews.ToList()) Draw(v); int n = NoteStore.Book.Todos.Count(t => !t.Done);
            if (noteBadge != null) { noteBadge.Text = n.ToString(); noteBadgeBox.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed; }
            if (!stripOpen) FillStrip(); PlaceNotes();
        }

        static Border NoteTile(bool memo, double size, double round)
        {
            return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(round), Background = memo ? Theme.Accent : NoteRed, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = Ui.Glyph(memo ? "\uE8A5" : "\uE73E", size * 0.47, Theme.Dark ? Brushes.Black : Brushes.White) };
        }

        NoteCard View(int what, bool wide)
        {
            var v = new NoteCard { What = what, Wide = wide }; v.List = new StackPanel(); v.Scroll = Scroll(v.List); Fade(v.Scroll); if (what != 1) v.Add = NoteLine(v); if (what != 0) v.Memo = NoteSheet(v);
            var body = new DockPanel(); if (v.Add != null) { DockPanel.SetDock(v.Add, Dock.Bottom); body.Children.Add(v.Add); }
            v.Body = body; var rest = new Grid(); rest.Children.Add(v.Scroll); if (v.Memo != null) rest.Children.Add(v.Memo); body.Children.Add(rest);
            var d = new DockPanel { Margin = wide ? new Thickness(12, 9, 10, 7) : new Thickness(10, 9, 10, 7), Background = Brushes.Transparent }; v.Head = wide ? (Panel)new DockPanel { Width = 54, Margin = new Thickness(0, 3, 8, 4), LastChildFill = false } : new DockPanel { Margin = new Thickness(6, 0, 6, 5) };
            DockPanel.SetDock(v.Head, wide ? Dock.Left : Dock.Top); d.Children.Add(v.Head); d.Children.Add(body); v.Root = d; noteViews.Add(v); Draw(v);
            // The empty part of the card: what was begun is taken over, or a new one is begun.
            if (v.Add != null) d.MouseLeftButtonDown += (s, e) => { if (v.Add.Visibility != Visibility.Visible) return; e.Handled = true; if (v.Box.Text.Trim().Length > 0) v.Put(); else FocusBox(v.Box, () => v.Box.IsVisible); };
            return v;
        }

        void SwitchNote(int to) { if (Store.C.NoteTab == to) return; Store.C.NoteTab = to; Store.Save(); NotesChanged(false); }

        void DrawHead(NoteCard v, bool memo, int n)
        {
            var h = v.Head; h.Children.Clear(); bool both = v.What == 2;
            Func<int, FrameworkElement, FrameworkElement> tab = (to, e) => { if (!both) return e; var b = new Border { Child = e, Background = Brushes.Transparent, Cursor = Cursors.Hand, Tag = "note" + to }; Ui.Click(b, () => SwitchNote(to)); return b; };
            if (v.Wide)
            {
                // A sign at the top, and at the bottom how many there are and what they are.
                var signs = new StackPanel { Orientation = Orientation.Horizontal };
                for (int i = 0; i < 2; i++)
                {
                    if (!both && (i == 1) != memo) continue; bool on = memo == (i == 1); var tile = NoteTile(i == 1, on ? 28 : 20, on ? 9 : 7); if (!on) tile.Opacity = 0.4;
                    var t = tab(i, tile); t.Margin = new Thickness(0, 0, 6, 0); if (both) Ui.Tip((Border)t, i == 0 ? "待办" : "备忘", PlacementMode.Top); signs.Children.Add(t);
                }
                DockPanel.SetDock(signs, Dock.Top); h.Children.Add(signs); var name = Ui.Text(memo ? "备忘" : "待办", 13, memo ? Theme.Accent : NoteRed, true); DockPanel.SetDock(name, Dock.Bottom); h.Children.Add(name);
                if (!memo) { var c = Ui.Text(n.ToString(), 27, Theme.Text, true); c.Margin = new Thickness(0, 0, 0, -2); DockPanel.SetDock(c, Dock.Bottom); h.Children.Add(c); } return;
            }
            var count = Ui.Text(memo ? "" : n.ToString(), 21, Theme.Text, true); DockPanel.SetDock(count, Dock.Right); h.Children.Add(count); var names = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            for (int i = 0; i < 2; i++)
            {
                if (!both && (i == 1) != memo) continue; bool on = memo == (i == 1); var x = Ui.Text(i == 0 ? "待办" : "备忘", 14.5, !on ? Theme.Sub : i == 1 ? Theme.Accent : NoteRed, on); x.Margin = new Thickness(0, 3, 12, 3); names.Children.Add(tab(i, x));
            }
            h.MinHeight = 29; h.Children.Add(names);
        }

        void Draw(NoteCard v)
        {
            var book = NoteStore.Book; bool memo = v.What == 1 || v.What == 2 && Store.C.NoteTab == 1; var open = book.Todos.Where(t => !t.Done).ToList(); var done = book.Todos.Where(t => t.Done).ToList(); DrawHead(v, memo, open.Count);
            if (v.Add != null) v.Add.Visibility = memo ? Visibility.Collapsed : Visibility.Visible; v.Scroll.Visibility = memo ? Visibility.Collapsed : Visibility.Visible; if (v.Memo != null) v.Memo.Visibility = memo ? Visibility.Visible : Visibility.Collapsed;
            v.Body.VerticalAlignment = memo || v.Add == null ? VerticalAlignment.Stretch : VerticalAlignment.Top; // the line for a new one follows right after the last
            v.List.Children.Clear(); if (memo) return;
            foreach (var t in open) v.List.Children.Add(TodoRow(v, t));
            if (done.Count == 0) return;
            var line = new DockPanel { Margin = new Thickness(0, 3, 0, 2) }; var clear = Ui.Hoverable(Ui.Text("清空", 11.5, NoteRed), 7); clear.Padding = new Thickness(7, 2, 7, 3); clear.Tag = "noteclear"; Ui.Click(clear, () => { book.Todos.RemoveAll(t => t.Done); NotesChanged(); }); DockPanel.SetDock(clear, Dock.Right); if (noteDone) line.Children.Add(clear);
            var fold = Ui.Hoverable(Ui.Text((noteDone ? "收起已完成 " : "已完成 ") + done.Count, 11.5, Theme.Sub), 7); fold.Padding = new Thickness(6, 2, 7, 3); fold.HorizontalAlignment = HorizontalAlignment.Left; fold.Tag = "notedone"; Ui.Click(fold, () => { noteDone = !noteDone; NotesChanged(false); });
            line.Children.Add(fold); v.List.Children.Add(line);
            if (noteDone) foreach (var t in done) v.List.Children.Add(TodoRow(v, t));
        }

        // Emoji in their colours, which a line of text does not have by itself.
        static TextBlock NoteText(string s, bool faint)
        {
            var b = new TextBlock { FontSize = 13 * Theme.FontScale, Foreground = faint ? Theme.Sub : Theme.Text, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }; string plain = "";
            var each = StringInfo.GetTextElementEnumerator(s);
            while (each.MoveNext())
            {
                string x = each.GetTextElement(), bare = x.Replace("\uFE0F", ""); if (bare.Length == 0) continue; int c = char.IsSurrogatePair(bare, 0) ? char.ConvertToUtf32(bare, 0) : bare[0]; var pic = (c >= 0x1F000 || c >= 0x2600 && c < 0x27C0) && Emoji.Coloured ? Emoji.Show(bare, 16 * Theme.FontScale) as Image : null;
                if (pic == null) { plain += x; continue; }
                if (plain.Length > 0) b.Inlines.Add(new Run(plain)); plain = ""; b.Inlines.Add(new InlineUIContainer(pic) { BaselineAlignment = BaselineAlignment.Center });
            }
            if (plain.Length > 0) b.Inlines.Add(new Run(plain)); return b;
        }

        FrameworkElement NoteRing(Todo t)
        {
            var book = NoteStore.Book; Action<Border, bool> look = (r, on) => { r.BorderBrush = on ? NoteRed : NoteFaint; r.BorderThickness = new Thickness(on ? 1.5 : 1.3); r.Background = on ? NoteRed : Brushes.Transparent; r.Child = on ? Ui.Glyph("\uE73E", 9, Theme.Dark ? Brushes.Black : Brushes.White) : null; };
            var ring = new Border { Width = 17, Height = 17, CornerRadius = new CornerRadius(8.5) }; look(ring, t.Done);
            var hit = new Border { Child = ring, Background = Brushes.Transparent, Padding = new Thickness(6, 7, 8, 7), VerticalAlignment = VerticalAlignment.Top, Cursor = Cursors.Hand, Tag = "notering" };
            hit.MouseEnter += (s, e) => ring.BorderBrush = NoteRed; hit.MouseLeave += (s, e) => { if (!t.Done) ring.BorderBrush = NoteFaint; }; bool ticked = false;
            Ui.Click(hit, async () =>
            {
                // The tick is seen for a moment before the line goes down to the others. It counts at once.
                if (ticked) return; ticked = true; t.Done = !t.Done; book.Todos.Remove(t); book.Todos.Insert(t.Done ? book.Todos.Count(x => !x.Done) : 0, t); NoteStore.Save(); look(ring, t.Done);
                if (t.Done) await System.Threading.Tasks.Task.Delay(350); NotesChanged(false);
            });
            return hit;
        }

        FrameworkElement TodoRow(NoteCard v, Todo t)
        {
            var book = NoteStore.Book; var list = v.List; var d = new DockPanel(); var hit = NoteRing(t); DockPanel.SetDock(hit, Dock.Left); d.Children.Add(hit);
            var text = NoteText(t.Text, t.Done); text.MaxHeight = 54 * Theme.FontScale; text.Margin = new Thickness(0, 5, 6, 6); if (t.Done) text.TextDecorations = TextDecorations.Strikethrough;
            // A fine line below, from where the text begins.
            var cell = new Border { BorderBrush = NoteHair, BorderThickness = new Thickness(0, 0, 0, 1), Child = text }; d.Children.Add(cell);
            var row = Ui.Hoverable(d, 8); row.Tag = t; if (t.Text.Length > 45) Ui.Tip(row, t.Text, PlacementMode.Bottom);
            Action edit = () => EditTodo(t, cell);
            var m = Menu(); m.Items.Add(Ui.Item("修改", edit)); if (!t.Done && book.Todos.IndexOf(t) > 0) m.Items.Add(Ui.Item("移到最前", () => { book.Todos.Remove(t); book.Todos.Insert(0, t); NotesChanged(); }));
            m.Items.Add(Ui.Item("复制", async () => await ClipData.SetText(hwnd, t.Text))); m.Items.Add(Ui.Item("删除", () => { book.Todos.Remove(t); NotesChanged(); })); row.ContextMenu = m;

            // Up and down while the button is held; a click without moving opens the line for writing.
            bool down = false, pulled = false; double from = 0, grip = 0;
            row.MouseLeftButtonDown += (s, e) => { if (cell.Child is NoteInput) return; e.Handled = true; down = true; pulled = false; from = e.GetPosition(list).Y; grip = e.GetPosition(row).Y; row.CaptureMouse(); };
            row.MouseMove += (s, e) =>
            {
                if (!down || t.Done) return; double y = e.GetPosition(list).Y;
                if (!pulled) { if (Math.Abs(y - from) < 5) return; pulled = true; held++; Panel.SetZIndex(row, 9); row.Opacity = 0.85; }
                var kids = list.Children; int i = kids.IndexOf(row); if (i < 0) return;
                for (int step = -1; step <= 1; step += 2)
                    while (i + step >= 0 && i + step < kids.Count)
                    {
                        var o = (FrameworkElement)kids[i + step]; var other = o.Tag as Todo; if (other == null || other.Done) break;
                        double top = VisualTreeHelper.GetOffset(o).Y; if (step < 0 ? y > top + o.ActualHeight / 2 : y < top + o.ActualHeight / 2) break;
                        kids.RemoveAt(i + step); kids.Insert(i, o); i += step; list.UpdateLayout(); Slide(o, 0, top - VisualTreeHelper.GetOffset(o).Y);
                    }
                row.RenderTransform = new TranslateTransform(0, y - grip - VisualTreeHelper.GetOffset(row).Y);
            };
            row.MouseLeftButtonUp += (s, e) => { if (!down) return; e.Handled = true; bool click = !pulled && row.IsMouseOver; row.ReleaseMouseCapture(); if (click) edit(); };
            row.LostMouseCapture += (s, e) =>
            {
                down = false; if (!pulled) return; pulled = false; held--;
                var now = list.Children.OfType<FrameworkElement>().Select(x => x.Tag as Todo).Where(x => x != null && !x.Done).ToList(); book.Todos = now.Concat(book.Todos.Where(x => !now.Contains(x))).ToList(); NoteStore.Save(); DrawNotes();
            };
            return row;
        }

        NoteInput NoteField(string text)
        {
            var b = new NoteInput { Text = text, FontSize = 13 * Theme.FontScale, BorderThickness = new Thickness(0), Padding = new Thickness(0), Background = Brushes.Transparent, Foreground = Theme.Text, CaretBrush = Theme.Text, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Center, MinHeight = 0, ContextMenu = null };
            b.TextChanged += (s, e) => wrote = DateTime.UtcNow; b.PreviewMouseLeftButtonDown += (s, e) => FocusBox(b, () => b.IsVisible);
            b.PreviewKeyDown += (s, e) => { wrote = DateTime.UtcNow; if ((e.Key == Key.C || e.Key == Key.X) && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; if (b.SelectionLength > 0) TypeCopy(b, e.Key == Key.X); } }; return b;
        }

        void EditTodo(Todo t, Border cell)
        {
            var b = NoteField(t.Text); b.Margin = new Thickness(-2, 5, 4, 5); cell.Child = b; bool over = false;
            Action<bool> end = keep =>
            {
                if (over) return; over = true; string s = b.Text.Trim();
                if (keep && s.Length == 0) NoteStore.Book.Todos.Remove(t); else if (keep) t.Text = s;
                NotesChanged(keep);
            };
            b.PreviewKeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; end(true); } else if (e.Key == Key.Escape) { e.Handled = true; end(false); } };
            b.LostKeyboardFocus += (s, e) => Dispatcher.BeginInvoke(new Action(() => end(true))); // not in the middle of handing over the keyboard
            FocusBox(b, () => !over && b.IsVisible);
        }

        FrameworkElement NoteLine(NoteCard v)
        {
            var box = v.Box = NoteField(noteDraft); box.Tag = "noteadd"; var hint = Ui.Text("添加待办", 13, Theme.Sub); hint.IsHitTestVisible = false; hint.Margin = new Thickness(3, 0, 0, 0); hint.Visibility = noteDraft.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            box.MaxHeight = 56; box.TextChanged += (s, e) => { noteDraft = box.Text; hint.Visibility = noteDraft.Length == 0 ? Visibility.Visible : Visibility.Collapsed; Dispatcher.BeginInvoke(new Action(() => { PlaceNotes(); if (Slender && isle == "notes") Refit(); }), DispatcherPriority.Loaded); };
            Action<string> put = s =>
            {
                // Several lines pasted at once become several things to do.
                var l = NoteStore.Book.Todos; var add = s.Split('\r', '\n').Select(x => x.Trim()).Where(x => x.Length > 0).Select(x => new Todo { Text = x }).ToList(); if (add.Count == 0) return;
                l.InsertRange(l.Count(x => !x.Done), add); NotesChanged(); Dispatcher.BeginInvoke(new Action(() => { var last = v.List.Children.OfType<FrameworkElement>().LastOrDefault(x => add.Contains(x.Tag as Todo)); if (last != null) last.BringIntoView(); }), DispatcherPriority.Loaded);
            };
            v.Put = () => { string x = box.Text; if (x.Trim().Length == 0) return; box.Text = ""; put(x); };
            box.PreviewKeyDown += (s, e) => { if (e.Key != Key.Enter) return; e.Handled = true; v.Put(); };
            // Gone somewhere else without Enter: it counts all the same.
            box.LostKeyboardFocus += (s, e) => Dispatcher.BeginInvoke(new Action(() => { if (!box.IsKeyboardFocused) v.Put(); }), DispatcherPriority.Background);
            DataObject.AddPastingHandler(box, (s, e) => { var x = e.DataObject.GetData(DataFormats.UnicodeText) as string; if (x == null || x.Trim().IndexOf('\n') < 0) return; e.CancelCommand(); put(x); });
            var d = new DockPanel(); var plus = new Border { Width = 17, Height = 17, Margin = new Thickness(6, 7, 8, 5), VerticalAlignment = VerticalAlignment.Top, Child = Ui.Glyph("\uE710", 11, NoteRed) }; DockPanel.SetDock(plus, Dock.Left); d.Children.Add(plus);
            var g = new Grid { Margin = new Thickness(-2, 5, 6, 4) }; g.Children.Add(box); g.Children.Add(hint); d.Children.Add(g);
            var line = new Border { Child = d, CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, Cursor = Cursors.IBeam }; line.MouseLeftButtonDown += (s, e) => { e.Handled = true; FocusBox(box, () => box.IsVisible); }; return line;
        }

        FrameworkElement NoteSheet(NoteCard v)
        {
            var box = NoteField(NoteStore.Book.Memo); box.AcceptsReturn = true; box.VerticalContentAlignment = VerticalAlignment.Top; box.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden; box.MinHeight = 56; box.Tag = "notememo"; if (v.What == 2 && !v.Wide) box.MaxHeight = 210;
            var hint = Ui.Text("随手记点什么", 13, Theme.Sub); hint.VerticalAlignment = VerticalAlignment.Top; hint.IsHitTestVisible = false; hint.Margin = new Thickness(3, 1, 0, 0); hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (noteSaver == null) { noteSaver = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; noteSaver.Tick += (s, e) => { noteSaver.Stop(); NoteStore.Save(); }; Closing += (s, e) => { if (noteSaver.IsEnabled) NoteStore.Save(); }; }
            box.TextChanged += (s, e) => { NoteStore.Book.Memo = box.Text; hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; noteSaver.Stop(); noteSaver.Start(); Dispatcher.BeginInvoke(new Action(() => { PlaceNotes(); if (Slender && isle == "notes") Refit(); }), DispatcherPriority.Loaded); };
            var g = new Grid { Margin = v.Wide ? new Thickness(6, 4, 2, 2) : new Thickness(4, 0, 4, 2) }; g.Children.Add(box); g.Children.Add(hint); return g;
        }

        // ---------- settings ----------

        void NoteSettings(Panel g)
        {
            Toggle(g, "待办和备忘录", Store.C.Notes, v => { Store.C.Notes = v; Store.Save(); if (!v && notesOpen) CloseFlyout(); Relayout(); }, "点圆圈打勾，点文字修改，按住能调先后，写完自动保存。"); if (!Store.C.Notes) return;
            var names = new List<Tuple<int, string>>();
            if (Flat) { names.Add(Tuple.Create(NoteBeside, "右边")); names.Add(Tuple.Create(NoteAbove, "左边")); }
            else { names.Add(Tuple.Create(NoteBeside, "旁边")); if (!Pole) { names.Add(Tuple.Create(NoteAbove, "上面")); names.Add(Tuple.Create(NoteBelow, "下面")); names.Add(Tuple.Create(NoteBoth, "上下各一")); } }
            names.Add(Tuple.Create(NotePage, Slender ? "小岛里" : "点图标")); if (!Laid) names.Add(Tuple.Create(NoteUnder, "时间下"));
            int now = names.FindIndex(x => x.Item1 == NoteAt); var label = Ui.Text("放在哪里", 13, Theme.Text); label.Margin = new Thickness(9, 2, 9, 5); g.Children.Add(label);
            var row = new UniformGrid { Rows = 1 };
            for (int k = 0; k < names.Count; k++)
            {
                var it = names[k]; bool on = k == now; var b = Ui.Hoverable(Ui.Text(it.Item2, 12, on ? Theme.Text : Theme.Sub, on), 7, on ? Theme.Raised : null); ((TextBlock)b.Child).HorizontalAlignment = HorizontalAlignment.Center; if (on) { b.BorderBrush = Theme.Stroke; b.MouseEnter += (s, e) => b.Background = Theme.Raised; } b.BorderThickness = new Thickness(1); b.Padding = new Thickness(0, 3, 0, 4);
                Ui.Click(b, () => { if (on) return; Store.C.NotePlace = it.Item1; if (Slender && isle == "notes") isle = ""; Store.Save(); Relayout(); }); row.Children.Add(b);
            }
            g.Children.Add(new Border { Background = Theme.Well, CornerRadius = new CornerRadius(9), Padding = new Thickness(2), Margin = new Thickness(9, 0, 9, 9), Child = row, Tag = "noteplaces" });
        }
    }
}
