using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
#if !WIN7
using Windows.Devices.Radios;
#endif

namespace EdgeDock
{
    // The clock on top of the panel and the control center behind it.
    public partial class PanelWindow
    {
        bool centerOpen; SystemState sys = new SystemState(); DateTime sysRead;
        TextBlock clockTime, clockDate, clockPower;
        readonly Newest volume = new Newest();
        readonly List<Slide> bars = new List<Slide>(); DateTime month;
        bool sysBusy;

        FrameworkElement Clock()
        {
            clockTime = Ui.Text("", 29, Theme.Text, true); clockTime.FontFamily = new FontFamily("Segoe UI Variable Display, " + Theme.Font.Source);
            clockDate = Ui.Text("", 12.5, Theme.Text, true);
            clockPower = Ui.Text("", 11.5, Theme.Sub); clockPower.Margin = new Thickness(0, 1, 0, 0);
            bool center = !Store.C.Hidden.Contains("center");
            var d = new DockPanel { LastChildFill = true };
            var more = Ui.Glyph("\uE76C", 10, Theme.Sub);
            var two = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 1, 0, 0) };
            two.Children.Add(clockDate); two.Children.Add(clockPower);
            DockPanel.SetDock(more, Dock.Right); DockPanel.SetDock(clockTime, Dock.Left);
            if (center) d.Children.Add(more);
            d.Children.Add(clockTime); d.Children.Add(two);
            var all = new StackPanel(); if (Board) more.Visibility = Visibility.Collapsed;
            if (Slender) { more.Visibility = two.Visibility = Visibility.Collapsed; clockTime.FontSize *= Pole ? 0.57 : 0.66; } all.Children.Add(d); if (!Slender) BuildZones(all); else zoneLines.Clear(); plugClock = new UniformGrid { Columns = 1, Margin = new Thickness(1, 3, 0, 1), Visibility = Visibility.Collapsed }; all.Children.Add(plugClock);
            var b = center ? Ui.Hoverable(all, 12) : new Border { Child = all, Background = Brushes.Transparent };
            clockBox = b; b.Padding = new Thickness(6, 0, 8, 3); b.Margin = new Thickness(0, 0, 0, 8); if (Board) b.Padding = new Thickness(9, 4, 4, 7); else if (Pole) b.Padding = new Thickness(5, 5, 5, 6); else if (Isle) b.Padding = new Thickness(9, 6, 9, 8);
            if (center) { Ui.Tip(b, "打开控制中心", PlacementMode.Right); Ui.Click(b, ToggleCenter); }
            b.ContextMenu = Menu(); b.ContextMenu.Items.Add(Ui.Item("添加其他地区的时间…", AddZone));
            if (Store.C.Zones.Count > 0) b.ContextMenu.Items.Add(new Separator());
            foreach (var x in Store.C.Zones) { var z = x; b.ContextMenu.Items.Add(Ui.Item("删除「" + z.Name + "」", () => RemoveZone(z))); }
            if (Store.C.Hidden.Contains("clock")) b.Visibility = Visibility.Collapsed;
            Tick();
            return b;
        }
        void ToggleCenter() { if (centerOpen && !centerPage.StartsWith("space")) CloseFlyout(); else { month = DateTime.Today; centerPage = ""; ShowCenter(); ReadSystem(); ReadAhead(); } }

        // Once a second while the panel is open.
        void Tick()
        {
            var n = DateTime.Now; string t = n.ToString("HH:mm");
            if (clockTime.Text != t)
            {
                clockTime.Text = t;
                clockDate.Text = n.ToString("M月d日"); TickZones(); Refit();
            }
            var p = System.Windows.Forms.SystemInformation.PowerStatus;
            string w = (p.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) != 0 ? "" : " · " + Math.Round(p.BatteryLifePercent * 100) + "%";
            w = "周" + "日一二三四五六"[(int)n.DayOfWeek] + w;
            if (clockPower.Text != w) clockPower.Text = w;
            foreach (var a in plugTicks.ToList()) a(); foreach (var a in listMoves.ToList()) a.Value();
            if (centerOpen && centerPage != "") { if ((n - sysRead).TotalSeconds > (centerPage == "sound" ? 0.8 : 2.5)) ReadPage(); }
            else if (centerOpen && (n - sysRead).TotalSeconds > 2) ReadSystem();
        }

        async void ReadSystem()
        {
            if (sysBusy || turning || radioBusy) return;
            sysBusy = true; int turn = radioTurn;
            try
            {
                var s = await SystemState.Read();
                sysRead = DateTime.Now;
                if (!centerOpen || centerPage != "" || turning || turn != radioTurn || bars.Any(b => b.Dragging)) return;
                while (flying != null) await Task.Delay(15);
                if (!centerOpen || centerPage != "" || turn != radioTurn || bars.Any(b => b.Dragging)) return;
                bool same = Describe(s) == Describe(sys);
                sys = s;
                if (!same) { StayCenter(); ShowCenter(); }
            }
            finally { sysBusy = false; }
        }
        static string Describe(SystemState s) { return string.Join("|", typeof(SystemState).GetFields().Select(f => f.GetValue(s))); }

        ScrollViewer centerScroll; double centerAt;
        void StayCenter() { centerAt = centerScroll == null ? 0 : centerScroll.VerticalOffset; }

        async void After(Task t) { await t; await Task.Delay(250); ReadSystem(); }
        bool turning, radioBusy; int radioTurn; // what was read before a switch was touched no longer counts

        // The switch moves at once; Windows needs a second or two for the radio itself.
        async void SwitchRadio(RadioKind kind, bool on, string page)
        {
            if (radioBusy) return;
            radioBusy = true; radioTurn++; ShowRadio(kind, on);
            bool ok = false;
            try { var t = SystemState.SetRadio(kind, on); ok = await Task.WhenAny(t, Task.Delay(12000)) == t && t.Result; }
            catch (Exception e) { Util.Log(e); }
            radioBusy = false; radioTurn++;
            if (!ok) { ShowRadio(kind, !on); if (centerOpen) OpenSettings(page); return; } // Windows did not allow it here: go to its own switch
            if (!centerOpen) return;
            StayCenter(); ShowCenter(); await Task.Delay(300);
            if (centerOpen) { if (centerPage == "") ReadSystem(); else ReadPage(); }
        }
        void ShowRadio(RadioKind kind, bool on)
        {
            if (kind == RadioKind.WiFi) sys.Wifi = on ? 1 : 0; else sys.Bluetooth = on ? 1 : 0;
#if !WIN7
            if (kind == RadioKind.Bluetooth && paired != null) foreach (var x in paired) { x.Connected = false; x.Battery = -1; }
#endif
            if (centerOpen) { StayCenter(); ShowCenter(); }
        }
