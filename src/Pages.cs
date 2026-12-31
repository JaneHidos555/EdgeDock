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
    // The pages behind the control center: sound and Bluetooth, to be used right here.
    public partial class PanelWindow
    {
        string centerPage = ""; bool pageBusy; double pageAt; // which page, and how far down the control center was
        SoundState sound = new SoundState(); readonly Dictionary<string, Newest> voices = new Dictionary<string, Newest>();

        void OpenPage(string page)
        {
            StayCenter(); pageAt = centerAt; centerAt = 0;
            centerPage = page; ShowCenter(); ReadPage();
        }
        // Reads both pages as soon as the control center opens, so that they are there at once.
        async void ReadAhead()
        {
            int turn = radioTurn;
            try
            {
                var s = await Task.Run(() => Sound.Read()); if (centerPage == "") sound = s;
#if !WIN7
                int radio = await SystemState.ReadBluetooth(); var b = radio == 1 ? await Blue.Read() : null;
                if (centerPage == "" && turn == radioTurn) { paired = b ?? paired; sys.Bluetooth = radio; }
#endif
            }
            catch (Exception e) { Util.Log(e); }
        }
        void BackToCenter() { centerPage = ""; centerAt = pageAt; ShowCenter(); ReadSystem(); }

        async void ReadPage()
        {
            if (pageBusy || radioBusy || centerPage.StartsWith("space")) return;
            pageBusy = true; int turn = radioTurn; string page = centerPage;
            try
            {
                string was = null, now = null;
                if (page == "sound")
                {
                    var s = await Task.Run(() => Sound.Read());
                    if (bars.Any(b => b.Dragging)) return;
                    was = sound.Describe(); sound = s; now = s.Describe();
                }
#if !WIN7
                else if (page == "blue")
                {
                    was = Tell();
                    int radio = await SystemState.ReadBluetooth(); var found = radio == 1 ? await Blue.Read() : null;
                    if (turn != radioTurn) return;
                    sys.Bluetooth = radio; paired = found ?? paired; // kept while it is off, for the moment it comes back
                    Answered();
                    now = Tell();
                }
                else if (page == "wifi") { was = TellWifi(); await ReadWifi(turn); if (turn != radioTurn) return; now = wifiAsk != null ? was : TellWifi(); } // not while a password is being written
#endif
                while (flying != null) await Task.Delay(15);
                if (centerOpen && centerPage == page && was != now && !bars.Any(b => b.Dragging)) { StayCenter(); ShowCenter(); }
            }
            catch (Exception e) { Util.Log(e); }
            finally { pageBusy = false; sysRead = DateTime.Now; }
        }
        async void Then(Action a)
        {
            try { await Task.Run(a); } catch (Exception e) { Util.Log(e); }
            await Task.Delay(250);
            if (centerOpen && centerPage != "") ReadPage();
        }

        // Head with a way back, the content, and links to Windows' own pages below.
        void PageBox(string title, UIElement extra, Panel p, bool opening)
        {
            var head = new DockPanel { Margin = new Thickness(10, 14, 12, 8) };
            var close = Ui.Button("\uE711", "关闭", CloseFlyout, 30, 12); DockPanel.SetDock(close, Dock.Right); head.Children.Add(close);
            if (extra != null) { DockPanel.SetDock(extra, Dock.Right); head.Children.Add(extra); }
            head.Children.Add(Ui.Button("\uE76B", "返回控制中心", BackToCenter, 30, 11));
            var t = Ui.Text(title, 15, Theme.Text, true); t.Margin = new Thickness(6, 0, 0, 0); head.Children.Add(t);
            var box = new DockPanel(); DockPanel.SetDock(head, Dock.Top); box.Children.Add(head);
            var sv = centerScroll = Scroll(p); double y = centerAt; centerAt = 0;
            sv.Loaded += (o, e) => sv.ScrollToVerticalOffset(y);
            box.Children.Add(sv); OpenFlyout(box, opening);
        }
        static Border Card(UIElement c) { return new Border { Background = Theme.Card, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(5), Margin = new Thickness(0, 0, 0, 8), Child = c }; }
        static TextBlock Small(string s) { var t = Ui.Text(s, 12, Theme.Sub, true); t.Margin = new Thickness(5, 6, 0, 6); return t; }

        static Border DeviceRow(string glyph, string title, string state, bool on, bool check, Action click)
        {
            var d = new DockPanel();
            var dot = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = on ? Theme.Accent : Theme.Track, Child = Ui.Glyph(glyph, 16, on ? Brushes.White : Theme.Text) };
            d.Children.Add(dot);
            if (check) { var c = Ui.Glyph("\uE73E", 14, Theme.Text); c.Margin = new Thickness(6, 0, 8, 0); DockPanel.SetDock(c, Dock.Right); d.Children.Add(c); }
            d.Children.Add(Names(title, state, Theme.Text, Theme.Sub));
            var b = Ui.Hoverable(d, 12); b.Padding = new Thickness(7, 6, 4, 6);
            if (click != null) { b.Cursor = Cursors.Hand; Ui.Click(b, click); }
            return b;
        }
        void Links(Panel p, params string[] all) // name, address, name, address
        {
            var d = new DockPanel { LastChildFill = false };
            for (int i = 0; i < all.Length; i += 2)
            {
                string to = all[i + 1]; var b = Ui.Hoverable(Ui.Text(all[i], 12, Theme.Sub), 8); b.Padding = new Thickness(9, 5, 9, 6); b.Cursor = Cursors.Hand;
                Ui.Click(b, () => { if (to.StartsWith("ms-")) OpenSettings(to); else { Util.Start(to); Leave(); } });
                DockPanel.SetDock(b, i == 0 ? Dock.Left : Dock.Right); d.Children.Add(b);
            }
            p.Children.Add(d);
        }

        // ---------- sound ----------

        void SoundPage(bool opening)
        {
            var s = sound; var p = new StackPanel { Margin = new Thickness(14, 0, 14, 14) }; bars.Clear();
            if (!s.Read) p.Children.Add(Small("正在读取…"));
            if (s.Volume >= 0) p.Children.Add(BarCard(s.Muted ? "音量（已静音）" : "音量", s.Muted ? "\uE74F" : "\uE767", s.Volume, null, () => Then(() => SystemState.SetMute(!s.Muted)), v => { sound.Volume = sys.Volume = v; volume.Post(() => SystemState.SetVolume(v)); }));
            if (s.Read) p.Children.Add(Small(s.Outputs.Count > 0 ? "从哪里播放" : "没有找到播放设备"));
            var list = new StackPanel();
            foreach (var x in s.Outputs)
            {
                var o = x;
#if WIN7
                string glyph = "\uE767";
#else
                string glyph = o.Form == 3 || o.Form == 5 ? "\uE7F6" : o.Form == 9 ? "\uE7F4" : "\uE767";
#endif
                list.Children.Add(DeviceRow(glyph, o.Kind, o.Name, o.Current, o.Current, () =>
                {
                    if (o.Current) return;
                    foreach (var y in sound.Outputs) y.Current = y == o; // shown at once; Windows follows
                    StayCenter(); ShowCenter();
                    Then(() => { if (!Sound.Use(o.Id)) Dispatcher.BeginInvoke(new Action(() => OpenSettings("ms-settings:sound"))); });
                }));
            }
            if (list.Children.Count > 0) p.Children.Add(Card(list));
            if (s.Voices.Count > 0)
            {
                p.Children.Add(Small("每个软件的音量"));
                var mix = new StackPanel { Margin = new Thickness(8, 4, 6, 6) };
                foreach (var x in s.Voices) mix.Children.Add(VoiceRow(x));
                p.Children.Add(Card(mix));
            }
#if WIN7
            Links(p, "更多声音设置", "ms-settings:sound", "音量合成器", "sndvol.exe");
#else
            Links(p, "更多声音设置", "ms-settings:sound", "音量合成器设置", "ms-settings:apps-volume");
#endif
            PageBox("声音", null, p, opening);
        }

        FrameworkElement VoiceRow(Voice v)
        {
            var d = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
            FrameworkElement icon;
            if (v.System) icon = Ui.Glyph(v.Muted ? "\uE74F" : "\uE767", 17, Theme.Text);
            else { var i = Ui.Img(28); Icons.Shell(i, v.Exe); icon = i; }
            var hit = new Border { Background = Brushes.Transparent, Child = icon, Width = 30, Opacity = v.Muted ? 0.4 : 1, Cursor = Cursors.Hand };
            Ui.Tip(hit, v.Muted ? "点一下取消静音" : "点一下静音", PlacementMode.Bottom); Ui.Click(hit, () => Then(() => Sound.Set(v.Key, 0, !v.Muted)));
            d.Children.Add(hit);
            var number = Ui.Text(v.Muted ? "静音" : v.Volume + "%", 11.5, Theme.Sub); number.Margin = new Thickness(6, 0, 3, 0);
            var top = new DockPanel { Margin = new Thickness(9, 0, 0, 0) }; DockPanel.SetDock(number, Dock.Right); top.Children.Add(number); top.Children.Add(Ui.Text(v.Name, 12.5, Theme.Text, true));
            Newest post; if (!voices.TryGetValue(v.Key, out post)) voices[v.Key] = post = new Newest();
            var s = new Slide { Value = v.Volume / 100.0, Step = 0.02, Margin = new Thickness(0, 2, 0, 0) };
            s.Changed = (x, done) => { int n = v.Volume = (int)Math.Round(x * 100); number.Text = n + "%"; post.Post(() => Sound.Set(v.Key, n, null)); };
            bars.Add(s);
            var two = new StackPanel(); two.Children.Add(top); two.Children.Add(s); d.Children.Add(two);
            return d;
        }

