using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace EdgeDock
{
    public class AppGroup { public int Id; public string Name; } // a group of the launcher made by the user; Id from 100 on

    // What the launcher finds besides programs, and its groups.
    public partial class PanelWindow
    {
        int findRun; bool findPart, findWaits; // Enter was pressed before anything was there

        async void SeekFiles(string q)
        {
            int run = ++findRun; findWaits = findPart = false; var body = launchBody; Func<bool> late = () => run != findRun; bool apps = hits.Count > 0;
            Action<string> say = t => { if (!apps) { body.Children.Clear(); Note(body, t); } };
            // A path leads straight there.
            string path = AsPath(q, null); if (path != null && await Task.Run(() => File.Exists(path) || Directory.Exists(path)) && !late() && launchOpen) { body.Children.Clear(); hits.Clear(); hit = 0; ShowFound("", new List<string> { path.Length > 3 ? path.TrimEnd('\\') : path }); return; }
            if (!Disk.On || Disk.Short(q)) { if (!apps && !late()) say("没找到「" + q + "」"); return; }
            if (!apps) say("正在找…"); await Task.Delay(90); if (late()) return;
            var l = await Task.Run(() => { try { return Disk.Search(q, 24, late); } catch (Exception e) { Util.Log(e); return new List<Disk.Hit>(); } });
            if (late() || !launchOpen || body != launchBody) return;
            if (l.Count > 0) { if (!apps) body.Children.Clear(); ShowFound(apps ? "文件和文件夹" : "", l.Select(x => x.Path).ToList()); }
            bool any = l.Count > 0; if (!Store.C.NoInner && q.Length > 1)
            {
                await Task.Delay(260); if (late()) return; var have = new HashSet<string>(l.Select(x => x.Path), StringComparer.OrdinalIgnoreCase);
                var i = await Task.Run(() => Inner.Find(q, 12)); if (late() || !launchOpen || body != launchBody) return; i.RemoveAll(have.Contains);
                if (i.Count > 0) { if (!apps && !any) body.Children.Clear(); ShowFound("文件内容里有", i); any = true; }
            }
            if (Disk.Partly) { findPart = true; if (!any) say("第一次用，正在记下电脑里的文件，要一两分钟"); else { Label(body, "还在记下电脑里的文件，稍后能找到更多"); } }
            else if (!any) say("没找到「" + q + "」");
        }

        void ShowFound(string title, List<string> paths)
        {
            if (title.Length > 0) Label(launchBody, title); var rows = new StackPanel { Margin = new Thickness(3) }; launchBody.Children.Add(Plate(rows)); bool first = hits.Count == 0;
            foreach (string p in paths) rows.Children.Add(FoundView(p));
            if (first) Select(0); if (findWaits && hits.Count > 0) { findWaits = false; OpenApp(hits[0].Item1, true); }
        }

        Border FoundView(string path)
        {
            bool folder = Directory.Exists(path); var a = new AppEntry { Name = Util.FileTitle(path), File = path, Disk = true, Folder = folder };
            var d = new DockPanel(); var img = Ui.Img(26); img.Margin = new Thickness(1, 0, 11, 0); Icons.Shell(img, path); d.Children.Add(img);
            var two = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; two.Children.Add(Ui.Text(a.Name, 13, Theme.Text)); two.Children.Add(Ui.Text(Ending(Path.GetDirectoryName(path) ?? path, 46), 11, Theme.Sub)); d.Children.Add(two);
            var b = Ui.Hoverable(d, 10); b.Padding = new Thickness(9, 4, 9, 5); int n = hits.Count; hits.Add(Tuple.Create(a, b)); b.MouseLeave += (s, e) => { if (hit == n && hits.Count > n && hits[n].Item2 == b) b.Background = Theme.Active; };
            Ui.Tip(b, path, PlacementMode.Bottom); Draggable(b, a, () => new[] { path }, () => OpenApp(a));
            var m = Menu(); m.Items.Add(Ui.Item("打开", () => OpenApp(a))); if (Path.GetDirectoryName(path) != null) m.Items.Add(Ui.Item("在面板里打开它的文件夹", () => { launchInput.Text = ""; OpenBeside(Path.GetDirectoryName(path), true); }));
            m.Items.Add(Ui.Item("在资源管理器里显示", () => Reveal(path))); m.Items.Add(Ui.Item("复制", () => CopyFiles(new[] { path }, false)));
            m.Items.Add(Ui.Item("复制路径", async () => await ClipData.SetText(hwnd, path))); m.Items.Add(Ui.Item("放到文件架", () => { AddFiles(new[] { path }, int.MaxValue); SaveShelf(); }));
            b.ContextMenu = m; return b;
        }

        void OpenFound(AppEntry a, bool typed)
        {
            if (Directory.Exists(a.File)) { query = ""; OpenBeside(a.File, true); return; } // to be looked through right here
            if (!File.Exists(a.File)) { Held(() => Ui.Say("它已经不在了：\n" + a.File)); return; }
            Util.Start(a.File); if (typed && !pinned) HidePanel(); else Leave();
        }

        // ---------- groups ----------

        void PutKind(AppEntry a, int kind)
        {
            if (kind == a.Sort) Store.C.AppKinds.Remove(a.Open); else Store.C.AppKinds[a.Open] = kind;
            Store.Save(); KeepApps();
        }
        // Shortcuts and programs from the desktop or a folder are let go in the launcher, or on one of its groups.
        static string[] AppFiles(DragEventArgs e)
        {
            var l = e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null;
            return l == null ? new string[0] : l.Where(f => new[] { ".lnk", ".exe", ".url" }.Contains(Path.GetExtension(f).ToLowerInvariant())).ToArray();
        }
        void TakesApps(FrameworkElement on, Func<int> kind)
        {
            on.AllowDrop = true;
            on.DragOver += (s, e) => { if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return; e.Handled = true; e.Effects = AppFiles(e).Length == 0 ? DragDropEffects.None : (e.AllowedEffects & DragDropEffects.Link) != 0 ? DragDropEffects.Link : e.AllowedEffects & DragDropEffects.Copy; };
            on.Drop += (s, e) => { var l = AppFiles(e); if (l.Length == 0) return; e.Handled = true; e.Effects = DragDropEffects.None; int k = kind(); Dispatcher.BeginInvoke(new Action(() => AddApps(l, k))); };
        }
        async void AddApps(string[] files, int kind)
        {
            try
            {
                await Apps.Refresh();
                Func<string, AppEntry> known = f =>
                {
                    var it = Path.GetExtension(f).ToLowerInvariant() == ".url" ? null : Util.AppFromFile(f); string to = it == null ? null : it.Exe;
                    return Apps.All.FirstOrDefault(a => SameExe(a.File, f)) ?? Apps.All.FirstOrDefault(a => string.Equals(a.Name, Apps.Called(f), StringComparison.OrdinalIgnoreCase)) ?? (string.IsNullOrEmpty(to) || Named.IsHost(to) || Scanner.IsBrowser(to) ? null : Apps.All.FirstOrDefault(a => a.Sort != 3 && (SameExe(a.To, to) || SameExe(a.File, to))));
                };
                var fresh = files.Where(f => known(f) == null).ToList(); if (fresh.Count > 0) { Store.C.OwnApps.AddRange(fresh.Where(f => !Store.C.OwnApps.Contains(f, StringComparer.OrdinalIgnoreCase))); Store.Save(); await Apps.Anew(); }
                foreach (string f in files) { var a = known(f); if (a == null || a.Kind == kind || kind == 0 && a.Sort == 1) continue; if (kind == a.Sort) Store.C.AppKinds.Remove(a.Open); else Store.C.AppKinds[a.Open] = kind; }
                Store.Save(); if (shown && launchOpen) { if (kind != appKind && fresh.Count > 0) appKind = kind; KeepApps(); }
            }
            catch (Exception e) { Util.Log(e); }
        }
        async void DropApp(AppEntry a)
        {
            Store.C.OwnApps.RemoveAll(f => SameExe(f, a.File)); Store.C.AppKinds.Remove(a.Open); Store.Save(); try { await Apps.Anew(); } catch (Exception e) { Util.Log(e); } KeepApps();
        }
        void KeepApps() { if (!launchOpen) return; double at = launchScroll.VerticalOffset; FillApps(); launchScroll.ScrollToVerticalOffset(at); }

        void NewKind(AppEntry with)
        {
            Held(() =>
            {
                var r = Ui.Ask("新建分组", new[] { "名称" }, new[] { "" }); if (r == null || r[0].Length == 0) return;
                var g = new AppGroup { Id = Math.Max(99, Store.C.AppGroups.Select(x => x.Id).DefaultIfEmpty(99).Max()) + 1, Name = r[0] }; Store.C.AppGroups.Add(g);
                if (with != null) Store.C.AppKinds[with.Open] = g.Id; else { appKind = g.Id; FillKind(g); }
                Store.Save();
            });
            KeepApps();
        }

        MenuItem KindsFor(AppEntry a)
        {
            var m = Ui.Item("归到分组", null);
            foreach (var x in Apps.AllKinds()) { var k = x; m.Items.Add(Ui.Item(k.Value, () => { if (a.Kind != k.Key) PutKind(a, k.Key); }, a.Kind == k.Key)); }
            m.Items.Add(Ui.Item("新建分组…", () => NewKind(a))); return m;
        }

        ContextMenu KindMenu(AppGroup g)
        {
            var m = Menu(); var l = Store.C.AppGroups; int i = l.IndexOf(g);
            m.Items.Add(Ui.Item("添加应用…", () => { Held(() => FillKind(g)); KeepApps(); }));
            m.Items.Add(Ui.Item("改名…", () => { Held(() => { var r = Ui.Ask("分组改名", new[] { "名称" }, new[] { g.Name }); if (r != null && r[0].Length > 0) { g.Name = r[0]; Store.Save(); } }); KeepApps(); }));
            if (i > 0) m.Items.Add(Ui.Item("往前移", () => { l.Remove(g); l.Insert(i - 1, g); Store.Save(); KeepApps(); }));
            if (i < l.Count - 1) m.Items.Add(Ui.Item("往后移", () => { l.Remove(g); l.Insert(i + 1, g); Store.Save(); KeepApps(); }));
            m.Items.Add(Ui.Item("解散分组（应用放回原处）", () => { l.Remove(g); foreach (string k in Store.C.AppKinds.Where(x => x.Value == g.Id).Select(x => x.Key).ToList()) Store.C.AppKinds.Remove(k); if (appKind == g.Id) appKind = 0; Store.Save(); KeepApps(); }));
            return m;
        }

        // All programs to tick, with a line to search in.
        void FillKind(AppGroup g)
        {
            var p = new StackPanel(); var find = new TextBox { Margin = new Thickness(1, 8, 1, 0) }; var tiles = new WrapPanel { Margin = new Thickness(0, 0, 6, 0) }; var chosen = new HashSet<string>(Apps.All.Where(a => a.Kind == g.Id).Select(a => a.Open)); Action fill = null; List<AppEntry> seen = null;
            var first = Apps.All.OrderBy(a => a.Kind == g.Id ? 0 : a.Kind == 2 ? 3 : a.Kind == 3 ? 4 : a.Kind == 1 ? 2 : 1).ToList(); // Windows' own and little helpers last
            p.Children.Add(Note("点一下放进「" + g.Name + "」，再点一下拿出来。")); p.Children.Add(find);
            fill = () =>
            {
                tiles.Children.Clear(); string q = find.Text.Trim(); seen = q.Length == 0 ? first.Take(60).ToList() : Apps.Find(q); if (seen.Count == 0) { var none = Ui.Text("没找到「" + q + "」", 12.5, Theme.Sub); none.Margin = new Thickness(9, 8, 0, 8); tiles.Children.Add(none); }
                foreach (var x in seen)
                {
                    var a = x; bool on = chosen.Contains(a.Open); var d = new DockPanel { Width = 142 }; var img = Ui.Img(22); img.Margin = new Thickness(0, 0, 8, 0); Icons.Shell(img, a.Open); d.Children.Add(img);
                    if (on) { var tick = Ui.Glyph("\uE73E", 11, Theme.Accent); tick.Margin = new Thickness(6, 0, 0, 0); DockPanel.SetDock(tick, Dock.Right); d.Children.Add(tick); } d.Children.Add(Ui.Text(a.Name, 12.5, Theme.Text));
                    var b = Ui.Hoverable(d, 9, on ? Theme.Active : null); b.Padding = new Thickness(8, 6, 8, 6); b.Margin = new Thickness(2); b.BorderThickness = new Thickness(1); b.BorderBrush = on ? Theme.Accent : Brushes.Transparent; b.Cursor = Cursors.Hand; b.Tag = a;
                    Ui.Click(b, () => { if (!chosen.Remove(a.Open)) chosen.Add(a.Open); fill(); }); tiles.Children.Add(b);
                }
            };
            fill(); find.TextChanged += (s, e) => fill();
            find.PreviewKeyDown += (s, e) => { if (e.Key != Key.Enter || find.Text.Trim().Length == 0) return; e.Handled = true; if (seen.Count > 0) { if (!chosen.Remove(seen[0].Open)) chosen.Add(seen[0].Open); find.Text = ""; } };
            var list = Scroll(tiles); list.Height = 264; list.Margin = new Thickness(0, 8, -8, 0); p.Children.Add(list); Fade(list);
            var ok = new Button { Content = "保存", IsDefault = true }; var w = Ui.Dialog("添加应用", p, new Button { Content = "取消", IsCancel = true }, ok); ok.Click += (s, e) => w.DialogResult = true; w.Loaded += (s, e) => find.Focus();
            if (w.ShowDialog() != true) return;
            foreach (var a in Apps.All) { bool on = chosen.Contains(a.Open); if (on) Store.C.AppKinds[a.Open] = g.Id; else if (a.Kind == g.Id) Store.C.AppKinds.Remove(a.Open); } Store.Save();
        }

        // ---------- settings ----------

        void FindSettings(Panel p)
        {
            Heading(p, "启动台搜索"); var g = Group(p); var c = Store.C;
            Toggle(g, "搜全电脑的文件和文件夹", Disk.On, v => { Disk.Set(v); ShowSettings(); }, !Disk.On ? null : Disk.Busy ? "正在记下文件名，已记 " + Disk.Found.ToString("N0") + " 个。" : Disk.Ready ? "文件名只记在这台电脑的 data 文件夹里。" : "第一次打开启动台时开始记，要一两分钟。");
            if (Disk.On) Toggle(g, "也搜文件里面的文字", !c.NoInner, v => { c.NoInner = !v; Store.Save(); ShowSettings(); }, "用的是 Windows 自己的搜索索引，只包含它收录的文件夹。");
            if (Disk.On && !Disk.Busy) Link(g, "\uE72C", "重新记一遍文件名", () => { Disk.Renew(TimeSpan.Zero); ShowSettings(); });
        }
    }
}
