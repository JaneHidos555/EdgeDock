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
using System.Windows.Media.Imaging;

namespace EdgeDock
{
    // Text != null: a piece of text. Otherwise File is a picture or any other file.
    public class StashItem { public string Text, File; public long Ticks; public bool Mark; public List<string> Signs; }
    public class StashChat { public string Id, Name; public List<StashItem> Items = new List<StashItem>(); }
    public class StashBook { public string Current; public List<StashChat> Chats = new List<StashChat>(); }

    // What the user put aside for later. Kept on this computer only, see StashPlace.cs for where.
    public static partial class StashStore
    {
        static readonly string FilePath = Path.Combine(Store.Dir, "chats.json"), Older = Path.Combine(Store.Dir, "stash.json");
        static readonly string[] Pictures = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".tif", ".tiff" };
        static StashBook book;
        public static bool IsLoaded { get { return book != null; } }
        public static StashBook Book { get { return book ?? (book = Load()); } }
        public static List<StashChat> Chats { get { return Book.Chats; } }
        public static StashChat Chat { get { return Chats.FirstOrDefault(c => c.Id == Book.Current) ?? Chats[0]; } }
        public static List<StashItem> Items { get { return Chat.Items; } }
        public static int Stamp; public static void Save() { Stamp++; Store.Write(FilePath, Book); }

        static StashBook Load()
        {
            var b = Store.Read<StashBook>(FilePath) ?? new StashBook();
            if (File.Exists(Older))
            {
                // The first version had a single list. It becomes a conversation; the old file goes only once that is saved.
                var items = Store.Read<List<StashItem>>(Older);
                if (items != null)
                {
                    if (items.Count > 0) b.Chats.Insert(0, new StashChat { Id = NewId(), Name = "暂存", Items = items });
                    if (b.Chats.Count == 0) b.Chats.Add(new StashChat { Id = NewId(), Name = "暂存" });
                    Store.Write(FilePath, b);
                    var check = Store.Read<StashBook>(FilePath);
                    if (check != null && check.Chats.Sum(c => c.Items.Count) == b.Chats.Sum(c => c.Items.Count)) File.Delete(Older);
                }
            }
            if (b.Chats.Count == 0) b.Chats.Add(new StashChat { Id = NewId(), Name = "暂存" });
            return b;
        }
        static string NewId() { return Guid.NewGuid().ToString("N"); }

        public static void AddChat(string name)
        {
            var c = new StashChat { Id = NewId(), Name = name };
            Chats.Add(c); Book.Current = c.Id; Save();
        }
        public static void RemoveChat(StashChat c)
        {
            RemoveAll(c.Items.ToList());
            if (Chats.Count > 1) Chats.Remove(c);
            Book.Current = Chat.Id; Save();
        }
        public static void Move(StashItem i, StashChat to)
        {
            foreach (var c in Chats) c.Items.Remove(i);
            int at = to.Items.FindIndex(x => x.Ticks > i.Ticks); // keeps every conversation in order of time
            to.Items.Insert(at < 0 ? to.Items.Count : at, i); Save();
        }

        public static bool IsPicture(string f) { return Pictures.Contains(Path.GetExtension(f).ToLowerInvariant()); }

        public static void Add(StashItem i, StashChat to = null) { i.Ticks = DateTime.Now.Ticks; (to ?? Chat).Items.Add(i); Save(); }

        public static string NewFile(string name)
        {
            Directory.CreateDirectory(Dir);
            return Free(Dir, name);
        }
        static string Free(string dir, string name)
        {
            string stem = Path.GetFileNameWithoutExtension(name), ext = Path.GetExtension(name), f = Path.Combine(dir, name);
            for (int n = 2; File.Exists(f); n++) f = Path.Combine(dir, stem + " (" + n + ")" + ext);
            return f;
        }