#if !WIN7
        // ---------- Bluetooth ----------

        List<Paired> paired; Guid calling, missed, hinted; bool callOn; DateTime callEnds;
        string Tell() { return sys.Bluetooth + "|" + calling + missed + hinted + (paired == null ? "?" : string.Join("|", paired.Select(x => x.Name + x.Box + x.Connected + x.Battery + x.Sounds))); }

        // Has the one that was called come, or gone, or is it too late?
        bool Answered()
        {
            if (calling == Guid.Empty) return false;
            bool there = sys.Bluetooth == 1 && paired != null && paired.Any(x => x.Box == calling && x.Connected == callOn);
            if (!there && DateTime.UtcNow <= callEnds && sys.Bluetooth == 1) return false;
            missed = !there && callOn ? calling : Guid.Empty; calling = Guid.Empty; return true;
        }

        // While the page is open it is looked at four times a second, which takes a few thousandths each, and shown at once.
        bool blueWatch;
        async void WatchBlue()
        {
            if (blueWatch) return;
            blueWatch = true;
            try
            {
                while (shown && centerOpen && centerPage == "blue")
                {
                    await Task.Delay(250);
                    if (paired == null || radioBusy || sys.Bluetooth != 1) continue;
                    var live = await Task.Run(() => Sound.Live());
                    if (paired == null || radioBusy) continue;
                    bool heard = Blue.Hear(paired, live), done = Answered();
                    if (!heard && !done) continue;
                    while (flying != null) await Task.Delay(15);
                    if (!shown || !centerOpen || centerPage != "blue") break;
                    StayCenter(); ShowCenter(); ReadPage(); // the battery follows
                }
            }
            catch (Exception e) { Util.Log(e); }
            finally { blueWatch = false; }
        }

        void BluePage(bool opening)
        {
            WatchBlue();
            var p = new StackPanel { Margin = new Thickness(14, 0, 14, 14) }; bars.Clear(); bool on = sys.Bluetooth == 1;
            if (sys.Bluetooth < 0) p.Children.Add(Small("这台电脑没有蓝牙"));
            else if (!on) p.Children.Add(Small(radioBusy ? "正在关闭…" : "蓝牙已关闭，打开后可以看到设备"));
            else if (radioBusy) p.Children.Add(Small("正在打开…"));
            else if (paired == null) p.Children.Add(Small("正在读取…"));
            else if (paired.Count == 0) p.Children.Add(Small("还没有配对过设备"));
            var list = new StackPanel();
            if (on && paired != null) foreach (var x in paired) list.Children.Add(PairedRow(x));
            if (list.Children.Count > 0) p.Children.Add(Card(list));
            Links(p, "添加设备", "DevicePairingWizard.exe", "蓝牙和其他设备设置", "ms-settings:bluetooth");

            PageBox("蓝牙", sys.Bluetooth < 0 ? null : RadioSwitch(RadioKind.Bluetooth, on, "ms-settings:bluetooth"), p, opening);
        }
        FrameworkElement RadioSwitch(RadioKind kind, bool on, string page)
        {
                var knob = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = on ? Brushes.White : Theme.Sub, HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 2, 0) };
                var sw = new Border { Width = 40, Height = 20, CornerRadius = new CornerRadius(10), Background = on ? Theme.Accent : Theme.Well, BorderBrush = on ? Theme.Accent : Theme.Track, BorderThickness = new Thickness(1), Child = knob, Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                Ui.Click(sw, () => SwitchRadio(kind, !on, page)); return sw;
        }

        FrameworkElement PairedRow(Paired d)
        {
            bool busy = calling != Guid.Empty && calling == d.Box;
            string state = busy ? (callOn ? "正在连接…" : "正在断开…") : d.Connected ? "已连接" + (d.Battery >= 0 ? " · " + d.Battery + "%" : "")
                : missed != Guid.Empty && missed == d.Box ? "没连上，看看它有没有开机" : hinted != Guid.Empty && hinted == d.Box ? "这类设备要在它那边点连接" : "未连接";
            string glyph = d.Sounds || d.Major == 4 ? "\uE7F6" : d.Major == 2 ? "\uE8EA" : d.Major == 1 ? "\uE7F8" : d.Major == 5 ? "\uE962" : "\uE702";
            var row = DeviceRow(glyph, d.Name, state, d.Connected, false, busy ? (Action)null : () =>
            {
                missed = hinted = Guid.Empty;
                if (!d.Sounds) { hinted = d.Connected ? Guid.Empty : d.Box; StayCenter(); ShowCenter(); return; } // only headsets and speakers can be called from here
                bool to = callOn = !d.Connected; calling = d.Box; callEnds = DateTime.UtcNow.AddSeconds(to ? 15 : 5); StayCenter(); ShowCenter();
                Then(() => { if (!Sound.Headset(d.Box, to)) callEnds = DateTime.UtcNow; });
            });
            if (d.Sounds && !busy) Ui.Tip(row, d.Connected ? "点一下断开" : "点一下连接", PlacementMode.Right);
            return row;
        }
#endif
    }
}
