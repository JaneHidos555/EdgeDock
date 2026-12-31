using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace EdgeDock
{
    public partial class PanelWindow : Window
    {
        const double RailW = 72, Gap = 8;
        double FlyW { get { return settingsOpen ? 372 + NavW : Isle ? PanelW : stashOpen ? StashW : 372; } } // the settings have a list of categories beside them
        const string DragFormat = "EdgeDockItem";

        readonly Scanner scanner = new Scanner();
        readonly Media media = new Media();
        readonly DispatcherTimer poll, mediaTimer;
        readonly HashSet<string> expanded = new HashSet<string>();
        IntPtr hwnd;
        double scale = 1, builtFor;                        // Windows display scaling, and the one everything was built for
        // The size from the appearance page. The window is told a higher or lower scaling for it, so that text and symbols are
        // really drawn in that size. Windows 7 has one scaling for everything; there the finished panel is stretched.
#if WIN7
        double Zoom { get { return Store.C.Zoom / 100.0; } }
        static double ScaleOf(System.Drawing.Rectangle wa) { return Screens.ScaleAt(wa); }
#else
        const double Zoom = 1;
        static double ScaleOf(System.Drawing.Rectangle wa) { return Screens.ScaleAt(wa) * Store.C.Zoom / 100.0; }
#endif
        double K { get { return scale * Zoom; } }            // panel units to screen pixels

        Border panel, flyout, mediaCard, gridCard;
        Panel rail; StackPanel sections;
        WrapPanel grid;
        Snapshot snap = new Snapshot();
        string signature;

        ShelfItem flyItem;          // what the flyout shows
        volatile bool shown;
        bool entered;
        bool pinnedNow; FrameworkElement pinMark;
        bool pinned { get { return pinnedNow; } set { pinnedNow = value; if (pinMark != null) { pinMark.Visibility = value ? Visibility.Visible : Visibility.Collapsed; Refit(); } } }
        // Open menus, dialogs and drags keep the panel visible. Menus are asked themselves, not counted: one that
        // vanishes together with its row does not always say goodbye.
        int held;
        readonly List<ContextMenu> menus = new List<ContextMenu>();
        int hold { get { menus.RemoveAll(m => !m.IsOpen); return held + menus.Count + (Asked() ? 1 : 0); } }
        // A question is open, whoever asks it: one that belongs to the panel switches it off meanwhile, others are in front.
        bool Asked()
        {
            if (hwnd == IntPtr.Zero) return false; if (!Native.IsWindowEnabled(hwnd)) return true;
            var f = Native.GetForegroundWindow(); uint pid; if (f == IntPtr.Zero || f == hwnd || Native.GetWindowThreadProcessId(f, out pid) == 0 || pid != (uint)System.Diagnostics.Process.GetCurrentProcess().Id) return false;
            string c = Native.Class(f); return c == "#32770" || c == "OperationStatusWindow";
        }
        DateTime? outSince;
        Point dragStart; object dragItem; bool dragged;

        public PanelWindow()
        {
            // A flat panel needs no graphics card, and its driver alone would take about 70 MB in this process.
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ShowInTaskbar = false;
            ShowActivated = false; Topmost = true; ResizeMode = ResizeMode.NoResize;
            UseLayoutRounding = true; SnapsToDevicePixels = true; // with 125 or 150 % most things would start in the middle of a pixel and blur
            Title = "Portside";
            Theme.Refresh(); Slim();
            PreviewDragOver += (z, e) => WheelWhileDragging();
            Build();
            var wih = new WindowInteropHelper(this); hwnd = wih.EnsureHandle();
            Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x08000000 | 0x80); // never steals focus, not in Alt+Tab
            scale = ScaleOf(WF.Screen.PrimaryScreen.WorkingArea);

            HwndSource.FromHwnd(hwnd).AddHook(Hook); Ui.Flip = OnRight; Ui.Over = Side == AtTop ? 1 : Side == AtBottom ? -1 : 0; SetHotkey(); WatchClips(); WatchAlerts(); PreviewKeyDown += (s, e) => FolderKeys(e);
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (s, e) => Dispatcher.BeginInvoke(new Action(ScreensChanged));
            scanner.Updated += s => Dispatcher.BeginInvoke(new Action(() => Apply(s)));
            scanner.Start();
            poll = new DispatcherTimer(TimeSpan.FromMilliseconds(40), DispatcherPriority.Normal, (s, e) => Poll(), Dispatcher);
            StartPlugins(); StartSweeper(); Disk.Start(); Disk.Changed += () => Dispatcher.BeginInvoke(new Action(() => { if (settingsOpen && settingsPage == SitesAt) ShowSettings(); else if (launchOpen && findPart && !Disk.Partly) FillApps(); }), DispatcherPriority.Background);
            mediaTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (s, e) => { if (moving || blending) return; StayOnTop(); RefreshMedia(); Tick(); RefreshTray(); ReadLoad(); if (shown) { Plugins.Owner = hwnd; Plugins.Tick(); if (plugUiHost != null) plugUiHost.CheckTheme(); } }, Dispatcher);
            Dispatcher.BeginInvoke(new Action(async () => { await System.Threading.Tasks.Task.Delay(900); try { Warm(); } catch (Exception e) { Util.Log(e); } }), DispatcherPriority.ApplicationIdle);
            poll.Stop(); mediaTimer.Stop(); // both run only while the panel is open
            new System.Threading.Thread(WatchEdge) { IsBackground = true, Priority = System.Threading.ThreadPriority.AboveNormal }.Start();
            // Runs at the last step so context menus close when the user clicks elsewhere.
            AddHandler(ContextMenuService.ContextMenuOpeningEvent, new ContextMenuEventHandler((s, e) => Native.SetForegroundWindow(hwnd)));
        }

        // ---------- show and hide ----------

        double PanelHeight(System.Drawing.Rectangle wa) { return Math.Min(Store.C.PanelHeight, wa.Height / K - 40 - NoteRoom); }

        volatile HashSet<int> edges = Edges();

        // While hidden this thread is all that runs: a few cursor queries, without waking the UI. The time at the edge is
        // taken here, so that even a short touch counts.
        volatile bool asked;
        bool KeysOnly { get { return Store.C.NoEdge && HotkeyWorks; } } // without working keys nothing would bring it out any more
        void WatchEdge()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            long since = -1; bool ready = false;
            for (int n = 1; ; n++)
            {
                System.Threading.Thread.Sleep(15);
                if (n % 64 == 0) Taskbar.Keep();
                if ((shown && !alone) || KeysOnly || Store.C.Light) { ready = false; since = -1; continue; }
                Native.POINT c;
                if (!Native.GetCursorPos(out c)) continue;
                if (!Touches(c)) { ready = true; since = -1; Nearing(c); continue; }
                if (!ready || asked) continue; // just closed with the mouse still at the edge: it has to leave first
                if (since < 0) since = clock.ElapsedMilliseconds;
                bool button = Native.GetAsyncKeyState(1) < 0; // dragging a file here opens it too, after a longer pause
                if (clock.ElapsedMilliseconds - since < (button ? Math.Max(400, Store.C.ShowDelay) : Store.C.ShowDelay)) continue;
                asked = true;
                Dispatcher.BeginInvoke(new Action(() => { try { Touched(c); } finally { asked = false; } }), DispatcherPriority.Send);
            }
        }

        void Touched(Native.POINT c)
        {
            if (shown && !alone) return;
            var sc = WF.Screen.FromPoint(new System.Drawing.Point(c.X, c.Y));
            // The same screen, whatever its free area is by now: that changes when the taskbar is hidden. With the button down only for something that is dragged.
            if (alone) { if (!moving && !viewing && (dragItem != null || Native.GetAsyncKeyState(1) >= 0) && sc.Bounds.Contains(area.Left + 10, area.Top + 10) && Zone(sc).Contains(c.X, c.Y)) Unfold(); return; }
            // Only next to the shelf, so resizing or snapping windows elsewhere on the edge is undisturbed.
            if (!Zone(sc).Contains(c.X, c.Y) || Native.ForegroundIsFullscreen(sc.Bounds)) return;
            ShowPanel(sc);
            visited = false;
        }

        bool wasIn; static readonly int[] IsleWaits = { 1000, 350, 2500 }; // wasIn: the mouse has been on it since something was opened
        bool visited; // after a short touch the mouse may already be elsewhere: leave time to come back
        void Poll()
        {
            if (!shown) return;
            if (alertWindow != null) alertWindow.Follow();
            Native.POINT c; Native.GetCursorPos(out c);
            var now = DateTime.UtcNow;
            bool inside = Hit(panel, c) || NoteHit(c) || (flyShown && Hit(flyout, c)) || (peek != null && peek.Under(c));
            if (inside) { entered = visited = wasIn = true; outSince = null; return; }
            if (alone && settingsOpen) { outSince = null; if (hold == 0 && SettingsLeft(c)) HidePanel(); return; }
            if (Native.GetAsyncKeyState(1) < 0 && !Native.IsOwn(c)) foreach (var m in menus.ToArray()) m.IsOpen = false; // clicked somewhere else
            if (pinned && wasIn && Slender && Store.C.IsleBack != 3 && hold == 0 && !moving && !Typing() && !settingsOpen && (isle != "" || flyShown) && Native.GetAsyncKeyState(1) >= 0)
            {
                if (outSince == null) outSince = now;
                if ((now - outSince.Value).TotalMilliseconds > IsleWaits[Store.C.IsleBack < 0 || Store.C.IsleBack > 2 ? 0 : Store.C.IsleBack]) { outSince = null; if (isle != "") ShowIsle(""); else CloseFlyout(); }
                return;
            }
            if (pinned || hold > 0 || Typing()) { outSince = null; return; }
            if (outSince == null) outSince = now;
            if ((now - outSince.Value).TotalMilliseconds > (!entered ? 4000 : visited ? Store.C.HideDelay : Math.Max(1200, Store.C.HideDelay))) HidePanel();
        }

        bool Hit(FrameworkElement e, Native.POINT c)
        {
            if (!e.IsVisible || e.ActualWidth == 0) return false;
            var p = e.PointFromScreen(new Point(c.X, c.Y));
            double near = OnRight ? 2 : 6, far = OnRight ? 6 : 2, high = Flat ? Gap + 6 : 10;
            return p.X > -Gap - near && p.Y > -high && p.X < e.ActualWidth + Gap + far && p.Y < e.ActualHeight + high;
        }

        public void Summon() { if (Store.C.Light) { SettingsOnly(); return; } if (shown && alone) { Unfold(); entered = false; } if (!shown) { ShowPanel(WF.Screen.PrimaryScreen); entered = false; } }

        void ShowPanel(WF.Screen sc)
        {
            bool deep = tileApp != null; tileApp = null;
#if WIN7
            Shots.Front();
#endif
            var wa = sc.WorkingArea; if (Slender && isle != "") { isle = ""; Build(); } // small again
            else if (deep && Tiled) DrawTiles();
            if ((DateTime.UtcNow - hiddenAt).TotalMinutes > 2) picked.Clear(); // long forgotten
            scale = ScaleOf(wa);
            if (Theme.Refresh() || builtFor != scale) Build();
            Gone();
            if (!IsVisible && (leaving == null || leaving.Over)) TakeBackdrop(wa); // still sliding out: keep the picture from last time
            area = wa;
            screenBeside = Beside(wa);
            Seat(); Screens.Fit(this, hwnd, scale);
            Height = wa.Height / scale;
            Seat();
            Sizes(wa);
            Glaze();
            shown = true; entered = visited = true; outSince = null; ShowAlerts();
            scanner.Active = true; scanner.Wake();
            poll.Start(); mediaTimer.Start(); Plugins.Seen(true); if (stripOpen) { stripOpen = false; FillStrip(); }
            RebuildRail(); Tick(); RefreshTray(); ReadLoad();
            moving = coming = true; Unkeep(); // comes out together with the panel
            bool early = Moves && warmed;
            if (early) Come(); // the picture sets off first; the real panel is drawn while it is already moving
            if (Moves) ((UIElement)Content).Opacity = 0.01;
            Cloak(true); Show(); warmed = true; Unveil();
            Screens.Fit(this, hwnd, scale);
            Seat();
            Native.SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x13); // back on top without activating
            if (early) { if (ride != null) ride.Raise(); } else if (Moves) Come(); else Stand(null);
        }

        // A screen was plugged in or out, or its scaling was changed.
        // Windows moves things little by little, and says so several times: it is looked at again until it has settled.
        int screenTurn;
        async void ScreensChanged()
        {
            edges = Edges(); int mine = ++screenTurn; bool first = true;
            foreach (int ms in new[] { 600, 1400, 3000 })
            {
                await System.Threading.Tasks.Task.Delay(ms); for (int n = 0; n < 60 && moving; n++) await System.Threading.Tasks.Task.Delay(50);
                if (mine != screenTurn) return; edges = Edges();
                try
                {
                    if (shown && !moving) // otherwise the next opening fits itself
                    {
                        var wa = WF.Screen.FromHandle(hwnd).WorkingArea; double k = ScaleOf(wa);
                        if (first || wa != area || k != scale) { first = false; area = wa; scale = k; screenBeside = Beside(wa); Screens.Fit(this, hwnd, k); Height = wa.Height / k; Seat(); Relayout(); } else Seat();
                    }
                    ShowAlerts();
                }
                catch (Exception e) { Util.Log(e); }
            }
        }

        // What was open beside the panel, and how far down, comes back with it.
        bool keptEnd; object kept; string keptDir; double keptAt; bool settled, coming; ScrollViewer flyScroll;
        void Keep()
        {
            if (!settled) return; // closed again before it was back
            settled = false;
            kept = skinFor != null ? null : flyItem ?? (stashOpen ? (object)"stash" : null);
            keptDir = flyDir; keptEnd = stashOpen && stashScroll != null && stashScroll.VerticalOffset >= stashScroll.ScrollableHeight - 1; // then it follows what is new
            keptAt = stashOpen && stashScroll != null ? stashScroll.VerticalOffset : flyItem != null && flyScroll != null ? flyScroll.VerticalOffset : 0;
        }
        void Unkeep()
        {
            if (flyShown) return;
            if (onlySettings) { ShowSettings(); Arrange(); return; }
            var it = kept as ShelfItem;
            if (it != null) { flyItem = it; flyDir = keptDir; ShowFlyout(it, keptAt); }
            else if (kept != null) { if (Again()) return; if (!keptEnd) stayAt = keptAt; ShowStash(); }
            else if (Store.C.OpenStash) ShowStash();
        }

        void HidePanel()
        {
            if (stashPinned && shown) { FoldIn(); return; }
            EndShift(); Keep(); restPage = stashOpen ? flyout.Child : null; restKey = stashOpen ? StashKey() : null;
            coming = false; shown = false; hiddenAt = DateTime.UtcNow; scanner.Active = false; EndPeek(); Spring(null, null);
            poll.Stop(); mediaTimer.Stop(); Plugins.Seen(false);
            CloseFlyout();
            Go(); if (alone) { alone = false; Arrange(); }
            Rest(); SweepStash(); ShowAlerts();
        }

        // Gives memory back once the panel has not been used for a while. Right away would make the next opening wait for it.
        async void Rest()
        {
            var closed = hiddenAt;
            await System.Threading.Tasks.Task.Delay(RestAfter);
            if (shown || hiddenAt != closed) return;
            backdrop = null; flyout.Child = restPage = null;
            if (Theme.Glass) { panel.Background = flyout.Background = Theme.Panel; foreach (var v in noteViews) if (v.Card != null) { v.Card.Background = Theme.Panel; v.Seen = null; v.Behind = null; } }
            Icons.Trim(StashStore.IsLoaded ? LastPictures().ToArray() : null); canvases.Clear(); Flight.Forget(); Glass.Forget();
            await System.Threading.Tasks.Task.Run(() =>
            {
                GiveBack();
                if (!shown) Native.SetProcessWorkingSetSize(new IntPtr(-1), new IntPtr(-1), new IntPtr(-1));
            });
        }

        static int RestAfter = 60000;
        bool warmed; // has been drawn once
        bool moving; // on its way in: nothing is redrawn meanwhile
        System.Drawing.Rectangle area; bool screenBeside;

        void Seat() { Native.SetWindowPos(hwnd, IntPtr.Zero, SeatX(area), area.Top, 0, 0, 0x15); }
        async void ToggleTaskbar()
        {
            Taskbar.Set(!Store.C.HideTaskbar);
            await System.Threading.Tasks.Task.Delay(400); // until Windows has worked out the free area again
            if (!shown) return;
            area = WF.Screen.FromHandle(hwnd).WorkingArea;
            Height = area.Height / scale; Seat();
            Relayout();
        }

        // Rebuilds everything after a change of theme or size, keeping the settings page open.
        void Relayout()
        {
            bool open = flyShown; double at = stashOpen && stashScroll != null ? stashScroll.VerticalOffset : flyItem != null && flyScroll != null ? flyScroll.VerticalOffset : 0;
            Theme.Refresh();
            var wa = WF.Screen.FromHandle(hwnd).WorkingArea;
            scale = ScaleOf(wa);
            Build();
            if (shown) { Screens.Fit(this, hwnd, scale); Height = wa.Height / scale; Seat(); }
            Sizes(wa);
            Glaze();
            RefreshMedia();
            still = open; // it was there already
            if (settingsOpen) ShowSettings(); else if (stashOpen) { if (open) stayAt = at; ShowStash(); } else if (centerOpen) ShowCenter(); else if (launchOpen) ShowLauncher(); else if (notesOpen) ShowNotes(); else if (skinFor != null) ShowSkin(skinFor); else if (flyItem != null) ShowFlyout(flyItem, at);
            still = false;
        }

        // ---------- liquid glass ----------

        Glass backdrop;

        void TakeBackdrop(System.Drawing.Rectangle wa)
        {
            backdrop = Theme.Glass ? Behind(new System.Drawing.Rectangle(SeatX(wa), wa.Top, Flat ? wa.Width : Math.Min(wa.Right - SeatX(wa), (int)((2 * Gap + MaxWide + MaxStash + 60) * K)), wa.Height)) : null;
        }

        void Glaze() { Glaze(panel, Flat ? FlatAt : Gap, PanelW); if (flyShown) Glaze(flyout, PageAt, FlyW); PlaceNotes(); }
        void Glaze(Border b, double left, double width, double high = double.NaN)
        {
            if (double.IsNaN(high)) high = b.Height;
            bool on = Theme.Glass && backdrop != null;
            b.BorderThickness = new Thickness(on ? 0 : 1);
            b.Background = on ? backdrop.Render((OnRight ? Width / Zoom - left - width : left) * K, (Side == AtTop ? (b == flyout ? PageIn : Gap) : Side == AtBottom ? Height / Zoom - high - (b == flyout ? PageIn : Gap) : Pole && b == panel ? PoleTop(high) : (Height / Zoom - high) / 2 + (b == flyout ? PageLower : Lower)) * K, (int)(width * K), (int)(high * K), Store.C.Radius * K, K, Theme.Dark, Store.C.Style == 2, Store.C.GlassOpacity / 100.0, Store.C.Back.Length > 0 ? Theme.Back : (Color?)null) : Theme.Panel;
        }

        // The panel has to step aside for a moment so that it is not part of its own background.
        async void SetStyle(int style)
        {
            Store.C.Style = style; Store.Save();
            Theme.Refresh();
            if (style > 0)
            {
                held++;
                Opacity = 0;
                await System.Threading.Tasks.Task.Delay(120);
                TakeBackdrop(WF.Screen.FromHandle(hwnd).WorkingArea);
                Opacity = 1; held--;
            }
            Relayout();
        }

        // Something was opened. The panel stays as long as the mouse is on it, so that one can go on clicking.
        void Leave()
        {
            if (pinned) return;
            Native.POINT c; Native.GetCursorPos(out c);
            if (Store.C.QuickClose || !shown || !(Hit(panel, c) || NoteHit(c) || flyShown && Hit(flyout, c))) { HidePanel(); return; }
            wrote = DateTime.MinValue; entered = visited = true; outSince = null;
        }

        // ---------- layout ----------

        static Border Surface(double width)
        {
            return new Border
            {
                Width = width, CornerRadius = new CornerRadius(Store.C.Radius), Background = Theme.Panel, BorderBrush = Theme.Line, BorderThickness = new Thickness(1),
                HorizontalAlignment = Along, VerticalAlignment = Upright
            };
        }

        // The shadow is a layer of its own, behind the panel.
        FrameworkElement Shadow(Border of)
        {
            var g = new Shade(of.CornerRadius.TopLeft, K, Theme.Dark)
            {
                Width = of.Width + 48, Margin = From((OnRight ? of.Margin.Right : of.Margin.Left) - 24, 24), IsHitTestVisible = false,
                HorizontalAlignment = Along, VerticalAlignment = Upright
            };
            g.SetBinding(HeightProperty, new System.Windows.Data.Binding("Height") { Source = of, Converter = new Taller() });
            g.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("Visibility") { Source = of });
            return g;
        }

        // A panel larger or smaller than 100 % goes back to the other way of drawing text, so there the content is kept as a picture.
        // Lists of cards do that card by card.
        ScrollViewer Scroll(UIElement c, bool cards = false)
        {
            if (!cards && Zoom != 1) c.CacheMode = new BitmapCache { RenderAtScale = K, SnapsToDevicePixels = true };
            var v = new ScrollViewer { Content = c, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
            new Glider(v, () => K);
            return v;
        }

        void Build()
        {
            FontFamily = Theme.Font;
            RemoveHandler(ContextMenuOpeningEvent, new ContextMenuEventHandler(DressOpening)); AddHandler(ContextMenuOpeningEvent, new ContextMenuEventHandler(DressOpening), true);
            EndShift(); Land(); builtFor = scale; Icons.Scale = K; Letters.Apply(this, K);
            Widen(RailW + MainW + FlyW + 60);
            var root = new Grid { LayoutTransform = new ScaleTransform(Zoom, Zoom) };
            panel = Surface(RailW + MainW);
            panel.Margin = From(Gap);
            flyout = Surface(FlyW);
            flyout.Margin = From(Gap + RailW + MainW + Gap);
            flyout.Visibility = Visibility.Collapsed; flyShown = false;
            flyout.AllowDrop = true;
            flyout.DragOver += (s, e) => OverPage(e);
            flyout.PreviewMouseDown += (s, e) => { if (e.ChangedButton == MouseButton.XButton1 && flyItem != null && skinFor == null && Upper() != null) { e.Handled = true; Up(); } };
            flyout.Drop += (s, e) => DropOnPage(e);

            // Left: the shelf (EdgeShelf).
            noteViews.Clear(); noteStrip = null; stripView = null; noteBadge = null; flatApps = null; flatHead = isleBar = null; isles.Clear(); isleTabs.Clear(); // nothing measures what is no longer there
            rail = Slender ? (Panel)new WrapPanel { ItemWidth = RailItem } : new StackPanel { Orientation = Board ? Orientation.Horizontal : Orientation.Vertical }; rail.Margin = new Thickness(0, 4, 0, 4);
            var foot = new StackPanel { Margin = new Thickness(0, 2, 0, 10) };
            foot.Children.Add(Meter());
            var pinButton = Ui.Button("\uE77A", "面板已固定，点一下恢复自动收起", () => { pinned = false; if (settingsOpen) ShowSettings(); else if (stashOpen) { Stay(); ShowStash(); } else if (skinFor != null) ShowSkin(skinFor); else if (flyItem != null) ShowFlyout(flyItem); }, 40, 16);
            ((TextBlock)pinButton.Child).Foreground = Theme.Accent;
            pinMark = pinButton; pinned = pinnedNow; foot.Children.Add(pinButton);
            foot.Children.Add(Ui.Button("\uE710", "添加到文件架", AddMenu, 40, 16));
            // Without the clock the control center needs a door of its own.
            if (Store.C.Hidden.Contains("clock") && !Store.C.Hidden.Contains("center")) foot.Children.Add(Ui.Button("\uE9E9", "控制中心", ToggleCenter, 40, 16));
            var bar = Ui.Button("\uE90E", Store.C.HideTaskbar ? "显示系统任务栏" : "隐藏系统任务栏", ToggleTaskbar, 40, 16);
            if (Store.C.HideTaskbar) ((TextBlock)bar.Child).Foreground = Theme.Accent; if (Store.C.Hidden.Contains("taskbar")) bar.Visibility = Visibility.Collapsed;
            bar.Tag = "taskbar"; foot.Children.Add(bar);
            var desk = Ui.Button("\uE7F4", "返回桌面，再点一下回来", ShowDesktop, 40, 16); desk.Tag = "desk"; if (Store.C.Hidden.Contains("desk")) desk.Visibility = Visibility.Collapsed; foot.Children.Add(desk);
            var gear = new Grid { Width = 40, Height = 40 }; gear.Children.Add(Ui.Button("\uE713", "设置", ToggleSettings, 40, 16)); gear.Children.Add(updateMark = Dot(Updater.State == Stage.Ready)); foot.Children.Add(gear);
            for (int n = 1; n < foot.Children.Count; n++) Tool((FrameworkElement)foot.Children[n]); // not the meter
            var railDock = new DockPanel();
            DockPanel.SetDock(foot, Dock.Bottom);
            var clock = Clock(); var stash = StashIcon(); var find = LaunchIcon(); if (Store.C.Hidden.Contains("apps")) find.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(stash, Dock.Top); DockPanel.SetDock(find, Dock.Top); var todo = NoteAt == NotePage && !Slender ? NoteIcon() : null; Tool(stash); Tool(find); Tool(todo); if (!Laid) { railDock.Children.Add(stash); railDock.Children.Add(find); if (todo != null) { DockPanel.SetDock(todo, Dock.Top); railDock.Children.Add(todo); } }
            var rule = new Border { Height = 1, Width = 30, Background = Theme.Track, Margin = new Thickness(0, 2, 0, 2) }; DockPanel.SetDock(rule, Dock.Top); railDock.Children.Add(rule);
            if (!Laid) { railDock.Children.Add(foot); railDock.Children.Add(Scroll(rail)); }
            var railBox = new Border { Width = RailW, Background = Theme.Rail, CornerRadius = OnRight ? new CornerRadius(0, Math.Max(0, Store.C.Radius - 1), Math.Max(0, Store.C.Radius - 1), 0) : new CornerRadius(Math.Max(0, Store.C.Radius - 1), 0, 0, Math.Max(0, Store.C.Radius - 1)), Child = railDock, AllowDrop = true };
            railBox.DragOver += (s, e) => { e.Handled = true; if (OfShelf) { e.Effects = DragDropEffects.Link; SortRail(e); } else e.Effects = DropEffect(e); };
            railBox.Drop += (s, e) => { Spring(null, null); DropOnRail(e); e.Handled = true; };

            // Right: everything that is open (DockDart).
            mediaCard = new Border { CornerRadius = new CornerRadius(14), Background = Theme.Card, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), Padding = new Thickness(8), Margin = new Thickness(0, 0, 0, 10), Visibility = Visibility.Collapsed };
            plugCards = new UniformGrid { Columns = 1 }; if (!Laid) plugCards = new StackPanel(); grid = new WrapPanel { Background = Brushes.Transparent }; gridHeld = null; WatchGrid();
            gridCard = new Border { Background = Theme.Card, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(TilePad, 6, TilePad, 4), Child = grid };
            var main = new DockPanel { Margin = new Thickness(12, 12, 12, 8) };
            var gridBar = BuildGridHead();
            DockPanel.SetDock(mediaCard, Dock.Top); DockPanel.SetDock(gridBar, Dock.Top); DockPanel.SetDock(gridCard, Dock.Top);
            var tray = BuildTray();
            if (Laid) panel.Child = Lying(railBox, clock, stash, find, foot, tray, todo);
            else if (Deck) panel.Child = Decked(railBox, clock, tray);
            else
            {
                DockPanel.SetDock(clock, Dock.Top); main.Children.Add(clock);
                if (NoteAt == NoteUnder) { var strip = NoteStrip(); strip.Margin = new Thickness(0, 0, 0, 10); DockPanel.SetDock(strip, Dock.Top); main.Children.Add(strip); }
                main.Children.Add(mediaCard); DockPanel.SetDock(plugCards, Dock.Top); main.Children.Add(plugCards);
                if (Split) { var some = new StackPanel(); some.Children.Add(gridBar); some.Children.Add(gridCard); main.Children.Add(TwoPages(some, BuildSections(), tray)); }
                else
                {
                    main.Children.Add(gridBar); main.Children.Add(gridCard);
                    DockPanel.SetDock(tray, Dock.Bottom); main.Children.Add(tray);
                    main.Children.Add(BuildSections());
                }

                var dock = new DockPanel();
                DockPanel.SetDock(railBox, OnRight ? Dock.Right : Dock.Left);
                dock.Children.Add(railBox); dock.Children.Add(main);
                panel.Child = dock;
            }
            var was = flyout.Parent as Panel; if (was != null) was.Children.Remove(flyout);
            flyHost = new Grid(); flyHost.Children.Add(flyShadow = Shadow(flyout)); flyHost.Children.Add(flyout); flyHost.Children.Add(pageGrip = PageGrip());
            root.Children.Add(flyHost); FloatNotes(root); root.Children.Add(panelShadow = Shadow(panel)); root.Children.Add(panel); root.Children.Add(grips = Grips());
            FitTiles(); Carry();
            Content = root;
            mediaState = null; signature = null;
            if (alone) Arrange();
            RebuildRail(); Apply(snap);
        }

        // ---------- media ----------

        string mediaState; ImageSource mediaArt; int mediaTurn;
        async void RefreshMedia()
        {
            int turn = ++mediaTurn; if (media.Changed == null) media.Changed = () => Dispatcher.BeginInvoke(new Action(() => { if (!moving && !blending) RefreshMedia(); }), DispatcherPriority.Background);
            var m = Store.C.Hidden.Contains("media") ? null : await media.Get(); if (turn != mediaTurn) return; // a later look is on its way
            string st = m == null ? "" : m.Title + "|" + m.Artist + "|" + m.Playing;
            if (st == mediaState && (m == null || m.Art == mediaArt)) return;
            mediaState = st; mediaArt = m == null ? null : m.Art; DrawMedia(m);
        }
        void DrawMedia(NowPlaying m)
        {
            playing = m; mediaCard.Visibility = m == null ? Visibility.Collapsed : Visibility.Visible; Beside();
            if (m == null) return;
            var d = new DockPanel { LastChildFill = true };
            var art = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(8), Background = m.Art == null ? Theme.Hover : new ImageBrush(m.Art) { Stretch = Stretch.UniformToFill } };
            if (m.Art == null && m.Exe != null) { var face = Ui.Img(26); Icons.Shell(face, m.Exe); art.Child = face; } else if (m.Art == null) art.Child = Ui.Glyph("\uE8D6", 16, Theme.Sub);
            bool tight = CardW < 250; double bw = tight ? 28 : 32, bs = tight ? 13 : 15; // no room for a title beside three buttons: they go below it
            var last = Ui.Button("\uF8AC", "上一首", async () => { await media.Previous(); }, bw, bs); var next = Ui.Button("\uF8AD", "下一首", async () => { await media.Next(); }, bw, bs);
            var play = Ui.Button(m.Playing ? "\uF8AE" : "\uF5B0", m.Playing ? "暂停" : "播放", async () => { await media.Toggle(); RefreshMedia(); }, bw, bs);
            var keys = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; foreach (var b in new[] { last, play, next }) keys.Children.Add(b); DockPanel.SetDock(art, Dock.Left); DockPanel.SetDock(keys, Dock.Right);
            var t = new StackPanel { Margin = new Thickness(10, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(Ui.Text(m.Title, 13, Theme.Text, true));
            if (tight) { foreach (Border b in keys.Children) b.Height = 22; keys.Margin = new Thickness(-6, 1, 0, -2); t.Children.Add(keys); Ui.Tip(t, string.IsNullOrEmpty(m.Artist) ? m.Title : m.Title + " - " + m.Artist, PlacementMode.Top); }
            else if (!string.IsNullOrEmpty(m.Artist)) t.Children.Add(Ui.Text(m.Artist, 11.5, Theme.Sub));
            d.Children.Add(art); if (!tight) d.Children.Add(keys); d.Children.Add(t);
            mediaCard.Child = d; if (Laid) Refit();
        }

        // ---------- sites, apps, open items ----------

        string appSignature;
        void Apply(Snapshot s)
        {
            FollowRenames(s);
            string sig = s.Signature() + Plugins.Stamp;
            snap = s;
            if (dragItem != null && (hold > 0 || Mouse.LeftButton == MouseButtonState.Pressed)) return; // do not redraw under a drag
            if (moving) return;
            if (sig == signature) return; if (listLate = ListHeld()) return;
            string apps = s.AppSignature();
            if (signature == null || apps != appSignature || plugTiles != PlugTiles()) { appSignature = apps; RebuildGrid(); } // a page with a new title does not touch the icons
            signature = sig;
            DrawPlugins();
            sections.Children.Clear(); listMoves.Clear();
            views = Arrange(s);
            if (!Listed) { } else if (Tiled) DrawTiles(); else foreach (var v in views) AddSection(v); // empty groups too: what was just made has to be seen
            if (noWindows != null) noWindows.Visibility = Laid && sections.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            targetView = null; CheckPeek(); if (Slender && isle == "wins") Refit();
        }

        // The sites and apps fold away like the groups below them.
        const string GridFold = "grid"; DockPanel gridHead; TextBlock gridArrow, gridCount, gridTitle;
        FrameworkElement BuildGridHead()
        {
            gridArrow = Ui.Glyph("\uE70D", 10, Theme.Sub); gridCount = Ui.Text("", 11.5, Theme.Sub); gridTitle = Ui.Text("应用", 12, Theme.Sub, true);
            gridCount.Margin = new Thickness(0, 0, 4, 0); gridTitle.Margin = new Thickness(5, 3, 9, 4);
            var fold = Ui.Hoverable(gridArrow, 7); fold.Width = 30; fold.Height = 24;
            gridHead = new DockPanel { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 4) };
            DockPanel.SetDock(fold, Dock.Right); DockPanel.SetDock(gridCount, Dock.Right);
            gridHead.Children.Add(fold); gridHead.Children.Add(gridCount); gridHead.Children.Add(gridTitle);
            Ui.Click(gridHead, () => { if (!Store.C.Collapsed.Remove(GridFold)) Store.C.Collapsed.Add(GridFold); Store.Save(); Glide(RebuildGrid); });
            return gridHead;
        }

        void RebuildGrid()
        {
            FillGrid();
            bool any = grid.Children.Count > 0, folded = !Laid && !Split && Store.C.Collapsed.Contains(GridFold);
            gridHead.Visibility = any && !Split ? Visibility.Visible : Visibility.Collapsed;
            gridCard.Visibility = any && !folded ? Visibility.Visible : Visibility.Collapsed;
            gridTitle.Text = Store.C.Hidden.Contains("apps") ? "常用网站" : "应用";
            gridArrow.Text = folded ? "\uE76C" : "\uE70D"; gridCount.Text = folded ? grid.Children.Count.ToString() : ""; if (Laid) FitTiles(); Refit();
        }

        void FillGrid()
        {
            grid.Children.Clear(); gridCard.Visibility = Visibility.Collapsed;
            if (!Store.C.Hidden.Contains("sites")) foreach (var x in Store.C.Sites)
            {
                var site = x;
                var img = Ui.Img(TilePx - 2);
                var holder = new Grid();
                var letter = Ui.Text(site.Name.Length > 0 ? site.Name.Substring(0, 1).ToUpper() : "?", TilePx * 0.57, Theme.Accent, true);
                letter.HorizontalAlignment = HorizontalAlignment.Center;
                holder.Children.Add(letter); holder.Children.Add(img);
                Icons.Site(img, site.Url, () => letter.Visibility = Visibility.Collapsed);
                var menu = Menu();
                FrameworkElement at = null;
                menu.Items.Add(Ui.Item("用哪个浏览器打开…", () => Dispatcher.BeginInvoke(new Action(() => Pop(BrowserMenu(site, RebuildGrid), at)))));
                menu.Items.Add(Ui.Item("编辑…", () => EditSite(site)));
                menu.Items.Add(Ui.Item("移除", () => { Store.C.Sites.Remove(site); Store.Save(); RebuildGrid(); }));
                at = AddTile(holder, site.Name, false, () => { OpenSite(site); Leave(); }, menu, site);
            }
            bool own = !Store.C.Hidden.Contains("apps"); var pins = own ? Store.C.Apps : new List<AppItem>(); var tiles = new List<Tuple<string, Action>>();
            foreach (var x in pins)
            {
                var a = x; var run = Runs(a, pins);
                var menu = Menu();
                string icon = Util.IconOf(a.Exe, a.Aumid);
                menu.Items.Add(Ui.Item("换图标…", () => DressApp(a.Key, icon, a.Name))); if (TeamsOn) menu.Items.Add(TeamsFor(a));
                menu.Items.Add(Ui.Item("取消固定", () => { pins.Remove(a); Store.Save(); RebuildGrid(); }));
                tiles.Add(Tuple.Create(a.Key, (Action)(() => AddAppTile(a.Key, icon, a.Name, run, () => Recall.Or(a.Exe, a.Aumid, () =>
                {
                    if (a.Path != null && a.Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(a.Path)) Util.Start(a.Path);
                    else if (!string.IsNullOrEmpty(a.Aumid)) Util.Start("explorer.exe", "shell:AppsFolder\\" + a.Aumid);
                    else Util.Start(File.Exists(a.Path) ? a.Path : a.Exe);
                }), menu, a))));
            }
            foreach (var x in own ? Loose(pins) : new List<RunningApp>())
            {
                var r = x; var menu = Menu();
                menu.Items.Add(Ui.Item("换图标…", () => DressApp(r.Key, Util.IconOf(r.Exe, r.Aumid), r.Name))); if (TeamsOn) menu.Items.Add(TeamsFor(new AppItem { Name = r.Name, Path = r.Exe, Exe = r.Exe, Aumid = r.Aumid }));
                menu.Items.Add(Ui.Item("固定到边栏", () =>
                {
                    pins.Add(new AppItem { Name = r.Name, Path = r.Exe, Exe = r.Exe, Aumid = r.Aumid }); Store.Save(); RebuildGrid();
                }));
                tiles.Add(Tuple.Create(r.Key, (Action)(() => AddAppTile(r.Key, Util.IconOf(r.Exe, r.Aumid), r.Name, r, null, menu, r.Key))));
            }
            foreach (var x in PlugsAt("app")) { var it = x; tiles.Add(Tuple.Create(it.Sec, (Action)(() => PlugTile(it)))); }
            plugTiles = PlugTiles();
            // What the user has never moved comes after the rest.
            var order = Store.C.AppOrder; foreach (var x in tiles.OrderBy(q => { int i = order.IndexOf(q.Item1); return i < 0 ? int.MaxValue : i; })) x.Item2();
        }

        void AddAppTile(string key, string icon, string name, RunningApp run, Action launch, ContextMenu menu, object pin = null)
        {
            var img = AppFace(key, icon, TilePx);
            FrameworkElement tile = null;
            tile = AddTile(img, name, run != null, () =>
            {
                if (run != null)
                {
                    foreach (var h in run.Windows.Take(1)) Shrink.To(h, img);
                    // A click on the app already in front moves on to its next window, or puts away the only one.
                    if (run.Windows.Count == 1 && PutAway(run.Windows[0], "w" + run.Windows[0], true)) { Leave(); return; }
                    int i = run.Windows.IndexOf(Native.GetForegroundWindow());
                    Scanner.Bring(i == 0 && run.Windows.Count > 1 ? run.Windows[run.Windows.Count - 1] : run.Windows[0]);
                }
                else launch();
                Leave();
            }, menu, pin);
            var item = pin as AppItem; Droppable((Border)tile, key, () => { if (run != null) Native.Activate(run.Windows[0]); else if (item != null) System.Threading.Tasks.Task.Run(() => { try { Recall.Back(item.Exe, item.Aumid); } catch (Exception e) { Util.Log(e); } }); });
            if (run == null) return;
            if (Calls(run.Exe)) ((Grid)tile.Parent).Children.Add(new System.Windows.Shapes.Ellipse { Width = 9, Height = 9, Fill = Brushes.Red, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 3, 0), IsHitTestVisible = false });
            if (!Store.C.NoAppPeek) AppPeekable(tile, run);
        }

        // Something dragged here and held for a moment brings the program to the front, to be let go in its window.
        // Files let go on the icon itself: the program comes as well, and they are ready to be pasted there.
        void Droppable(Border tile, string key, Action front)
        {
            Func<DragEventArgs, bool> files = e => e.Data.GetDataPresent(DataFormats.FileDrop) && (e.AllowedEffects & DragDropEffects.Copy) != 0; tile.AllowDrop = true;
            tile.DragOver += (s, e) => { bool fits = files(e); e.Effects = fits ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; if (fits) tile.Background = Theme.Active; Spring("app:" + key, front); };
            tile.DragLeave += (s, e) => { Spring(null, null); tile.Background = Brushes.Transparent; };
            tile.Drop += (s, e) =>
            {
                e.Handled = true; Spring(null, null); tile.Background = Brushes.Transparent; var l = files(e) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null; e.Effects = l == null ? DragDropEffects.None : DragDropEffects.Copy; if (l == null) return;
                Dispatcher.BeginInvoke(new Action(async () => { bool ok = await ClipData.SetFiles(hwnd, l); Beside(tile, ok ? "已复制，到窗口里按 Ctrl+V" : "剪贴板被别的程序占着，稍后再试"); front(); }));
            };
        }
        // A word beside an icon, for a moment.
        async void Beside(FrameworkElement of, string say)
        {
            var p = new Popup { PlacementTarget = of, Placement = PlacementMode.Bottom, VerticalOffset = 4, AllowsTransparency = true, IsHitTestVisible = false, Child = new Border { Child = Ui.Text(say, 12.5, Theme.Text), Background = Theme.Tip, BorderBrush = Theme.Track, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9), Padding = new Thickness(11, 6, 11, 7) } };
            p.IsOpen = true; await System.Threading.Tasks.Task.Delay(2200); p.IsOpen = false;
        }

        FrameworkElement AddTile(UIElement icon, string name, bool running, Action click, ContextMenu menu, object item = null)
        {
            gridCard.Visibility = Visibility.Visible;
            var g = new Grid { Width = TilePx + TileGap, Height = TilePx + TileGap + 5 };
            var b = Ui.Hoverable(icon, 10);
            b.Width = b.Height = TilePx + Math.Min(12, TileGap - 2); b.VerticalAlignment = VerticalAlignment.Top;
            Ui.Tip(b, name, PlacementMode.Bottom); if (item == null) Ui.Click(b, click); else Sortable(g, b, item, click); b.ContextMenu = menu;
            g.Children.Add(b);
            if (running) g.Children.Add(new Border { Width = 12, Height = 3, CornerRadius = new CornerRadius(1.5), Background = Theme.Accent, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 3) });
            grid.Children.Add(g);
            return b;
        }

        // ---------- shelf ----------

        void RebuildRail()
        {
            rail.Children.Clear();
            foreach (var x in Store.C.Shelf)
            {
                var it = x; double px = ShelfPx; UIElement view = Face(it, px);
                if (Board)
                {
                    var side = new StackPanel { Orientation = Orientation.Horizontal }; var name = Ui.Text(Caption(it), 12.5, Theme.Text); name.MaxWidth = 110; name.Margin = new Thickness(9, 0, 0, 0);
                    side.Children.Add(view); side.Children.Add(name); view = side;
                }
                else if (Labelled)
                {
                    var two = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    var label = Ui.Text(Caption(it), 10.5, Theme.Text); label.HorizontalAlignment = HorizontalAlignment.Center; label.MaxWidth = Deck ? 58 : 62; label.Margin = new Thickness(0, 1, 0, 0);
                    two.Children.Add(view); two.Children.Add(label); view = two;
                }
                var b = Ui.Hoverable(view, 12, it == flyItem ? Theme.Active : null);
                bool named = Labelled; b.Width = Board ? double.NaN : Slender ? Math.Min(ShelfWide, RailItem - 4) : Math.Max(Deck && named ? 60 : named ? 66 : 54, Math.Min(62, px + 10)); b.Height = Board ? 44 : ShelfTall(px); b.Margin = ShelfOut; b.Tag = it; if (Board) b.Padding = new Thickness(8, 0, view is Panel ? 12 : 8, 0);
                if (!it.IsGroup && !Exists(it.Path)) b.Opacity = 0.4;
                Ui.Tip(b, Caption(it), PlacementMode.Right);
                b.ContextMenu = ShelfMenu(it);
                b.MouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Middle && (it.IsGroup || Directory.Exists(it.Path))) { e.Handled = true; NewTab(new FolderTab { Item = it }, true); } };
                Draggable(b, it, () => it.IsGroup ? it.Items.ToArray() : new[] { it.Path }, () => OpenShelf(it));
                b.AllowDrop = true;
                b.DragOver += (s, e) =>
                {
                    // Resting on a folder opens it, so that the files can be let go inside.
                    if (!it.IsGroup && !(dragItem is ShelfItem) && e.Data.GetDataPresent(DataFormats.FileDrop) && flyItem != it && Directory.Exists(it.Path)) Spring("rail:" + it.Path, () => { if (flyItem != it) OpenShelf(it); });
                    if (OntoFolder(b, it, e))
                    {
                        e.Effects = IntoEffect(e, it.Path); e.Handled = true;
                        if (e.Effects != DragDropEffects.None && b.Background != Theme.Active) Toast((e.Effects == DragDropEffects.Move ? "松手，移动到「" : "松手，复制到「") + it.Title + "」");
                        b.Background = Theme.Active; return;
                    }
                    if (!it.IsGroup) { if (it != flyItem) b.Background = Brushes.Transparent; return; } // bubbles to the rail: add or reorder
                    if (!IntoGroup(b, it, e)) { if (it != flyItem) b.Background = Brushes.Transparent; return; }
                    e.Effects = DropEffect(e); b.Background = Theme.Active; e.Handled = true;
                };
                b.DragLeave += (s, e) => { Spring(null, null); if (it != flyItem) b.Background = Brushes.Transparent; };
                b.Drop += (s, e) =>
                {
                    if (OntoFolder(b, it, e)) { Spring(null, null); if (it != flyItem) b.Background = Brushes.Transparent; DropIntoFolder(e, it.Path, true); e.Handled = true; return; }
                    if (!IntoGroup(b, it, e)) return; DropInto(it, e); e.Handled = true;
                };
                if (Lies) Lift(b);
                rail.Children.Add(b);
            }
            if (Store.C.Shelf.Count == 0)
                rail.Children.Add(new TextBlock { Text = Lies ? "拖文件到这里" : "拖文件\n到这里", FontSize = 11.5 * Theme.FontScale, Foreground = Theme.Sub, TextAlignment = TextAlignment.Center, Margin = Lies ? new Thickness(12, 8, 0, 8) : new Thickness(0, 20, 0, 0) });
            AddBin(); Refit();
        }

        // The middle of a folder on the shelf takes files into the folder; its upper and lower rim puts them on the shelf beside it.
        bool OntoFolder(Border b, ShelfItem it, DragEventArgs e)
        {
            if (it.IsGroup || dragItem is ShelfItem || !e.Data.GetDataPresent(DataFormats.FileDrop)) return false;
            double y = Lies ? e.GetPosition(b).X / b.ActualWidth : e.GetPosition(b).Y / b.ActualHeight;
            return y > 0.18 && y < 0.82 && Directory.Exists(it.Path);
        }

        static bool Exists(string p) { return File.Exists(p) || Directory.Exists(p); }
        void SaveShelf() { Store.Save(); RebuildRail(); if (skinFor != null) ShowSkin(skinFor); else if (flyItem != null) ShowFlyout(flyItem); }

        void OpenShelf(ShelfItem it)
        {
            // Gone from it to a folder somewhere else: that one stays, and its own is opened beside it.
            bool away = flyItem == it && skinFor == null && !it.IsGroup && flyDir != null && !Around(it.Path, flyDir);
            if (it.IsGroup || Directory.Exists(it.Path)) { int open = flyItem == it && !away ? -1 : TabOf(it); if (flyItem == it && !away) CloseFlyout(); else if (open >= 0) { if (open == tab) OpenTab(open); else ShowTab(open); } else { RoomFor(); flyDir = null; flyWere.Clear(); flyMax = 120; ShowFlyout(it); } }
            else OpenPath(it.Path);
        }
        void OpenPath(string p)
        {
            if (!Exists(p)) { Held(() => Ui.Say("文件不存在，可能已被移动或删除：\n" + p)); return; }
            Util.Start(p); Leave();
        }

        // Click opens, press and move drags the files out into any other program. Originals are never moved.
        void Draggable(FrameworkElement e, object item, Func<string[]> paths, Action click)
        {
            Draggable(e, item, () =>
            {
                var files = paths().Where(Exists).ToArray();
                var data = new DataObject(DragFormat, "1");
                if (files.Length > 0) data.SetData(DataFormats.FileDrop, files);
                return data;
            }, DragDropEffects.Copy | DragDropEffects.Link, click);
        }

        void Draggable(FrameworkElement e, object item, Func<DataObject> data, DragDropEffects effects, Action click)
        {
            e.MouseLeftButtonDown += (s, x) => { dragStart = x.GetPosition(this); dragItem = item; dragged = false; e.CaptureMouse(); x.Handled = true; };
            e.MouseMove += (s, x) =>
            {
                if (x.LeftButton != MouseButtonState.Pressed || dragItem != item || dragged) return;
                var d = x.GetPosition(this) - dragStart;
                if (Math.Abs(d.X) < 6 && Math.Abs(d.Y) < 6) return;
                dragged = true; e.ReleaseMouseCapture();
                Held(() => DragDrop.DoDragDrop(e, data(), effects));
                dragItem = null; dropLine.Visibility = Visibility.Collapsed;
                RailBack(); Apply(snap); // catch up with what changed meanwhile
            };
            e.MouseLeftButtonUp += (s, x) => { bool c = dragItem == item && !dragged && e.IsMouseOver; dragItem = null; e.ReleaseMouseCapture(); if (c) click(); };
        }

        static DragDropEffects DropEffect(DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop) && !e.Data.GetDataPresent(DragFormat)) return DragDropEffects.None;
            // Link first: the shelf only remembers where a file is.
            return (e.AllowedEffects & DragDropEffects.Link) != 0 ? DragDropEffects.Link : e.AllowedEffects & DragDropEffects.Copy;
        }

        void DropInto(ShelfItem group, DragEventArgs e)
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null) return;
            foreach (string f in files) if (!group.Items.Contains(f)) group.Items.Add(f);
            var own = dragItem as ShelfItem;
            if (own != null && !own.IsGroup) Store.C.Shelf.Remove(own); // moved from the rail into the group
            SaveShelf();
        }

        void DropOnRail(DragEventArgs e)
        {
            var list = Store.C.Shelf;
            int at = rail.Children.OfType<Border>().TakeWhile(b => Lies ? Slender && e.GetPosition(b).Y > b.ActualHeight || e.GetPosition(b).X > b.ActualWidth / 2 && e.GetPosition(b).Y > 0 : e.GetPosition(b).Y > b.ActualHeight / 2).Count();
            if (OfShelf) { SortRail(e); KeepRail(); return; }
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files == null) return;
                AddFiles(files, at);
            }
            SaveShelf();
        }

        static void AddFiles(IEnumerable<string> files, int at)
        {
            var list = Store.C.Shelf;
            foreach (string f in files)
                if (!list.Any(i => i.Path == f)) list.Insert(Math.Min(at++, list.Count), new ShelfItem { Path = f });
        }

        // ---------- flyout ----------

        void CloseFlyout()
        {
            if (flyItem == null && !settingsOpen && !stashOpen && !centerOpen && !launchOpen && !notesOpen) return;
            if (shown && stashPinned)
            {
                if (stashOpen) { stashPinned = false; Native.POINT c; Native.GetCursorPos(out c); if (alone || !Hit(panel, c)) { pinned = false; HidePanel(); kept = null; return; } } // everything goes with it at once, unless the mouse is on the panel
                else if (alone) { Latest(); ShowStash(); return; } // something opened in its place
            }
            if (shown && alone && settingsOpen) { HidePanel(); return; } // nothing is left without them
            EndShift(); pageGrip.Visibility = Visibility.Collapsed;
            flyKind = null; if (plugUi != null) { plugUi = null; plugUiFaultSum = null; plugUiFault = null; } DropPluginUiView();
            flyItem = skinFor = null; settingsOpen = stashOpen = centerOpen = launchOpen = notesOpen = false; WatchFolder(null); Depart(); if (shown) PlaceNotes(); RebuildRail();
        }

        // Folders open in place: where we are below (or above) the folder of the shelf, null at its own.
        string flyDir; int flyMax = 120;
        readonly Dictionary<string, double> flyWere = new Dictionary<string, double>(); // how far down each folder was

        void Go(string dir)
        {
            var it = flyItem;
            string from = flyDir ?? it.Path ?? "";
            if (flyScroll != null) flyWere[from] = flyScroll.VerticalOffset;
            flyDir = dir == null || !it.IsGroup && Same(dir, it.Path) ? null : dir;
            flyScroll = null; flyMax = 120;
            double at; flyWere.TryGetValue(flyDir ?? it.Path ?? "", out at);
            ShowFlyout(it, at);
        }
        static bool Same(string a, string b) { return string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
        // The folder above: "" is the group itself, null means there is none.
        string Upper()
        {
            if (flyItem.IsGroup && (flyDir == null || flyItem.Items.Any(p => Same(p, flyDir)))) return flyDir == null ? null : "";
            return Path.GetDirectoryName((flyDir ?? flyItem.Path).TrimEnd('\\'));
        }
        void Up() { string u = Upper(); if (u != null) Go(u == "" ? null : u); }
        void OpenHere(string p) { if (Directory.Exists(p)) Go(p); else OpenPath(p); }

        void ShowFlyout(ShelfItem it, double at = 0)
        {
            bool opening = !flyShown;
            if (!opening && flyItem == it && skinFor == null && flyScroll != null) at = flyScroll.VerticalOffset; // redrawn in place
            if (!it.IsGroup && !Directory.Exists(it.Path) || !Store.C.Shelf.Contains(it)) { CloseFlyout(); return; }
            if (flyItem != it || flyDir != null && !Directory.Exists(flyDir)) flyDir = null;
            flyItem = it; skinFor = null; settingsOpen = stashOpen = centerOpen = launchOpen = notesOpen = false; SyncTab();
            bool group = it.IsGroup && flyDir == null; string dir = flyDir ?? it.Path;
            var paths = new List<string>(); string error = null; int more = 0;
            if (group) paths.AddRange(it.Items);
            else
                try
                {
                    var found = Sorted(new DirectoryInfo(dir).EnumerateFileSystemInfos()
                        .Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)).Select(f => f.FullName).ToList();
                    paths.AddRange(found.Take(flyMax)); more = found.Count - paths.Count;
                }
                catch (Exception e) { error = "读不到这个文件夹：" + e.Message; }
            bool list = group ? it.ListView : Store.C.FolderListView;
            string place = group ? "group " + it.Name : dir;
            if (pickedIn != place) { picked.Clear(); pickAnchor = null; pickedIn = place; } else picked.IntersectWith(paths);

            var head = new DockPanel { Background = Brushes.Transparent, Margin = new Thickness(18, 14, 12, 8) };
            head.MouseRightButtonUp += (s, e) => { e.Handled = true; Up(); };
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(tools, Dock.Right);
            Action<bool> setView = v => { if (group) it.ListView = v; else Store.C.FolderListView = v; flyScroll = null; SaveShelf(); };
            var bg = Ui.Button("\uF0E2", "网格", () => setView(false)); var bl = Ui.Button("\uEA37", "列表", () => setView(true));
            (list ? bl : bg).Background = Theme.Active;
            tools.Children.Add(bg); tools.Children.Add(bl);
            tools.Children.Add(Ui.Button("\uE77F", group ? "把复制的文件加进来" : "粘贴到这里", PasteFiles));
            if (!group) { Border plus = null; plus = Ui.Button("\uE710", "新建、排序、撤销", () => Pop(PageMenu(), plus)); tools.Children.Add(plus); }
            if (!group) tools.Children.Add(Ui.Button("\uE838", "在资源管理器中打开", () => OpenPath(dir)));
            var pin = Ui.Button(pinned ? "\uE77A" : "\uE718", pinned ? "取消固定" : "固定，不自动收起", () => { pinned = !pinned; ShowFlyout(it); });
            if (pinned) pin.Background = Theme.Active;
            tools.Children.Add(pin);
            Border dots = null;
            dots = Ui.Button("\uE712", "更多", () => Pop(ShelfMenu(it), dots));
            if (flyDir == null) tools.Children.Add(dots); // its commands are about the item on the shelf
            head.Children.Add(tools);
            string upper = Upper();
            if (upper != null)
            {
                var up = Ui.Button("\uE76B", "上一级：" + (upper == "" ? it.Title : Util.FileTitle(upper)), Up, 30, 12);
                up.Margin = new Thickness(-8, 0, 4, 0); head.Children.Add(up);
            }
            var title = Ui.Text(flyDir == null ? it.Title : Util.FileTitle(flyDir), 15, Theme.Text, true);
            if (!group) Ui.Tip(title, dir, PlacementMode.Bottom);
            head.Children.Add(title);

            Panel body = list ? (Panel)new StackPanel { Margin = new Thickness(10, 0, 10, 10) } : new WrapPanel { Margin = new Thickness(9, 0, 0, 10) };
            var bare = new List<Border>();
            Action<string> add = p =>
            {
                double px = FilePx; var img = Ui.Img(list ? Math.Round(24 * Math.Min(1.5, px / 60)) : px); Icons.Shell(img, p);
                var name = Ui.Text(Util.FileTitle(p), 12.5, Theme.Text);
                Border b;
                if (list)
                {
                    var d = new DockPanel(); img.Margin = new Thickness(0, 0, 10, 0);
                    d.Children.Add(img); d.Children.Add(name);
                    b = Ui.Hoverable(d, 8); b.Padding = new Thickness(7.5, 4.5, 7.5, 4.5);
                }
                else
                {
                    var s = new StackPanel(); img.Margin = new Thickness(0, 0, 0, 6);
                    name.TextWrapping = TextWrapping.Wrap; name.TextAlignment = TextAlignment.Center; name.MaxHeight = 35 * Theme.FontScale;
                    s.Children.Add(img); s.Children.Add(name);
                    b = Ui.Hoverable(s, 12); b.Width = px + 54; b.Height = px + 62; b.Padding = new Thickness(4.5, 7.5, 4.5, 2.5); b.Margin = new Thickness(1.5);
                }
                name.HorizontalAlignment = list ? HorizontalAlignment.Left : HorizontalAlignment.Center; // beside the name is an empty spot, see Picking
                b.Tag = p; b.BorderThickness = new Thickness(1.5); PaintPick(b);
                bare.Add(b);
                if (!Exists(p)) b.Opacity = 0.4;
                Ui.Tip(b, Util.FileTitle(p), PlacementMode.Bottom);
                Draggable(b, p, () => picked.Contains(p) ? Picked : new[] { p }, () => Clicked(p));
                b.PreviewMouseRightButtonUp += (s, e) => { if (picked.Count > 1 && picked.Contains(p)) { e.Handled = true; Pop(PickMenu(), null); } else Choose(p); };
                bool folder = Directory.Exists(p);
                if (folder) b.MouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; OpenBeside(p, false); } };
                var menu = Menu(); // filled when it is asked for: a page full of them takes longer than the page itself
                Action fill = () =>
                {
                    if (menu.Items.Count > 0) return;
                    menu.Items.Add(Ui.Item("打开", () => OpenHere(p)));
                    if (folder)
                    {
                        menu.Items.Add(Ui.Item("在新标签页中打开", () => OpenBeside(p, true)));
                        menu.Items.Add(Ui.Item("在资源管理器中打开", () => OpenPath(p)));
                    }
                    menu.Items.Add(Ui.Item("复制", () => CopyFiles(new[] { p }, false)));
                    if (!group)
                    {
                        menu.Items.Add(Ui.Item("剪切", () => CopyFiles(new[] { p }, true)));
                        menu.Items.Add(Ui.Item("重命名…", () => RenameFile(p)));
                        menu.Items.Add(Ui.Item("删除（进回收站）", () => DeleteFiles(new[] { p })));
                    }
                    if (!group)
                    {
                        if (Zip.Is(p)) menu.Items.Add(Ui.Item("解压到这里", () => UnpackFiles(new[] { p })));
                        else menu.Items.Add(Ui.Item("压缩成 ZIP", () => PackFiles(new[] { p })));
                    }
                    menu.Items.Add(Ui.Item("复制路径", () => CopyPath(new[] { p })));
                    if (File.Exists(p)) menu.Items.Add(Ui.Item("打开方式…", () => Verb(p, "openas")));
                    menu.Items.Add(Ui.Item("属性", () => Verb(p, "properties")));
                    if (group) menu.Items.Add(Ui.Item("打开所在位置", () => Reveal(p)));
                    if (group) menu.Items.Add(Ui.Item("从分组移除", () => { it.Items.Remove(p); SaveShelf(); }));
                    else menu.Items.Add(Ui.Item("放到文件架", () => { AddFiles(new[] { p }, int.MaxValue); SaveShelf(); }));
                };
                menu.Tag = fill; b.ContextMenuOpening += (s, e) => fill();
                b.ContextMenu = menu; if (folder) TakesFiles(b, p, group);
                body.Children.Add(b);
            };
            // Scaled pictures are slow to draw again at every step of scrolling, so each is kept. Making them takes a while too: not while the page is on its way in.
            Action keep = () => { foreach (var b in bare) b.CacheMode = new BitmapCache { RenderAtScale = K, SnapsToDevicePixels = true }; bare.Clear(); };
            // What fits on the screen at once, the rest in small portions so that nothing stalls.
            int next = Math.Max(24, at <= 0 ? 0 : list ? (int)((at + 1000) / 30) : ((int)((at + 1000) / 120) + 1) * 3);
            foreach (string p in paths.Take(next)) add(p); Action rest = null;
            rest = () =>
            {
                if (blending) { Later(rest); return; }
                if (flyItem != it || !flyout.IsAncestorOf(body)) return;
                foreach (string p in paths.Skip(next).Take(12)) add(p);
                keep();
                next += 12;
                if (next < paths.Count) Dispatcher.BeginInvoke(rest, DispatcherPriority.Background);
            };
            if (next < paths.Count) Dispatcher.BeginInvoke(rest, DispatcherPriority.Background);
            string note = error ?? (paths.Count == 0 ? (group ? "把文件拖到这里" : "文件夹是空的，可以把文件拖进来，或者点上面的粘贴") : more > 0 ? "还有 " + more + " 个，点这里再显示一些" : null);
            var box = new DockPanel();
            DockPanel.SetDock(head, Dock.Top); box.Children.Add(head);
            var address = AddressBar(place, group ? null : dir); DockPanel.SetDock(address, Dock.Top); box.Children.Add(address);
            var strip = TabStrip(); DockPanel.SetDock(strip, Dock.Top); box.Children.Add(strip);
            pickBody = body;
            var chosen = PickBar(); DockPanel.SetDock(chosen, Dock.Bottom); box.Children.Add(chosen);
            if (note != null)
            {
                var n = new TextBlock { Text = note, FontSize = 12 * Theme.FontScale, Foreground = Theme.Sub, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(18, 8, 18, 14) };
                if (more > 0) { n.Background = Brushes.Transparent; n.Foreground = Theme.Accent; Ui.Click(n, () => { flyMax += 240; ShowFlyout(it); }); }
                DockPanel.SetDock(n, Dock.Bottom); box.Children.Add(n);
            }
            var sv = flyScroll = Scroll(body, true);
            bool placed = at <= 0; sv.ScrollChanged += (s, e) => { if (placed || sv.ViewportHeight <= 0) return; placed = true; sv.ScrollToVerticalOffset(at); }; // before the picture that slides in is taken
            box.Children.Add(AddressPage(Picking(sv, body))); ShowPicks(); if (addrText.Length > 0) Suggest(group ? null : dir); WatchFolder(group || error != null ? null : dir);
            OpenFlyout(box, opening); Later(keep);
        }

        void OpenFlyout(UIElement box, bool opening)
        { if (opening) wasIn = false;
            // A transparent fill makes the whole flyout accept drops.
            EndShift(); Remember(); HoldOld(); if (flyItem == null || skinFor != null) WatchFolder(null);
            var frame = new Border { Background = Brushes.Transparent, Child = box };
            // The glass is made in the pixels of the screen already. Stretching it smoothly at every step would take longer than everything else together.
            RenderOptions.SetBitmapScalingMode(flyout, BitmapScalingMode.NearestNeighbor); RenderOptions.SetBitmapScalingMode(frame, BitmapScalingMode.Linear);
            // Making the window wider draws it on the spot, so what is about to fly in has to be veiled before that.
            var hide = !Moves || !shown || coming || still ? null : opening ? (UIElement)flyHost : former != null ? frame : null;
            if (hide != null) hide.Opacity = 0.01;
            flyout.Child = frame;
            flyout.Visibility = Visibility.Visible; flyShown = true;
            bool other = flyout.Width != FlyW;
            FitPage();
            if (opening || other || flyout.Background == Theme.Panel) Glaze(flyout, PageAt, FlyW);
            RebuildRail();
            Turn(opening, box as Panel);
            if (hide != null && (flying == null || flying.All(e => VisualTreeHelper.GetParent(e) != hide))) hide.ClearValue(OpacityProperty);
            if (blending && flying == null) EndBlend(); // nothing came of it
        }

        void Reveal(string p) { Util.Start("explorer.exe", "/select,\"" + p + "\""); Leave(); }

        // ---------- menus and dialogs ----------

        void Held(Action a) { held++; try { a(); } finally { held--; } }
        // Every row has a menu, few are ever opened: the look is put on when one is about to show.
        static void Dress(ContextMenu m)
        {
            if (m == null || m.Resources.MergedDictionaries.Contains(Theme.Looks)) return;
            m.Resources.MergedDictionaries.Clear(); m.Resources.MergedDictionaries.Add(Theme.Looks); m.Style = (Style)Theme.Looks[typeof(ContextMenu)];
        }
        void DressOpening(object sender, ContextMenuEventArgs e)
        {
            for (var x = e.OriginalSource as DependencyObject; x != null; x = x is Visual ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
            {
                var f = x as FrameworkElement;
                if (f != null && f.ContextMenu != null) { Dress(f.ContextMenu); return; }
            }
        }

        ContextMenu Menu()
        {
            var m = new ContextMenu { FontFamily = Theme.Font };
            // Faded in by Windows it stays half transparent for as long as the panel is busy, with everything below showing through.
            if (Application.Current != null) Application.Current.Resources[SystemParameters.MenuPopupAnimationKey] = Application.Current.Resources[SystemParameters.ToolTipPopupAnimationKey] = PopupAnimation.None;
            m.Opened += (s, e) => { if (!menus.Contains(m)) menus.Add(m); };
            return m;
        }
        void Pop(ContextMenu m, UIElement at)
        {
            Native.SetForegroundWindow(hwnd); Dress(m);
            m.PlacementTarget = at; m.Placement = at == null ? PlacementMode.MousePoint : PlacementMode.Bottom; m.IsOpen = true;
        }

        ContextMenu ShelfMenu(ShelfItem it)
        {
            var m = Menu();
            if (it.IsGroup || Directory.Exists(it.Path)) m.Items.Add(Ui.Item("在新标签页中打开", () => NewTab(new FolderTab { Item = it }, true)));
            if (it.IsGroup)
            {
                m.Items.Add(Ui.Item("添加文件…", () => PickFiles(f => { it.Items.AddRange(f.Where(p => !it.Items.Contains(p))); SaveShelf(); })));
                m.Items.Add(Ui.Item("重命名…", () => Held(() =>
                {
                    var r = Ui.Ask("重命名分组", new[] { "名称" }, new[] { it.Name });
                    if (r != null && r[0].Length > 0) { it.Name = r[0]; SaveShelf(); }
                })));
                m.Items.Add(Ui.Item("换图标…", () => ShowSkin(it)));
                m.Items.Add(Ui.Item("移除分组（不删除文件）", () => Remove(it)));
                return m;
            }
            m.Items.Add(Ui.Item("打开", () => OpenPath(it.Path)));
            m.Items.Add(Ui.Item("打开所在位置", () => Reveal(it.Path)));
            m.Items.Add(Ui.Item("换图标…", () => ShowSkin(it)));
            m.Items.Add(Ui.Item("改显示的名字…", () => RenameShelf(it)));
            var groups = Store.C.Shelf.Where(g => g.IsGroup).ToList();
            if (groups.Count > 0)
            {
                var sub = Ui.Item("移入分组", null);
                foreach (var x in groups)
                {
                    var g = x;
                    sub.Items.Add(Ui.Item(g.Name, () => { if (!g.Items.Contains(it.Path)) g.Items.Add(it.Path); Store.C.Shelf.Remove(it); SaveShelf(); }));
                }
                m.Items.Add(sub);
            }
            m.Items.Add(Ui.Item("从文件架移除（不删除文件）", () => Remove(it)));
            return m;
        }
        void Remove(ShelfItem it) { DropPicture(it); Store.C.Shelf.Remove(it); SaveShelf(); }

        void PickFiles(Action<string[]> done)
        {
            Held(() =>
            {
                var d = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "选择文件", DereferenceLinks = false };
                if (d.ShowDialog() == true) done(d.FileNames);
            });
        }

        void AddMenu()
        {
            var m = Menu();
            m.Items.Add(Ui.Item("添加文件…", () => PickFiles(f => { AddFiles(f, int.MaxValue); SaveShelf(); })));
            m.Items.Add(Ui.Item("添加文件夹…", () => Held(() =>
            {
                using (var d = new WF.FolderBrowserDialog { Description = "选择要放到文件架的文件夹" })
                    if (d.ShowDialog() == WF.DialogResult.OK) { AddFiles(new[] { d.SelectedPath }, int.MaxValue); SaveShelf(); }
            })));
            m.Items.Add(Ui.Item("新建分组…", () => Held(() =>
            {
                var r = Ui.Ask("新建分组", new[] { "名称" }, new[] { "文件" });
                if (r == null || r[0].Length == 0) return;
                var g = new ShelfItem { Name = r[0], Items = new List<string>() };
                Store.C.Shelf.Add(g); Store.Save(); ShowFlyout(g);
            })));
            if (Flat) m.Items.Add(Ui.Item("新建窗口分组…", NewGroup)); // has no button of its own there
            Pop(m, null);
        }

        void PinApps()
        {
            PickFiles(f =>
            {
                foreach (string p in f)
                {
                    var a = Util.AppFromFile(p);
                    if (a != null && !Store.C.Apps.Any(x => x.Key == a.Key)) Store.C.Apps.Add(a);
                }
                Store.Save(); RebuildGrid();
                if (settingsOpen) ShowSettings();
            });
        }

        void EditSite(SiteItem site)
        {
            Held(() =>
            {
                var r = Ui.Ask(site == null ? "添加常用网站" : "编辑网站", new[] { "网址", "名称（可不填）" }, site == null ? new[] { "https://", "" } : new[] { site.Url, site.Name });
                if (r == null) return;
                string url = r[0].Contains("://") ? r[0] : "https://" + r[0];
                Uri u;
                if (!Uri.TryCreate(url, UriKind.Absolute, out u) || !(u.Scheme == "http" || u.Scheme == "https") || u.Host.Length == 0) { Ui.Say("网址不正确：" + r[0]); return; }
                if (site == null) Store.C.Sites.Add(site = new SiteItem());
                site.Url = url; site.Name = r[1].Length > 0 ? r[1] : u.Host.Replace("www.", "");
                Store.Save(); RebuildGrid();
                if (settingsOpen) ShowSettings();
            });
        }
    }
}
