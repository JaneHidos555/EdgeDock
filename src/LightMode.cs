using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace EdgeDock
{
    // For those who want little: no panel, no cards, no keys, only the strip of icons, standing where it was put.
    // A click opens a program, brings it to the front or puts it away; the right button opens the settings.
    public partial class TeamStrip
    {
        readonly bool light; DispatcherTimer guard; readonly Dictionary<SpaceItem, FrameworkElement> dots = new Dictionary<SpaceItem, FrameworkElement>();

        // Something new in this program.
        FrameworkElement Dotted(FrameworkElement icon, SpaceItem i)
        {
            var g = new Grid(); g.Children.Add(icon);
            var d = dots[i] = new System.Windows.Shapes.Ellipse { Width = 9, Height = 9, Fill = System.Windows.Media.Brushes.Red, Stroke = new System.Windows.Media.SolidColorBrush(dark ? System.Windows.Media.Color.FromRgb(0x26, 0x27, 0x2A) : System.Windows.Media.Color.FromRgb(0xEC, 0xEC, 0xEE)), StrokeThickness = 1, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 1, 0), IsHitTestVisible = false };
            d.Visibility = owner.CallOf(i) != null ? Visibility.Visible : Visibility.Collapsed; g.Children.Add(d); return g;
        }
        internal void Dot() { foreach (var d in dots) d.Value.Visibility = owner.CallOf(d.Key) != null ? Visibility.Visible : Visibility.Collapsed; }

        WF.Screen Here
        {
            get
            {
                if (!light) return WF.Screen.FromHandle(cur);
                if (drag > 1) { Native.POINT c; Native.GetCursorPos(out c); return WF.Screen.FromPoint(new System.Drawing.Point(c.X, c.Y)); }
                return WF.Screen.AllScreens.FirstOrDefault(s => s.DeviceName == Store.C.LightScreen) ?? WF.Screen.PrimaryScreen;
            }
        }
        internal WF.Screen Screen { get { return Here; } }
        internal Native.RECT Box { get { Native.RECT r; Native.GetWindowRect(hwnd, out r); return r; } }

        // It hears which window comes to the front. A film or a game that fills the screen later on is looked for now and then.
        void Stand()
        {
            guard = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1.5) }; guard.Tick += (s, e) => { if (drag < 2 && Covered == IsVisible) LayLight(); else if (IsVisible) upper.Keep(hwnd); }; guard.Start();
            Closed += (s, e) => guard.Stop(); Fill(); LayLight(); Again();
        }
        readonly OnTop upper = new OnTop(); internal void Woken() { if (IsVisible && drag < 2) upper.Keep(hwnd, true); }
        bool Covered { get { return Native.ForegroundIsFullscreen(Here.Bounds); } }

        void LayLight()
        {
            if (gone || drag > 1) return; if (Covered) { if (IsVisible) Hide(); return; }
            var a = Here.WorkingArea; double k = Factor; int w = (int)Math.Round(Wide * k), tall = (int)(Need * k), rim = (int)(4 * k); var c = Store.C;
            int x = c.LightX < 0 ? a.Right - w - rim : a.Left + (int)Math.Round(c.LightX * (a.Width - w)), y = a.Top + (int)Math.Round((c.LightX < 0 ? 0.5 : c.LightY) * Math.Max(0, a.Height - tall));
            place = 3; Screens.Fit(this, hwnd, k); Native.SetWindowPos(hwnd, new IntPtr(-1), x, y, w, tall, 0x10);
            if (!IsVisible) { Show(); Screens.Fit(this, hwnd, k); Native.SetWindowPos(hwnd, new IntPtr(-1), x, y, w, tall, 0x10); }
        }
        void KeepLight()
        {
            var r = Box; var s = WF.Screen.FromPoint(new System.Drawing.Point((r.L + r.R) / 2, (r.T + r.B) / 2)); var a = s.WorkingArea; var c = Store.C;
            c.LightScreen = s.DeviceName; c.LightX = Math.Max(0, Math.Min(1, (r.L - a.Left) / (double)Math.Max(1, a.Width - (r.R - r.L)))); c.LightY = Math.Max(0, Math.Min(1, (r.T - a.Top) / (double)Math.Max(1, a.Height - (r.B - r.T))));
            Store.Save(); LayLight();
        }

        // Which programs are open, and which one is in front.
        async void LookLight()
        {
            bool other; try { other = await owner.KnownOf(Team); } catch (Exception e) { Util.Log(e); return; }
            if (gone) return; var f = GetAncestor(Native.GetForegroundWindow(), 3); var now = owner.WindowsOf(Team).ContainsValue(f) ? f : IntPtr.Zero;
            if (other || now != cur) { cur = now; Fill(); } LayLight();
        }
        void PressLight(SpaceItem i)
        {
            var call = owner.CallOf(i); if (call != null) { owner.Answer(call); Again(); return; } // straight to what is new
            IntPtr h; var f = GetAncestor(Native.GetForegroundWindow(), 3);
            if (owner.WindowsOf(Team).TryGetValue(i, out h) && h == f && !Native.IsIconic(h)) { Native.Minimize(h); Again(); } else owner.OpenLight(Team, i, Again);
        }
    }

    public partial class Scanner
    {
        // All windows of one of them, the one furthest in front first.
        public Task<List<Row>> Each(SpaceItem i, IntPtr known)
        {
            return Apart<List<Row>>(() =>
            {
                var l = i.Kind == "folder" ? new List<IntPtr> { known } : Windows().Where(w => !Floats(w.H) && (!string.IsNullOrEmpty(i.Aumid) ? i.Aumid == w.Aumid : Named.Same(i.Exe, w.Exe))).Select(w => w.H).ToList();
                return l.Where(Native.IsWindow).Select(h => new Row { Title = Native.Title(h), Peek = h, Window = h, Shot = "w" + h }).ToList();
            });
        }
        // True if something was opened or closed since.
        public Task<bool> Known(Team t, Dictionary<SpaceItem, IntPtr> known)
        {
            return Apart<bool>(() =>
            {
                lock (leaf)
                {
                    var at = Members(t, Copy(known));
                    lock (known)
                    {
                        bool same = t.Items.All(i => { IntPtr a, b; bool x = known.TryGetValue(i, out a), y = at.TryGetValue(i, out b); return x == y && a == b; });
                        foreach (var i in t.Items) known.Remove(i); foreach (var x in at) known[x.Key] = x.Value; return !same;
                    }
                }
            });
        }
    }

    public partial class PanelWindow
    {
        const int LightMost = 12; TeamStrip lightStrip; bool onlySettings; IntPtr settingsFront;
        static readonly int[] LightPages = { 0, 1, 10 }; // what is left to set
        static bool Lean { get { return Store.C.Light; } }

        internal Task<bool> KnownOf(Team t) { return scanner.Known(t, teamWindows); }
        internal async void OpenLight(Team t, SpaceItem i, Action then)
        {
            string lost; try { lost = await scanner.Single(t, i, IntPtr.Zero, teamWindows, () => Dispatcher.BeginInvoke(then)); } catch (Exception e) { Util.Log(e); lost = i.Name + "：" + e.Message; }
            if (lost != null) Held(() => Ui.Say("没有打开：" + lost));
        }

        // At the start, and when it was chosen in the settings.
        public void StartLight()
        {
            if (!Lean) { ShowAlerts(); return; } var c = Store.C;
            if (c.LightTeam == null)
            {
                // To begin with: what the user has put together already, otherwise the programs of the panel.
                var l = c.Teams.SelectMany(t => t.Items).Select(i => TeamItem(i)).ToList(); if (l.Count == 0) l = c.Apps.Select(a => TeamItem(a)).Take(6).ToList();
                c.LightTeam = new Team { Id = "light", Items = l.GroupBy(Scanner.TeamKey).Select(g => g.First()).Take(LightMost).ToList() }; Store.Save();
            }
            if (lightStrip == null) { var w = lightStrip = new TeamStrip(this, c.LightTeam, true); w.Closed += (s, e) => { if (lightStrip == w) lightStrip = null; }; }
        }

        async void SetLight(bool on)
        {
            if (on == Lean) return; var c = Store.C; settingsPage = 0; settingsScroll = 0;
            stashPinned = pinned = false; if (shown) HidePanel(); kept = null;
            c.Light = on; Store.Save(); Plugins.Keep(); SetHotkey(); WatchClips(); alerts.Clear(); ShowAlerts();
            if (teamWindow != null) teamWindow.Go(false); if (on && strip != null) strip.Close(); if (!on && lightStrip != null) lightStrip.Close();
            StartLight(); await Task.Delay(350); // until the panel is out of the way
            Turn(); if (on) SettingsOnly(); else { Summon(); if (!settingsOpen) ShowSettings(); }
        }

        int turned = -1;
        void Turn()
        {
            if (turned == Side && !shown) return; turned = Side; edges = Edges(); Ui.Flip = OnRight; Ui.Over = Side == AtTop ? 1 : Side == AtBottom ? -1 : 0;
            if (!shown) { Gone(); Build(); }
        }

        // The settings without the panel, on the screen of the strip and beside it. They stay until something else is clicked.
        public void SettingsOnly(TeamStrip from = null)
        {
            if (from != null && !Lean) { settingsPage = TeamsAt; settingsScroll = 0; }
            if (Lean && !LightPages.Contains(settingsPage)) settingsPage = 0;
            if (shown) { outSince = null; if (!settingsOpen) ShowSettings(); return; }
            if (Lean) Turn(); if (from == null) from = lightStrip;
            settingsFront = IntPtr.Zero; alone = onlySettings = true;
            try { ShowPanel(from == null ? WF.Screen.PrimaryScreen : from.Screen); } finally { onlySettings = false; } entered = false;
        }
        // True: they are to go.
        bool SettingsLeft(Native.POINT c)
        {
            var f = Native.GetForegroundWindow(); if (settingsFront == IntPtr.Zero) settingsFront = f;
            if ((Native.GetAsyncKeyState(1) < 0 || Native.GetAsyncKeyState(2) < 0) && !Native.IsOwn(c)) return true;
            if (f == settingsFront || f == IntPtr.Zero) return false; uint pid; Native.GetWindowThreadProcessId(f, out pid);
            if (pid == System.Diagnostics.Process.GetCurrentProcess().Id) { settingsFront = f; return false; } return true;
        }

        // ---------- what is new, and the windows of a program ----------

        internal Alert CallOf(SpaceItem i)
        {
            if (alerts.Count == 0 || i.Kind == "folder") return null;
            return alerts.FirstOrDefault(a => !string.IsNullOrEmpty(i.Aumid) && i.Aumid == a.Aumid || !string.IsNullOrEmpty(i.Exe) && (Named.Same(i.Exe, a.Exe) || Named.Same(i.Exe, Named.Main(a.Exe, a.Name))));
        }

        bool peekStrip; DispatcherTimer stripTimer; // peekStrip: the preview belongs to the strip, not to the panel
        internal void StripPeek(TeamStrip s, Border b, SpaceItem i, bool open)
        {
            if (!open || Store.C.NoAppPeek) return;
            b.ToolTip = null; // the pictures carry the names
            b.MouseEnter += (x, e) =>
            {
                Native.POINT c; Native.GetCursorPos(out c); if (Math.Abs((long)c.X - clicked.X) < 5 && Math.Abs((long)c.Y - clicked.Y) < 5) return; clicked.X = int.MinValue;
                peekRow = b; peekStrip = true; if (stripTimer != null) stripTimer.Stop();
                var t = stripTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(peek != null && peek.IsVisible ? 200 : 380) };
                t.Tick += (y, z) => { t.Stop(); if (peekRow == b) ShowStripPeek(s, b, i); }; t.Start();
            };
            b.MouseLeave += (x, e) => { if (peekRow != b) return; peekRow = null; LaterEndPeek(); };
            b.PreviewMouseDown += (x, e) => { EndPeek(); Native.GetCursorPos(out clicked); };
        }
        // The icons were drawn anew: the old one does not say that the mouse has left it, the new one that it is there.
        internal void StripRedrawn() { if (!peekStrip || peekRow == null) return; peekRow = null; LaterEndPeek(); }

        async void ShowStripPeek(TeamStrip s, Border b, SpaceItem i)
        {
            IntPtr h; if (!WindowsOf(s.Team).TryGetValue(i, out h)) return;
            List<Row> l; try { l = await scanner.Each(i, h); } catch (Exception e) { Util.Log(e); return; }
            if (peekRow != b || !b.IsVisible || hold > 0 || Native.GetAsyncKeyState(1) < 0 || l.Count == 0) return;
            MakePeek(); if (peek == null) return; Ui.Flip = OnRight; Ui.Over = 0;
            var r = s.Box; int middle = (int)b.PointToScreen(new Point(0, b.ActualHeight / 2)).Y; FillStripPeek("strip:" + i.Name, l, OnRight ? r.L - 5 : r.R + 8, middle, s.Screen.WorkingArea);
        }
        void FillStripPeek(string key, List<Row> l, int left, int middle, System.Drawing.Rectangle wa)
        {
            peek.ShowApp(key, l, left, middle, wa, ScaleOf(wa), r => { EndPeek(); Scanner.Bring(r.Window); }, r => { CloseWindow(r); FillStripPeek(key, l.Where(x => x != r).ToList(), left, middle, wa); });
        }

        // Beside the strip, not under it.
        double LightAt
        {
            get
            {
                if (!Lean || lightStrip == null || !lightStrip.IsVisible || area.Width == 0) return Gap; var r = lightStrip.Box; if (r.L < area.Left - 4 || r.R > area.Right + 4) return Gap;
                double d = (OnRight ? area.Right - r.L : r.R - area.Left) / K + Gap; return d < 560 ? Math.Max(Gap, d) : Gap;
            }
        }

        void ModeChoice(Panel p)
        {
            Heading(p, "使用方式"); var g = Group(p);
            Choice(g, "模式", new[] { "完整", "轻量" }, Lean ? 1 : 0, i => SetLight(i == 1));
            var n = Note(Lean ? "屏幕上只留一小条常用软件：点一下打开，再点一下收起，右键打开设置。原来的内容都还在，换回完整就能看到。" : "嫌功能多可以选轻量：屏幕上只留一小条常用软件，右键它打开设置。"); n.Margin = new Thickness(9, 0, 9, 9); g.Children.Add(n);
            if (!Lean) return;
            Heading(p, "小图标条"); g = Group(p);
            var pick = Pill("选择…"); Ui.Click(pick, () => PickTeam(Store.C.LightTeam)); Line(g, "放哪些软件", pick, "最多 " + LightMost + " 个。"); Toggle(g, "悬停图标时预览窗口", !Store.C.NoAppPeek, v => { Store.C.NoAppPeek = !v; Store.Save(); if (lightStrip != null) lightStrip.Fill(); });
            StripRange(g); var how = Note("按住顶端的小横条拖到想放的位置，双击它回到屏幕右边。按住图标上下拖，可以换顺序。全屏看视频、玩游戏时会自动藏起来。"); how.Margin = new Thickness(9, 4, 9, 9); g.Children.Add(how);
        }
    }
}