#if WIN7
        bool Calling { get { return false; } }
#else
        bool Calling { get { return calling != Guid.Empty; } }
#endif
        void ToggleSaver(SystemState s)
        {
            if (turning) return;
            bool on = !s.Saver; turning = true; s.Saver = on; StayCenter(); ShowCenter(); // shown at once; Windows needs a moment
            After(Task.Run(() =>
            {
                // On older systems: by way of the limit for the battery, and failing that on Windows' own page.
                if (on) Saver.Restore();
                bool ok = SaverSwitch.Set(on) || (!s.Charging && s.Battery >= 0 && Saver.Set(on, s.Battery));
                Dispatcher.BeginInvoke(new Action(() => { turning = false; if (!ok) OpenSettings("ms-settings:batterysaver"); }));
            }));
        }
#if WIN7
        // The pages of the old control panel.
        void OpenSettings(string uri)
        {
            string page = uri == "ms-settings:display" ? "desk.cpl" : uri == "ms-settings:sound" ? "mmsys.cpl" : uri == "ms-settings:powersleep" ? "powercfg.cpl" : "";
            Util.Start("control.exe", page); Leave();
        }
#else
        void OpenSettings(string uri) { Util.Start(uri); Leave(); }
#endif

        void ShowCenter()
        {
            bool opening = !flyShown;
            centerOpen = true; settingsOpen = stashOpen = launchOpen = notesOpen = false; flyItem = null;
            if (centerPage == "sound") { SoundPage(opening); return; }
            if (centerPage == "spaces") { SpacesPage(opening); return; }
            if (centerPage == "space") { SpacePage(opening); return; }
#if !WIN7
            if (centerPage == "blue") { BluePage(opening); return; }
            if (centerPage == "wifi") { WifiPage(opening); return; }
#endif
            var s = sys;
            var p = new StackPanel { Margin = new Thickness(14, 0, 14, 14) };

            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition());
            bool bar = Store.C.HideTaskbar;
            FrameworkElement power = Tile(s.Battery < 0 ? "\uE83E" : s.Charging ? "\uEBB5" : "\uEBAA", s.Battery < 0 ? "电源" : s.Battery + "%", s.Battery < 0 ? "没有电池" : s.Battery == 100 && s.Charging ? "已充满" : s.Charging ? "正在充电" : "使用电池", false, () => OpenSettings("ms-settings:powersleep"));
            FrameworkElement icons = Tile(s.IconsHidden ? "\uED1A" : "\uE7B3", "隐藏桌面图标", s.IconsHidden ? "已打开" : "已关闭", s.IconsHidden, () => After(Task.Run(() => SystemState.ToggleIcons())));
            FrameworkElement hide = Tile("\uE90E", "隐藏任务栏", bar ? "已打开" : "已关闭", bar, ToggleTaskbar);
