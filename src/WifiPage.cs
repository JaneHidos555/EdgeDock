#if !WIN7
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Windows.Devices.Radios;

namespace EdgeDock
{
    // The networks around, to be entered right here, like the devices on the page of Bluetooth.
    public partial class PanelWindow
    {
        WifiState wifi; DateTime wifiScan; string joining, wifiAsk, wifiKey = "", wifiFor, wifiSay; bool wifiPlain, wifiAll; Control wifiBox;
        string TellWifi() { return sys.Wifi + "|" + sys.Network + "|" + joining + "|" + wifiFor + wifiSay + "|" + (wifi == null ? "?" : wifi.Denied + string.Join("|", wifi.Nets.Select(n => n.Name + n.Bars + n.On + n.Saved))); }
        bool WifiTyping { get { return centerOpen && centerPage == "wifi" && wifiAsk != null && wifiBox != null && wifiBox.IsKeyboardFocused; } }

        async Task ReadWifi(int turn)
        {
            bool scan = (DateTime.UtcNow - wifiScan).TotalSeconds > 12; if (scan) wifiScan = DateTime.UtcNow;
            int radio = await SystemState.ReadRadio(RadioKind.WiFi); string net = null;
            var s = await Task.Run(() => { if (scan && radio == 1) Wlan.Scan(); net = SystemState.NetworkName(); if (radio != 1) return null; var w = Wlan.Look(); if (w.Denied) w.Nets = Wlan.Known(net); return w; });
            if (turn != radioTurn) return; sys.Wifi = radio; sys.Network = net; wifi = s ?? wifi;
        }
        void DrawWifi() { if (shown && centerOpen && centerPage == "wifi") { StayCenter(); ShowCenter(); } }

        void WifiPage(bool opening)
        {
            var p = new StackPanel { Margin = new Thickness(14, 0, 14, 14) }; bars.Clear(); bool on = sys.Wifi == 1; wifiBox = null;
            if (sys.Wifi < 0) p.Children.Add(Small("这台电脑没有 Wi-Fi"));
            else if (!on) p.Children.Add(Small(radioBusy ? "正在关闭…" : "Wi-Fi 已关闭，打开后可以看到附近的网络"));
            else if (radioBusy) p.Children.Add(Small("正在打开…"));
            else if (wifi == null) p.Children.Add(Small("正在读取…"));
            else if (wifi.Nets.Count == 0) p.Children.Add(Small("正在找附近的 Wi-Fi…"));
            else
            {
                var list = new StackPanel(); int most = wifi.Denied && !wifiAll && wifi.Nets.Count > 9 ? 8 : wifi.Nets.Count;
                foreach (var n in wifi.Nets.Take(most)) list.Children.Add(WifiRow(n));
                if (most < wifi.Nets.Count) { var more = Ui.Hoverable(Ui.Text("还有 " + (wifi.Nets.Count - most) + " 个连过的", 12, Theme.Sub), 10); more.Padding = new Thickness(51, 6, 9, 7); more.Cursor = Cursors.Hand; Ui.Click(more, () => { wifiAll = true; DrawWifi(); }); list.Children.Add(more); }
                p.Children.Add(Card(list));
                if (wifi.Denied) p.Children.Add(Card(DeviceRow("\uE710", "连新的 Wi-Fi", "没连过的，在系统的列表里选", false, false, () => OpenSettings("ms-availablenetworks:"))));
            }
            if (wifi != null && wifi.Denied) Links(p, "Wi-Fi 设置", "ms-settings:network-wifi"); else Links(p, "系统的列表", "ms-availablenetworks:", "Wi-Fi 设置", "ms-settings:network-wifi");
            PageBox("Wi-Fi", sys.Wifi < 0 ? null : RadioSwitch(RadioKind.WiFi, on, "ms-settings:network-wifi"), p, opening);
            if (wifiBox != null) FocusWifi();
        }
        void FocusWifi() { var box = wifiBox; FocusBox(box, () => centerOpen && centerPage == "wifi" && box == wifiBox); }

        FrameworkElement WifiRow(Net n)
        {
            bool busy = joining == n.Name, ask = wifiAsk == n.Name && !busy; string glyph = n.Bars > 3 ? "\uE701" : n.Bars == 3 ? "\uE874" : n.Bars == 2 ? "\uE873" : "\uE872";
            string state = busy ? "正在连接…" : n.On ? "已连接" : wifiFor == n.Name && wifiSay != null ? wifiSay : n.Saved ? "已保存" : !n.Simple ? "要在系统的列表里登录" : n.NeedsKey ? "需要密码" : "不用密码";
            var row = DeviceRow(glyph, n.Name, state, n.On, false, busy || n.On || joining != null ? (Action)null : () => PickWifi(n));
            if (n.On && !busy) { var off = Pill("断开", () => { Then(() => Wlan.Disconnect()); }); off.Margin = new Thickness(6, 0, 6, 0); DockPanel.SetDock(off, Dock.Right); ((DockPanel)row.Child).Children.Insert(1, off); }
            if (n.Saved && !busy) { row.ContextMenu = Menu(); row.ContextMenu.Items.Add(Ui.Item("忘记这个网络", () => Held(() => { if (Ui.Sure("忘记「" + n.Name + "」？", "保存的密码会删掉，下次要重新输入。", "忘记")) Then(() => Wlan.Forget(n.Profile)); }))); }
            if (!ask) return row;
            var all = new StackPanel(); all.Children.Add(row); all.Children.Add(WifiKeyBox(n)); return all;
        }

