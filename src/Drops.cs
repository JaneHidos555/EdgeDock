using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace EdgeDock
{
    // An open folder takes files as Explorer does: dropped, or pasted from the clipboard.
    public partial class PanelWindow
    {
        bool FolderOpen { get { return flyShown && flyItem != null && skinFor == null; } }
        // The folder that is shown; null for a group, which only remembers where its files are.
        string Here { get { return !FolderOpen || flyItem.IsGroup && flyDir == null ? null : flyDir ?? flyItem.Path; } }

        static bool Inside(string f, string folder) { string d = Path.GetDirectoryName(f.TrimEnd('\\')); return d != null && Same(d, folder); }
        static bool Around(string f, string folder) { return Same(f, folder) || folder.StartsWith(f.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }

        // ---------- dropping ----------

        static DragDropEffects IntoEffect(DragEventArgs e, string folder)
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Any(f => Around(f, folder))) return DragDropEffects.None;
            if ((e.KeyStates & DragDropKeyStates.ControlKey) == 0 && files.All(f => Inside(f, folder))) return DragDropEffects.None; // it is there already
            return FolderEffect(e, folder);
        }

        void OverPage(DragEventArgs e)
        {
            e.Handled = true; e.Effects = DragDropEffects.None;
            if (stashOpen) e.Effects = StashEffect(e);
            else if (Here != null) OverFolder(e, Here);
            else if (FolderOpen && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effects = DropEffect(e);
        }
        void OverFolder(DragEventArgs e, string folder)
        {
            e.Effects = IntoEffect(e, folder);
            if (e.Effects != DragDropEffects.None) FolderNote((e.Effects == DragDropEffects.Move ? "松手，移动到「" : "松手，复制到「") + Util.FileTitle(folder) + "」", 1200);
        }
        void DropOnPage(DragEventArgs e)
        {
            e.Handled = true; Spring(null, null);
            if (stashOpen) StashDrop(e);
            else if (Here != null) DropIntoFolder(e, Here);
            else if (FolderOpen) DropInto(flyItem, e);
        }
        void DropIntoFolder(DragEventArgs e, string folder, bool say = false)
        {
            var what = IntoEffect(e, folder); var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            // Reporting "moved" would let the source delete its files, even those the user chose to skip.
            e.Effects = what == DragDropEffects.Copy ? DragDropEffects.Copy : DragDropEffects.None;
            if (files == null || what == DragDropEffects.None) { FolderNote(null, 0); return; }
            string done = (what == DragDropEffects.Move ? "已移动到「" : "已复制到「") + Util.FileTitle(folder) + "」";
            Bring(files, folder, what == DragDropEffects.Move, ok => { if (say) Toast(ok ? done : "没有全部完成"); }); // the stash may be what is open
        }

        // A folder in the list: files can be let go on it, and resting there opens it.
        void TakesFiles(Border b, string p, bool group)
        {
            b.AllowDrop = true;
            b.DragOver += (s, e) =>
            {
                if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Any(f => Around(f, p))) { Spring(null, null); e.Effects = DragDropEffects.None; e.Handled = true; return; }
                Spring("fly:" + p, () => Go(p));
                if (group) return; // goes into the group
                b.Background = Theme.Active; OverFolder(e, p); e.Handled = true;
            };
            b.DragLeave += (s, e) => { Spring(null, null); if (!picked.Contains(p)) b.Background = System.Windows.Media.Brushes.Transparent; };
            b.Drop += (s, e) =>
            {
                Spring(null, null);
                if (group) return;
                b.Background = System.Windows.Media.Brushes.Transparent; DropIntoFolder(e, p); e.Handled = true;
            };
        }

        void Bring(string[] files, string folder, bool move, Action<bool> after)
        {
            string what = move ? "移动" : "复制";
            FolderNote("正在" + what + " " + files.Length + " 个…", 600000);
            // Packing programs delete their unpacked files as soon as the drop returns, so those are fetched before that.
            string temp = Path.GetTempPath(); bool now = files.Any(f => f.StartsWith(temp, StringComparison.OrdinalIgnoreCase));
            Work(files.Select(f => new FileOps.Step { What = move ? FileOps.Kind.Move : FileOps.Kind.Copy, From = f, Folder = folder }).ToList(), now, r =>
            {
                Remembered(move ? Did.Moved : Did.Copied, what + " " + r.All.Count + " 个", r.All); // what was replaced or merged is not among them
                FolderNote(r.Ok ? "已" + what + " " + files.Length + " 个" : "没有全部完成", r.All.Count > 0 ? 6000 : 1800, r.All.Count > 0); RefreshFolder();
                if (after != null) after(r.Ok);
            });
        }

        // ---------- clipboard ----------

        async void CopyFiles(string[] files, bool cut)
        {
            files = files.Where(Exists).ToArray();
            if (files.Length == 0) return;
            bool ok = await ClipData.SetFiles(hwnd, files, cut);
            FolderNote(!ok ? "剪贴板被占用，再试一次" : cut ? "已剪切 " + files.Length + " 个，到目标文件夹里粘贴" : "已复制 " + files.Length + " 个", 1800);
        }

        async void PasteFiles()
        {
            var it = flyItem; string to = Here;
            var c = await ClipData.GetFiles(hwnd);
            if (c == null) { FolderNote("剪贴板被占用，再试一次", 1800); return; }
            var files = c.Files.Where(Exists).ToArray();
            if (files.Length == 0)
            {
                bool own = c.Origin != null && Exists(c.Origin);
                if (to == null) { FolderNote(own || ClipData.HasPicture ? "分组里放不了截图，先贴到一个文件夹里" : "剪贴板里没有文件", 2400); return; }
                if (!own) { PastePicture(to); return; }
                files = new[] { c.Origin };
            }
            if (to == null)
            {
                if (it == null || !it.IsGroup) return;
                foreach (string f in files) if (!it.Items.Contains(f)) it.Items.Add(f);
                SaveShelf(); return;
            }
            if (files.Any(f => Around(f, to))) { FolderNote("文件夹不能放进它自己里面", 1800); return; }
            if (c.Cut && files.All(f => Inside(f, to))) { FolderNote("已经在这个文件夹里了", 1800); return; }
            Bring(files, to, c.Cut, ok => { if (ok && c.Cut) ClipData.Clear(hwnd, c.Number); }); // what was cut can be pasted once
        }

        ContextMenu PageMenu()
        {
            var m = Menu(); FillPage(m);
            m.Opened += (s, e) => { m.Items.Clear(); FillPage(m); }; // what can be undone changes
            return m;
        }
        void FillPage(ContextMenu m)
        {
            var paste = Ui.Item("粘贴", PasteFiles); m.Items.Add(paste);
            if (Here != null)
            {
                m.Items.Add(Ui.Item("新建文件夹…", () => NewThing(true))); m.Items.Add(Ui.Item("新建文本文档…", () => NewThing(false)));
                if (undos.Count > 0) m.Items.Add(Ui.Item("撤销：" + undos[undos.Count - 1].Label, Undo));
                m.Items.Add(SortMenu());
            }
            m.Items.Add(Ui.Item("全选", PickAll));
            if (Here != null) { string dir = Here; m.Items.Add(Ui.Item("在资源管理器中打开", () => OpenPath(dir))); if (flyDir != null) m.Items.Add(Ui.Item("把这个文件夹放到文件架", () => { AddFiles(new[] { dir }, int.MaxValue); SaveShelf(); })); }
            paste.IsEnabled = ClipData.HasFiles || Here != null && (ClipData.HasOrigin || ClipData.HasPicture);
        }
        void PickAll() { foreach (var b in Tiles) picked.Add((string)b.Tag); ShowPicks(); }

        // The panel normally never takes the keyboard. After a click on an empty spot it does, for Ctrl + C, X, V and A.
        async void FocusFolder()
        {
            KeepFocusOut(false);
            for (int n = 0; n < 10; n++)
            {
                if (!shown || !FolderOpen) return;
                if (Native.GetForegroundWindow() == hwnd) { Focusable = true; FocusManager.SetFocusedElement(this, null); Keyboard.Focus(this); return; } // otherwise the window hands it back to the box
                Native.Activate(hwnd);
                await System.Threading.Tasks.Task.Delay(20);
            }
        }
        void FolderKeys(KeyEventArgs e)
        {
            if (!FolderOpen || Addressing) return;
            var mod = Keyboard.Modifiers; e.Handled = true;
            if (mod == ModifierKeys.Control && e.Key == Key.L) { FocusAddress(Here); return; }
            if (TabKeys(e.Key, mod)) return;
            if (mod == ModifierKeys.Control && e.Key == Key.C) CopyFiles(Picked, false);
            else if (mod == ModifierKeys.Control && e.Key == Key.X && Here != null) CopyFiles(Picked, true);
            else if (mod == ModifierKeys.Control && e.Key == Key.V) PasteFiles();
            else if (mod == ModifierKeys.Control && e.Key == Key.A) PickAll();
            else if (mod == ModifierKeys.None && e.Key == Key.Escape && picked.Count > 0) ClearPicks();
            else if (mod == ModifierKeys.Control && e.Key == Key.Z) Undo();
            else if (mod == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.N) NewThing(true);
            else if (mod == ModifierKeys.None && e.Key == Key.F2 && Here != null && picked.Count == 1) RenameFile(picked.First());
            else if (mod == ModifierKeys.None && e.Key == Key.Delete && Here != null && picked.Count > 0) DeleteFiles(Picked);
            else if (mod == ModifierKeys.None && e.Key == Key.Enter && picked.Count == 1) { string one = picked.First(); ClearPicks(); OpenHere(one); }
            else if (mod == ModifierKeys.None && e.Key == Key.F5) RefreshFolder();
            else if (mod == ModifierKeys.None && e.Key == Key.Back) Up();
            else e.Handled = false;
        }

        // ---------- a word at the lower end ----------

        Border noteView; TextBlock noteWords, noteBack; bool noteUndo; Action noteStop; string noteText; DateTime noteUntil; DispatcherTimer noteTimer;
        Border NoteView()
        {
            noteWords = Ui.Text("", 12.5, Theme.Text); noteBack = Ui.Text("撤销", 12.5, Theme.Accent, true); noteBack.Margin = new Thickness(14, 0, 0, 0); noteBack.Background = System.Windows.Media.Brushes.Transparent; noteBack.Cursor = Cursors.Hand;
            Ui.Click(noteBack, () => { if (noteStop != null) noteStop(); else Undo(); }); var line = new StackPanel { Orientation = Orientation.Horizontal }; line.Children.Add(noteWords); line.Children.Add(noteBack);
            noteView = new Border
            {
                Background = Theme.Tip, CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 6, 14, 7), BorderBrush = Theme.Hover, BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(12, 0, 12, 12), Child = line
            };
            PaintNote();
            return noteView;
        }
        void PaintNote()
        {
            if (noteView == null) return;
            bool on = noteText != null && DateTime.UtcNow < noteUntil;
            if (on) { noteWords.Text = noteText; noteBack.Text = noteStop != null ? "取消" : "撤销"; noteBack.Visibility = noteUndo ? Visibility.Visible : Visibility.Collapsed; noteView.IsHitTestVisible = noteUndo; }
            noteView.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }
        void FolderNote(string text, int ms, bool undo = false, Action stop = null)
        {
            bool other = (noteStop == null) != (stop == null); noteStop = stop;
            noteUntil = DateTime.UtcNow.AddMilliseconds(ms);
            if (noteTimer == null) { noteTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) }; noteTimer.Tick += (s, e) => { if (DateTime.UtcNow < noteUntil) return; noteTimer.Stop(); PaintNote(); }; }
            noteTimer.Stop(); if (ms > 0) noteTimer.Start();
            if (!other && text == noteText && undo == noteUndo && noteView != null && noteView.IsVisible && ms > 0) return;
            noteText = text; noteUndo = undo; PaintNote();
        }

        // ---------- staying up to date ----------

        FileSystemWatcher watcher; string watched; DispatcherTimer renew;
        void WatchFolder(string dir)
        {
            if (dir == watched) return;
            watched = dir;
            if (watcher != null) { watcher.Dispose(); watcher = null; }
            if (dir == null) return;
            try
            {
                var w = new FileSystemWatcher(dir) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName };
                Action changed = () => Dispatcher.BeginInvoke(new Action(() => { if (watcher == w) RefreshFolder(); }));
                w.Created += (s, e) => changed(); w.Deleted += (s, e) => changed(); w.Renamed += (s, e) => changed();
                watcher = w; w.EnableRaisingEvents = true;
            }
            catch (Exception e) { Util.Log(e); } // some network drives do not report changes
        }

        // Draws the folder again, but not under the user's hand.
        void RefreshFolder()
        {
            if (renew == null)
            {
                renew = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                renew.Tick += (s, e) =>
                {
                    if (!shown || !FolderOpen) { renew.Stop(); return; }
                    if (Addressing || hold > 0 || dragItem != null || moving || blending || flight != null || Mouse.LeftButton == MouseButtonState.Pressed) return;
                    renew.Stop(); ShowFlyout(flyItem);
                };
            }
            if (!renew.IsEnabled) renew.Start();
        }
    }
}
