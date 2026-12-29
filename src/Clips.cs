using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EdgeDock
{
    // What was copied anywhere, newest first. Only while the user wants it, and only on this computer.
    public class ClipItem { public string Text, File, Mark; public long Ticks; public bool Pin; } // Mark: tells two pictures apart

    public static class ClipStore
    {
        static readonly string FilePath = Path.Combine(Store.Dir, "clips.json"), Dir = Path.Combine(Store.Dir, "clips");
        static List<ClipItem> items;
        public static List<ClipItem> Items { get { return items ?? (items = Store.Read<List<ClipItem>>(FilePath) ?? new List<ClipItem>()); } }
        public static int Stamp; static void Save() { Stamp++; Store.Write(FilePath, Items); }

        // The same thing copied again moves to the front instead of standing there twice.
        public static void AddText(string s)
        {
            var i = Items.FirstOrDefault(x => x.Text == s) ?? new ClipItem { Text = s };
            Front(i);
        }
        public static void AddPicture(byte[] png)
        {
            string mark; using (var h = SHA1.Create()) mark = Convert.ToBase64String(h.ComputeHash(png));
            var i = Items.FirstOrDefault(x => x.Mark == mark && File.Exists(x.File));
            if (i == null)
            {
                Directory.CreateDirectory(Dir);
                string f = Path.Combine(Dir, DateTime.Now.ToString("yyyy-MM-dd HHmmss fff") + ".png"); File.WriteAllBytes(f, png);
                i = new ClipItem { File = f, Mark = mark };
            }
            Front(i);
        }
        static void Front(ClipItem i) { Items.Remove(i); i.Ticks = DateTime.Now.Ticks; Items.Insert(0, i); Trim(); Save(); }
        // What is pinned stays, and does not count.
        static void Trim() { foreach (var old in Items.Where(x => !x.Pin).Skip(Math.Max(10, Store.C.ClipMax)).ToList()) Drop(old); }
        static void Drop(ClipItem i)
        {
            Items.Remove(i);
            if (i.File != null && i.File.StartsWith(Dir + "\\", StringComparison.OrdinalIgnoreCase)) try { File.Delete(i.File); } catch (IOException e) { Util.Log(e); } catch (UnauthorizedAccessException e) { Util.Log(e); }
        }
        public static void Remove(ClipItem i) { Drop(i); Save(); }
        public static void Pin(ClipItem i, bool on) { i.Pin = on; Save(); }
        public static void Limit(int n) { Store.C.ClipMax = n; Store.Save(); Trim(); Save(); }
        public static void Clear() { foreach (var i in Items.Where(x => !x.Pin).ToList()) Drop(i); Save(); }
    }

    // A tag that is being dragged: looks like an entry of the stash, but is not one yet.
    public class ClipFace : StashItem { }

    public partial class PanelWindow
    {
        [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr h);
        [DllImport("user32.dll")] static extern bool RemoveClipboardFormatListener(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetClipboardOwner();
        const int ClipUpdate = 0x31D, LongestClip = 100000;
        static readonly int[] ClipSizes = { 50, 100, 200 };
        bool clipOpen, clipWatched; int clipTurn;

        void WatchClips()
        {
            bool want = Store.C.ClipOn && !Store.C.Light; if (want == clipWatched) return;
            clipWatched = want;
            if (clipWatched) AddClipboardFormatListener(hwnd); else RemoveClipboardFormatListener(hwnd);
        }
        void SetClips(bool on) { Store.C.ClipOn = on; Store.Save(); WatchClips(); }

        async void ClipChanged()
        {
            int turn = ++clipTurn;
            await Task.Delay(150); // programs often write twice in a row
            if (turn != clipTurn || !Store.C.ClipOn || GetClipboardOwner() == hwnd) return; // what was taken from here is known already
            try
            {
                if (ClipData.HasFiles || await ClipData.Secret(hwnd)) return;
                if (ClipData.HasText)
                {
                    string s = await ClipData.GetText(hwnd);
                    if (string.IsNullOrWhiteSpace(s) || s.Length > LongestClip) return;
                    ClipStore.AddText(s.Trim('\r', '\n'));
                }
                else if (ClipData.HasPicture && !Store.C.NoClipPics)
                {
                    if (!await ClipData.Free(hwnd)) return;
                    var d = Clipboard.GetDataObject(); var pic = d == null ? null : Picture(d); if (pic == null) return; if (!(pic is CachedBitmap)) { pic = new CachedBitmap(pic, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); pic.Freeze(); } // one that still hangs on its decoder belongs to this thread
                    var png = await Task.Run(() => { var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(pic)); using (var m = new MemoryStream()) { enc.Save(m); return m.ToArray(); } });
                    ClipStore.AddPicture(png);
                }
                else return;
                if (shown && !moving && stashOpen && clipOpen && dragItem == null) { Stay(); ShowStash(); }
            }
            catch (Exception e) { Util.Log(e); }
        }

        void OpenClips() { if (clipOpen) return; clipOpen = true; stayAt = null; ShowStash(); }

        FrameworkElement ClipChip()
        {
            var name = Ui.Text("剪贴板", 12.5, clipOpen ? Theme.Text : Theme.Sub, clipOpen);
            var b = Ui.Hoverable(name, 9, clipOpen ? Theme.Active : Theme.Card);
            b.Padding = new Thickness(11, 5, 11, 6); b.Margin = new Thickness(0, 0, 6, 0);
            Ui.Tip(b, "复制过的文字和图片", PlacementMode.Bottom); Ui.Click(b, OpenClips);
            return b;
        }

        // The page of the stash with small tags instead of a conversation.
        void ShowClips(DockPanel head)
        {
            bool opening = !flyShown;
            var list = new StackPanel { UseLayoutRounding = true, Margin = new Thickness(14, 0, 12, 12) };
            stashCards.Clear(); cardAt = null; stashInput = null; jumpTo = null; jumpFlash = false;
            var pins = ClipStore.Items.Where(i => i.Pin).ToList(); var rest = ClipStore.Items.Where(i => !i.Pin).ToList();
            if (!Store.C.ClipOn)
            {
                var card = new StackPanel { Margin = new Thickness(4, 6, 4, 8) };
                card.Children.Add(Ui.Text("自动收下复制过的内容", 13.5, Theme.Text, true));
                var why = Note("打开后，在任何地方复制的文字和图片都会排在这里，点一下就能再复制。只存在这台电脑上；密码管理器标明不能记录的内容不会收。"); why.Margin = new Thickness(0, 5, 0, 10); card.Children.Add(why);
                var on = Ui.Hoverable(Ui.Text("打开", 13, Brushes.White, true), 9, Theme.Accent); on.Padding = new Thickness(18, 6, 18, 7); on.HorizontalAlignment = HorizontalAlignment.Left;
                on.MouseEnter += (s, e) => on.Background = Theme.Accent;
                Ui.Click(on, () => { SetClips(true); ShowStash(); }); card.Children.Add(on);
                list.Children.Add(new Border { Child = card, Background = Theme.Card, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(10, 6, 10, 4), Margin = new Thickness(0, 0, 0, 10) });
            }
            Action<string, List<ClipItem>> part = (title, all) =>
            {
                if (all.Count == 0) return;
                var t = Ui.Text(title, 11.5, Theme.Sub); t.Margin = new Thickness(3, 4, 0, 5); list.Children.Add(t);
                var wrap = new WrapPanel(); foreach (var i in all) wrap.Children.Add(ClipTag(i)); list.Children.Add(wrap);
            };
            part("固定", pins); part("最近", rest);
            if (Store.C.ClipOn && pins.Count + rest.Count == 0) { var none = Ui.Text("去别处复制点什么，就会出现在这里", 12.5, Theme.Sub); none.HorizontalAlignment = HorizontalAlignment.Center; none.Margin = new Thickness(0, 60, 0, 0); list.Children.Add(none); }

            var box = new DockPanel();
            DockPanel.SetDock(head, Dock.Top); box.Children.Add(head);
            var chats = StashChats(); DockPanel.SetDock(chats, Dock.Top); box.Children.Add(chats);
            signRow = new Decorator(); DockPanel.SetDock(signRow, Dock.Top); box.Children.Add(signRow);
            stashScroll = Scroll(list, true); stashToast = StashNote();
            var middle = new Grid { ClipToBounds = true }; middle.Children.Add(stashScroll); middle.Children.Add(stashToast); box.Children.Add(middle);
            timeline = new Timeline { Items = new List<StashItem>() }; // nothing to point at here
            var sv = stashScroll; double at = stayAt ?? 0; stayAt = null; bool placed = at == 0;
            sv.ScrollChanged += (s, e) => { if (!placed && sv.ViewportHeight > 0) { placed = true; sv.ScrollToVerticalOffset(at); } };
            OpenFlyout(box, opening);
        }

        FrameworkElement ClipTag(ClipItem i)
        {
            bool gone = i.File != null && !File.Exists(i.File), pic = i.File != null && !gone; FrameworkElement body; Grid over = null;
            if (pic)
            {
                var img = new Image { Height = 40, MaxWidth = 110, Stretch = Stretch.Uniform }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                Icons.Shell(img, i.File, (int)(110 * K), "c"); over = new Grid { MinWidth = 40 }; over.Children.Add(img); body = over; // room for the dots on a narrow picture
            }
            else
            {
                string line = gone ? "图片已不在" : System.Text.RegularExpressions.Regex.Replace(i.Text.Length > 200 ? i.Text.Substring(0, 200) : i.Text, @"\s+", " ").Trim();
                var t = Ui.Text(line, 12.5, Theme.Text); t.MaxWidth = 148; body = t;
            }
            var b = Ui.Hoverable(body, 8, Theme.Card);
            b.Tag = "clip"; b.Padding = pic ? new Thickness(4) : new Thickness(9, 5, 9, 6); b.Margin = new Thickness(0, 0, 6, 6); b.VerticalAlignment = VerticalAlignment.Top;
            b.BorderThickness = new Thickness(1); b.BorderBrush = i.Pin ? Theme.Accent : Theme.Stroke;
            if (i.Text != null) Ui.Tip(b, i.Text.Length > 400 ? i.Text.Substring(0, 400) + "…" : i.Text, PlacementMode.Bottom);
            else if (pic) Ui.Tip(b, "左键复制，右键看大图", PlacementMode.Bottom);
            var face = new ClipFace { Text = i.Text, File = i.File, Ticks = i.Ticks };
            Draggable(b, face, () => StashData(face), DragDropEffects.Copy | DragDropEffects.Link, () => CopyStash(face));

            var m = Menu();
            m.Items.Add(Ui.Item("复制", () => CopyStash(face)));
            if (pic) m.Items.Add(Ui.Item("放大查看", () => ViewPicture(i.File)));
            m.Items.Add(Ui.Item(i.Pin ? "取消固定" : "固定在最前面", () => { ClipStore.Pin(i, !i.Pin); Stay(); ShowStash(); }));
            foreach (var x in StashStore.Chats) { var c = x; m.Items.Add(Ui.Item("存到「" + c.Name + "」", () => KeepClip(face, c))); }
            m.Items.Add(Ui.Item("删除", () => { ClipStore.Remove(i); Stay(); ShowStash(); }));
            if (!pic) { b.ContextMenu = m; return b; }
            // A picture: the right button shows it large, and the menu is behind the dots that come with the mouse.
            var dots = Ui.Hoverable(Ui.Glyph("\uE712", 11, Theme.Text), 6, Theme.Tip); dots.Tag = "dots"; dots.Width = dots.Height = 20; dots.HorizontalAlignment = HorizontalAlignment.Right; dots.VerticalAlignment = VerticalAlignment.Top; dots.Visibility = Visibility.Hidden;
            dots.BorderBrush = Theme.Stroke; dots.BorderThickness = new Thickness(1); Ui.Tip(dots, "固定、删除、存到对话", PlacementMode.Bottom); over.Children.Add(dots);
            Ui.Click(dots, () => Pop(m, dots)); b.MouseEnter += (s, e) => dots.Visibility = Visibility.Visible; b.MouseLeave += (s, e) => { if (!m.IsOpen) dots.Visibility = Visibility.Hidden; };
            m.Closed += (s, e) => { if (!b.IsMouseOver) dots.Visibility = Visibility.Hidden; };
            bool right = false; b.MouseRightButtonDown += (s, e) => { right = true; e.Handled = true; }; b.MouseLeave += (s, e) => right = false;
            b.MouseRightButtonUp += (s, e) => { e.Handled = true; if (right) ViewPicture(i.File); right = false; };
            return b;
        }

        // Into a conversation, with a copy of the picture: the tag may be gone tomorrow.
        void KeepClip(ClipFace f, StashChat to)
        {
            try
            {
                if (f.Text != null) StashStore.Add(new StashItem { Text = f.Text }, to);
                else
                {
                    if (!File.Exists(f.File)) { Toast("图片已不在"); return; }
                    string file = StashStore.NewFile("图片 " + new DateTime(f.Ticks).ToString("yyyy-MM-dd HHmmss") + ".png"); File.Copy(f.File, file); StashStore.Add(new StashItem { File = file }, to);
                }
                Toast("已存到「" + to.Name + "」");
            }
            catch (Exception e) { Util.Log(e); Toast("没能存进去"); }
        }

        void ClearClips()
        {
            int n = ClipStore.Items.Count(i => !i.Pin); if (n == 0) return;
            Held(() => { if (Ui.Sure("清空剪贴板记录？", "没固定的 " + n + " 条会删除，找不回来。固定的会留下。", "清空")) { ClipStore.Clear(); ShowStash(); } });
        }

        void ClipSettings(Panel p)
        {
            var c = Store.C; Heading(p, "剪贴板"); var g = Group(p);
            Toggle(g, "自动收下复制过的内容", c.ClipOn, v => { SetClips(v); ShowSettings(); }, "文字和图片会排在暂存的「剪贴板」里，点一下就能再复制。只存在这台电脑上。");
            if (!c.ClipOn) return;
            Toggle(g, "也收图片", !c.NoClipPics, v => { c.NoClipPics = !v; Store.Save(); ShowSettings(); });
            Choice(g, "最多留下", new[] { "50 条", "100 条", "200 条" }, Array.IndexOf(ClipSizes, c.ClipMax), k => { ClipStore.Limit(ClipSizes[k]); ShowSettings(); });
        }
    }
}