#if WIN7
            for (int i = 0; i < 2; i++) g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(70) });
            Cell(g, power, 0, 0);
            Cell(g, Tile("\uEBC6", "多屏显示", "投影仪和第二屏", false, () => { Util.Start("displayswitch.exe"); Leave(); }), 0, 1);
            Cell(g, hide, 1, 0); Cell(g, icons, 1, 1);
#else
            for (int i = 0; i < 4; i++) g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(70) });

            // The round symbols switch, the names open the matching page of Windows.
            var nets = new Grid(); nets.RowDefinitions.Add(new RowDefinition()); nets.RowDefinitions.Add(new RowDefinition());
            var wifi = RadioRow("\uE701", "Wi-Fi", s.Wifi, s.Network ?? "未连接", RadioKind.WiFi, "ms-settings:network-wifi", () => { wifiAsk = wifiSay = wifiFor = null; wifiKey = ""; wifiAll = false; OpenPage("wifi"); });
            var blue = RadioRow("\uE702", "蓝牙", s.Bluetooth, "已打开", RadioKind.Bluetooth, "ms-settings:bluetooth", () => OpenPage("blue"));
            Grid.SetRow(blue, 1); nets.Children.Add(wifi); nets.Children.Add(blue);
            Cell(g, new Border { Background = Theme.Card, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Child = nets }, 0, 0, 2);

            Cell(g, power, 0, 1);
            Cell(g, Tile("\uEBC6", "投屏", "无线显示器", false, () => OpenSettings("ms-settings-connectabledevices:devicediscovery")), 1, 1);
            Cell(g, hide, 2, 0);
            Cell(g, Tile("\uEC48", "节电模式", s.Saver ? "已打开" : "已关闭", s.Saver, () => ToggleSaver(s)), 2, 1);
            Cell(g, Tile("\uE708", "深色模式", s.DarkMode ? "已打开" : "已关闭", s.DarkMode, () => After(Task.Run(() => SystemState.SetDark(!s.DarkMode)))), 3, 0);
            Cell(g, icons, 3, 1);