        // Files stay where they are; only those in the temp folder are copied, because they would vanish.
        public static void AddFile(string f, StashChat into = null)
        {
            if (File.Exists(f) && Path.GetFullPath(f).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase))
            {
                string to = NewFile(Path.GetFileName(f));
                File.Copy(f, to); f = to;
            }
            Add(new StashItem { File = f }, into);
        }

        public static void Remove(StashItem i) { RemoveAll(new[] { i }); }
    }

    public partial class PanelWindow
    {
        bool stashOpen; string draft = "";
        const int Page = 40;
        int viewEnd = int.MaxValue, viewCount = Page;      // the part of a long conversation that is drawn
        StashItem jumpTo; bool jumpFlash; double? stayAt;  // where the list stands after redrawing; otherwise at the end
        readonly Dictionary<StashItem, FrameworkElement> stashCards = new Dictionary<StashItem, FrameworkElement>();
        Timeline timeline; Border preview;
        TextBox stashInput; ScrollViewer stashScroll; Border stashToast;
        StashItem stashFull; // long text shown completely
        StashItem editing; string draftBefore = ""; // text being changed, and what stood in the box before

        void ToggleStash() { if (stashOpen) CloseFlyout(); else { stashOnly = null; Latest(); ShowStash(); } }
        void Latest() { viewEnd = int.MaxValue; viewCount = Page; if (stashOnly != "open") stashOnly = null; } // what is new must not be hidden
        void Stay() { if (stashOpen && stashScroll != null) stayAt = stashScroll.VerticalOffset; }

        // A box with a sheet and a picture sticking out: things put aside for a moment.
        static ImageSource stashArt;
        static ImageSource StashArt
        {
            get
            {
                if (stashArt != null) return stashArt;
                Func<uint, uint, Brush> fade = (a, z) => new LinearGradientBrush(Tone(a), Tone(z), 90);
                var g = new DrawingGroup();
                using (var d = g.Open())
                {
                    d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 40, 40));
                    d.DrawRoundedRectangle(fade(0x1F7A5C, 0x17634A), null, new Rect(5.5, 14, 29, 18), 5, 5);
                    d.PushTransform(new RotateTransform(9, 26, 16));
                    d.DrawRoundedRectangle(fade(0xFFB36B, 0xF58A4B), null, new Rect(18.5, 6, 14, 20), 2.6, 2.6);
                    d.DrawEllipse(new SolidColorBrush(Tone(0xFFF1DC)), null, new Point(28.4, 10.4), 1.9, 1.9);
                    d.Pop();
                    d.PushTransform(new RotateTransform(-7, 16, 16));
                    d.DrawRoundedRectangle(Brushes.White, new Pen(new SolidColorBrush(Color.FromArgb(36, 0, 0, 0)), 0.6), new Rect(8.5, 4, 15.5, 22), 2.6, 2.6);
                    var ink = new SolidColorBrush(Tone(0xB9C4BE));
                    d.DrawRoundedRectangle(ink, null, new Rect(11.5, 8, 9.5, 1.7), 0.8, 0.8); d.DrawRoundedRectangle(ink, null, new Rect(11.5, 11.6, 9.5, 1.7), 0.8, 0.8); d.DrawRoundedRectangle(ink, null, new Rect(11.5, 15.2, 6, 1.7), 0.8, 0.8);
                    d.Pop();
                    d.DrawGeometry(fade(0x4CC796, 0x2A9E74), null, Geometry.Parse("M4,24 Q4,19 9,19 H12.4 C14.2,19 14.7,20 15.3,21.4 C16,23.3 17.4,24 20,24 C22.6,24 24,23.3 24.7,21.4 C25.3,20 25.8,19 27.6,19 H31 Q36,19 36,24 V30 Q36,36 30,36 H10 Q4,36 4,30 Z"));
                    d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)), null, new Rect(15.5, 29, 9, 2), 1, 1);
                }
                g.Freeze(); stashArt = new DrawingImage(g); stashArt.Freeze();
                return stashArt;
            }
        }
        static Color Tone(uint c) { return Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c); }

        FrameworkElement StashIcon()
        {
            FrameworkElement face = new Image { Width = Lies ? 32 : 40, Height = Lies ? 32 : 40, Source = StashArt };
            var b = Ui.Hoverable(face, 12);
            b.Width = b.Height = Lies ? 44 : 50; b.Margin = new Thickness(0, 10, 0, 2); b.AllowDrop = true;
            Ui.Tip(b, "暂存：文字、图片、文件先放这里", PlacementMode.Right);
            Ui.Click(b, ToggleStash);
            b.DragOver += (s, e) => { e.Effects = StashEffect(e); if (e.Effects != DragDropEffects.None) b.Background = Theme.Active; e.Handled = true; };
            b.DragLeave += (s, e) => b.Background = Brushes.Transparent;
            b.Drop += (s, e) => { b.Background = Brushes.Transparent; StashDrop(e); e.Handled = true; };
            return b;
        }

        // ---------- putting in ----------

        DragDropEffects StashEffect(DragEventArgs e)
        {
            if (dragItem is StashItem || !CanStash(e.Data)) return DragDropEffects.None;
            return (e.AllowedEffects & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : e.AllowedEffects & DragDropEffects.Link;
        }
        static bool CanStash(IDataObject d)
        {
            return d.GetDataPresent(DataFormats.FileDrop) || d.GetDataPresent(DataFormats.UnicodeText) || d.GetDataPresent("PNG") || d.GetDataPresent(DataFormats.Bitmap);
        }
        void StashDrop(DragEventArgs e, StashChat to = null)
        {
            if (StashEffect(e) == DragDropEffects.None) return;
            AddToStash(e.Data, to);
        }

        async void AddToStash(IDataObject d, StashChat to = null)
        {
            to = to ?? StashStore.Chat;
            try
            {
                var files = d.GetData(DataFormats.FileDrop) as string[];
                string text = files == null ? d.GetData(DataFormats.UnicodeText) as string : null;
                if (files != null) foreach (string f in files) StashStore.AddFile(f, to);
                else if (!string.IsNullOrWhiteSpace(text)) StashStore.Add(new StashItem { Text = text.Trim('\r', '\n') }, to);
                else
                {
                    var pic = Picture(d);
                    if (pic == null) { Toast("剪贴板里没有能存的内容"); return; }
                    string file = StashStore.NewFile("图片 " + DateTime.Now.ToString("yyyy-MM-dd HHmmss") + ".png");
                    await Task.Run(() =>
                    {
                        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(pic));
                        using (var o = File.Create(file)) enc.Save(o);
                    });
                    StashStore.Add(new StashItem { File = file }, to);
                }
                if (!stashOpen) return;
                if (to == StashStore.Chat) { clipOpen = false; Latest(); } else Stay();
                ShowStash();
                if (to != StashStore.Chat) Toast("已存到「" + to.Name + "」");
            }
            catch (Exception e) { Util.Log(e); Ui.Say("没能存进去：" + e.Message); }
        }

        static BitmapSource Picture(IDataObject d)
        {
            var png = d.GetDataPresent("PNG") ? d.GetData("PNG") as MemoryStream : null;
            var s = png != null ? Icons.Decode(png.ToArray()) as BitmapSource : null;
            if (s == null)
            {
                s = d.GetData(DataFormats.Bitmap) as BitmapSource;
                if (s == null) return null;
                s = new FormatConvertedBitmap(s, PixelFormats.Bgr32, null, 0); // screenshots often carry an empty alpha channel
            }
            if (!(s is CachedBitmap)) s = new CachedBitmap(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); // one that still hangs on its decoder belongs to this thread, and is written by another
            s.Freeze(); return s;
        }

        async void PasteToStash()
        {
            if (!await ClipData.Free(hwnd)) { Toast("剪贴板被别的程序占着，稍后再试"); return; }
            IDataObject d = null;
            try { d = Clipboard.GetDataObject(); } catch (System.Runtime.InteropServices.COMException e) { Util.Log(e); }
            if (d == null || !CanStash(d)) Toast("剪贴板里没有能存的内容"); else AddToStash(d);
        }

        void SendDraft()
        {
            if (string.IsNullOrWhiteSpace(draft)) return;
            if (editing != null)
            {
                var i = editing; string text = draft.Trim();
                bool there = StashStore.Chats.Any(c => c.Items.Contains(i));
                if (there) { i.Text = text; StashStore.Save(); } else StashStore.Add(new StashItem { Text = text }); // deleted meanwhile
                EndEdit(); if (there) Toast("已修改");
                return;
            }
            StashStore.Add(new StashItem { Text = draft.Trim() });
            draft = ""; Latest(); ShowStash(); FocusInput();
        }

        // Changing a text happens in the box below; the entry keeps its place and time.
        void Edit(StashItem i)
        {
            if (editing == null) draftBefore = draft;
            editing = i; draft = i.Text; Stay(); ShowStash();
            FocusInput(); stashInput.CaretIndex = draft.Length;
        }
        void EndEdit() { editing = null; draft = draftBefore; draftBefore = ""; Stay(); ShowStash(); }

        // ---------- taking out ----------

        static DataObject StashData(StashItem i)
        {
            var d = new DataObject();
            if (i.Text != null) d.SetText(i.Text);
            else if (Exists(i.File)) d.SetData(DataFormats.FileDrop, new[] { i.File });
            return d;
        }

        bool copying;
        async void CopyStash(StashItem i)
        {
            if (i.File != null && !Exists(i.File)) { Toast("文件已被移动或删除"); return; }
            if (copying) return;
            copying = true;
            bool ok = await (i.Text != null ? ClipData.SetText(hwnd, i.Text) : ClipData.SetFile(hwnd, i.File, StashStore.IsPicture(i.File)));
            copying = false;
            Toast(ok ? "已复制" : "剪贴板被别的程序占着，稍后再试");
        }

        async void Toast(string s)
        {
            if (!stashOpen || stashToast == null) return;
            var t = stashToast;
            ((TextBlock)t.Child).Text = s; t.Visibility = Visibility.Visible;
            object mark = t.Tag = new object();
            await Task.Delay(1200);
            if (t.Tag == mark) t.Visibility = Visibility.Collapsed;
        }

        // ---------- drawing ----------

        void ShowStash()
        {
            bool opening = !flyShown;
            stashOpen = true; settingsOpen = centerOpen = launchOpen = notesOpen = false; flyItem = null;
            var items = StashShown();

            var head = new DockPanel { Margin = new Thickness(18, 14, 12, 8) };
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(tools, Dock.Right);
            if (clipOpen) { if (ClipStore.Items.Any(i => !i.Pin)) tools.Children.Add(Ui.Button("\uE74D", "清空剪贴板记录", ClearClips)); }
            else if (StashStore.Items.Count > 0) tools.Children.Add(Ui.Button("\uE74D", "清空这个对话", ClearStash));
            tools.Children.Add(Ui.Button("\uE713", "占用、清理和存放位置", () => { settingsPage = StashAt; settingsScroll = 0; ShowSettings(); }));
            var pin = Ui.Button(stashPinned ? "\uE77A" : "\uE718", stashPinned ? "取消固定" : "固定暂存：鼠标移开后只留下它", PinStash);
            if (stashPinned) pin.Background = Theme.Active;
            tools.Children.Add(pin); tools.Children.Add(Ui.Button("\uE711", "关闭", CloseFlyout, 30, 12));
            head.Children.Add(tools); head.Children.Add(Ui.Text("暂存", 15, Theme.Text, true));
            if (clipOpen) { ShowClips(head); return; }

            var list = new StackPanel { UseLayoutRounding = true, Margin = new Thickness(14, 0, 36, 4), VerticalAlignment = VerticalAlignment.Bottom };
            stashCards.Clear(); cardAt = null;
            int end = Math.Min(viewEnd, items.Count), start = Math.Max(0, end - viewCount);
            if (start > 0) list.Children.Add(StashMore("显示更早的 " + start + " 条", () => { jumpTo = items[start]; viewEnd = end; viewCount += Page; ShowStash(); }));
            for (int k = start; k < end; k++) { var card = StashCard(items[k]); stashCards[items[k]] = card; list.Children.Add(card); }
            if (end < items.Count) list.Children.Add(StashMore("显示更晚的 " + (items.Count - end) + " 条", () => { jumpTo = items[end - 1]; viewEnd = end + Page; viewCount += Page; ShowStash(); }));
            if (items.Count == 0 && stashOnly != null) { var none = Ui.Text(stashOnly == "open" ? "都解决了" : "没有这个标记的内容", 12.5, Theme.Sub); none.HorizontalAlignment = HorizontalAlignment.Center; none.Margin = new Thickness(0, 0, 0, 60); list.Children.Add(none); }
            else if (items.Count == 0)
                list.Children.Add(new TextBlock
                {
                    Text = "待会儿要用的东西先放这里\n\n打字、粘贴，或者把文字、图片、文件拖进来\n点一下就复制，也能直接拖出去；点图片是放大看", FontSize = 12.5 * Theme.FontScale, LineHeight = 21 * Theme.FontScale, Foreground = Theme.Sub,
                    TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 0, 0, 60)
                });

            var box = new DockPanel();
            DockPanel.SetDock(head, Dock.Top); box.Children.Add(head);
            var chats = StashChats(); DockPanel.SetDock(chats, Dock.Top); box.Children.Add(chats);
            signRow = new Decorator { Child = SignFilter() }; DockPanel.SetDock(signRow, Dock.Top); box.Children.Add(signRow);
            var write = StashWrite(); DockPanel.SetDock(write, Dock.Bottom); box.Children.Add(write);
            stashScroll = Scroll(list, true);
            stashToast = StashNote();
            var middle = new Grid { ClipToBounds = true };
            middle.Children.Add(stashScroll); BuildTimeline(middle, items); middle.Children.Add(stashToast);
            box.Children.Add(middle);
            var sv = stashScroll; var to = jumpTo; bool flash = jumpFlash; double? stay = stayAt;
            jumpTo = null; jumpFlash = false; stayAt = null;
            // Already where it belongs when it is first measured. Later would be too late: the picture that slides in is taken before that.
            bool placed = false, end1 = to == null && stay == null;
            Action place = () =>
            {
                if (placed || sv != stashScroll || sv.ViewportHeight <= 0) return;
                placed = true;
                if (to != null) JumpTo(to, flash);
                else if (stay != null) sv.ScrollToVerticalOffset(stay.Value);
                else sv.ScrollToEnd(); // newest at the bottom, as in a chat
            };
            sv.ScrollChanged += (s, e) =>
            {
                if (!placed) place(); // the first time it is known how large everything is, still within the same layout
                else if (e.ExtentHeightChange != 0) { cardAt = null; if (placed && end1 && sv.VerticalOffset < sv.ScrollableHeight) sv.ScrollToEnd(); } // a picture turned out taller
                else if (e.VerticalChange != 0) end1 = sv.VerticalOffset >= sv.ScrollableHeight - 1;
                MarkVisible();
            };
            OpenFlyout(box, opening);
        }

        static Border StashNote()
        {
            return new Border
            {
                Background = Theme.Tip, CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 6, 14, 7), BorderBrush = Theme.Hover, BorderThickness = new Thickness(1), IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 10), Visibility = Visibility.Collapsed, Child = Ui.Text("", 12.5, Theme.Text)
            };
        }

        static FrameworkElement StashMore(string text, Action a)
        {
            var b = Ui.Hoverable(Ui.Text(text, 12, Theme.Sub), 8);
            b.Padding = new Thickness(12, 5, 12, 6); b.HorizontalAlignment = HorizontalAlignment.Center;
            Ui.Click(b, a);
            return b;
        }

        // ---------- conversations ----------

        FrameworkElement StashChats()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            FrameworkElement current = null; var clips = ClipChip(); if (clipOpen) current = clips; row.Children.Add(clips);
            foreach (var x in StashStore.Chats)
            {
                var c = x; bool on = c == StashStore.Chat && !clipOpen;
                var name = Ui.Text(c.Name, 12.5, on ? Theme.Text : Theme.Sub, on); name.MaxWidth = 130;
                var b = Ui.Hoverable(name, 9, on ? Theme.Active : Theme.Card);
                b.Padding = new Thickness(11, 5, 11, 6); b.Margin = new Thickness(0, 0, 6, 0); b.AllowDrop = true;
                if (on) current = b;
                Ui.Tip(b, c.Name + "（" + c.Items.Count + " 条）", PlacementMode.Bottom);
                Ui.Click(b, () => OpenChat(c));
                b.DragOver += (s, e) =>
                {
                    e.Effects = dragItem is StashItem ? (on ? DragDropEffects.None : DragDropEffects.Copy) : StashEffect(e);
                    if (e.Effects != DragDropEffects.None && !on) b.Background = Theme.Hover;
                    e.Handled = true;
                };
                b.DragLeave += (s, e) => { if (!on) b.Background = Theme.Card; };
                b.Drop += (s, e) =>
                {
                    e.Handled = true;
                    var own = dragItem as StashItem;
                    if (own == null) StashDrop(e, c); else if (!on) MoveStash(own, c);
                };
                var m = Menu();
                m.Items.Add(Ui.Item("重命名…", () => Held(() =>
                {
                    var r = Ui.Ask("重命名对话", new[] { "名称" }, new[] { c.Name });
                    if (r == null || r[0].Length == 0) return;
                    c.Name = r[0]; StashStore.Save(); Stay(); ShowStash();
                })));
                if (StashStore.Chats.Count > 1) m.Items.Add(Ui.Item("删除对话…", () => Held(() =>
                {
                    if (c.Items.Count > 0 && !Ui.Sure("删除「" + c.Name + "」？", "里面的 " + c.Items.Count + " 条内容会一起删除，找不回来。\n拖进来的原文件不受影响。", "删除")) return;
                    StashStore.RemoveChat(c); Latest(); ShowStash();
                })));
                b.ContextMenu = m;
                row.Children.Add(b);
            }
            var add = Ui.Button("\uE710", "新建对话", () => Held(() =>
            {
                var r = Ui.Ask("新建对话", new[] { "名称" }, new[] { "对话 " + (StashStore.Chats.Count + 1) });
                if (r == null || r[0].Length == 0) return;
                StashStore.AddChat(r[0]); clipOpen = false; Latest(); ShowStash();
            }), 28, 12);
            var dock = new DockPanel { Margin = new Thickness(14, 0, 12, 8) };
            DockPanel.SetDock(add, Dock.Right); dock.Children.Add(add);
            var sv = new ScrollViewer { Content = row, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            sv.PreviewMouseWheel += (s, e) => { sv.ScrollToHorizontalOffset(sv.HorizontalOffset - e.Delta / 2.0); e.Handled = true; };
            sv.Loaded += (s, e) => { if (current != null) current.BringIntoView(); };
            dock.Children.Add(sv);
            return dock;
        }

        void OpenChat(StashChat c)
        {
            if (c == StashStore.Chat && !clipOpen) return;
            clipOpen = false; StashStore.Book.Current = c.Id; StashStore.Save(); stashOnly = null; Latest(); ShowStash();
        }

        void MoveStash(StashItem i, StashChat to)
        {
            if (i is ClipFace) { KeepClip((ClipFace)i, to); return; }
            StashStore.Move(i, to); Stay();
            Dispatcher.BeginInvoke(new Action(() => { ShowStash(); Toast("已移到「" + to.Name + "」"); }));
        }

        // ---------- timeline ----------

        void BuildTimeline(Grid middle, List<StashItem> items)
        {
            timeline = new Timeline { Items = items, HorizontalAlignment = HorizontalAlignment.Right };
            preview = new Border
            {
                Width = 286, CornerRadius = new CornerRadius(13), Background = Theme.Tip, BorderBrush = Theme.Track, BorderThickness = new Thickness(1), Padding = new Thickness(13, 10, 11, 11),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed, Cursor = Cursors.Hand
            };
            if (items.Count == 0) return;
            var t = timeline; var p = preview; int shownItem = -1;
            // The card touches the axis, so the mouse can go over to it and use the bookmark.
            var both = new Grid { HorizontalAlignment = HorizontalAlignment.Right, Width = 320 };
            p.Margin = new Thickness(0, 0, 32, 0);
            both.Children.Add(p); both.Children.Add(t);
            both.MouseLeave += (s, e) => t.Point(-1);
            t.Hover = (i, y) =>
            {
                shownItem = i;
                if (i < 0) { p.Visibility = Visibility.Collapsed; return; }
                p.Child = PreviewOf(items[i]);
                p.Visibility = Visibility.Visible;
                p.Measure(new Size(p.Width + 32, double.PositiveInfinity));
                double h = p.DesiredSize.Height;
                p.Margin = new Thickness(0, Math.Max(2, Math.Min(t.ActualHeight - h - 2, y - h / 2)), 32, 0);
            };
            t.Pick = i => GoTo(items[i]);
            Ui.Click(p, () => { if (shownItem >= 0 && shownItem < items.Count) GoTo(items[shownItem]); });
            middle.Children.Add(both);
        }

        FrameworkElement PreviewOf(StashItem i)
        {
            string title, body = null;
            if (i.Text != null)
            {
                var lines = i.Text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Take(8).ToList();
                title = lines[0].Length > 200 ? lines[0].Substring(0, 200) : lines[0];
                if (lines.Count > 1) body = string.Join(" ", lines.Skip(1));
                else if (title.Length > 20) { body = title; title = title.Substring(0, 20) + "…"; }
            }
            else title = Util.FileTitle(i.File);

            var ribbon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M1.5,0.5 H8.5 Q9.5,0.5 9.5,1.5 V12.5 L5,9 L0.5,12.5 V1.5 Q0.5,0.5 1.5,0.5 Z"), StrokeThickness = 1,
                Stroke = i.Mark ? Theme.Accent : Theme.Sub, Fill = i.Mark ? Theme.Accent : Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            var mark = Ui.Hoverable(ribbon, 6); mark.Width = 24; mark.Height = 22;
            Ui.Click(mark, () => { i.Mark = !i.Mark; StashStore.Save(); timeline.InvalidateVisual(); preview.Child = PreviewOf(i); });
            var top = new DockPanel(); DockPanel.SetDock(mark, Dock.Right); top.Children.Add(mark); top.Children.Add(Ui.Text(title, 13.5, Theme.Text, true));
            var s = new StackPanel(); s.Children.Add(top);
            if (body != null) s.Children.Add(new TextBlock { Text = body.Length > 300 ? body.Substring(0, 300) : body, FontSize = 12.5 * Theme.FontScale, LineHeight = 19 * Theme.FontScale, MaxHeight = 57 * Theme.FontScale, Foreground = Theme.Sub, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 3, 4, 0) });
            if (i.File != null && StashStore.IsPicture(i.File) && Exists(i.File))
            {
                var img = new Image { Height = 110, HorizontalAlignment = HorizontalAlignment.Left, Stretch = Stretch.Uniform, Margin = new Thickness(0, 6, 0, 0) };
                Icons.Shell(img, i.File, (int)(300 * K)); s.Children.Add(img);
            }
            var time = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 0) }; time.Children.Add(Ui.Text(StashTime(new DateTime(i.Ticks)), 11, Theme.Sub)); s.Children.Add(time);
            if (i.Signs != null) foreach (string x in i.Signs.Take(8)) { var p = Emoji.Show(x, 13); p.Margin = new Thickness(6, 0, 0, 0); time.Children.Add(p); }
            return s;
        }

        void GoTo(StashItem i)
        {
            if (stashCards.ContainsKey(i)) { JumpTo(i, true); return; }
            int at = StashShown().IndexOf(i);
            viewEnd = Math.Max(Page, at + Page / 2); viewCount = Page;
            jumpTo = i; jumpFlash = true; ShowStash();
        }

        async void JumpTo(StashItem i, bool flash)
        {
            FrameworkElement f;
            if (!stashCards.TryGetValue(i, out f)) return;
            stashScroll.UpdateLayout();
            double y = f.TranslatePoint(new Point(), (UIElement)stashScroll.Content).Y;
            stashScroll.ScrollToVerticalOffset(y - Math.Max(8, (stashScroll.ViewportHeight - f.ActualHeight) / 2));
            var b = f as Border;
            if (!flash || b == null) return;
            b.BorderBrush = Theme.Accent;
            await Task.Delay(1100);
            b.BorderBrush = Theme.Stroke;
        }

        List<Tuple<int, double, double>> cardAt; // entry, top and bottom of each card
        // The ticks of what is on screen are darker.
        void MarkVisible()
        {
            var t = timeline; int first = -1, last = -1;
            if (cardAt == null) // measured once, not at every step of a scroll
                cardAt = stashCards.Select(p => { double y = p.Value.TranslatePoint(new Point(), (UIElement)stashScroll.Content).Y; return Tuple.Create(t.Items.IndexOf(p.Key), y, y + p.Value.ActualHeight); }).ToList();
            double top = stashScroll.VerticalOffset;
            foreach (var p in cardAt)
            {
                if (p.Item3 - top < 10 || p.Item2 - top > stashScroll.ViewportHeight - 10) continue;
                int i = p.Item1;
                if (first < 0 || i < first) first = i;
                if (i > last) last = i;
            }
            if (first == t.First && last == t.Last) return;
            t.First = first; t.Last = last; t.InvalidateVisual();
        }

        FrameworkElement StashCard(StashItem i)
        {
            var body = new StackPanel();
            bool gone = i.File != null && !Exists(i.File); Image large = null;
            if (i.Text != null)
            {
                var t = new TextBlock { Text = i.Text, FontSize = 13 * Theme.FontScale, Foreground = Theme.Text, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis };
                if (stashFull != i) t.MaxHeight = 140;
                body.Children.Add(t);
                if (i.Text.Length > 320 || i.Text.Count(c => c == '\n') >= 8)
                {
                    var all = Ui.Hoverable(Ui.Text(stashFull == i ? "收起" : "显示全文", 12, Theme.Accent), 6);
                    all.HorizontalAlignment = HorizontalAlignment.Left; all.Padding = new Thickness(5, 2, 5, 3); all.Margin = new Thickness(-5, 4, 0, 0);
                    Ui.Click(all, () => { stashFull = stashFull == i ? null : i; Stay(); ShowStash(); });
                    body.Children.Add(all);
                }
            }
            else if (StashStore.IsPicture(i.File) && !gone)
            {
                var img = new Image { MaxHeight = 190, MaxWidth = 290, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, MinHeight = 40 };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                img.MinHeight = PicHeight(i.File); // the room is there before the picture is
                Icons.Shell(img, i.File, (int)(300 * K), "k");
                large = img; img.Cursor = Cursors.Hand;
                body.Children.Add(img);
            }
            else
            {
                var d = new DockPanel(); var img = Ui.Img(30); img.Margin = new Thickness(0, 0, 10, 0); Icons.Shell(img, i.File);
                d.Children.Add(img); d.Children.Add(Ui.Text(Util.FileTitle(i.File) + (gone ? "（已不在）" : ""), 13, Theme.Text));
                body.Children.Add(d);
            }

            var foot = new DockPanel { Margin = new Thickness(0, 5, 0, 0), Height = 22 };
            var act = new StackPanel { Orientation = Orientation.Horizontal, Opacity = 0 };
            DockPanel.SetDock(act, Dock.Right);
            bool link = i.Text != null && (i.Text.StartsWith("http://") || i.Text.StartsWith("https://")) && !i.Text.Any(char.IsWhiteSpace);
            Action open = () => { if (link) { Util.Start(i.Text); Leave(); } else OpenPath(i.File); };
            if (link || i.File != null) act.Children.Add(Ui.Button("\uE8A7", "打开", open, 22, 12));
            if (i.Text != null) act.Children.Add(Ui.Button("\uE70F", "编辑", () => Edit(i), 22, 12));
            act.Children.Add(Ui.Button("\uE8C8", "复制", () => CopyStash(i), 22, 12));
            act.Children.Add(Ui.Button("\uE74D", "删除", () => { StashStore.Remove(i); Stay(); ShowStash(); }, 22, 12));
            bool choosing = false; Border smile = Ui.Hoverable(Smile(), 8); smile.Width = smile.Height = 22; Ui.Tip(smile, "贴个标记", PlacementMode.Bottom); act.Children.Add(smile);
            Ui.Click(smile, () => { var sm = SignMenu(i); choosing = true; sm.Closed += (s, e) => { choosing = false; act.Opacity = 0; }; Pop(sm, smile); });
            var time = Ui.Text(StashTime(new DateTime(i.Ticks)), 11, Theme.Sub); time.Margin = new Thickness(0, 0, 5, 0); DockPanel.SetDock(time, Dock.Left);
            if (Has(i, Emoji.Done)) foreach (UIElement x in body.Children) x.Opacity = 0.5; // done: steps back behind what is still open
            foot.Children.Add(act); foot.Children.Add(time);
            if (i.Signs != null)
            {
                Panel chips = i.Signs.Count > 3 ? (Panel)new WrapPanel { Margin = new Thickness(-3, 5, 0, -2) } : new StackPanel { Orientation = Orientation.Horizontal };
                foreach (string x in i.Signs) chips.Children.Add(SignChip(i, x));
                if (i.Signs.Count > 3) body.Children.Add(chips); else foot.Children.Add(chips);
            }
            foot.LastChildFill = i.Signs != null && i.Signs.Count <= 3;
            body.Children.Add(foot);

            var b = Ui.Hoverable(body, 12, Theme.Card);
            b.Padding = new Thickness(11, 8, 7, 4); b.Margin = new Thickness(0, 4, 0, 4);
            b.BorderThickness = new Thickness(1); b.BorderBrush = Theme.Stroke; // coloured for a moment after a jump
            b.CacheMode = new BitmapCache { RenderAtScale = K, SnapsToDevicePixels = true };
            if (gone) b.Opacity = 0.5;
            if (i == editing) b.BorderBrush = Theme.Accent;
            b.MouseEnter += (s, e) => act.Opacity = 1; b.MouseLeave += (s, e) => { if (!choosing) act.Opacity = 0; };
            Draggable(b, i, () => StashData(i), DragDropEffects.Copy | DragDropEffects.Link, () =>
            {
                // The picture itself opens large, everything around it copies. (Asked by place: the card has just held the mouse.)
                if (large != null && large.Source != null && new Rect(large.RenderSize).Contains(Mouse.GetPosition(large))) Dispatcher.BeginInvoke(new Action(() => ViewPicture(i.File))); else CopyStash(i);
            });

            var m = Menu();
            if (large != null) m.Items.Add(Ui.Item("放大查看", () => ViewPicture(i.File)));
            m.Items.Add(Ui.Item("复制", () => CopyStash(i)));
            if (i.File != null && StashStore.IsPicture(i.File)) m.Items.Add(Ui.Item("复制成文件（贴到资源管理器）", () => CopyStashFile(i)));
            if (i.Text != null) m.Items.Add(Ui.Item("编辑", () => Edit(i)));
            if (link || i.File != null) m.Items.Add(Ui.Item("打开", open));
            if (i.File != null) m.Items.Add(Ui.Item("打开所在位置", () => Reveal(i.File)));
            if (i.Text != null) m.Items.Add(Ui.Item(stashFull == i ? "收起全文" : "显示全文", () => { stashFull = stashFull == i ? null : i; Stay(); ShowStash(); }));
            m.Items.Add(Ui.Item(i.Mark ? "取消书签" : "加书签", () => { i.Mark = !i.Mark; StashStore.Save(); timeline.InvalidateVisual(); Stay(); ShowStash(); }));
            foreach (var x in StashStore.Chats.Where(x => x != StashStore.Chat)) { var c = x; m.Items.Add(Ui.Item("移到「" + c.Name + "」", () => MoveStash(i, c))); }
            m.Items.Add(Ui.Item("删除", () => { StashStore.Remove(i); Stay(); ShowStash(); }));
            b.ContextMenu = m;
            return b;
        }

        static readonly Dictionary<string, double> picHeights = new Dictionary<string, double>();
        double PicHeight(string f)
        {
            double h; string key = K + "|" + f; if (picHeights.TryGetValue(key, out h)) return h;
            h = 40;
            try
            {
                using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    var p = BitmapFrame.Create(s, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                    double w = p.PixelWidth, t = p.PixelHeight, box = (int)(300 * K), fit = Math.Min(1, box / Math.Max(w, t)); w *= fit; t *= fit; // what Windows makes of it, one unit per pixel
                    h = Math.Max(40, Math.Floor(t * Math.Min(1, Math.Min(290 / w, 190 / t))) - 1);
                }
            }
            catch (Exception) { } // some other kind of picture: it takes its room when it comes
            return picHeights[key] = h;
        }
        // The last pictures stay in memory, so that they are there when the panel comes out again.
        static IEnumerable<string> LastPictures() { return StashStore.Items.Where(i => i.File != null && StashStore.IsPicture(i.File)).Reverse().Take(3).Select(i => i.File); }

        static string StashTime(DateTime t)
        {
            if (t.Date == DateTime.Today) return t.ToString("HH:mm");
            if (t.Date == DateTime.Today.AddDays(-1)) return "昨天 " + t.ToString("HH:mm");
            return t.ToString(t.Year == DateTime.Today.Year ? "M月d日 HH:mm" : "yyyy年M月d日");
        }

        FrameworkElement StashWrite()
        {
            stashInput = new TextBox
            {
                Text = draft, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxHeight = editing != null ? 300 : 120, MinHeight = 24, FontSize = 13 * Theme.FontScale, BorderThickness = new Thickness(0),
                Background = Brushes.Transparent, Foreground = Theme.Text, CaretBrush = Theme.Text, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalContentAlignment = VerticalAlignment.Center
            };
            var box = stashInput;
            var hint = Ui.Text("写点什么，回车存入", 13, Theme.Sub); hint.IsHitTestVisible = false; hint.Margin = new Thickness(4, 0, 0, 0);
            hint.Visibility = draft.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            box.TextChanged += (s, e) => { wrote = DateTime.UtcNow; draft = box.Text; hint.Visibility = draft.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
            // The panel normally never takes the keyboard; typing needs it.
            box.PreviewMouseLeftButtonDown += (s, e) => FocusInput();
            box.PreviewKeyDown += (s, e) =>
            {
                var mod = Keyboard.Modifiers; wrote = DateTime.UtcNow;
                if (e.Key == Key.Enter && mod == ModifierKeys.None) { e.Handled = true; SendDraft(); }
                else if (e.Key == Key.Escape && editing != null) { e.Handled = true; EndEdit(); }
                else if (e.Key == Key.V && mod == ModifierKeys.Control)
                {
                    e.Handled = true;
                    if (ClipData.HasText && !ClipData.HasFiles) TypePaste(box); else PasteToStash(); // ordinary text goes into the box
                }
                else if ((e.Key == Key.C || e.Key == Key.X) && mod == ModifierKeys.Control)
                {
                    e.Handled = true;
                    if (box.SelectionLength > 0) TypeCopy(box, e.Key == Key.X);
                }
            };
            box.ContextMenu = null;
            var field = new Grid(); field.Children.Add(box); field.Children.Add(hint);
            var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom };
            tools.Children.Add(Ui.Button("\uE77F", "把剪贴板里的内容存进来", PasteToStash));
            tools.Children.Add(Ui.Button("\uE723", "选择图片或文件", () => PickFiles(f => { foreach (string x in f) StashStore.AddFile(x); Latest(); ShowStash(); })));
            tools.Children.Add(Ui.Button(editing != null ? "\uE73E" : "\uE724", editing != null ? "保存修改" : "存入", SendDraft));
            var d2 = new DockPanel();
            if (editing != null)
            {
                var bar = new DockPanel { Margin = new Thickness(4, 0, 0, 5) };
                var stop = Ui.Hoverable(Ui.Text("取消", 12, Theme.Accent), 7); stop.Padding = new Thickness(8, 2, 8, 3); Ui.Click(stop, EndEdit);
                DockPanel.SetDock(stop, Dock.Right); bar.Children.Add(stop); bar.Children.Add(Ui.Text("正在修改 · 回车保存，Shift + 回车换行", 11.5, Theme.Sub));
                DockPanel.SetDock(bar, Dock.Top); d2.Children.Add(bar);
            }
            DockPanel.SetDock(tools, Dock.Right); d2.Children.Add(tools); d2.Children.Add(field);
            var card = new Border { Background = Theme.Card, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(10, 6, 6, 6), Margin = new Thickness(14, 4, 14, 14), Child = d2 };
            card.MouseLeftButtonDown += (s, e) => { e.Handled = true; FocusInput(); }; // the rim around the text belongs to the box too
            return card;
        }

        async void TypePaste(TextBox box)
        {
            string t = await ClipData.GetText(hwnd);
            if (t == null) { Toast("剪贴板被别的程序占着，稍后再试"); return; }
            if (t.Length == 0 || box != stashInput) return;
            box.SelectedText = t; box.CaretIndex = box.SelectionStart + box.SelectionLength; box.ScrollToLine(box.GetLineIndexFromCharacterIndex(box.CaretIndex));
        }
        async void TypeCopy(TextBox box, bool cut)
        {
            string t = box.SelectedText;
            if (!await ClipData.SetText(hwnd, t)) { Toast("剪贴板被别的程序占着，稍后再试"); return; }
            if (cut && box.SelectedText == t) box.SelectedText = "";
        }

        // Windows hands the keyboard over with a delay, above all right after the panel came out. Asking once is
        // sometimes too early and the click seems to do nothing, so ask again until the caret is really there.
        void FocusInput() { var box = stashInput; FocusBox(box, () => stashOpen && box == stashInput); }
        async void FocusBox(Control box, Func<bool> there)
        {
            bool front = false; wrote = DateTime.UtcNow;
            KeepFocusOut(false);
            Native.Activate(hwnd);
            for (int n = 0; n < 16; n++)
            {
                if (n == 0) await Dispatcher.BeginInvoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.Input); // let the box handle the click first
                else await Task.Delay(20);
                if (!shown || !there()) return;
                bool now = Native.GetForegroundWindow() == hwnd;
                if (front && !now) return; // the user has gone elsewhere
                front |= now;
                if (!now) { Native.Activate(hwnd); continue; }
                if (!box.IsKeyboardFocused) { Keyboard.Focus(box); if (box.IsKeyboardFocused && (box == addrInput || !box.IsMouseOver)) { var t = box as TextBox; if (t == null) ((PasswordBox)box).SelectAll(); else if (box == addrInput) t.SelectAll(); else t.CaretIndex = t.Text.Length; } continue; }
                if (n > 1) return;
            }
        }
        // The panel is marked as a window that never takes the focus. While writing it has to be an ordinary one.
        void KeepFocusOut(bool on)
        {
            int st = Native.GetWindowLong(hwnd, -20), to = on ? st | 0x08000000 : st & ~0x08000000;
            if (to != st) Native.SetWindowLong(hwnd, -20, to);
        }
        // While something is being written the panel stays, even if the mouse wanders off. An empty box with a caret
        // in it, as after storing something, does not keep it for long.
        DateTime wrote;
        bool Typing()
        {
            if (Keyboard.FocusedElement is NoteInput) return NoteTyping;
#if !WIN7
            if (WifiTyping) return Native.GetForegroundWindow() == hwnd && (DateTime.UtcNow - wrote).TotalSeconds < (wifiKey.Length > 0 ? 60 : 15);
#endif
            if (Addressing) return Native.GetForegroundWindow() == hwnd && (DateTime.UtcNow - wrote).TotalSeconds < (addrText.Length > 0 && !(flyItem != null && Same(addrText, flyDir ?? flyItem.Path ?? "")) ? 30 : 5);
            if (launchOpen) return launchInput.IsKeyboardFocused && Native.GetForegroundWindow() == hwnd && (query.Length > 0 || (DateTime.UtcNow - wrote).TotalSeconds < 10);
            return stashOpen && stashInput != null && stashInput.IsKeyboardFocused && Native.GetForegroundWindow() == hwnd && (draft.Length > 0 || (DateTime.UtcNow - wrote).TotalSeconds < 5);
        }

        void ClearStash()
        {
            Held(() =>
            {
                int n = StashStore.Items.Count;
                if (!Ui.Sure("清空「" + StashStore.Chat.Name + "」？", "里面的 " + n + " 条内容会删除，找不回来。\n拖进来的原文件不受影响。", "清空")) return;
                StashStore.RemoveAll(StashStore.Items.ToList());
                Latest(); ShowStash();
            });
        }
    }
}