        void PickWifi(Net n)
        {
            wifiSay = wifiFor = null; bool same = wifiAsk == n.Name; wifiAsk = null; wifiKey = ""; wifiPlain = false;
            if (!n.Simple && !n.Saved) { OpenSettings("ms-availablenetworks:"); return; }
            if (n.NeedsKey && !n.Saved) { if (!same) wifiAsk = n.Name; DrawWifi(); return; }
            JoinWifi(n, null);
        }

        FrameworkElement WifiKeyBox(Net n)
        {
            var hint = Ui.Text("输入密码", 12.5, Theme.Sub); hint.IsHitTestVisible = false; hint.Margin = new Thickness(4, 0, 0, 0); hint.Visibility = wifiKey.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Border go = null; Action typed = () => { wrote = DateTime.UtcNow; hint.Visibility = wifiKey.Length == 0 ? Visibility.Visible : Visibility.Collapsed; if (go != null) go.Opacity = wifiKey.Length < 8 ? 0.45 : 1; };
            Action enter = () => { if (wifiKey.Length >= 8 && joining == null) JoinWifi(n, wifiKey); };
            Control box;
            if (wifiPlain) { var t = new TextBox { Text = wifiKey, MaxLength = 64, ContextMenu = null }; InputMethod.SetIsInputMethodEnabled(t, false); t.CaretBrush = Theme.Text; t.TextChanged += (s, e) => { wifiKey = t.Text; typed(); }; box = t; }
            else { var t = new PasswordBox { Password = wifiKey, MaxLength = 64, ContextMenu = null }; t.CaretBrush = Theme.Text; t.PasswordChanged += (s, e) => { wifiKey = t.Password; typed(); }; box = t; }
            box.FontSize = 12.5 * Theme.FontScale; box.BorderThickness = new Thickness(0); box.Background = Brushes.Transparent; box.Foreground = Theme.Text; box.VerticalContentAlignment = VerticalAlignment.Center; box.MinHeight = 22; wifiBox = box;
            box.PreviewMouseLeftButtonDown += (s, e) => { if (!box.IsKeyboardFocused) { e.Handled = true; FocusWifi(); } };
            box.PreviewKeyDown += (s, e) => { wrote = DateTime.UtcNow; if (e.Key == Key.Enter) { e.Handled = true; enter(); } else if (e.Key == Key.Escape) { e.Handled = true; wifiAsk = null; wifiKey = ""; DrawWifi(); } };
            var field = new Grid(); field.Children.Add(box); field.Children.Add(hint);
            go = Pill("连接", enter); go.Margin = new Thickness(6, 0, 0, 0); DockPanel.SetDock(go, Dock.Right);
            var eye = Ui.Button(wifiPlain ? "\uED1A" : "\uE7B3", wifiPlain ? "隐藏密码" : "显示密码", () => { wifiPlain = !wifiPlain; DrawWifi(); }, 24, 12); DockPanel.SetDock(eye, Dock.Right);
            var line = new DockPanel(); line.Children.Add(go); line.Children.Add(eye); line.Children.Add(field); typed();
            return new Border { Background = Theme.Card, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(8, 4, 5, 4), Margin = new Thickness(7, 2, 6, 7), Child = line, Cursor = Cursors.IBeam };
        }

        async void JoinWifi(Net n, string key)
        {
            joining = n.Name; wifiSay = wifiFor = null; DrawWifi(); string say;
            try { say = await Task.Run(() => Wlan.Enter(n, key)); } catch (Exception e) { Util.Log(e); say = "没连上"; }
            joining = null;
            if (say == null) { wifiAsk = null; wifiKey = ""; wifiPlain = false; foreach (var x in wifi.Nets) x.On = x == n || x.Name == n.Name; wifi.Nets = wifi.Denied ? wifi.Nets.OrderByDescending(x => x.On).ToList() : Wlan.Sorted(wifi.Nets); }
            else { wifiFor = n.Name; wifiSay = say; if (n.Saved && n.NeedsKey && n.Simple) wifiAsk = n.Name; } // the password may be another one by now
            DrawWifi(); await Task.Delay(1200); if (shown && centerOpen && centerPage == "wifi") ReadPage();
        }
    }
}
#endif
