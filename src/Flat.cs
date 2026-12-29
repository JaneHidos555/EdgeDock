using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace EdgeDock
{
    // At the top and at the bottom the panel has one of three looks. Cards: a board of them. Island: a small bar that grows on the
    // spot into what is clicked. Drawer: the panel from the side, low and wide. Pages open above it, or below it at the top.
    // The window is as wide as the screen there, so that a panel that grows does not have to move it.
    public partial class PanelWindow
    {
        public static readonly string[] FlatNames = { "卡片", "小岛", "抽屉" };
        static int FlatLook { get { return Store.C.FlatLook < 0 || Store.C.FlatLook > 2 ? 0 : Store.C.FlatLook; } }
        static bool Board { get { return Flat && FlatLook == 0; } }
        static bool Isle { get { return Flat && FlatLook == 1; } }
        static bool Drawer { get { return Flat && FlatLook == 2; } }
        // The same three at the sides. There the drawer is the panel as it always was, and the island a bar that stands upright.
        static int SideLook { get { return Store.C.Light || Store.C.SideLook < 0 || Store.C.SideLook > 2 ? 2 : Store.C.SideLook; } }
        static bool Deck { get { return !Flat && SideLook == 0; } }
        static bool Pole { get { return !Flat && SideLook == 1; } }
        static bool Slender { get { return Isle || Pole; } }
        static bool Laid { get { return Flat || Pole; } } // put together by Lying
        static bool Listed { get { return !Flat || Isle || Store.C.FlatWins; } } // the programs lead to their windows as well
        const double PoleBar = 66; double PoleBody { get { return Math.Max(230, SideW - RailW); } }
        double PoleW { get { return isle == "" ? PoleBar : PoleBar + PoleBody + 10; } }
        double PoleTall(System.Drawing.Rectangle wa) { return isle == "" ? barLong : Math.Max(barLong, Math.Min(isleTall, Math.Min(PanelHeight(wa), wa.Height / K - 2 * Gap))); }
        double BodyW { get { return Pole ? PoleBody : IsleW - 26; } }
        static bool Lies { get { return Flat && FlatLook != 2 || Pole; } } // the shelf runs sideways

        public static int MinFlat { get { return Listed ? FlatLook == 0 ? 660 : 600 : FlatLook == 0 ? 500 : 620; } }
        public const int MaxFlat = 1500, MinLow = 216, MaxLow = 640;
        const double PageLeast = 420, TimeW = 178, ShelfH = 50, BarH = 48, MostTall = 292, SmallPage = 380, LargePage = 560;
        public const int MinIsle = 430, MaxIsle = 1000, IsleLow = 150, IsleTop = 600;
        static double IsleW { get { return Math.Max(MinIsle, Math.Min(MaxIsle, Store.C.IsleWidth)); } }
        double RailItem { get { double w = BodyW - 12; return Math.Floor(w / Math.Max(Pole ? 2 : 5, Math.Floor(w / (ShelfWide + (Pole ? 6 : 8))))); } }
        static int FlatWDefault { get { return Listed ? FlatLook == 2 ? 640 : 780 : FlatLook == 2 ? 640 : 620; } }
        static int FlatHDefault { get { return MinLow; } } // grows with the rows of icons, up to MostTall
        static int FlatW { get { return Math.Max(MinFlat, Math.Min(MaxFlat, Store.C.FlatWidth > 0 ? Store.C.FlatWidth : FlatWDefault)); } }
        static int FlatH { get { return Math.Max(MinLow, Math.Min(MaxLow, Store.C.FlatHeight > 0 ? Store.C.FlatHeight : FlatHDefault)); } }

        Grid isleBodies; readonly List<FrameworkElement> lowGrips = new List<FrameworkElement>(); string isle = ""; readonly double[] barLongs = { 389, 430 }; double barLong = 330, isleTall, flatNeed; Border flatApps; FrameworkElement flatHead; FrameworkElement isleBar; readonly Dictionary<string, FrameworkElement> isles = new Dictionary<string, FrameworkElement>();
        readonly Dictionary<string, Border> isleTabs = new Dictionary<string, Border>();

        double Wide(System.Drawing.Rectangle wa) { return Math.Min(Isle ? Math.Max(barLong, IsleW) : FlatW, Math.Floor(wa.Width / K - 2 * Gap)); }
        double FlatAt { get { return Gap + Math.Round(Math.Max(0, Here0.Width / K - 2 * Gap - PanelW) * At); } }
        System.Drawing.Rectangle Here0 { get { return area.Width > 0 ? area : System.Windows.Forms.Screen.PrimaryScreen.WorkingArea; } }

        // On a low screen the panel gives way, so that a page still has room to be read.
        double Low(System.Drawing.Rectangle wa)
        {
            double room = wa.Height / K - 3 * Gap - PageLeast;
            return Isle ? BarH + 2 + (isle == "" ? 0 : Store.C.IsleHeight > 0 ? Math.Min(Math.Max(IsleLow, Store.C.IsleHeight), Math.Max(IsleLow, room - BarH)) : Math.Min(isleTall, Math.Max(150, Math.Min(270, room - BarH)))) : Math.Max(MinLow, Math.Min(Store.C.FlatHeight > 0 ? FlatH : Math.Max(FlatH, Math.Min(flatNeed, MostTall + CardsMore)), room)); // no row of icons is cut in half
        }
        double PanelTall(System.Drawing.Rectangle wa) { return Flat ? Low(wa) : Pole ? PoleTall(wa) : PanelHeight(wa); }
        double PageTall(System.Drawing.Rectangle wa) { return Flat ? Math.Min(settingsOpen || centerOpen || launchOpen ? LargePage : SmallPage, wa.Height / K - 3 * Gap - Low(wa)) : PanelHeight(wa); }
        double ListW { get { return !Listed ? 0 : 10 + Math.Max(232, Math.Round(PanelW * (Drawer ? 0.38 : 0.3))); } }
        double AppsW { get { return Slender ? BodyW : Drawer ? PanelW - 2 - RailW - 26 - ListW : PanelW - 2 - 20 - TimeW - ListW - 10; } }

        void Sizes(System.Drawing.Rectangle wa)
        {
            Bands();
            panel.Height = PanelTall(wa); flyout.Height = PageTall(wa);
            if (Laid) { panel.Width = PanelW; panelShadow.Width = PanelW + 48; if (flatApps != null && flatApps.Width != AppsW) { flatApps.Width = AppsW; FitTiles(); }
                if (Slender && isleBodies != null) { isleBodies.Width = BodyW; var w = rail as WrapPanel; if (w != null) w.ItemWidth = RailItem; } }
            foreach (var g in lowGrips) g.Visibility = Slender && isle == "" ? Visibility.Collapsed : Visibility.Visible; // the bar alone is as high as it is
            Settle();
        }

        // How far the page is from the edge of the screen.
        double PageIn { get { return !Flat ? 0 : alone ? Gap : 2 * Gap + panel.Height; } }
        Thickness PageFrom(double x, double more = 0) { return !Flat ? From(x, more, PageLower) : Side == AtTop ? new Thickness(x, PageIn - more, 0, 0) : new Thickness(x, 0, 0, PageIn - more); }
        double FlatPageAt
        {
            get
            {
                // Over the panel if that is the smaller one, otherwise at the end where it was asked for.
                double free = PanelW - FlyW, x = FlatAt + free * (free < 0 ? 0.5 : stashOpen || launchOpen || centerOpen ? 0 : 0.5);
                return Math.Max(Gap, Math.Min(Math.Round(x), Here0.Width / K - Gap - FlyW));
            }
        }
        // Away from the panel, or for less than nothing towards it.
        Flight.Pose Aside(double d, double size) { return Flat ? Off(0, Side == AtTop ? d : -d, size) : Off(d * Dir, 0, size); }

        static readonly PlacementMode[] Beyond = { PlacementMode.Right, PlacementMode.Left, PlacementMode.Bottom, PlacementMode.Top };
        static void Lift(DependencyObject e)
        {
            var f = e as FrameworkElement; var t = f == null ? null : f.ToolTip as ToolTip;
            if (t != null) { t.Placement = Beyond[Side]; t.HorizontalOffset = 0; }
            foreach (var c in LogicalTreeHelper.GetChildren(e).OfType<DependencyObject>()) Lift(c);
        }

        // What goes on below or above fades out instead of being cut through.
        static FrameworkElement Fade(FrameworkElement e)
        {
            var v = e as ScrollViewer; if (v == null) return e; int was = 0; double tall = 0;
            v.ScrollChanged += (s, a) =>
            {
                double h = v.ViewportHeight; int now = (v.VerticalOffset > 1 ? 1 : 0) + (v.ScrollableHeight - v.VerticalOffset > 1 ? 2 : 0); if (h < 60) now = 0;
                if (now == was && (now == 0 || h == tall)) return; was = now; tall = h;
                if (now == 0) { v.OpacityMask = null; return; }
                double part = Math.Min(0.3, 26 / h); var m = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                m.GradientStops.Add(new GradientStop((now & 1) != 0 ? Colors.Transparent : Colors.Black, 0)); m.GradientStops.Add(new GradientStop(Colors.Black, part));
                m.GradientStops.Add(new GradientStop(Colors.Black, 1 - part)); m.GradientStops.Add(new GradientStop((now & 2) != 0 ? Colors.Transparent : Colors.Black, 1)); m.Freeze(); v.OpacityMask = m;
            };
            return v;
        }

        // The shelf runs sideways here, and the wheel moves it.
        ScrollViewer Sideways(UIElement c)
        {
            if (Zoom != 1) c.CacheMode = new BitmapCache { RenderAtScale = K, SnapsToDevicePixels = true };
            var v = new ScrollViewer { Content = c, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
            v.PreviewMouseWheel += (s, e) => { e.Handled = true; v.ScrollToHorizontalOffset(v.HorizontalOffset - e.Delta * 0.6); };
            return v;
        }

        static Border Sheet(UIElement c) { return new Border { Child = c, Background = Theme.Card, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16) }; }
        static StackPanel Line2(params FrameworkElement[] all)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var x in all) if (x != null) { x.Margin = new Thickness(); x.VerticalAlignment = VerticalAlignment.Center; p.Children.Add(x); }
            return p;
        }

        FrameworkElement Lying(Border shelf, FrameworkElement clock, FrameworkElement stash, FrameworkElement find, StackPanel foot, FrameworkElement tray, FrameworkElement todo)
        {
            var hidden = Store.C.Hidden; bool top = Side == AtTop; double r = Math.Max(0, Store.C.Radius - 1);
            var old = foot.Children.Cast<FrameworkElement>().ToList(); foot.Children.Clear();
            var meter = old[0]; var gear = old.Last(); var bar = old.First(b => (b.Tag as string) == "taskbar"); var desk = old.First(b => (b.Tag as string) == "desk");
            var center = hidden.Contains("clock") && !hidden.Contains("center") ? Ui.Button("\uE9E9", "控制中心", ToggleCenter, 40, 16) : null; Tool(center);
            var spaces = hidden.Contains("spaces") ? null : Ui.Button("\uE737", "工作区：保存一组窗口，一键恢复", ToggleSpaces, 40, 16);
            var plus = Ui.Button("\uE710", "添加到文件架", AddMenu, 40, 16); Tool(plus); Tool(spaces);
            mediaCard.Margin = new Thickness(0, 0, 0, 4); tray.Margin = new Thickness(0, 2, 0, 0); mediaCard.Background = trayCard.Background = Brushes.Transparent; mediaCard.BorderThickness = trayCard.BorderThickness = new Thickness(); trayCard.Margin = new Thickness();

            // The programs fill their column; what plays is above them and the icons of the taskbar below.
            grid.HorizontalAlignment = HorizontalAlignment.Center;
            gridCard.Child = null; gridCard.Child = new Whole { Step = TilePx + TileGap + 5, Top = Pole, Child = Scroll(grid) }; gridCard.Background = Brushes.Transparent; gridCard.BorderThickness = new Thickness();
            Func<FrameworkElement> apps = () =>
            {
                var d = new DockPanel { Margin = new Thickness(8, 6, 8, 6) }; DockPanel.SetDock(mediaCard, Dock.Top); DockPanel.SetDock(tray, Dock.Bottom);
                DockPanel.SetDock(plugCards, Dock.Top); if (Flat) plugCards.Children.Add(mediaCard); else d.Children.Add(mediaCard); d.Children.Add(plugCards); d.Children.Add(tray); d.Children.Add(gridCard); flatApps = Sheet(d); flatApps.Width = AppsW; return flatApps;
            };

            if (Drawer)
            {
                // Only folders at the side, everything to press in one line at the top.
                var side = (DockPanel)shelf.Child; side.Children.Clear(); rail.Margin = new Thickness(0, 8, 0, 8); side.Children.Add(Fade(Scroll(rail)));
                clock.Margin = new Thickness(0, 0, 0, 8); clock.HorizontalAlignment = HorizontalAlignment.Left;
                var head = new DockPanel(); var more = Line2(stash, find, todo, meter, center, plus, spaces, bar, desk, pinMark, gear); more.Margin = new Thickness(0, 0, 0, 8); DockPanel.SetDock(more, Dock.Right); head.Children.Add(more); head.Children.Add(clock); flatHead = head;
                var main = new DockPanel { Margin = new Thickness(14, 10, 12, 12) }; DockPanel.SetDock(head, Dock.Top); main.Children.Add(head);
                var a = apps(); a.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(a, Dock.Left); if (!Listed) a.Margin = new Thickness(); main.Children.Add(a); var list = Sheet(BuildSections()); list.Padding = new Thickness(7, 6, 7, 6); if (Listed) main.Children.Add(list);
                var all = new DockPanel(); DockPanel.SetDock(shelf, Dock.Left); all.Children.Add(shelf); all.Children.Add(main); return all;
            }

            rail.VerticalAlignment = Pole ? VerticalAlignment.Top : VerticalAlignment.Center; rail.Margin = new Thickness();
            shelf.Width = double.NaN; shelf.Child = null;
            if (Board)
            {
                shelf.Height = ShelfH; shelf.Background = Theme.Card; shelf.BorderBrush = Theme.Stroke; shelf.BorderThickness = new Thickness(1); shelf.CornerRadius = new CornerRadius(16);
                var row = new DockPanel { Margin = new Thickness(6, 0, 6, 0) }; var more = Line2(meter, plus, spaces, bar, desk); DockPanel.SetDock(more, Dock.Right); row.Children.Add(more); row.Children.Add(Sideways(rail)); shelf.Child = row; Lift(shelf);
                var left = new DockPanel { Width = TimeW, Margin = new Thickness(0, 0, 10, 0) };
                var keys = Sheet(new Viewbox { Child = Line2(stash, find, todo, center, gear, pinMark), StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(4, 0, 4, 0) }); keys.Height = 48; DockPanel.SetDock(keys, Dock.Bottom); left.Children.Add(keys);
                clock.Margin = new Thickness(); clock.VerticalAlignment = VerticalAlignment.Stretch; ((FrameworkElement)((Border)clock).Child).VerticalAlignment = VerticalAlignment.Center;
                flatHead = clock; var face = Sheet(clock); face.Padding = new Thickness(5); face.Margin = new Thickness(0, 0, 0, 8); face.Visibility = clock.Visibility; left.Children.Add(face);
                if (hidden.Contains("clock")) left.LastChildFill = false;
                var main = new DockPanel(); DockPanel.SetDock(left, Dock.Left); main.Children.Add(left);
                var a = apps(); a.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(a, Dock.Left); if (!Listed) a.Margin = new Thickness(); main.Children.Add(a); var list = Sheet(BuildSections()); list.Padding = new Thickness(7, 6, 7, 6); if (Listed) main.Children.Add(list);
                var all = new DockPanel { Margin = new Thickness(10) }; DockPanel.SetDock(shelf, top ? Dock.Top : Dock.Bottom); shelf.Margin = top ? new Thickness(0, 0, 0, 8) : new Thickness(0, 8, 0, 0);
                all.Children.Add(shelf); all.Children.Add(main); return all;
            }

            // The island.
            isles.Clear(); isleTabs.Clear();
            if (Pole) clock.Margin = new Thickness(0, 0, 0, 2); else clock.Margin = new Thickness(6, 0, 0, 0); clock.VerticalAlignment = VerticalAlignment.Center;
            var tabs = new StackPanel { Orientation = Pole ? Orientation.Vertical : Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var x in new[] { stash, find }) { x.Margin = Pole ? new Thickness(0, 1, 0, 1) : new Thickness(1, 0, 1, 0); x.HorizontalAlignment = HorizontalAlignment.Center; tabs.Children.Add(x); }
            foreach (var x in new[] { "apps|\uE71D|应用", "wins|\uE7C4|窗口", "files|\uE8B7|文件架", "notes|\uE73E|待办" }) { if (x.StartsWith("notes") && NoteAt != NotePage) continue; var q = x.Split('|'); tabs.Children.Add(IsleTab(q[0], q[1], q[2])); }
            var ends = Line2(pinMark, center, gear); FrameworkElement strip;
            if (Pole)
            {
                ends.Orientation = Orientation.Vertical; var line3 = new StackPanel { Width = PoleBar - 2, VerticalAlignment = VerticalAlignment.Center }; clock.HorizontalAlignment = HorizontalAlignment.Center;
                line3.Children.Add(clock); line3.Children.Add(tabs); line3.Children.Add(ends); strip = line3;
            }
            else { ends.Margin = new Thickness(0, 0, 8, 0); var line3 = new DockPanel { Height = BarH }; DockPanel.SetDock(clock, Dock.Left); DockPanel.SetDock(ends, Dock.Right); line3.Children.Add(clock); line3.Children.Add(ends); line3.Children.Add(tabs); strip = line3; }
            isleBar = strip; Lift(strip);
            // The shelf in rows of five, and below it one line from edge to edge.
            shelf.Background = Brushes.Transparent; var files = new DockPanel(); var folders = Sheet(Scroll(rail)); folders.Padding = new Thickness(5, 6, 5, 4);
            var tools = new DockPanel { Margin = new Thickness(8, 0, 6, 0) }; var keys2 = Line2(plus, spaces, bar, desk); DockPanel.SetDock(keys2, meter.Visibility == Visibility.Visible && !Pole ? Dock.Right : Pole ? Dock.Bottom : Dock.Top); tools.Children.Add(keys2);
            if (meter.Visibility == Visibility.Visible) { meter.Margin = new Thickness(); meter.HorizontalAlignment = Pole ? HorizontalAlignment.Center : HorizontalAlignment.Left; meter.VerticalAlignment = VerticalAlignment.Center; tools.Children.Add(meter); }
            var line = Sheet(tools); line.Height = Pole && meter.Visibility == Visibility.Visible ? 80 : 42; line.Margin = new Thickness(0, 6, 0, 0); DockPanel.SetDock(line, Dock.Bottom); files.Children.Add(line); files.Children.Add(folders); shelf.Child = files;
            isles["apps"] = apps(); isles["wins"] = BuildSections(); isles["files"] = shelf; if (NoteAt == NotePage) { var v = View(2, false); v.Scroll.MaxHeight = Pole ? 260 : 150; isles["notes"] = Sheet(v.Root); } else if (isle == "notes") isle = "";
            var bodies = isleBodies = new Grid { Width = BodyW, HorizontalAlignment = Pole ? Along : HorizontalAlignment.Center, Margin = Pole ? OnRight ? new Thickness(10, 10, 0, 10) : new Thickness(0, 10, 10, 10) : top ? new Thickness(0, 0, 0, 10) : new Thickness(0, 10, 0, 0) };
            foreach (var x in isles) { x.Value.Visibility = x.Key == isle ? Visibility.Visible : Visibility.Hidden; bodies.Children.Add(x.Value); }
            var whole = new DockPanel { ClipToBounds = true }; DockPanel.SetDock(strip, Pole ? OnRight ? Dock.Right : Dock.Left : top ? Dock.Top : Dock.Bottom); whole.Children.Add(strip); whole.Children.Add(bodies);
            return whole;
        }

        // At the side: every part on a card of its own.
        FrameworkElement Decked(Border shelf, FrameworkElement clock, FrameworkElement tray)
        {
            Action<FrameworkElement, FrameworkElement> with = (e, of) => e.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("Visibility") { Source = of }); var under = new Thickness(0, 0, 0, 8);
            shelf.Width = 64; shelf.CornerRadius = new CornerRadius(16); shelf.Margin = OnRight ? new Thickness(8, 0, 0, 0) : new Thickness(0, 0, 8, 0);
            if (Plain) shelf.Background = System.Windows.Media.Brushes.Transparent; else { shelf.Background = Theme.Card; shelf.BorderBrush = Theme.Stroke; shelf.BorderThickness = new Thickness(1); }
            Func<UIElement, Border> part = e => Plain ? new Border { Child = e } : Sheet(e);
            clock.Margin = new Thickness(); var time = part(clock); time.Padding = new Thickness(5); time.Margin = under; with(time, clock);
            mediaCard.Margin = under; gridCard.Background = trayCard.Background = Brushes.Transparent; gridCard.BorderThickness = trayCard.BorderThickness = new Thickness(); gridCard.Padding = new Thickness(TilePad, 0, TilePad, 0); trayCard.Margin = new Thickness(); tray.Margin = new Thickness();
            if (Plain) { mediaCard.Background = Brushes.Transparent; mediaCard.BorderThickness = new Thickness(); mediaCard.Padding = new Thickness(9, 2, 9, 2); }
            var two = new StackPanel(); two.Children.Add(gridHead); two.Children.Add(gridCard); var icons = part(tray); icons.Padding = new Thickness(6, 5, 6, 4); icons.Margin = new Thickness(0, 8, 0, 0); with(icons, tray); var list = part(BuildSections()); list.Padding = new Thickness(6, 0, 6, 4);
            var main = new DockPanel(); Border strip = null; if (NoteAt == NoteUnder) { strip = NoteStrip(); strip.Margin = Plain ? new Thickness(6, 0, 6, 10) : under; }
            if (Split) two.Margin = Plain ? new Thickness(0, 3, 0, 3) : new Thickness(6, 5, 6, 3); var apps = Split ? null : part(two); if (apps != null) { apps.Padding = new Thickness(6, 5, 6, 3); apps.Margin = under; with(apps, gridHead); }
            foreach (var x in new FrameworkElement[] { time, strip, mediaCard, plugCards, apps }.Where(q => q != null)) { DockPanel.SetDock(x, Dock.Top); main.Children.Add(x); }
            if (Split) { var both = TwoPages(Plain ? (FrameworkElement)two : Sheet(two), list, icons); if (Plain) both.Margin = new Thickness(6, 0, 6, 0); main.Children.Add(both); }
            else { DockPanel.SetDock(icons, Dock.Bottom); main.Children.Add(icons); main.Children.Add(list); }
            if (Plain) { var sheet = new Border { Child = main, Background = Theme.Sheet, CornerRadius = new CornerRadius(16), Padding = new Thickness(0, 2, 0, 2) }; var one = new DockPanel { Margin = new Thickness(8) }; DockPanel.SetDock(shelf, OnRight ? Dock.Right : Dock.Left); one.Children.Add(shelf); one.Children.Add(sheet); return one; }
            var all = new DockPanel { Margin = new Thickness(8) }; DockPanel.SetDock(shelf, OnRight ? Dock.Right : Dock.Left); all.Children.Add(shelf); all.Children.Add(main); return all;
        }

        // The list of windows went: the panel is narrower by as much, once.
        static void Slim()
        {
            var c = Store.C; if (c.FlatSlim) return; c.FlatSlim = true;
            if (c.FlatWidth > 0 && !c.FlatWins && FlatLook != 1) c.FlatWidth = Math.Max(FlatLook == 0 ? 500 : 620, c.FlatWidth - 10 - (int)Math.Max(232, Math.Round(c.FlatWidth * (FlatLook == 2 ? 0.38 : 0.3))));
            Store.Save();
        }

        // ---------- the island ----------

        Border IsleTab(string id, string glyph, string name)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }; bool on = isle == id;
            p.Children.Add(ArtAt(id == "notes" ? "todo" : "tab-" + id, 26)); var t = Ui.Text(name, 13, Theme.Accent, true); t.Margin = new Thickness(7, 0, 0, 0); t.MinWidth = 40; t.TextAlignment = TextAlignment.Center; if (on && !Pole) p.Children.Add(t);
            var b = Ui.Hoverable(p, 14, on ? Theme.Active : null); b.Height = 36; b.MinWidth = 38; b.Margin = new Thickness(1, 0, 1, 0); if (Pole) { b.Width = 44; b.Height = 40; b.Margin = new Thickness(0, 1, 0, 1); b.HorizontalAlignment = HorizontalAlignment.Center; } else if (on) b.Padding = new Thickness(11, 0, 12, 0);
            if (!on) { Ui.Tip(b, name, PlacementMode.Top); Lift(b); }
            // Resting on it is enough. A click that comes right after that was meant to open it as well.
            Ui.Click(b, () => { if (isle == id && (DateTime.UtcNow - isleHovered).TotalMilliseconds < 700) return; bool shut = isle == id; ShowIsle(shut ? "" : id); isleShut = shut ? id : null; if (shut) AwaitLeave(id); });
            b.MouseEnter += (s, e) => Rest(b, id); b.MouseLeave += (s, e) => { if (b.Parent != null) isleShut = null; }; // not when it is only drawn anew
            b.AllowDrop = true; b.DragOver += (s, e) => Spring("isle:" + id, () => { if (isle != id) ShowIsle(id); }); b.DragLeave += (s, e) => Spring(null, null); // something dragged can be taken along
            b.Tag = id + "|" + glyph + "|" + name; isleTabs[id] = b; Tool(b); return b;
        }

        string isleShut; DateTime isleHovered; System.Windows.Threading.DispatcherTimer isleRest; // isleShut: closed by a click, stays so until the mouse has left
        // The bar gets narrower when it closes, and the symbol may move away from under the mouse without the mouse having left it.
        void AwaitLeave(string id)
        {
            int off = 0; var from = DateTime.UtcNow; var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
            t.Tick += (s, e) =>
            {
                Border b; if (isleShut != id || !isleTabs.TryGetValue(id, out b)) { t.Stop(); return; }
                if ((DateTime.UtcNow - from).TotalMilliseconds < 400 || b.IsMouseOver) { off = 0; return; }
                if (++off > 1) { t.Stop(); isleShut = null; }
            };
            t.Start();
        }
        void Rest(Border b, string id)
        {
            if (isleRest != null) isleRest.Stop();
            if (Store.C.IsleClick || isle == id || isleShut == id) return;
            var since = DateTime.UtcNow; var t = isleRest = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(30) };
            t.Tick += (s, e) =>
            {
                if (!b.IsMouseOver || b.Parent == null || isle == id || isleShut == id || !shown || Mouse.LeftButton == MouseButtonState.Pressed) { t.Stop(); return; }
                // A page that is open is not taken away by just passing by, and settings or a search not at all.
                if (moving || (DateTime.UtcNow - since).TotalMilliseconds < (flyShown ? 380 : 130)) return;
                t.Stop(); if (flyShown && (settingsOpen || launchOpen || stashPinned)) return;
                isleHovered = DateTime.UtcNow; ShowIsle(id);
            };
            t.Start();
        }

        void ShowIsle(string id)
        {
            if (!Slender || isle == id) return;
            if (flyShown) CloseFlyout();
            bool turns = isle != "" && id != ""; isle = id; tileApp = null; wasIn = false;
            Swell(() =>
            {
                if (Tiled) DrawTiles();
                foreach (var x in isles) x.Value.Visibility = x.Key == isle ? Visibility.Visible : Visibility.Hidden; // still measured
                var row = (StackPanel)isleTabs["apps"].Parent;
                foreach (var x in isleTabs.Values.ToList()) { int n = row.Children.IndexOf(x); var q = ((string)x.Tag).Split('|'); row.Children.RemoveAt(n); row.Children.Insert(n, IsleTab(q[0], q[1], q[2])); }
                Refit(); Sizes(Here0);
            });
            ShowAlerts();
            if (Moves && shown && !moving && isle != "" && !turns) Arrive(isles[isle], Pole ? 0 : Side == AtTop ? -14 : 14, true, 260); // from page to page it is just there
        }

        // Makes a change and lets the panel grow or shrink to the new size.
        bool swelling; int swells;
        void Swell(Action change)
        {
            double w = panel.ActualWidth, h = panel.ActualHeight; var at = panel.Margin; var under = panelShadow.Margin; var bar = isleBar == null ? new Thickness() : isleBar.Margin; bool open = isleBodies != null && w > PoleBar + 2 && h > BarH + 4;
            swells++; Still(); swelling = true; try { change(); } finally { swelling = false; }
            if (!Slender) return;
            if (Math.Abs(panel.Width - w) < 1 && Math.Abs(panel.Height - h) < 1) { Glaze(); return; } // another page of the same size
            if (!Moves || !shown || moving || w < 1) { Glaze(); return; }
            var time = TimeSpan.FromMilliseconds(Ms(300)); var ease = new System.Windows.Media.Animation.QuinticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            Action<FrameworkElement, DependencyProperty, double, double> run = (e, p, a, b) => { if (Math.Abs(a - b) >= 0.5) e.BeginAnimation(p, new System.Windows.Media.Animation.DoubleAnimation(a, b, time) { EasingFunction = ease, FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop }); };
            Action<FrameworkElement, Thickness, Thickness> slide = (e, a, b) => { if (a != b) e.BeginAnimation(MarginProperty, new System.Windows.Media.Animation.ThicknessAnimation(a, b, time) { EasingFunction = ease, FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop }); };
            var tall = new System.Windows.Media.Animation.DoubleAnimation(h, panel.Height, time) { EasingFunction = ease, FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop }; int turn = ++swells;
            if (isle != "" && open)
            {
                // From page to page: what is on it has its final size and place at once, and the edge of the panel moves over it.
                panel.UpdateLayout(); isleBodies.Height = isleBodies.ActualHeight; isleBodies.VerticalAlignment = Side == AtBottom ? VerticalAlignment.Bottom : VerticalAlignment.Top;
                Glaze(panel, Flat ? FlatAt : Gap, PanelW, Math.Max(h, panel.Height)); PlaceNotes(); var glass = panel.Background as ImageBrush;
                if (glass != null && Math.Abs(panel.Width - w) < 1) { glass = glass.Clone(); glass.Stretch = Stretch.UniformToFill; glass.AlignmentX = AlignmentX.Left; glass.AlignmentY = Side == AtBottom ? AlignmentY.Bottom : AlignmentY.Top; panel.Background = glass; }
            }
            else Glaze();
            tall.Completed += (s, e) => { if (turn != swells) return; Still(); if (shown) Glaze(); };
            run(panel, WidthProperty, w, panel.Width); run(panelShadow, WidthProperty, w + 48, panelShadow.Width); slide(panel, at, panel.Margin); slide(panelShadow, under, panelShadow.Margin); if (Pole && isleBar != null) slide(isleBar, bar, isleBar.Margin); panel.BeginAnimation(HeightProperty, tall);
        }
        // Ends the way to another size. What is there afterwards is the size that was wanted.
        void Still()
        {
            foreach (var e in new[] { panel, panelShadow, isleBar }) if (e != null) { e.BeginAnimation(WidthProperty, null); e.BeginAnimation(HeightProperty, null); e.BeginAnimation(MarginProperty, null); }
            if (isleBodies != null) { isleBodies.ClearValue(HeightProperty); isleBodies.ClearValue(VerticalAlignmentProperty); }
        }

        // As large as what is in it. Called whenever that may have changed.
        void Refit()
        {
            // What was just put in is only noticed further up at the next layout: ask again all the way.
            if (Laid) foreach (var x in new DependencyObject[] { grid, rail, sections }) for (var y = x; y != null && y != panel; y = (y is Visual ? VisualTreeHelper.GetParent(y) : null) ?? LogicalTreeHelper.GetParent(y)) { var e = y as UIElement; if (e != null) e.InvalidateMeasure(); }
            if (Flat && !Isle)
            {
                // The icons decide how low the panel can be.
                if (flatApps == null || flatHead == null) return; // still being built
                flatApps.InvalidateMeasure(); flatApps.Measure(new Size(AppsW, double.PositiveInfinity)); flatHead.InvalidateMeasure(); flatHead.Measure(new Size(Board ? TimeW - 12 : PanelW, double.PositiveInfinity)); double tall = flatHead.DesiredSize.Height, need = flatApps.DesiredSize.Height;
                need = Math.Ceiling(Board ? Math.Max(need, tall + 12 + 8 + 48) + 20 + ShelfH + 8 : need + 22 + tall) + 2; flatApps.InvalidateMeasure(); flatHead.InvalidateMeasure();
                if (Math.Abs(need - flatNeed) < 1) return;
                flatNeed = need; if (panel.Child != null && panelShadow != null) { Sizes(Here0); if (shown && !moving) Glaze(); }
                return;
            }
            if (!Slender || isleBar == null || isles.Count == 0) return;
            isleBar.Measure(Pole ? new Size(PoleBar - 2, double.PositiveInfinity) : new Size(double.PositiveInfinity, BarH)); double w = Pole ? Math.Ceiling(isleBar.DesiredSize.Height) + 14 : Math.Ceiling(isleBar.DesiredSize.Width) + 10; isleBar.InvalidateMeasure();
            // As high as the page that is open. The bar keeps its place, so nothing moves away from under the mouse.
            double h = isle == "" ? isleTall : 0;
            foreach (var b in isles.Where(x => x.Key == isle).Select(x => x.Value))
            {
                var v = b as ScrollViewer; var c = v == null ? b : (FrameworkElement)v.Content;
                c.InvalidateMeasure(); c.Measure(new Size(BodyW, double.PositiveInfinity)); h = Math.Max(h, Math.Ceiling(c.DesiredSize.Height) + (Pole ? 22 : 12)); c.InvalidateMeasure(); b.InvalidateMeasure();
            }
            if (Pole) h = Math.Min(h, 520); if (Math.Abs(w - barLong) < 1 && Math.Abs(h - isleTall) < 1) return;
            barLong = w; barLongs[Flat ? 1 : 0] = w; isleTall = h; if (panel.Child == null || panelShadow == null) return;
            Sizes(Here0); if (shown && !moving && !swelling) Glaze();
        }
    }
    // As high as whole lines of its content, so that no line shows only in part.
    public class Whole : Decorator
    {
        public double Step; public bool Top; // Top: what is left over stays below
        double Fit(double h) { return double.IsInfinity(h) ? h : Math.Max(1, Math.Floor((h + 0.5) / Step)) * Step; }
        protected override Size MeasureOverride(Size s) { Child.Measure(new Size(s.Width, Fit(s.Height))); return Child.DesiredSize; }
        protected override Size ArrangeOverride(Size s) { double h = Math.Min(Fit(s.Height), Child.DesiredSize.Height); Child.Arrange(new Rect(0, Top ? 0 : Math.Max(0, Math.Floor((s.Height - h) / 2)), s.Width, h)); return s; }
    }
    // One below the other, or with Least set in as many columns as there is room for. What belongs together stays together,
    // and every group goes where there is the most room.
    public class Flow : StackPanel
    {
        public double Least; public Func<UIElement, object> Key; const double Between = 12, Under = 8;

        List<Rect> Lay(double width, out double high)
        {
            int n = Math.Max(1, (int)((width + Between) / (Least + Between)));
            int groups = Children.Cast<UIElement>().Select(Key).Distinct().Count(); n = Math.Max(1, Math.Min(n, groups));
            double w = Math.Floor((width - Between * (n - 1)) / n); var at = new double[n]; var l = new List<Rect>(); object last = null; int c = 0; bool any = false;
            foreach (UIElement e in Children)
            {
                var k = Key(e);
                if (!any || !Equals(k, last)) { c = Array.IndexOf(at, at.Min()); if (at[c] > 0) at[c] += Under; last = k; any = true; }
                e.Measure(new Size(w, double.PositiveInfinity));
                l.Add(new Rect(c * (w + Between), at[c], w, e.DesiredSize.Height)); at[c] += e.DesiredSize.Height;
            }
            high = at.Max(); return l;
        }
        protected override Size MeasureOverride(Size s)
        {
            if (Least <= 0 || double.IsInfinity(s.Width)) return base.MeasureOverride(s);
            double h; Lay(s.Width, out h); return new Size(s.Width, h);
        }
        protected override Size ArrangeOverride(Size s)
        {
            if (Least <= 0) return base.ArrangeOverride(s);
            double h; int i = 0; foreach (var r in Lay(s.Width, out h)) Children[i++].Arrange(r);
            return s;
        }
    }
}
