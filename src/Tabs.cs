using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace EdgeDock
{
    // Several folders open at once, one shown. Every tab remembers how far down it was and how much of the folder was listed.
    public partial class PanelWindow
    {
        class FolderTab { public ShelfItem Item; public string Dir; public double At; public int Max = 120; public bool Kept; } // Dir null: the item's own folder, or the group itself
        const double TabH = 24, TabMin = 62, TabMax = 112;
        List<FolderTab> tabs; int tab; double tabsAt; Border tabHost;

        static string PlaceOf(FolderTab t) { return t.Dir ?? (t.Item.IsGroup ? null : t.Item.Path); } // null: a group
        static string TitleOf(FolderTab t) { return t.Dir == null ? t.Item.Title : Util.FileTitle(t.Dir); }

        // A folder is always shown on behalf of something on the shelf; its own entry if it has one.
        FolderTab TabFor(string dir)
        {
            var own = Store.C.Shelf.FirstOrDefault(i => !i.IsGroup && Same(i.Path, dir));
            if (own != null) return new FolderTab { Item = own };
            var any = flyItem != null && Store.C.Shelf.Contains(flyItem) ? flyItem : Store.C.Shelf.FirstOrDefault(i => i.IsGroup || Directory.Exists(i.Path));
            return any == null ? null : new FolderTab { Item = any, Dir = dir };
        }

        void LoadTabs()
        {
            if (tabs != null) return;
            tabs = new List<FolderTab>();
            foreach (string s in Store.C.FolderTabs ?? new List<string>())
            {
                var g = s.StartsWith("group:") ? Store.C.Shelf.FirstOrDefault(i => i.IsGroup && i.Name == s.Substring(6)) : null;
                var t = g != null ? new FolderTab { Item = g } : s.StartsWith("group:") ? null : TabFor(s);
                if (t != null) tabs.Add(t);
            }
            tab = Math.Max(0, Math.Min(Store.C.FolderTab, tabs.Count - 1)); if (tabs.Count > 1) foreach (var t in tabs) t.Kept = true;
        }
        void SaveTabs()
        {
            var now = tabs.Select(t => PlaceOf(t) ?? "group:" + t.Item.Name).ToList(); var c = Store.C;
            if (c.FolderTab == tab && c.FolderTabs != null && c.FolderTabs.SequenceEqual(now)) return;
            c.FolderTabs = now; c.FolderTab = tab; Store.Save();
        }

        // Called whenever a folder is shown: wherever one went, the tab in front went along.
        void SyncTab()
        {
            LoadTabs(); if (tabs.Count == 0) tabs.Add(new FolderTab());
            tab = Math.Max(0, Math.Min(tab, tabs.Count - 1));
            var t = tabs[tab]; t.Item = flyItem; t.Dir = flyDir; t.Max = flyMax; SaveTabs();
        }
        void KeepTab() { if (FolderOpen && tabs != null && tab < tabs.Count && flyScroll != null) { tabs[tab].At = flyScroll.VerticalOffset; tabs[tab].Max = flyMax; } }

        // The tab that already has this entry of the shelf, or -1. With a single tab the entry simply takes its place.
        int TabOf(ShelfItem it)
        {
            LoadTabs(); if (tabs.Count < 2) return -1;
            int n = tabs.FindIndex(t => t.Item == it && t.Dir == null);
            return n >= 0 || it.IsGroup ? n : tabs.FindIndex(t => t.Dir != null && Around(it.Path, t.Dir));
        }

        // Something on the shelf is about to be opened. A tab the user has made, or gone somewhere with, is not taken for it: it gets one of
        // its own, and only that one is used again for the next.
        void RoomFor()
        {
            LoadTabs(); if (tabs.Count == 0 || tab >= tabs.Count || tabs[tab].Item == null || !tabs[tab].Kept && tabs[tab].Dir == null) return; KeepTab();
            int free = tabs.FindIndex(t => !t.Kept && t.Dir == null); if (free < 0) tabs.Insert(free = tab + 1, new FolderTab()); tab = free; flyScroll = null;
        }

        void ShowTab(int n) { if (n < 0 || n >= tabs.Count || n == tab && FolderOpen) return; KeepTab(); OpenTab(n); }
        void OpenTab(int n)
        {
            var t = tabs[n]; string dir = t.Item == null ? null : PlaceOf(t);
            if (t.Item == null || !Store.C.Shelf.Contains(t.Item)) // taken off the shelf meanwhile
            {
                var other = dir == null ? null : TabFor(dir);
                if (other == null) { Forget(n); return; }
                t.Item = other.Item; t.Dir = other.Dir;
            }
            if (dir != null && !Directory.Exists(dir)) { Forget(n); FolderNote("「" + Short(Util.FileTitle(dir)) + "」已经不在了", 2600); return; }
            tab = n; flyItem = t.Item; skinFor = null; flyDir = t.Dir; flyMax = t.Max; flyScroll = null;
            ShowFlyout(t.Item, t.At);
        }
        void Forget(int n)
        {
            bool front = n == tab; tabs.RemoveAt(n); if (n < tab) tab--; if (tabs.Count == 1) tabs[0].Kept = false;
            if (tabs.Count == 0) { tab = 0; SaveTabs(); CloseFlyout(); return; }
            tab = Math.Min(tab, tabs.Count - 1);
            if (front) OpenTab(tab); else { SaveTabs(); PaintTabs(); }
        }

        void NewTab(FolderTab t, bool front)
        {
            if (t == null) return;
            LoadTabs(); KeepTab(); int at = Math.Min(tab + 1, tabs.Count); tabs.Insert(at, t); foreach (var x in tabs) x.Kept = true;
            if (front) OpenTab(at); else { SaveTabs(); PaintTabs(); }
        }
        void OpenBeside(string dir, bool front) { NewTab(TabFor(dir), front); }
        void SameTab() { NewTab(new FolderTab { Item = flyItem, Dir = flyDir }, true); }
        void OtherTabs(int n) { var t = tabs[n]; KeepTab(); bool front = n == tab; tabs.RemoveAll(x => x != t); t.Kept = false; tab = 0; if (front) { SaveTabs(); PaintTabs(); } else OpenTab(0); }

        bool TabKeys(Key key, ModifierKeys mod)
        {
            if ((mod & ModifierKeys.Control) == 0 || tabs == null) return false;
            if (key == Key.T && mod == ModifierKeys.Control) SameTab();
            else if (key == Key.W && mod == ModifierKeys.Control) Forget(tab);
            else if (key == Key.Tab && tabs.Count > 1) ShowTab((tab + ((mod & ModifierKeys.Shift) != 0 ? tabs.Count - 1 : 1)) % tabs.Count);
            else return false;
            return true;
        }

        // ---------- the strip ----------

        FrameworkElement TabStrip() { tabHost = new Border { Margin = new Thickness(14, 0, 14, 6), Height = TabH }; PaintTabs(); return tabHost; }

        void PaintTabs()
        {
            if (tabHost == null || tabs == null) return;
            double room = FlyW - 28 - TabH - 2, wide = Math.Floor(Math.Max(TabMin, Math.Min(TabMax, room / Math.Max(1, tabs.Count))));
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < tabs.Count; i++) line.Children.Add(TabButton(i, wide));
            var sv = new ScrollViewer { Content = line, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, MaxWidth = room };
            sv.PreviewMouseWheel += (s, e) => { e.Handled = true; sv.ScrollToHorizontalOffset(tabsAt = Math.Max(0, Math.Min(sv.ScrollableWidth, sv.HorizontalOffset - e.Delta * wide / 120))); };
            tabsAt = Math.Max(0, Math.Min(Math.Max(0, tabs.Count * wide - room), Math.Max((tab + 1) * wide - room, Math.Min(tab * wide, tabsAt)))); // the one in front can be seen
            double to = tabsAt; if (to > 0) sv.Loaded += (s, e) => sv.ScrollToHorizontalOffset(to);
            Border plus = null; plus = Ui.Button("\uE710", "新标签页", () => Pop(PlacesMenu(), plus), TabH, 10); plus.Margin = new Thickness(2, 0, 0, 0);
            var all = new StackPanel { Orientation = Orientation.Horizontal }; all.Children.Add(sv); all.Children.Add(plus); tabHost.Child = all;
        }

        Border TabButton(int n, double wide)
        {
            var t = tabs[n]; bool on = n == tab; string dir = PlaceOf(t);
            FrameworkElement pic = Ui.Glyph(Sign(dir), 12, on ? Theme.Text : Theme.Sub); // in one colour: the coloured ones of Windows are loud at this size
            pic.Margin = new Thickness(0, 0, 5, 0); bool narrow = wide < 84; if (narrow) pic.Visibility = Visibility.Collapsed; // the name says more
            var x = Ui.Button("\uE711", "关闭标签页", () => { int at = tabs.IndexOf(t); if (at >= 0) Forget(at); }, 16, 7); x.Margin = new Thickness(2, 0, -3, 0); DockPanel.SetDock(x, Dock.Right);
            bool shows = on && !narrow; x.Visibility = shows ? Visibility.Visible : Visibility.Collapsed;
            var d = new DockPanel(); d.Children.Add(x); d.Children.Add(pic); d.Children.Add(Ui.Text(TitleOf(t), narrow ? 11 : 11.5, on ? Theme.Text : Theme.Sub, on));
            var b = Ui.Hoverable(d, 7, on ? Theme.Active : null); b.Width = wide - 2; b.Height = TabH; b.Margin = new Thickness(0, 0, 2, 0); b.Padding = narrow ? new Thickness(5, 0, 5, 0) : new Thickness(7, 0, 6, 0); b.Tag = t;
            b.MouseEnter += (s, e) => x.Visibility = Visibility.Visible; b.MouseLeave += (s, e) => x.Visibility = shows ? Visibility.Visible : Visibility.Collapsed;
            Ui.Tip(b, dir ?? t.Item.Title, PlacementMode.Bottom); ToolTipService.SetInitialShowDelay(b, 900); ToolTipService.SetBetweenShowDelay(b, 0); // not in the way of whoever is about to click
            Ui.Click(b, () => ShowTab(tabs.IndexOf(t)));
            b.MouseDown += (s, e) => { if (e.ChangedButton != MouseButton.Middle) return; e.Handled = true; int at = tabs.IndexOf(t); if (at >= 0) Forget(at); };
            var m = Menu();
            m.Items.Add(Ui.Item("关闭标签页", () => { int at = tabs.IndexOf(t); if (at >= 0) Forget(at); }));
            if (tabs.Count > 1) m.Items.Add(Ui.Item("关闭其他标签页", () => { int at = tabs.IndexOf(t); if (at >= 0) OtherTabs(at); }));
            m.Items.Add(Ui.Item("再开一个同样的", () => NewTab(new FolderTab { Item = t.Item, Dir = t.Dir }, true)));
            b.ContextMenu = m;
            // Files can be let go on a tab; resting there brings it to the front.
            b.AllowDrop = true;
            b.DragOver += (s, e) =>
            {
                e.Handled = true; e.Effects = DragDropEffects.None;
                if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                if (tabs.IndexOf(t) != tab) Spring("tab:" + tabs.IndexOf(t), () => ShowTab(tabs.IndexOf(t)));
                if (dir == null) e.Effects = DropEffect(e); else OverFolder(e, dir);
                if (e.Effects != DragDropEffects.None) b.Background = Theme.Active;
            };
            b.DragLeave += (s, e) => { Spring(null, null); if (!on) b.Background = Brushes.Transparent; };
            b.Drop += (s, e) => { e.Handled = true; Spring(null, null); if (!on) b.Background = Brushes.Transparent; if (dir == null) DropInto(t.Item, e); else DropIntoFolder(e, dir); };
            return b;
        }

        static string downloads;
        static string Downloads { get { return downloads ?? (downloads = Environment.ExpandEnvironmentVariables(Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders", "{374DE290-123F-4565-9164-39C4925E467B}", null) as string ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"))); } }
        static string Sign(string dir)
        {
            if (dir == null) return "\uE8B7";
            if (Same(dir, Downloads)) return "\uE896";
            if (Same(dir, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments))) return "\uE8A5";
            if (Same(dir, Environment.GetFolderPath(Environment.SpecialFolder.MyPictures))) return "\uE8B9";
            return "\uE8B7";
        }

        // Where a new tab can start.
        ContextMenu PlacesMenu()
        {
            var m = Menu(); m.Items.Add(Ui.Item("当前文件夹（Ctrl + T）", SameTab)); m.Items.Add(new Separator());
            foreach (var x in Store.C.Shelf.Where(i => i.IsGroup || Directory.Exists(i.Path))) { var it = x; m.Items.Add(Ui.Item(it.Title, () => NewTab(new FolderTab { Item = it }, true))); }
            m.Items.Add(new Separator());
            var places = new[] { Tuple.Create("桌面", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)), Tuple.Create("下载", Downloads), Tuple.Create("文档", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)), Tuple.Create("图片", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)) };
            foreach (var x in places.Where(p => p.Item2.Length > 0 && Directory.Exists(p.Item2) && !Store.C.Shelf.Any(i => !i.IsGroup && Same(i.Path, p.Item2)))) { var p = x; m.Items.Add(Ui.Item(p.Item1, () => OpenBeside(p.Item2, true))); }
            foreach (var x in DriveInfo.GetDrives().Where(v => v.DriveType == DriveType.Fixed || v.DriveType == DriveType.Removable && v.IsReady)) { string root = x.Name; m.Items.Add(Ui.Item(root.TrimEnd('\\') + " 盘", () => OpenBeside(root, true))); }
            return m;
        }
    }
}