#endif
            p.Children.Add(g);

            bars.Clear();
            foreach (var x in s.Displays)
            {
                var d = x; string name = (d.Place.Length > 0 ? d.Place + " · " : "") + (d.BuiltIn ? "内置屏幕" : d.Name.Length > 0 ? "显示器 " + d.Name : "显示器");
                if (d.Brightness >= 0) p.Children.Add(BarCard(name, "\uE706", d.Brightness, () => OpenSettings("ms-settings:display"), null, d.Set, 0.05));
                else p.Children.Add(new Border
                {
                    Background = Theme.Card, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(13, 9, 11, 10), Margin = new Thickness(0, 0, 0, 8),
                    Child = new TextBlock { Text = name + " 不接受亮度指令。可以在显示器自己的菜单里找 DDC/CI，打开后再试。", FontSize = 12 * Theme.FontScale, Foreground = Theme.Sub, TextWrapping = TextWrapping.Wrap }
                });
            }
            if (s.Volume >= 0) p.Children.Add(BarCard(s.Muted ? "声音（已静音）" : "声音", s.Muted ? "\uE74F" : "\uE767", s.Volume, () => OpenPage("sound"), () => After(Task.Run(() => SystemState.SetMute(!s.Muted))), v => { sys.Volume = v; volume.Post(() => SystemState.SetVolume(v)); }));
            p.Children.Add(MonthCard());

            var head = new DockPanel { Margin = new Thickness(18, 14, 12, 8) };
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(tools, Dock.Right);
            Border off = null; off = Ui.Button("\uE7E8", "电源：锁定、睡眠、关机、重启", () => Pop(PowerMenu(), off), 30, 14); tools.Children.Add(off);
            tools.Children.Add(Ui.Button("\uE713", "Windows 设置", () => OpenSettings("ms-settings:"), 30, 13)); tools.Children.Add(Ui.Button("\uE711", "关闭", CloseFlyout, 30, 12));
            head.Children.Add(tools); head.Children.Add(Ui.Text("控制中心", 15, Theme.Text, true));
            var box = new DockPanel(); DockPanel.SetDock(head, Dock.Top); box.Children.Add(head);
            var sv = centerScroll = Scroll(p); double at = centerAt; centerAt = 0;
            sv.Loaded += (o, e) => sv.ScrollToVerticalOffset(at);
            box.Children.Add(sv);
            OpenFlyout(box, opening);
        }

        // Programs with something unsaved can still object, as with the menu of Windows itself.
        ContextMenu PowerMenu()
        {
            var m = Menu(); string[] names = { "锁定", "睡眠", "关机", "重启" }, glyphs = { "\uE72E", "\uE708", "\uE7E8", "\uE777" };
            for (int i = 0; i < 4; i++) { int n = i; m.Items.Add(Ui.Item(glyphs[n], names[n], () => { HidePanel(); PowerDo(n); })); }
            return m;
        }
        static Action<int> PowerDo = n => System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                if (n == 0) LockWorkStation();
                else if (n == 1) SetSuspendState(false, false, false);
#if WIN7
                else Util.Start("shutdown.exe", n == 2 ? "/s /t 0" : "/r /t 0");
#else
                else Util.Start("shutdown.exe", n == 2 ? "/s /hybrid /t 0" : "/r /t 0"); // as the start menu does it
