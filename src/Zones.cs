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
    // The time in other places, below the clock. Summer time comes from Windows.
    public partial class PanelWindow
    {
        // Name, name in English, time zone of Windows.
        static readonly string[] Cities =
        {
            "北京|Beijing Shanghai|China Standard Time", "香港|Hong Kong|China Standard Time", "台北|Taipei|Taipei Standard Time", "东京|Tokyo Japan|Tokyo Standard Time", "首尔|Seoul Korea|Korea Standard Time",
            "新加坡|Singapore|Singapore Standard Time", "吉隆坡|Kuala Lumpur Malaysia|Singapore Standard Time", "曼谷|Bangkok Thailand|SE Asia Standard Time", "河内|Hanoi Vietnam|SE Asia Standard Time", "雅加达|Jakarta Indonesia|SE Asia Standard Time",
            "马尼拉|Manila Philippines|Singapore Standard Time", "新德里|New Delhi India|India Standard Time", "卡拉奇|Karachi Pakistan|Pakistan Standard Time", "达卡|Dhaka Bangladesh|Bangladesh Standard Time", "加德满都|Kathmandu Nepal|Nepal Standard Time",
            "迪拜|Dubai UAE|Arabian Standard Time", "利雅得|Riyadh Saudi|Arab Standard Time", "德黑兰|Tehran Iran|Iran Standard Time", "伊斯坦布尔|Istanbul Turkey|Turkey Standard Time", "特拉维夫|Tel Aviv Israel|Israel Standard Time",
            "莫斯科|Moscow Russia|Russian Standard Time", "基辅|Kyiv Ukraine|FLE Standard Time", "赫尔辛基|Helsinki Finland|FLE Standard Time", "雅典|Athens Greece|GTB Standard Time", "开罗|Cairo Egypt|Egypt Standard Time",
            "约翰内斯堡|Johannesburg South Africa|South Africa Standard Time", "内罗毕|Nairobi Kenya|E. Africa Standard Time", "拉各斯|Lagos Nigeria|W. Central Africa Standard Time",
            "伦敦|London UK|GMT Standard Time", "都柏林|Dublin Ireland|GMT Standard Time", "里斯本|Lisbon Portugal|GMT Standard Time", "巴黎|Paris France|Romance Standard Time", "马德里|Madrid Spain|Romance Standard Time",
            "柏林|Berlin Germany|W. Europe Standard Time", "罗马|Rome Italy|W. Europe Standard Time", "阿姆斯特丹|Amsterdam Netherlands|W. Europe Standard Time", "苏黎世|Zurich Switzerland|W. Europe Standard Time", "维也纳|Vienna Austria|W. Europe Standard Time",
            "斯德哥尔摩|Stockholm Sweden|W. Europe Standard Time", "华沙|Warsaw Poland|Central European Standard Time", "布拉格|Prague Czech|Central Europe Standard Time",
            "纽约|New York|Eastern Standard Time", "华盛顿|Washington|Eastern Standard Time", "波士顿|Boston|Eastern Standard Time", "多伦多|Toronto Canada|Eastern Standard Time", "芝加哥|Chicago|Central Standard Time", "休斯敦|Houston Dallas|Central Standard Time",
            "丹佛|Denver|Mountain Standard Time", "洛杉矶|Los Angeles|Pacific Standard Time", "旧金山|San Francisco|Pacific Standard Time", "西雅图|Seattle|Pacific Standard Time", "温哥华|Vancouver Canada|Pacific Standard Time", "檀香山|Honolulu Hawaii|Hawaiian Standard Time",
            "墨西哥城|Mexico City|Central Standard Time (Mexico)", "圣保罗|Sao Paulo Brazil|E. South America Standard Time", "布宜诺斯艾利斯|Buenos Aires Argentina|Argentina Standard Time",
            "悉尼|Sydney Australia|AUS Eastern Standard Time", "墨尔本|Melbourne Australia|AUS Eastern Standard Time", "布里斯班|Brisbane Australia|E. Australia Standard Time", "珀斯|Perth Australia|W. Australia Standard Time", "奥克兰|Auckland New Zealand|New Zealand Standard Time"
        };

        static TimeZoneInfo ZoneOf(string id)
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { return null; } // an older Windows does not know all of them
            catch (InvalidTimeZoneException) { return null; }
        }
        // "02:29" and, where it is another day there, which.
        static string TimeAt(TimeZoneInfo z, DateTime utc, out string day)
        {
            var t = TimeZoneInfo.ConvertTimeFromUtc(utc, z); int d = (t.Date - utc.ToLocalTime().Date).Days;
            day = d < 0 ? "昨天" : d > 0 ? "明天" : ""; return t.ToString("HH:mm");
        }

        class ZoneLine { public TimeZoneInfo Zone; public TextBlock Time, Day; }
        readonly List<ZoneLine> zoneLines = new List<ZoneLine>();

        void BuildZones(Panel into)
        {
            zoneLines.Clear();
            var g = new UniformGrid { Columns = 2, Margin = new Thickness(1, 3, 0, 1) }; if (Board) g.Columns = 1;
            foreach (var x in Store.C.Zones)
            {
                var z = ZoneOf(x.Id); if (z == null) continue;
                var l = new ZoneLine { Zone = z, Time = Ui.Text("", 12.5, Theme.Text, true), Day = Ui.Text("", 10.5, Theme.Sub) };
                var name = Ui.Text(x.Name, 12, Theme.Sub); name.Margin = new Thickness(0, 0, 6, 0); l.Day.Margin = new Thickness(4, 1, 0, 0);
                var d = new DockPanel { Margin = new Thickness(0, 1, 6, 2), HorizontalAlignment = HorizontalAlignment.Left }; DockPanel.SetDock(l.Day, Dock.Right); DockPanel.SetDock(l.Time, Dock.Right);
                d.Children.Add(l.Day); d.Children.Add(l.Time); d.Children.Add(name); // a long name gives way, never the time
                var it = x; d.Background = Brushes.Transparent; d.ContextMenu = Menu();
                d.ContextMenu.Items.Add(Ui.Item("改名…", () => RenameZone(it))); d.ContextMenu.Items.Add(Ui.Item("删除「" + it.Name + "」", () => RemoveZone(it)));
                d.ContextMenu.Items.Add(new Separator()); d.ContextMenu.Items.Add(Ui.Item("添加其他地区的时间…", AddZone));
                g.Children.Add(d); zoneLines.Add(l);
            }
            if (zoneLines.Count > 0) into.Children.Add(g);
        }
        void TickZones()
        {
            var now = DateTime.UtcNow;
            foreach (var l in zoneLines) { string day; l.Time.Text = TimeAt(l.Zone, now, out day); l.Day.Text = day; }
        }

        void ZonesChanged() { Store.Save(); Relayout(); }
        void RemoveZone(ZoneItem z) { Store.C.Zones.Remove(z); ZonesChanged(); }
        void RenameZone(ZoneItem z)
        {
            Held(() =>
            {
                var r = Ui.Ask("显示的名字", new[] { "比如“总部”“小王那边”" }, new[] { z.Name });
                if (r == null || r[0].Length == 0) return;
                z.Name = r[0]; ZonesChanged();
            });
        }

        void ZoneSettings(Panel p)
        {
            var c = Store.C;
            Heading(p, "其他地区的时间");
            var g = Group(p);
            foreach (var x in c.Zones.ToList())
            {
                var it = x; var z = ZoneOf(it.Id); string day = "", t = z == null ? "这台电脑没有这个时区" : TimeAt(z, DateTime.UtcNow, out day);
                var now = Ui.Text(t + (day.Length > 0 ? " " + day : ""), 12, Theme.Sub);
                Entry(g, it.Name, () => RenameZone(it), () => RemoveZone(it), now);
            }
            Link(g, "\uE710", "添加地区…", AddZone);
            if (c.Hidden.Contains("clock") && c.Zones.Count > 0) { var n = Note("上面的“时间日期”关着，所以现在看不到。"); n.Margin = new Thickness(9, 2, 9, 8); g.Children.Add(n); }
        }

        void AddZone()
        {
            Held(() =>
            {
                ZoneItem got = null; Window w = null;
                var find = new TextBox(); var list = new StackPanel();
                var all = Cities.Select(s => s.Split('|')).Select(s => new { Name = s[0], Also = s[1], Zone = ZoneOf(s[2]) }).Where(s => s.Zone != null)
                    .Concat(TimeZoneInfo.GetSystemTimeZones().Select(z => new { Name = z.DisplayName, Also = z.Id, Zone = z })).ToList(); // places that are not among the cities
                int cities = all.Count - TimeZoneInfo.GetSystemTimeZones().Count; var utc = DateTime.UtcNow;
                Action fill = () =>
                {
                    list.Children.Clear(); string q = find.Text.Trim();
                    var hits = (q.Length == 0 ? all.Take(cities) : all.Where(s => s.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0 || s.Also.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)).Take(80).ToList();
                    foreach (var x in hits)
                    {
                        var s = x; string day, t = TimeAt(s.Zone, utc, out day);
                        var d = new DockPanel(); var time = Ui.Text((day.Length > 0 ? day + " " : "") + t, 12.5, Theme.Sub); DockPanel.SetDock(time, Dock.Right); time.Margin = new Thickness(10, 0, 0, 0);
                        d.Children.Add(time); d.Children.Add(Ui.Text(s.Name, 13, Theme.Text));
                        var b = Ui.Hoverable(d, 8); b.Padding = new Thickness(9, 6, 9, 7); b.Tag = "zone";
                        Ui.Click(b, () => { got = new ZoneItem { Id = s.Zone.Id, Name = s.Name.StartsWith("(") ? s.Name.Substring(s.Name.IndexOf(')') + 1).Trim() : s.Name }; w.DialogResult = true; });
                        list.Children.Add(b);
                    }
                    if (hits.Count == 0) { var n = Ui.Text("没有找到，换个城市名或者用英文试试", 12.5, Theme.Sub); n.Margin = new Thickness(9, 8, 0, 8); list.Children.Add(n); }
                };
                find.TextChanged += (s, e) => fill();
                var box = new StackPanel(); box.Children.Add(new TextBlock { Text = "输入城市名，点一下就添加", FontSize = 12.5 * Theme.FontScale, Foreground = Theme.Sub, Margin = new Thickness(1, 0, 0, 6) }); box.Children.Add(find);
                box.Children.Add(new ScrollViewer { Height = 300, Margin = new Thickness(0, 8, 0, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list, Focusable = false });
                w = Ui.Dialog("添加地区", box, new Button { Content = "取消", IsCancel = true });
                w.Loaded += (s, e) => find.Focus(); fill();
                if (w.ShowDialog() != true || got == null) return;
                if (!Store.C.Zones.Any(z => z.Id == got.Id && z.Name == got.Name)) Store.C.Zones.Add(got);
                ZonesChanged();
            });
        }
    }
}
