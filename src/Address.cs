using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace EdgeDock
{
    // The line above an open folder: a path typed or pasted here leads straight to it, anything else is looked for in this folder.
    public partial class PanelWindow
    {
        TextBox addrInput; string addrText = "", addrPlace; UIElement addrPage; ScrollViewer addrList; StackPanel addrRows; int addrRun, addrHit; string addrFor;
        readonly List<Tuple<string, Border>> addrHits = new List<Tuple<string, Border>>();
        bool Addressing { get { return FolderOpen && addrInput != null && addrInput.IsKeyboardFocused; } }

        FrameworkElement AddressBar(string place, string dir)
        {
            if (addrPlace != place) { addrPlace = place; addrText = ""; }
            var box = addrInput = new TextBox
            {
                Text = addrText, FontSize = 12.5 * Theme.FontScale, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Theme.Text, CaretBrush = Theme.Text,
                VerticalContentAlignment = VerticalAlignment.Center, MinHeight = 22, ContextMenu = null, MaxLength = 2000
            };
            var hint = Ui.Text(dir == null ? "输入路径，或搜这里的文件" : Ending(dir, 34), 12.5, Theme.Sub); hint.IsHitTestVisible = false; hint.Margin = new Thickness(4, 0, 0, 0);
            hint.Visibility = addrText.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            box.TextChanged += (s, e) => { wrote = DateTime.UtcNow; addrText = box.Text; addrHit = 0; hint.Visibility = addrText.Length == 0 ? Visibility.Visible : Visibility.Collapsed; Suggest(dir); };
            box.PreviewMouseLeftButtonDown += (s, e) => { if (!box.IsKeyboardFocused) { e.Handled = true; FocusAddress(dir); } };
            var enter = OnEnter(box, () => Jump(dir));
            box.PreviewKeyDown += (s, e) =>
            {
                var mod = Keyboard.Modifiers; wrote = DateTime.UtcNow;
                if (enter(e)) { }
                else if (e.Key == Key.Down || e.Key == Key.Up) { e.Handled = true; AddressPick(addrHit + (e.Key == Key.Down ? 1 : -1)); }
                else if (e.Key == Key.Escape) { e.Handled = true; if (addrText.Length > 0) box.Text = ""; else FocusFolder(); }
                else if (e.Key == Key.V && mod == ModifierKeys.Control) { e.Handled = true; PasteAddress(box); }
                else if ((e.Key == Key.C || e.Key == Key.X) && mod == ModifierKeys.Control) { e.Handled = true; if (box.SelectionLength > 0) TypeCopy(box, e.Key == Key.X); }
            };
            var field = new Grid(); field.Children.Add(box); field.Children.Add(hint);
            var glass = Ui.Glyph("\uE721", 12, Theme.Sub); glass.Margin = new Thickness(3, 0, 6, 0);
            var line = new DockPanel(); line.Children.Add(glass); line.Children.Add(field);
            var card = new Border { Background = Theme.Card, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(7, 4, 7, 4), Margin = new Thickness(14, 0, 14, 8), Child = line, Cursor = Cursors.IBeam };
            card.MouseLeftButtonDown += (s, e) => { e.Handled = true; FocusAddress(dir); };
            Ui.Tip(card, "输入或粘贴路径，回车跳转；也可以搜这个文件夹里的东西", PlacementMode.Bottom);
            return card;
        }

        // The end of a path says more than its beginning.
        static string Ending(string p, int max)
        {
            if (p.Length <= max) return p;
            int i = p.IndexOf('\\', p.Length - max);
            return "…" + (i < 0 ? p.Substring(p.Length - max) : p.Substring(i));
        }

        // What is found is shown in place of the folder.
        FrameworkElement AddressPage(FrameworkElement page)
        {
            addrPage = page; addrRows = new StackPanel { Margin = new Thickness(10, 0, 10, 10) }; addrHits.Clear();
            addrList = Scroll(addrRows, true); addrList.Visibility = Visibility.Collapsed;
            var g = new Grid(); g.Children.Add(page); g.Children.Add(addrList);
            return g;
        }

        void FocusAddress(string dir)
        {
            var box = addrInput;
            if (box.Text.Length == 0 && dir != null) box.Text = dir; // to be changed or typed over, as in Explorer
            box.SelectAll();
            FocusBox(box, () => FolderOpen && box == addrInput);
        }

        async void PasteAddress(TextBox box)
        {
            string t = await ClipData.GetText(hwnd);
            if (t == null) { FolderNote("剪贴板被占用，再试一次", 1800); return; }
            if (t.Length == 0 && ClipData.HasFiles) { var c = await ClipData.GetFiles(hwnd); if (c != null && c.Files.Length > 0) t = c.Files[0]; } // a copied file or folder: where it is
            if (t.Length == 0) { FolderNote(ClipData.HasPicture ? "剪贴板里是图片，不是路径" : "剪贴板里没有文字", 1800); return; }
            if (box != addrInput) return;
            box.SelectedText = Regex.Replace(t, @"[\r\n\t]+", " ").Trim(); box.CaretIndex = box.SelectionStart + box.SelectionLength;
        }

        // "E:\Games", with quotes, with slashes, %APPDATA%, file:///…; null when it is not a path at all.
        static string AsPath(string text, string dir)
        {
            string s = text.Trim().Trim('"', '“', '”', '\'').Trim();
            if (s.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) { Uri u; if (Uri.TryCreate(s, UriKind.Absolute, out u) && u.IsFile) s = u.LocalPath; }
            s = Environment.ExpandEnvironmentVariables(s).Replace('/', '\\');
            if (Regex.IsMatch(s, @"^[A-Za-z]:$")) s += "\\";
            if (s.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || s.IndexOfAny(new[] { '*', '?' }) >= 0) return null;
            if (Regex.IsMatch(s, @"^[A-Za-z]:\\|^\\\\[^\\]")) return s.Length > 3 ? s.TrimEnd('\\') + (text.TrimEnd().TrimEnd('"').EndsWith("\\") || text.TrimEnd().EndsWith("/") ? "\\" : "") : s;
            return dir != null && s.Contains("\\") && !s.Contains(":") ? Path.Combine(dir, s.TrimStart('\\')) : null;
        }

        class Found { public string Path, Note; public bool Folder; }

        async void Suggest(string dir)
        {
            int run = ++addrRun; string text = addrText.Trim(); var it = flyItem;
            if (text.Length == 0 || dir != null && Same(text, dir)) { addrHits.Clear(); addrRows.Children.Clear(); addrList.Visibility = Visibility.Collapsed; addrPage.Visibility = Visibility.Visible; return; }
            await Task.Delay(120);
            if (run != addrRun) return;
            var places = dir != null ? new[] { dir } : it.Items.ToArray();
            var found = await Task.Run(() => { try { return Seek(text, dir, places, () => run != addrRun); } catch (Exception e) { Util.Log(e); return new List<Found>(); } });
            if (run != addrRun || !FolderOpen) return;
            addrHits.Clear(); addrRows.Children.Clear(); addrFor = text;
            foreach (var x in found)
            {
                var f = x; var d = new DockPanel(); var img = Ui.Img(24); img.Margin = new Thickness(0, 0, 10, 0); Icons.Shell(img, f.Path); d.Children.Add(img);
                var two = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; two.Children.Add(Ui.Text(Util.FileTitle(f.Path), 12.5, Theme.Text));
                if (f.Note != null) two.Children.Add(Ui.Text(f.Note, 11, Theme.Sub));
                d.Children.Add(two);
                var b = Ui.Hoverable(d, 8); b.Padding = new Thickness(9, 5, 9, 6); int n = addrHits.Count;
                b.MouseLeave += (s, e) => { if (addrHit == n && addrHits.Count > n && addrHits[n].Item2 == b) b.Background = Theme.Active; };
                Ui.Tip(b, f.Path, PlacementMode.Bottom); Ui.Click(b, () => Visit(f.Path, true));
                addrHits.Add(Tuple.Create(f.Path, b)); addrRows.Children.Add(b);
            }
            if (found.Count == 0) Note(addrRows, AsPath(text, dir) != null ? "没有这个文件夹" : "这里没找到「" + (text.Length > 20 ? text.Substring(0, 20) + "…" : text) + "」");
            addrPage.Visibility = Visibility.Collapsed; addrList.Visibility = Visibility.Visible; addrList.ScrollToTop(); addrHit = 0; AddressPick(0);
        }

        static bool Shows(FileSystemInfo f) { return (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0; }

        static List<Found> Seek(string text, string dir, string[] places, Func<bool> stop)
        {
            var l = new List<Found>(); string path = AsPath(text, dir);
            if (path != null)
            {
                bool open = Directory.Exists(path);
                if (open || File.Exists(path)) l.Add(new Found { Path = path.Length > 3 ? path.TrimEnd('\\') : path, Note = open ? "回车打开这个文件夹" : "回车打开它所在的文件夹", Folder = open });
                // Folders that go on from here, or whose name begins as typed.
                string up = open && path.EndsWith("\\") ? path : Path.GetDirectoryName(path), part = open && path.EndsWith("\\") ? "" : Path.GetFileName(path);
                if (up != null && Directory.Exists(up))
                    try
                    {
                        l.AddRange(new DirectoryInfo(up).EnumerateDirectories().Where(f => Shows(f) && f.Name.StartsWith(part, StringComparison.OrdinalIgnoreCase) && !Same(f.FullName, path)).OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).Take(60).Select(f => new Found { Path = f.FullName, Folder = true }));
                    }
                    catch (UnauthorizedAccessException) { } catch (IOException) { }
                return l;
            }
            // By name: here first, then level by level further down, for at most two seconds.
            var clock = System.Diagnostics.Stopwatch.StartNew(); var words = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            Func<string, bool> fits = n => words.All(w => n.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
            var next = new Queue<Tuple<string, int>>(); string root = dir ?? "";
            if (dir != null) next.Enqueue(Tuple.Create(dir, 0));
            else foreach (string p in places) { if (fits(Util.FileTitle(p)) && (File.Exists(p) || Directory.Exists(p))) l.Add(new Found { Path = p, Folder = Directory.Exists(p) }); if (Directory.Exists(p)) next.Enqueue(Tuple.Create(p, 1)); }
            while (next.Count > 0 && l.Count < 80 && clock.ElapsedMilliseconds < 2000 && !stop())
            {
                var at = next.Dequeue();
                try
                {
                    foreach (var f in new DirectoryInfo(at.Item1).EnumerateFileSystemInfos())
                    {
                        if (!Shows(f)) continue;
                        bool folder = (f.Attributes & FileAttributes.Directory) != 0;
                        if (fits(f.Name)) l.Add(new Found { Path = f.FullName, Folder = folder, Note = at.Item2 == 0 ? null : Ending(root.Length > 0 && at.Item1.Length > root.Length ? at.Item1.Substring(root.TrimEnd('\\').Length + 1) : at.Item1, 40) });
                        if (folder && at.Item2 < 6 && (f.Attributes & FileAttributes.ReparsePoint) == 0) next.Enqueue(Tuple.Create(f.FullName, at.Item2 + 1));
                        if (l.Count >= 80 || clock.ElapsedMilliseconds > 2000 || stop()) break;
                    }
                }
                catch (UnauthorizedAccessException) { } catch (IOException) { } catch (ArgumentException) { }
            }
            return l.OrderBy(f => f.Folder ? 0 : 1).ToList(); // keeps the order otherwise: what is nearer comes first
        }

        void AddressPick(int i)
        {
            if (addrHits.Count == 0) return;
            if (addrHit < addrHits.Count) addrHits[addrHit].Item2.Background = Brushes.Transparent;
            addrHit = Math.Max(0, Math.Min(addrHits.Count - 1, i));
            addrHits[addrHit].Item2.Background = Theme.Active;
            if (i != 0) addrHits[addrHit].Item2.BringIntoView();
        }

        // Enter: a path that exists wins, even when the list is not there yet.
        async void Jump(string dir)
        {
            string text = addrText.Trim(); if (text.Length == 0) return;
            if (dir != null && Same(text, dir)) { addrInput.Text = ""; FocusFolder(); return; }
            string path = AsPath(text, dir);
            if (addrFor == text && addrHit > 0 && addrHit < addrHits.Count) { Visit(addrHits[addrHit].Item1, true); return; }
            if (path != null)
            {
                bool there = await Task.Run(() => File.Exists(path) || Directory.Exists(path)); // a network drive may take its time
                if (addrText.Trim() != text) return;
                if (there) Visit(path, false); else FolderNote("找不到这个文件夹", 2200);
                return;
            }
            for (int i = 0; i < 60 && addrFor != text; i++) { await Task.Delay(50); if (!FolderOpen || addrText.Trim() != text) return; } // still looking
            if (addrFor == text && addrHits.Count > 0) Visit(addrHits[0].Item1, true);
        }

        // A folder is opened; for a file, the folder it is in, with the file marked. One chosen from what was found by name is meant itself.
        void Visit(string path, bool chosen)
        {
            if (Directory.Exists(path)) { addrText = ""; Go(path.Length > 3 ? path.TrimEnd('\\') : path); FocusFolder(); return; }
            if (!File.Exists(path)) { FolderNote("它已经不在了", 1800); return; }
            string up = Path.GetDirectoryName(path); addrText = ""; Go(up); FocusFolder();
            picked.Clear(); picked.Add(path); ShowPicks();
            Dispatcher.BeginInvoke(new Action(() => { var b = Tiles.FirstOrDefault(t => Same((string)t.Tag, path)); if (b != null) b.BringIntoView(); }), System.Windows.Threading.DispatcherPriority.Background);
        }
    }
}