#endif
            }
            catch (Exception e) { Util.Log(e); }
        });
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool LockWorkStation();
        [System.Runtime.InteropServices.DllImport("powrprof.dll")] static extern bool SetSuspendState(bool hibernate, bool force, bool noWake);

        static void Cell(Grid g, FrameworkElement e, int row, int col, int span = 1)
        {
            e.Margin = new Thickness(col == 0 ? 0 : 4, 0, col == 0 ? 4 : 0, 8);
            Grid.SetRow(e, row); Grid.SetColumn(e, col); Grid.SetRowSpan(e, span); g.Children.Add(e);
        }

        static FrameworkElement Names(string title, string state, Brush a, Brush b)
        {
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            t.Children.Add(Ui.Text(title, 13, a, true)); t.Children.Add(Ui.Text(state, 11, b));
            return t;
        }

        static Border Tile(string glyph, string title, string state, bool on, Action click)
        {
            var d = new DockPanel(); var i = Ui.Glyph(glyph, 19, on ? Brushes.White : Theme.Text); i.Width = 26;
            d.Children.Add(i); d.Children.Add(Names(title, state, on ? Brushes.White : Theme.Text, on ? Brushes.White : Theme.Sub));
            var b = Ui.Hoverable(d, 16, on ? Theme.Accent : Theme.Card);
            b.Padding = new Thickness(13, 0, 8, 0); b.Cursor = Cursors.Hand;
            if (on) { b.MouseEnter += (s, e) => { b.Background = Theme.Accent; b.Opacity = 0.88; }; b.MouseLeave += (s, e) => { b.Background = Theme.Accent; b.Opacity = 1; }; }
            Ui.Click(b, click);
            return b;
        }

        FrameworkElement RadioRow(string glyph, string title, int state, string detail, RadioKind kind, string page, Action open = null)
        {
            bool on = state == 1;
            var dot = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = on ? Theme.Accent : Theme.Track, Child = Ui.Glyph(glyph, 16, on ? Brushes.White : Theme.Text), Cursor = Cursors.Hand };
            Ui.Tip(dot, state < 0 ? "这台电脑没有" : on ? "点一下关闭" : "点一下打开", PlacementMode.Bottom);
            if (state >= 0) Ui.Click(dot, () => SwitchRadio(kind, !on, page));
            var d = new DockPanel(); d.Children.Add(dot); d.Children.Add(Names(title, state < 0 ? "不可用" : on ? detail : "已关闭", Theme.Text, Theme.Sub));
            var b = Ui.Hoverable(d, 16); b.Padding = new Thickness(11, 0, 8, 0); b.Cursor = Cursors.Hand;
            Ui.Click(b, open ?? (() => OpenSettings(page)));
            return b;
        }

        FrameworkElement BarCard(string title, string glyph, int value, Action more, Action symbol, Action<int> set, double step = 0.02)
        {
            var number = Ui.Text(value + "%", 12, Theme.Sub);
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            if (more != null) { var go = Ui.Button("\uE76C", "更多设置", more, 24, 9); DockPanel.SetDock(go, Dock.Right); top.Children.Add(go); }
            DockPanel.SetDock(number, Dock.Right); number.Margin = new Thickness(0, 0, 4, 0); top.Children.Add(number);
            var name = Ui.Text(title, 13, Theme.Text, true);
            if (symbol != null) { name.Cursor = Cursors.Hand; Ui.Tip(name, "点一下静音或取消", PlacementMode.Bottom); Ui.Click(name, symbol); }
            name.HorizontalAlignment = HorizontalAlignment.Left; top.Children.Add(name);
            var s = new Slide { Thick = true, Height = 26, Glyph = glyph, Value = value / 100.0, Step = step };
            s.Changed = (v, done) => { int n = (int)Math.Round(v * 100); number.Text = n + "%"; set(n); };
            bars.Add(s);
            var p = new StackPanel(); p.Children.Add(top); p.Children.Add(s);
            return new Border { Background = Theme.Card, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(13, 8, 11, 12), Margin = new Thickness(0, 0, 0, 8), Child = p };
        }

        FrameworkElement MonthCard()
        {
            var first = new DateTime(month.Year, month.Month, 1);
            var top = new DockPanel { Margin = new Thickness(4, 0, 0, 4) };
            Action<int> turn = n => { month = first.AddMonths(n); StayCenter(); ShowCenter(); };
            var next = Ui.Button("\uE76C", "下个月", () => turn(1), 26, 10); var prev = Ui.Button("\uE76B", "上个月", () => turn(-1), 26, 10);
            DockPanel.SetDock(next, Dock.Right); DockPanel.SetDock(prev, Dock.Right);
            top.Children.Add(next); top.Children.Add(prev); top.Children.Add(Ui.Text(first.ToString("yyyy年M月"), 13, Theme.Text, true));
            var days = new UniformGrid { Columns = 7 };
            foreach (char c in "一二三四五六日") { var t = Ui.Text(c.ToString(), 11, Theme.Sub); t.TextAlignment = TextAlignment.Center; days.Children.Add(t); }
            int lead = ((int)first.DayOfWeek + 6) % 7, count = DateTime.DaysInMonth(first.Year, first.Month);
            for (int i = 0; i < lead; i++) days.Children.Add(new Border());
            for (int i = 1; i <= count; i++)
            {
                bool today = first.AddDays(i - 1) == DateTime.Today;
                var t = Ui.Text(i.ToString(), 12, today ? Brushes.White : Theme.Text, today); t.TextAlignment = TextAlignment.Center;
                days.Children.Add(new Border { Width = 27, Height = 27, CornerRadius = new CornerRadius(13.5), Background = today ? Theme.Accent : Brushes.Transparent, Child = t });
            }
            var p = new StackPanel(); p.Children.Add(top); p.Children.Add(days);
            return new Border { Background = Theme.Card, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(10, 8, 10, 9), Child = p };
        }
    }
}
