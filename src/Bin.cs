using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace EdgeDock
{
    // The recycle bin of Windows at the end of the shelf: opens it, empties it, and takes files that are let go on it.
    public partial class PanelWindow
    {
        [StructLayout(LayoutKind.Sequential)] struct BININFO { public int size; public long bytes, count; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string root, ref BININFO i);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr h, string root, int flags);

        const string BinPart = "bin"; Image binFace; TextBlock binTip; long binCount = -1; DateTime binRead;

        // A drive of its own may be slow to answer, so it is never waited for.
        static long BinCount() { var i = new BININFO(); i.size = IntPtr.Size == 8 ? 24 : 20; return SHQueryRecycleBin(null, ref i) == 0 ? i.count : 0; }
        // Drawn here, to go with the folders above it: a bin with a lid, and paper looking out when something is in it.
        internal static ImageSource BinPicture(bool full)
        {
            Func<string, Color> c = s => (Color)ColorConverter.ConvertFromString(s); Func<string, string, Brush> down = (a, b) => new LinearGradientBrush(c(a), c(b), 90);
            Func<string, Geometry> g = Geometry.Parse; var d = new DrawingGroup();
            using (var x = d.Open())
            {
                x.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 36, 36));
                if (full)
                {
                    x.PushTransform(new RotateTransform(-9, 14, 10)); x.DrawRoundedRectangle(down("#FFFFFF", "#F1EEE8"), null, new Rect(9.5, 2.5, 10, 14), 1.8, 1.8); x.DrawRoundedRectangle(new SolidColorBrush(c("#D5D0C6")), null, new Rect(11.8, 5.6, 5.4, 1.3), 0.6, 0.6); x.Pop();
                    x.PushTransform(new RotateTransform(10, 22, 10)); x.DrawRoundedRectangle(down("#FFB27A", "#F58F4E"), null, new Rect(17.5, 4, 9, 12), 1.8, 1.8); x.Pop();
                }
                else x.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(c("#74838F")), 1.9), new Rect(14, 3.6, 8, 5.4), 2.2, 2.2);
                x.DrawGeometry(down("#A9B7C1", "#7B8B97"), null, g("M7.6,11 L28.4,11 L26.7,29.6 C26.5,31.7 25,33 22.9,33 L13.1,33 C11,33 9.5,31.7 9.3,29.6 Z"));
                x.DrawGeometry(new LinearGradientBrush(Color.FromArgb(70, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 0), null, g("M7.6,11 L17,11 L16,33 L13.1,33 C11,33 9.5,31.7 9.3,29.6 Z"));
                var line = new Pen(new SolidColorBrush(Color.FromArgb(225, 255, 255, 255)), 1.9) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                x.DrawLine(line, new Point(14, 17), new Point(14.6, 27.4)); x.DrawLine(line, new Point(18, 17), new Point(18, 27.4)); x.DrawLine(line, new Point(22, 17), new Point(21.4, 27.4));
                x.DrawRoundedRectangle(down("#94A3AE", "#81909C"), null, new Rect(5, 8.2, 26, 4.2), 2.1, 2.1);
            }
            var p = new DrawingImage(d); p.Freeze(); return p;
        }

        void ReadBin(bool now = false)
        {
            if (binFace == null || !now && (DateTime.UtcNow - binRead).TotalSeconds < 5) return; binRead = DateTime.UtcNow;
                        Task.Run(() =>
            {
                try
                {
                    long n = BinCount();
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        bool was = binCount > 0; binCount = n; if (binFace == null) return;
                        if (was != n > 0) binFace.Source = BinPicture(n > 0); if (binTip != null) binTip.Text = n > 0 ? "回收站 · " + n + " 项" : "回收站 · 空的";
                    }));
                }
                catch (Exception e) { Util.Log(e); }
            });
        }

        void AddBin()
        {
            binFace = null; binTip = null; if (Store.C.Hidden.Contains(BinPart)) return;
            double size = ShelfPx - 1; binFace = new Image { Width = size, Height = size, Stretch = Stretch.Uniform, Source = BinPicture(binCount > 0), HorizontalAlignment = HorizontalAlignment.Center }; UIElement view = binFace;
            if (Board) { var side = new StackPanel { Orientation = Orientation.Horizontal }; var name = Ui.Text("回收站", 12.5, Theme.Text); name.Margin = new Thickness(9, 0, 0, 0); side.Children.Add(view); side.Children.Add(name); view = side; }
            else if (Labelled) { var two = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; var label = Ui.Text("回收站", 10.5, Theme.Text); label.HorizontalAlignment = HorizontalAlignment.Center; label.Margin = new Thickness(0, 4, 0, 0); two.Children.Add(view); two.Children.Add(label); view = two; }
            var b = Ui.Hoverable(view, 12); bool named = Labelled; b.Width = Board ? double.NaN : Slender ? Math.Min(ShelfWide, RailItem - 4) : Math.Max(Deck && named ? 60 : named ? 66 : 54, Math.Min(62, size + 11)); b.Height = Board ? 44 : ShelfTall(size + 1); b.Margin = ShelfOut; b.Tag = BinPart; if (Board) b.Padding = new Thickness(8, 0, 12, 0);
            Ui.Tip(b, "回收站", PlacementMode.Right); binTip = (TextBlock)((ToolTip)b.ToolTip).Content;
            Draggable(b, BinPart, () => new DataObject(BinFormat, "1"), DragDropEffects.Link, OpenBin); var m = Menu(); b.ContextMenu = m;
            m.Items.Add(Ui.Item("打开", OpenBin)); var clear = Ui.Item("清空回收站…", EmptyBin); m.Items.Add(clear); m.Items.Add(new Separator()); m.Items.Add(Ui.Item("不在这里显示", () => { Store.C.Hidden.Add(BinPart); Store.Save(); RebuildRail(); Toast("可以在设置的「显示内容」里重新打开"); }));
            m.Opened += (s, e) => { clear.IsEnabled = binCount != 0; ReadBin(true); };
            b.AllowDrop = true;
            b.DragOver += (s, e) =>
            {
                if (dragItem is ShelfItem || !e.Data.GetDataPresent(DataFormats.FileDrop)) return; // something of the shelf is only being sorted
                e.Handled = true; e.Effects = (e.AllowedEffects & DragDropEffects.Move) != 0 ? DragDropEffects.Move : e.AllowedEffects & DragDropEffects.Copy;
                if (b.Background != Theme.Active) { b.Background = Theme.Active; Toast("松手，移到回收站"); }
            };
            b.DragLeave += (s, e) => b.Background = Brushes.Transparent;
            b.Drop += (s, e) =>
            {
                b.Background = Brushes.Transparent; if (dragItem is ShelfItem) return; var files = e.Data.GetData(DataFormats.FileDrop) as string[]; if (files == null) return;
                e.Handled = true; e.Effects = DragDropEffects.None; // done here; whoever gave them has nothing left to do
                files = files.Where(Exists).ToArray(); if (files.Length == 0) return;
                Task.Run(() => { ToBin(files); Dispatcher.BeginInvoke(new Action(() => { ReadBin(true); if (flyItem != null && flyShown && !settingsOpen && !stashOpen && skinFor == null) ShowFlyout(flyItem); })); });
            };
            if (Lies) Lift(b); int at = Store.C.BinAt; rail.Children.Insert(at < 0 || Store.C.Shelf.Count == 0 ? rail.Children.Count : Math.Min(at, rail.Children.Count), b); ReadBin(true);
        }
        // Windows asks by itself when something is too large for the bin and would be gone for good.
        static void ToBin(string[] files) { var o = new FILEOP { what = 3, from = string.Join("\0", files) + "\0\0", flags = 0x4050 }; int r = SHFileOperation(ref o); if (r != 0 && !o.aborted) Util.Log(new IOException("SHFileOperation " + r)); }
        void OpenBin() { Util.Start("explorer.exe", "shell:RecycleBinFolder"); Leave(); }
        // Windows asks before it does it. The question belongs to the panel and would go away with it, so the panel stays until it is answered.
        void EmptyBin() { var h = hwnd; Asking(() => SHEmptyRecycleBin(h, null, 0), () => ReadBin(true)); }
        void Asking(Action ask, Action then)
        {
            held++;
            Task.Run(() => { try { ask(); } catch (Exception e) { Util.Log(e); } finally { Dispatcher.BeginInvoke(new Action(() => { held--; outSince = null; then(); })); } });
        }
    }
}
