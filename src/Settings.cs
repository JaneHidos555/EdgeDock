using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace EdgeDock
{
    // The settings: categories on the left, one page of them on the right. It uses the same flyout as folders and
    // groups, only wider, and every change applies at once.
    public partial class PanelWindow
    {
        bool settingsOpen;
        double settingsScroll, navScroll;
        int settingsPage; const int SitesAt = 6, StashAt = 7, TeamsAt = 8, PluginsAt = 9;
        const double NavW = 138;
        static readonly string[][] Pages = // symbol and name
        {
            new[] { "\uE713", "通用" }, new[] { "\uE790", "外观" }, new[] { "\uE740", "位置和大小" }, new[] { "\uE7C9", "呼出和收起" }, new[] { "\uE8A9", "显示内容" }, new[] { "\uE7C4", "窗口" },
            new[] { "\uE774", "网站和应用" }, new[] { "\uE896", "暂存" }, new[] { "\uE71D", "轮盘和编组" }, new[] { "\uEA86", "插件" }, new[] { "\uE946", "关于" }
        };

        void ToggleSettings() { if (settingsOpen) CloseFlyout(); else { settingsScroll = 0; ShowSettings(); } }

        void Changed() { Store.Save(); signature = null; Apply(snap); ShowSettings(); }

        void ShowSettings()
        {
            bool opening = !flyShown;
            settingsOpen = true; stashOpen = centerOpen = launchOpen = notesOpen = false; flyItem = null;
            if (plugUi != null && !PluginUiAlive(plugUi)) { plugUi = null; plugUiFaultSum = null; plugUiFault = null; DropPluginUiView(); } // plugin was switched off or changed meanwhile
            var p = new StackPanel { Margin = new Thickness(14, 0, 14, 16) };
            if (plugUi == null)
            {
                var fill = new Action<Panel>[] { GeneralPage, AppearancePage, PlacePage, ComePage, ContentPage, WindowsPage, SitesPage, StashPage, TeamsPage, PluginsPage, AboutPage };
                fill[settingsPage](p);
            }

            var nav = new StackPanel { Margin = new Thickness(8, 0, 8, 10) };
            var title = Ui.Text("设置", 15, Theme.Text, true); title.Margin = new Thickness(18, 19, 0, 12);
            for (int k = 0; k < Pages.Length; k++)
            {
                int n = k; bool on = k == settingsPage; if (Lean && Array.IndexOf(LightPages, k) < 0) continue;
                var line = new DockPanel();
                line.Children.Add(new Border { Width = 3, Height = 15, CornerRadius = new CornerRadius(1.5), Background = on ? Theme.Accent : Brushes.Transparent, Margin = new Thickness(0, 0, 7, 0) });
                var i = Ui.Glyph(Pages[k][0], 14, on ? Theme.Accent : Theme.Sub); i.Width = 16; i.Margin = new Thickness(0, 0, 8, 0); line.Children.Add(i);
                if (k == Pages.Length - 1 && Updater.State == Stage.Ready) { var dot = Dot(true); dot.VerticalAlignment = VerticalAlignment.Center; dot.Margin = new Thickness(0, 1, 8, 0); DockPanel.SetDock(dot, Dock.Right); line.Children.Add(dot); }
                line.Children.Add(Ui.Text(Pages[k][1], 13, Theme.Text, on));
                var b = Ui.Hoverable(line, 9, on ? Theme.Active : null);
                b.Padding = new Thickness(2, 8, 4, 9); b.Margin = new Thickness(0, 0, 0, 2);
                Ui.Click(b, () =>
                {
                    if (plugUi != null) { plugUi = null; plugUiFaultSum = null; plugUiFault = null; DropPluginUiView(); settingsPage = n; settingsScroll = 0; ShowSettings(); }
                    else if (n != settingsPage) { settingsPage = n; settingsScroll = 0; ShowSettings(); }
                });
                nav.Children.Add(b);
            }

            var head = new DockPanel { Margin = new Thickness(18, 14, 12, 0) };
            var close = Ui.Button("\uE711", "关闭", CloseFlyout, 30, 12);
            DockPanel.SetDock(close, Dock.Right);
            head.Children.Add(close);
            if (plugUi != null) { var back = Ui.Button("\uE76B", "返回插件设置", BackToPluginSettings, 30, 12); back.Margin = new Thickness(0, 0, 4, 0); DockPanel.SetDock(back, Dock.Right); head.Children.Add(back); }
            head.Children.Add(Ui.Text(plugUi != null ? plugUi.Name : Pages[settingsPage][1], 17, Theme.Text, true));
            var box = new DockPanel();
            double r = Math.Max(0, Store.C.Radius - 1);
            var menu = new DockPanel(); DockPanel.SetDock(title, Dock.Top); menu.Children.Add(title); var list = Scroll(nav); menu.Children.Add(list); // on a low screen the categories scroll
            double down = navScroll; list.Loaded += (s, e) => list.ScrollToVerticalOffset(down); list.ScrollChanged += (s, e) => { if (list.IsLoaded && e.VerticalChange != 0) navScroll = e.VerticalOffset; };
            box.Children.Add(new Border { Width = NavW, Background = Theme.Rail, CornerRadius = new CornerRadius(r, 0, 0, r), Child = menu });
            var side = new DockPanel(); var right = new Grid(); right.Children.Add(side); box.Children.Add(right); // the part that changes with the category
            DockPanel.SetDock(head, Dock.Top); side.Children.Add(head);
            if (plugUi != null) side.Children.Add(PluginUiBody(plugUi)); // an embedded plugin page takes the place of the category page
            else
            {
                var scroll = Scroll(p);
                double at = settingsScroll;
                scroll.Loaded += (s, e) => scroll.ScrollToVerticalOffset(at); // stay in place after a change
                scroll.ScrollChanged += (s, e) => { if (scroll.IsLoaded && e.VerticalChange != 0) settingsScroll = e.VerticalOffset; };
                side.Children.Add(scroll);
            }
            OpenFlyout(box, opening);
        }

        void GeneralPage(Panel p)
        {
            var c = Store.C; ModeChoice(p);
            Heading(p, "系统");
            var g = Group(p);
            Toggle(g, "开机自动启动", Program.Autostart, v => { Program.ToggleAutostart(); ShowSettings(); });
            Toggle(g, "系统任务栏", !c.HideTaskbar, v => ToggleTaskbar());

            if (Lean) { AlertSettings(p); return; }
            Heading(p, "平时怎么用");
            g = Group(p);
            Toggle(g, "固定面板，不自动收起", pinned, v => { pinned = v; ShowSettings(); });
            Toggle(g, "滑出时同时打开暂存", c.OpenStash, v => { c.OpenStash = v; Changed(); });
            AlertSettings(p);
        }

        void KeysPage(Panel p)
        {
            var c = Store.C;
            Heading(p, "快捷键");
            var g = Group(p);
            var keys = Pill(KeyName(c.HotMods, c.HotKey) + (c.HotKey != 0 && !HotkeyWorks ? "（被占用）" : ""));
            Ui.Click(keys, () => AskHotkey(0)); Line(g, "呼出快捷键", keys);
            keys = Pill(KeyName(c.AppMods, c.AppKey) + (c.AppKey != 0 && !AppKeyWorks ? "（被占用）" : ""));
            Ui.Click(keys, () => AskHotkey(1)); Line(g, "启动台快捷键", keys);
        }

        void LookSettings(Panel p)
        {
            Heading(p, "面板的样子"); var g = Group(p);
            if (Flat) Choice(g, "样子", FlatNames, FlatLook, i => { Store.C.FlatLook = Store.C.SideLook = i; Store.C.FlatWidth = Store.C.FlatHeight = 0; isle = ""; Store.Save(); Relayout(); });
            else Choice(g, "样子", FlatNames, SideLook, i => { Store.C.SideLook = i; isle = ""; Store.Save(); Relayout(); });
            var same = Note("放到屏幕哪一边都是这个样子。"); same.Margin = new Thickness(9, 0, 9, 9); g.Children.Add(same);
            if (Deck) Choice(g, "卡片的分区", new[] { "简洁", "带边框" }, Store.C.Boxes ? 1 : 0, i => { Store.C.Boxes = i == 1; Store.Save(); Relayout(); });
        }

        void PlacePage(Panel p)
        {
            Heading(p, "位置");
            var g = Group(p);
            Choice(g, "面板放在屏幕", SideNames, Side, i => { Store.C.SideAt = 0.5; SetSide(i); }); var how = Note("也可以直接拖：按住面板的空白处或顶部的时间，拖到想要的位置，松手就贴到最近的边。"); how.Margin = new Thickness(9, 0, 9, 9); g.Children.Add(how);
            if (Flat) { var why = Note("和系统任务栏在同一边时，建议在「通用」里关掉系统任务栏。"); why.Margin = new Thickness(9, 0, 9, 9); if (Side == AtBottom && !Store.C.HideTaskbar) g.Children.Add(why); }
            SizePage(p);
        }

        void ComePage(Panel p)
        {
            var c = Store.C;
            Heading(p, "呼出");
            var g = Group(p);
            Toggle(g, "鼠标碰到屏幕边缘就滑出", !c.NoEdge, v => { c.NoEdge = !v; Store.Save(); ShowSettings(); }, !c.NoEdge ? null : HotkeyWorks ? "已关掉，只用 " + KeyName(c.HotMods, c.HotKey) + " 呼出。" : "呼出快捷键现在不能用（在下面的「快捷键」里看），所以鼠标仍然可以呼出。");
            if (!KeysOnly) Choice(g, "触发位置", new[] { "架子旁边", "整条边缘" }, c.FullEdge ? 1 : 0, i => { c.FullEdge = i == 1; Changed(); });
            if (!KeysOnly) Choice(g, "唤出速度", new[] { "快", "中", "慢" }, Index(ShowDelays, c.ShowDelay), i => { c.ShowDelay = ShowDelays[i]; Changed(); });
            Toggle(g, "鼠标停上去就展开", !c.IsleClick, v => { c.IsleClick = !v; Store.Save(); ShowSettings(); }, c.IsleClick ? "现在要点一下才展开。" : "应用和窗口两页、小岛的图标，都不用点。文件架上的文件夹要点一下。");

            Heading(p, "收起");
            g = Group(p);
            Toggle(g, "点开东西后马上收起", c.QuickClose, v => { c.QuickClose = v; Store.Save(); ShowSettings(); }, c.QuickClose ? null : "现在点完会留着，鼠标移开才收起。");
            Choice(g, "收起速度", new[] { "快", "中", "慢" }, Index(HideDelays, c.HideDelay), i => { c.HideDelay = HideDelays[i]; Changed(); });
            if (Slender)
            {
                var ways = new[] { 1, 0, 2, 3 }; Choice(g, "固定小岛后自动收回", new[] { "快", "中", "慢", "关" }, Math.Max(0, Array.IndexOf(ways, c.IsleBack)), i => { c.IsleBack = ways[i]; Changed(); });
                var how = Note("鼠标移开后，展开的内容自己收回，小岛还留在屏幕上。"); how.Margin = new Thickness(9, 0, 9, 9); g.Children.Add(how);
            }
            CapsuleSettings(p); KeysPage(p); MotionPage(p);
        }

        void MotionPage(Panel p)
        {
            var c = Store.C;
            Heading(p, "过渡动画");
            var g = Group(p);
            Toggle(g, "动画效果", !c.NoMotion, v => { c.NoMotion = !v; Store.Save(); ShowSettings(); }, SystemParameters.ClientAreaAnimation ? null : "Windows 里关掉了动画，这里也会跟着关掉。");
            if (!c.NoMotion)
            {
                Choice(g, "样式", MotionNames, Look, i => { c.Motion = i; Store.Save(); Rehearse(); });
                Choice(g, "快慢", PaceNames, c.Pace, i => { c.Pace = i; Store.Save(); Rehearse(); });
            }
        }

        void ContentPage(Panel p)
        {
            Heading(p, "面板上的部分");
            var g = Group(p);
            Block(g, "启动台", "apps");
            Block(g, "时间日期", "clock");
            Block(g, "控制中心", "center");
            Block(g, "系统托盘图标", "tray");
            Block(g, "CPU 和内存小组件", "perf");
            Block(g, "显示系统任务栏按钮", "taskbar"); Block(g, "返回桌面按钮", "desk");
            Block(g, "回收站", BinPart);
            Block(g, "工作区", "spaces");
            NoteSettings(g);
            if (!Slender) Toggle(g, "文件架图标显示名字", Labelled, v => { Label(v); Changed(); RebuildRail(); });
#if !WIN7
            Part(g, "正在播放的音乐", "media");
#endif

            ZoneSettings(p);

            Heading(p, "图标");
            g = Group(p);
            Part(g, "常用网站", "sites");
            Part(g, "应用", "apps");
        }

        void SitesPage(Panel p)
        {
            var c = Store.C;
            Heading(p, "网站");
            var g = Group(p);
            foreach (var x in c.Sites)
            {
                var s = x;
                Entry(g, s.Name, () => EditSite(s), () => { c.Sites.Remove(s); Changed(); }, BrowserPick(s));
            }
            Link(g, "\uE710", "添加网站…", () => EditSite(null));
            Line(g, "默认用哪个浏览器", BrowserPick(null));

            Heading(p, "应用");
            g = Group(p);
            foreach (var x in c.Apps)
            {
                var a = x;
                Entry(g, a.Name, null, () => { c.Apps.Remove(a); Changed(); });
            }
            Link(g, "\uE710", "固定应用…", PinApps);
            FindSettings(p);
        }

        // Parts of the panel itself, which is built anew after a change.
        void Block(Panel g, string label, string id)
        {
            Toggle(g, label, !Store.C.Hidden.Contains(id), v =>
            {
                Store.C.Hidden.Remove(id); if (!v) Store.C.Hidden.Add(id);
                Store.Save();
                if (id == "tray") Tray.Set(v); else if (id == "apps" || id == "teams") { SetHotkey(); StripChanged(); }
                Relayout();
            });
        }

        static readonly int[] ShowDelays = { 0, 150, 400 }, HideDelays = { 200, 350, 900 };
        static int Index(int[] a, int v) { return Array.IndexOf(a, v); }

        static void Heading(Panel p, string s)
        {
            var t = Ui.Text(s, 12.5, Theme.Sub, true); t.Margin = new Thickness(6, 14, 0, 6); p.Children.Add(t);
        }

        static StackPanel Group(Panel p)
        {
            var s = new StackPanel();
            p.Children.Add(new Border { Background = Theme.Card, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(4), Child = s });
            return s;
        }

        static DockPanel Line(Panel g, string label, FrameworkElement right, string note = null)
        {
            if (g.Children.Count > 0) g.Children.Add(new Border { Height = 1, Background = Theme.Line, Margin = new Thickness(9, 0, 9, 0) });
            var d = new DockPanel { MinHeight = 38, Margin = new Thickness(9, 1, 8, 1) };
            if (right != null) { right.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(right, Dock.Right); d.Children.Add(right); }
            var name = Ui.Text(label, 13, Theme.Text);
            if (note == null) d.Children.Add(name);
            else
            {
                var two = new StackPanel { Margin = new Thickness(0, 7, 8, 8), VerticalAlignment = VerticalAlignment.Center };
                two.Children.Add(name); two.Children.Add(Note(note)); d.Children.Add(two);
            }
            g.Children.Add(d);
            return d;
        }

        static void Choice(Panel g, string label, string[] names, int current, Action<int> set)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            for (int k = 0; k < names.Length; k++)
            {
                int i = k;
                var b = Ui.Hoverable(Ui.Text(names[i], 12, i == current ? Theme.Text : Theme.Sub, i == current), 7, i == current ? Theme.Raised : null);
                if (i == current) { b.BorderBrush = Theme.Stroke; b.MouseEnter += (s, e) => b.Background = Theme.Raised; }
                b.BorderThickness = new Thickness(1);
                b.Padding = new Thickness(9, 3, 9, 4);
                Ui.Click(b, () => { if (i != current) set(i); });
                row.Children.Add(b);
            }
            Line(g, label, new Border { Background = Theme.Well, CornerRadius = new CornerRadius(9), Padding = new Thickness(2), Child = row });
        }

        static void Stepper(Panel g, string label, int value, int min, int max, Action<int> set)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var n = Ui.Text(value.ToString(), 13, Theme.Text, true); n.Width = 30; n.TextAlignment = TextAlignment.Center;
            row.Children.Add(Ui.Button("\uE738", "减少", () => { if (value > min) set(value - 1); }, 26, 10));
            row.Children.Add(n);
            row.Children.Add(Ui.Button("\uE710", "增加", () => { if (value < max) set(value + 1); }, 26, 10));
            Line(g, label, new Border { Background = Theme.Well, CornerRadius = new CornerRadius(9), Padding = new Thickness(2), Child = row });
        }

        static DockPanel Toggle(Panel g, string label, bool on, Action<bool> set, string note = null)
        {
            // Off is an outline, on is filled: told apart by more than the colour.
            var sw = Knob(on);
            var d = Line(g, label, sw, note);
            d.Background = Brushes.Transparent; // the whole line is clickable
            Ui.Click(d, () => set(!on)); return d;
        }
        static Border Knob(bool on)
        {
            double k = on ? 14 : 12;
            var knob = new Border { Width = k, Height = k, CornerRadius = new CornerRadius(k / 2), Background = on ? Brushes.White : Theme.Sub, HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 2, 0) };
            return new Border { Width = 40, Height = 20, CornerRadius = new CornerRadius(10), Background = on ? Theme.Accent : Theme.Well, BorderBrush = on ? Theme.Accent : Theme.Track, BorderThickness = new Thickness(1), Child = knob };
        }

        void Part(Panel g, string label, string part)
        {
            var hidden = Store.C.Hidden;
            Toggle(g, label, !hidden.Contains(part), v =>
            {
                if (v) hidden.Remove(part); else hidden.Add(part);
                mediaState = null; RefreshMedia(); Changed();
            });
        }

        static void Entry(Panel g, string name, Action edit, Action remove, FrameworkElement more = null)
        {
            var b = new StackPanel { Orientation = Orientation.Horizontal };
            if (more != null) { more.Margin = new Thickness(0, 0, 4, 0); b.Children.Add(more); }
            if (edit != null) b.Children.Add(Ui.Button("\uE70F", "编辑", edit, 28, 12));
            b.Children.Add(Ui.Button("\uE711", "移除", remove, 28, 11));
            Line(g, name, b);
        }

        static void Link(Panel g, string glyph, string text, Action a)
        {
            var d = new DockPanel();
            var i = Ui.Glyph(glyph, 13, Theme.Accent); i.Margin = new Thickness(0, 0, 9, 0);
            d.Children.Add(i); d.Children.Add(Ui.Text(text, 13, Theme.Accent));
            var b = Ui.Hoverable(d, 8); b.Padding = new Thickness(9, 7, 9, 8);
            Ui.Click(b, a);
            g.Children.Add(b);
        }
    }
}
