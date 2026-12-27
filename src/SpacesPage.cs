using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace EdgeDock
{
    // Workspaces: buttons at the foot of the panel, a page with all of them and one for what is in each.
    public partial class PanelWindow
    {
        StackPanel spaceFoot; Space space; bool spaceBusy, spaceWriting; string spaceNote;

        FrameworkElement SpaceFoot() { spaceFoot = new StackPanel(); FillSpaces(); return spaceFoot; }
        void FillSpaces()
        {
            if (spaceFoot == null) return;
            spaceFoot.Children.Clear(); var c = Store.C; if (c.Hidden.Contains("spaces")) return;
            var chips = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
            foreach (var x in c.Spaces.Take(6))
            {
                var s = x; var t = Ui.Text(s.Name, 12, Theme.Text); t.MaxWidth = 96;
                var b = Ui.Hoverable(t, 9, Theme.Card); b.Padding = new Thickness(10, 4, 10, 5); b.Margin = new Thickness(2); b.Opacity = spaceWriting ? 0.5 : 1;
                Ui.Tip(b, "恢复「" + s.Name + "」：" + Describe(s), PlacementMode.Top); Ui.Click(b, () => RestoreSpace(s)); b.ContextMenu = SpaceMenu(s); chips.Children.Add(b);
            }
            if (chips.Children.Count > 0) spaceFoot.Children.Add(chips);
        }
        void SpacesChanged() { Store.Save(); FillSpaces(); if (shown && centerOpen && centerPage.StartsWith("space")) { StayCenter(); ShowCenter(); } }

        static string Describe(Space s)
        {
            var l = new List<string>(); var a = s.Items.Where(i => !i.Out).ToList(); int apps = a.Count(i => i.Kind == "app"), pages = a.Where(i => i.Kind == "web").Sum(i => i.Urls.Count), folders = a.Count(i => i.Kind == "folder"), files = a.Count(i => i.Kind == "file");
            if (apps > 0) l.Add(apps + " 个应用窗口"); if (pages > 0) l.Add(pages + " 个网页"); if (folders > 0) l.Add(folders + " 个文件夹"); if (files > 0) l.Add(files + " 个文件");
            return l.Count == 0 ? "空的" : string.Join("、", l);
        }

        void ToggleSpaces() { if (centerOpen && centerPage == "spaces") CloseFlyout(); else GoSpaces("spaces"); }
        void GoSpaces(string page) { spaceNote = null; centerAt = 0; centerScroll = null; centerPage = page; ShowCenter(); }

        ContextMenu SpaceMenu(Space s)
        {
            var m = Menu();
            m.Items.Add(Ui.Item("恢复", () => RestoreSpace(s)));
            m.Items.Add(Ui.Item("查看和修改内容…", () => { space = s; GoSpaces("space"); }));
            m.Items.Add(Ui.Item("更新为现在的窗口", () => UpdateSpace(s)));
            m.Items.Add(Ui.Item("改名…", () => Held(() => { var r = Ui.Ask("改名", new[] { "名称" }, new[] { s.Name }); if (r == null || r[0].Length == 0) return; s.Name = r[0]; SpacesChanged(); })));
            m.Items.Add(Ui.Item("删除", () => RemoveSpace(s)));
            return m;
        }
        void RemoveSpace(Space s)
        {
            Held(() => { if (!Ui.Sure("删除工作区", "删除「" + s.Name + "」？只删这份记录，窗口和文件都不动。", "删除")) return; Store.C.Spaces.Remove(s); if (centerPage == "space") centerPage = "spaces"; SpacesChanged(); });
        }

        async void NewSpace()
        {
            if (spaceBusy) return; string name = null;
            Held(() => { var r = Ui.Ask("保存工作区", new[] { "名称" }, new[] { "工作区 " + (Store.C.Spaces.Count + 1) }); if (r != null && r[0].Length > 0) name = r[0]; });
            if (name == null) return;
            var items = await ReadSpace(); if (items == null) return;
            var s = new Space { Id = Guid.NewGuid().ToString("N"), Name = name, Items = items };
            Store.C.Spaces.Add(s); space = s; if (shown && centerOpen && centerPage == "spaces") centerPage = "space"; SpacesChanged();
        }
        async void UpdateSpace(Space s)
        {
            if (spaceBusy) return; var items = await ReadSpace(); if (items == null) return;
            foreach (var i in items) { var old = s.Items.FirstOrDefault(x => x.Kind == i.Kind && x.Open == i.Open && x.Title == i.Title) ?? s.Items.FirstOrDefault(x => x.Kind == i.Kind && x.Kind != "web" && x.Open == i.Open); if (old != null) i.Pick = old.Pick; } // what was chosen stays chosen
            s.Items = items.Concat(s.Items.Where(i => i.Rect == null)).ToList(); spaceNote = "已更新「" + s.Name + "」"; SpacesChanged(); // what was added by hand stays
        }
        async Task<List<SpaceItem>> ReadSpace()
        {
            spaceBusy = spaceWriting = true; spaceNote = "正在记下现在的窗口，请先别动浏览器…"; SpacesChanged();
            try
            {
                if (Apps.All.Count == 0) await Apps.Refresh();
                var l = await scanner.Capture(); spaceNote = l.Count == 0 ? "现在没有打开的窗口" : null; return l.Count == 0 ? null : l;
            }
            catch (Exception e) { Util.Log(e); spaceNote = "没能保存：" + e.Message; return null; }
            finally { spaceBusy = spaceWriting = false; SpacesChanged(); }
        }
        int spaceTurn; Space restoring;
        async void RestoreSpace(Space s, bool reopen = false)
        {
            if (spaceWriting) return;
            if (s.Items.All(i => i.Out)) { Held(() => Ui.Say("「" + s.Name + "」里没有打开的项目。右键它，选「查看和修改内容」，把要恢复的打开。")); return; }
            // The last one clicked is the one that is wanted.
            int turn = ++spaceTurn; spaceNote = "正在恢复「" + s.Name + "」…";
            if (restoring != null) { SpacesChanged(); Leave(); scanner.HaltRestore(); while (restoring != null) { await Task.Delay(15); if (turn != spaceTurn) return; } }
            spaceBusy = true; restoring = s; SpacesChanged(); Leave(); List<string> lost = null;
            try { lost = await scanner.Restore(reopen ? new Space { Name = s.Name, Clear = s.Clear, Items = s.Items } : s); }
            catch (Exception e) { Util.Log(e); lost = new List<string> { e.Message }; }
            finally { restoring = null; spaceBusy = turn != spaceTurn; if (!spaceBusy) spaceNote = null; SpacesChanged(); scanner.Wake(); }
            if (turn != spaceTurn) return;
            if (lost == null)
            {
                bool yes = false; Held(() => yes = Ui.Sure("恢复工作区", "「" + s.Name + "」里的窗口都已经关掉了。这次要重新打开吗？", "重新打开"));
                if (yes) RestoreSpace(s, true); return;
            }
            if (lost.Count > 0) Held(() => Ui.Say("「" + s.Name + "」已恢复，这些没有完全恢复：\n\n" + string.Join("\n", lost)));
        }

        void SpaceBox(string title, bool back, Panel p, bool opening)
        {
            var head = new DockPanel { Margin = new Thickness(back ? 10 : 18, 14, 12, 8) };
            var close = Ui.Button("\uE711", "关闭", CloseFlyout, 30, 12); DockPanel.SetDock(close, Dock.Right); head.Children.Add(close);
            if (back) head.Children.Add(Ui.Button("\uE76B", "返回工作区", () => GoSpaces("spaces"), 30, 11));
            var t = Ui.Text(title, 15, Theme.Text, true); if (back) t.Margin = new Thickness(6, 0, 0, 0); head.Children.Add(t);
            if (spaceNote != null) { var n = Ui.Text(spaceNote, 12, Theme.Sub); n.Margin = new Thickness(8, 0, 0, 10); p.Children.Insert(0, n); }
            var box = new DockPanel(); DockPanel.SetDock(head, Dock.Top); box.Children.Add(head);
            var sv = centerScroll = Scroll(p); double y = centerAt; centerAt = 0; sv.Loaded += (o, e) => sv.ScrollToVerticalOffset(y);
            box.Children.Add(sv); OpenFlyout(box, opening);
        }

        void SpacesPage(bool opening)
        {
            var p = new StackPanel { Margin = new Thickness(14, 0, 14, 16) }; bars.Clear();
            if (Store.C.Spaces.Count > 0)
            {
                var g = Group(p);
                foreach (var x in Store.C.Spaces)
                {
                    var s = x; var tools = new StackPanel { Orientation = Orientation.Horizontal };
                    tools.Children.Add(Ui.Button("\uE70F", "查看和修改内容", () => { space = s; GoSpaces("space"); }, 28, 12)); tools.Children.Add(Ui.Button("\uE711", "删除", () => RemoveSpace(s), 28, 11));
                    var d = Line(g, s.Name, tools, Describe(s)); d.Background = System.Windows.Media.Brushes.Transparent; d.Cursor = Cursors.Hand; d.ContextMenu = SpaceMenu(s);
                    var i = Ui.Glyph("\uE737", 16, Theme.Accent); i.Margin = new Thickness(1, 0, 12, 0); DockPanel.SetDock(i, Dock.Left); d.Children.Insert(0, i);
                    Ui.Tip(d, "点一下恢复", PlacementMode.Bottom); Ui.Click(d, () => RestoreSpace(s));
                }
            }
            var g2 = Group(p); ((FrameworkElement)g2.Parent).Margin = new Thickness(0, Store.C.Spaces.Count > 0 ? 10 : 0, 0, 0); Link(g2, "\uE710", "保存现在的窗口…", NewSpace);
            var note = Note("记下眼前看得见的应用、网页、文件夹和窗口位置，以后点一下就能回到这个样子。被挡住和最小化的也列出来，但默认不恢复。已经开着的只会归位，不会重复打开，也不会关掉任何窗口。\n保存时浏览器会快速翻一遍标签页，用来记下网址，无痕窗口不会记。"); note.Margin = new Thickness(8, 10, 8, 0); p.Children.Add(note);
            TeamList(p);
            SpaceBox(TeamsOn ? "工作区和编组" : "工作区", false, p, opening);
        }

        void SpacePage(bool opening)
        {
            var s = space; if (s == null || !Store.C.Spaces.Contains(s)) { centerPage = "spaces"; SpacesPage(opening); return; }
            var p = new StackPanel { Margin = new Thickness(14, 0, 14, 16) }; bars.Clear();
            var g = Group(p); Link(g, "\uE768", "恢复", () => RestoreSpace(s)); Link(g, "\uE72C", "更新为现在的窗口", () => UpdateSpace(s));
            Toggle(g, "恢复时把其他窗口最小化", s.Clear, v => { s.Clear = v; SpacesChanged(); });
            Toggle(g, "重新打开叉掉的窗口", !s.Shut, v => { s.Shut = !v; SpacesChanged(); }, s.Shut ? "叉掉的不再打开，只恢复还开着的" : "叉掉的也会重新打开");
            var small = s.Items.Where(i => i.Unseen).ToList(); int on = small.Count(i => !i.Out); bool open = aboutOpen.Contains("space"); var main = s.Items.Except(small).ToList();
            Heading(p, "恢复这些"); var first = g = Group(p);
            foreach (var x in main.Concat(small))
            {
                if (small.Count > 0 && x == small[0])
                {
                    g = Group(p); ((FrameworkElement)g.Parent).Margin = new Thickness(0, 10, 0, 0);
                    var more = Line(g, "其他开着的窗口", Ui.Glyph(open ? "\uE70D" : "\uE76C", 10, Theme.Sub), small.Count + " 个，被挡住或最小化了，" + (on > 0 ? "其中 " + on + " 个会恢复" : "不恢复"));
                    more.Background = System.Windows.Media.Brushes.Transparent; Ui.Click(more, () => { if (!aboutOpen.Remove("space")) aboutOpen.Add("space"); SpacesChanged(); });
                }
                if (!open && small.Contains(x)) break;
                var i = x; string note = i.Kind == "web" ? i.Urls.Count + " 个网页" : i.Kind == "folder" || i.Kind == "file" ? (i.Open.StartsWith("::") ? "文件夹" : i.Open) : i.Title;
                if (i.State == 1) note += " · 最大化"; else if (i.State == 2) note += " · 最小化";
                string label = i.Kind == "web" && !string.IsNullOrEmpty(i.Title) ? i.Title : i.Name;
                // What was added by hand is taken out again, a window only switched off.
                var d = i.Rect == null ? Line(g, label, Ui.Button("\uE711", "从这个工作区移除", () => { s.Items.Remove(i); SpacesChanged(); }, 28, 11), note) : Toggle(g, label, !i.Out, v => { i.Pick = v ? 1 : 2; SpacesChanged(); }, note);
                if (i.Out) d.Children[1].Opacity = 0.6;
                foreach (var t in ((Panel)d.Children[1]).Children.OfType<TextBlock>()) { t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; }
                var icon = Ui.Img(20); Icons.Shell(icon, i.Kind == "folder" && i.Open.StartsWith("::") ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe") : i.Kind == "folder" || i.Kind == "file" ? i.Open : i.Exe == null ? i.Open : Util.IconOf(Named.Main(i.Exe, i.Name), i.Aumid));
                icon.Margin = new Thickness(1, 0, 11, 0); DockPanel.SetDock(icon, Dock.Left); d.Children.Insert(0, icon);
                if (i.Kind == "web") { d.Background = System.Windows.Media.Brushes.Transparent; Ui.Tip(d, string.Join("\n", i.Urls.Take(12).Select(u => u.Length > 60 ? u.Substring(0, 60) + "…" : u)) + (i.Urls.Count > 12 ? "\n…" : ""), PlacementMode.Bottom); }
            }
            g = first; Link(g, "\uE710", "添加网页…", () => Held(() =>
            {
                var r = Ui.Ask("添加网页", new[] { "网址" }, new[] { "https://" }); if (r == null) return; string u = r[0].Contains("://") ? r[0] : "https://" + r[0]; Uri q;
                if (!Uri.TryCreate(u, UriKind.Absolute, out q) || q.Scheme != "http" && q.Scheme != "https" || q.Host.Length == 0) { Ui.Say("这不是一个网址：" + r[0]); return; }
                var w = s.Items.FirstOrDefault(i => i.Kind == "web"); if (w == null) { string exe = Store.C.SiteBrowser; if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) exe = Browsers(snap).Select(b => b.Value).FirstOrDefault(File.Exists); if (exe == null) { Ui.Say("没有找到浏览器。"); return; } s.Items.Add(w = new SpaceItem { Kind = "web", Name = BrowserName(exe), Exe = exe, Open = exe, Urls = new List<string>(), Titles = new List<string>() }); }
                if (!w.Urls.Contains(q.AbsoluteUri)) w.Urls.Add(q.AbsoluteUri); SpacesChanged();
            }));
            Link(g, "\uE8E5", "添加文件…", () => PickFiles(f => { foreach (string x in f) if (!s.Items.Any(i => i.Open == x)) s.Items.Add(new SpaceItem { Kind = "file", Name = Util.FileTitle(x), Open = x }); SpacesChanged(); }));
            var tip = Note("Word、WPS 这类软件只记得窗口，不知道开的是哪个文件。要一起打开，用「添加文件」加进来。"); tip.Margin = new Thickness(8, 10, 8, 0); p.Children.Add(tip);
            SpaceBox(s.Name, true, p, opening);
        }
    }
}