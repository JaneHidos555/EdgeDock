using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace EdgeDock
{
    public class AppUse { public string Key; public int Count; public long Last; }

    public class AppEntry
    {
        public string Name, Id;         // Id: name inside the shell's list of apps, or null for a shortcut from the desktop
        public string File;             // program or shortcut, when known
        public string Open { get { return Id != null ? "shell:AppsFolder\\" + Id : File; } }
        public string Low, Pinyin, Initials, Words, Exe; // what the search looks at
    }

    // Everything the start menu knows, plus what lies on the desktop.
    public static class Apps
    {
        public static List<AppEntry> All = new List<AppEntry>();
        static DateTime read; static Task<bool> busy;

        // True when the list has changed.
        public static Task<bool> Refresh()
        {
            if (busy != null && !busy.IsCompleted) return busy;
            if (All.Count > 0 && (DateTime.UtcNow - read).TotalSeconds < 30) return Task.FromResult(false);
            var done = new TaskCompletionSource<bool>();
            var t = new Thread(() =>
            {
                try
                {
                    var l = Read(); read = DateTime.UtcNow;
                    bool other = !l.Select(a => a.Open + a.Name).SequenceEqual(All.Select(a => a.Open + a.Name));
                    if (other) All = l;
                    done.SetResult(other);
                }
                catch (Exception e) { Util.Log(e); done.SetResult(false); }
            }) { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA); t.Start();
            return busy = done.Task;
        }

        static readonly Regex Junk = new Regex(@"卸载|反安装|\buninstall|^uninst|^deactivate ", RegexOptions.IgnoreCase);
        static readonly Regex Tail = new Regex(@"( - 快捷方式| - Shortcut)( \(\d+\))?$");
        static readonly Regex Papers = new Regex(@"\.(txt|chm|pdf|html?|url|rtf|docx?)$|^https?:", RegexOptions.IgnoreCase);

#if WIN7
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FILEINFO { public IntPtr icon; public int index; public uint attr; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string type; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path, uint attr, ref FILEINFO i, int size, uint flags);
        // Windows keeps English file names for its own programs and shows them translated.
        static string Shown(string f)
        {
            var i = new FILEINFO();
            string s = SHGetFileInfo(f, 0, ref i, Marshal.SizeOf(typeof(FILEINFO)), 0x200) != IntPtr.Zero ? i.name : null;
            return string.IsNullOrEmpty(s) ? System.IO.Path.GetFileNameWithoutExtension(f) : s;
        }
        static IEnumerable<string> Links(string dir)
        {
            var r = new List<string>();
            try { r.AddRange(Directory.GetFiles(dir, "*.lnk")); foreach (string d in Directory.GetDirectories(dir)) r.AddRange(Links(d)); }
            catch (UnauthorizedAccessException) { } catch (IOException) { } catch (ArgumentException) { }
            return r;
        }
#endif
        static List<AppEntry> Read()
        {
            var l = new List<AppEntry>(); var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
#if WIN7
            // No common list of apps there: the shortcuts of the start menu are the list.
            dynamic links = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            foreach (var m in new[] { Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.CommonStartMenu })
                foreach (string f in Links(Environment.GetFolderPath(m)))
                {
                    string name = Tail.Replace(Shown(f), ""), to = "";
                    try { to = (string)links.CreateShortcut(f).TargetPath ?? ""; } catch (COMException) { }
                    if (Junk.IsMatch(name) || Papers.IsMatch(to) || Directory.Exists(to) || !names.Add(name)) continue;
                    l.Add(new AppEntry { Name = name, File = f });
                }
#else
            foreach (dynamic i in shell.NameSpace("shell:AppsFolder").Items())
            {
                string name = Tail.Replace((string)i.Name, ""), id = i.Path;
                if (Junk.IsMatch(name) || Papers.IsMatch(id) || !names.Add(name)) continue;
                l.Add(new AppEntry { Name = name, Id = id, File = PathOf(id) });
            }
#endif
            foreach (var d in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory })
            {
                string dir = Environment.GetFolderPath(d);
                if (!Directory.Exists(dir)) continue;
                foreach (string f in Directory.GetFiles(dir))
                {
                    string ext = System.IO.Path.GetExtension(f).ToLowerInvariant();
                    if (ext != ".lnk" && ext != ".url" && ext != ".exe") continue;
                    string name = Tail.Replace(System.IO.Path.GetFileNameWithoutExtension(f), "");
                    if (Junk.IsMatch(name) || !names.Add(name)) continue;
                    l.Add(new AppEntry { Name = name, File = f });
                }
            }
            Pinyin.Fill(l);
            return l.OrderBy(a => char.IsLetter(a.Pinyin.FirstOrDefault()) ? 0 : 1).ThenBy(a => a.Pinyin, StringComparer.OrdinalIgnoreCase).ToList();
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);
        static string PathOf(string id)
        {
            var m = Regex.Match(id, @"^(\{[0-9A-Fa-f-]{36}\})(\\.+)$");
            if (m.Success)
            {
                IntPtr p;
                if (SHGetKnownFolderPath(new Guid(m.Groups[1].Value), 0, IntPtr.Zero, out p) != 0) return null;
                id = Marshal.PtrToStringUni(p) + m.Groups[2].Value; Marshal.FreeCoTaskMem(p);
            }
            return id.Length > 3 && id[1] == ':' && System.IO.File.Exists(id) ? id : null;
        }

        // Short names people use that are not in the name itself.
        static readonly Dictionary<string, string> Known = new Dictionary<string, string> { { "ps", "photoshop" }, { "pr", "premiere" }, { "ae", "aftereffects" }, { "ai", "illustrator" }, { "lr", "lightroom" }, { "au", "audition" }, { "ppt", "powerpoint" }, { "vs", "visualstudio" }, { "vsc", "visualstudiocode" }, { "vscode", "visualstudiocode" }, { "lol", "英雄联盟" }, { "wyy", "网易云音乐" }, { "vx", "微信" } };

        // Smaller is better, -1 is no match.
        public static int Rank(AppEntry a, string q)
        {
            if (a.Low == q) return 0;
            string full; if (Known.TryGetValue(q, out full) && a.Low.Contains(full)) return 0;
            if (a.Low.StartsWith(q, StringComparison.Ordinal)) return 1;
            if (a.Initials == q) return 2;
            if (a.Pinyin.StartsWith(q, StringComparison.Ordinal) || a.Initials.StartsWith(q, StringComparison.Ordinal)) return 3;
            if (a.Words.Contains(" " + q)) return 4;
            if (a.Exe.StartsWith(q, StringComparison.Ordinal)) return 5;
            if (a.Low.Contains(q)) return 6;
            if (q.Length < 2) return -1;
            if (a.Initials.Contains(q) || a.Pinyin.Contains(q)) return 7;
            foreach (string w in a.Words.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) // "ps" finds Photoshop
            {
                if (w[0] != q[0]) continue;
                int n = 0; foreach (char c in w) if (n < q.Length && c == q[n]) n++;
                if (n == q.Length) return 8;
            }
            return -1;
        }

        public static List<AppEntry> Find(string text)
        {
            string q = Regex.Replace(text.ToLowerInvariant(), @"[\s'’]+", "");
            if (q.Length == 0) return new List<AppEntry>();
            return All.Select(a => new { a, r = Rank(a, q), u = UseOf(a) }).Where(x => x.r >= 0)
                .OrderBy(x => x.r - (x.u == null ? 0 : Math.Min(3, x.u.Count))).ThenByDescending(x => x.u == null ? 0 : x.u.Count).ThenBy(x => x.a.Name.Length)
                .Select(x => x.a).Take(30).ToList();
        }

        static AppUse UseOf(AppEntry a) { return Store.C.Uses.FirstOrDefault(u => u.Key == a.Open); }
        public static void Used(AppEntry a)
        {
            var u = UseOf(a);
            if (u == null) Store.C.Uses.Add(u = new AppUse { Key = a.Open });
            u.Count++; u.Last = DateTime.Now.Ticks;
            Store.C.Uses = Store.C.Uses.OrderByDescending(x => x.Last).Take(60).ToList();
            Store.Save();
        }
        public static List<AppEntry> Recent(int n)
        {
            return Store.C.Uses.OrderByDescending(u => u.Last).Select(u => All.FirstOrDefault(a => a.Open == u.Key)).Where(a => a != null).Take(n).ToList();
        }
    }

    // Windows 10 (1903) and later bring the tables along; without them only the names themselves are searched.
    static class Pinyin
    {
#if WIN7
        // The table comes with the program; every line is a reading and the characters read that way.
        static readonly Dictionary<char, string> table = Table();
        static Dictionary<char, string> Table()
        {
            var d = new Dictionary<char, string>();
            using (var r = new StreamReader(typeof(Pinyin).Assembly.GetManifestResourceStream("pinyin.txt"), Encoding.UTF8))
                for (string s = r.ReadLine(); s != null; s = r.ReadLine())
                {
                    int n = 0; while (n < s.Length && s[n] < 128) n++;
                    string k = s.Substring(0, n); for (; n < s.Length; n++) d[s[n]] = k;
                }
            return d;
        }
#else
        [DllImport("icu.dll", CharSet = CharSet.Unicode)] static extern IntPtr utrans_openU(string id, int idLength, int dir, IntPtr rules, int rulesLength, IntPtr parseError, ref int status);
        [DllImport("icu.dll", CharSet = CharSet.Unicode)] static extern void utrans_transUChars(IntPtr t, [In, Out] char[] text, ref int length, int capacity, int start, ref int limit, ref int status);
        [DllImport("icu.dll")] static extern void utrans_close(IntPtr t);
#endif

        public static void Fill(List<AppEntry> l)
        {
#if !WIN7
            IntPtr t = IntPtr.Zero; int status = 0;
            try { t = utrans_openU("Han-Latin; Latin-ASCII", -1, 0, IntPtr.Zero, 0, IntPtr.Zero, ref status); } catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
#endif
            foreach (var a in l)
            {
                a.Low = Regex.Replace(a.Name.ToLowerInvariant(), @"\s+", "");
                a.Exe = a.File == null ? "" : System.IO.Path.GetFileNameWithoutExtension(a.File).ToLowerInvariant();
                string s = a.Name.Replace("音乐", "音月").Replace("银行", "银航").Replace("重庆", "虫庆"); // read differently in these words
                // Every Chinese character becomes a word of its own; so does every part of CamelCase.
                s = Regex.Replace(s, @"([\u3400-\u9FFF])", " $1 ");
#if WIN7
                string y; s = string.Concat(s.Select(c => table.TryGetValue(c, out y) ? y : c.ToString()));
#else
                if (t != IntPtr.Zero && Regex.IsMatch(s, @"[\u3400-\u9FFF]"))
                {
                    var buf = new char[s.Length * 8 + 64]; s.CopyTo(0, buf, 0, s.Length);
                    int n = s.Length, end = n; status = 0;
                    utrans_transUChars(t, buf, ref n, buf.Length, 0, ref end, ref status);
                    if (status <= 0) s = new string(buf, 0, n);
                }
#endif
                s = Regex.Replace(s, @"(?<=[a-z])(?=[A-Z])|[^\p{L}\p{Nd}]+", " ").ToLowerInvariant();
                var w = s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                a.Words = " " + string.Join(" ", w); a.Pinyin = string.Concat(w); a.Initials = string.Concat(w.Select(x => x[0]));
            }
#if !WIN7
            if (t != IntPtr.Zero) utrans_close(t);
#endif
        }
    }

    public partial class PanelWindow
    {
        bool launchOpen; TextBox launchInput; string query = ""; ScrollViewer launchScroll; StackPanel launchBody;
        readonly List<Tuple<AppEntry, Border>> hits = new List<Tuple<AppEntry, Border>>(); int hit;

        FrameworkElement LaunchIcon()
        {
            var face = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(12), Child = Ui.Glyph("\uE721", 19, Theme.Text) };
            var b = Ui.Hoverable(face, 12);
            b.Width = b.Height = 44; b.Margin = new Thickness(0, 0, 0, 4);
            Ui.Tip(b, "启动台：搜索并打开应用" + (Store.C.AppKey != 0 && AppKeyWorks ? "（" + KeyName(Store.C.AppMods, Store.C.AppKey) + "）" : ""), PlacementMode.Right);
            Ui.Click(b, () => { if (launchOpen) CloseFlyout(); else ShowLauncher(); });
            return b;
        }

        // From the shortcut: straight to typing, wherever the panel is.
        void Launch()
        {
            if (shown && launchOpen) { if (hold == 0) HidePanel(); return; }
            if (!shown)
            {
                Native.POINT c; Native.GetCursorPos(out c);
                ShowPanel(WF.Screen.FromPoint(new System.Drawing.Point(c.X, c.Y)));
                entered = false;
            }
            ShowLauncher();
        }

        async void ShowLauncher()
        {
            bool opening = flyout.Visibility != Visibility.Visible;
            if (!launchOpen) query = "";
            launchOpen = true; settingsOpen = stashOpen = centerOpen = false; flyItem = skinFor = null;

            var head = new DockPanel { Margin = new Thickness(18, 14, 12, 8) };
            var close = Ui.Button("\uE711", "关闭", CloseFlyout, 30, 12); DockPanel.SetDock(close, Dock.Right);
            head.Children.Add(close); head.Children.Add(Ui.Text("启动台", 15, Theme.Text, true));

            var box = launchInput = new TextBox
            {
                Text = query, FontSize = 14 * Theme.FontScale, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Theme.Text, CaretBrush = Theme.Text,
                VerticalContentAlignment = VerticalAlignment.Center, MinHeight = 26, ContextMenu = null, MaxLength = 60
            };
            InputMethod.SetPreferredImeConversionMode(box, ImeConversionModeValues.Alphanumeric); // letters are enough for Chinese names too
            var hint = Ui.Text("搜应用，拼音或首字母也行", 13.5, Theme.Sub); hint.IsHitTestVisible = false; hint.Margin = new Thickness(4, 0, 0, 0);
            hint.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            box.TextChanged += (s, e) => { wrote = DateTime.UtcNow; query = box.Text; hint.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed; FillApps(); };
            box.PreviewMouseLeftButtonDown += (s, e) => FocusLauncher();
            box.PreviewKeyDown += (s, e) =>
            {
                wrote = DateTime.UtcNow;
                if (e.Key == Key.Enter || e.Key == Key.ImeProcessed && e.ImeProcessedKey == Key.Enter) { e.Handled = true; if (hits.Count > 0 && query.Trim().Length > 0) OpenApp(hits[hit].Item1); }
                else if (e.Key == Key.Down || e.Key == Key.Up) { e.Handled = true; if (query.Trim().Length > 0) Select(hit + (e.Key == Key.Down ? 1 : -1)); }
                else if (e.Key == Key.Escape) { e.Handled = true; if (query.Length > 0) box.Text = ""; else Leave(); }
                else if ((e.Key == Key.C || e.Key == Key.X) && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; if (box.SelectionLength > 0) TypeCopy(box, e.Key == Key.X); }
            };
            var field = new Grid(); field.Children.Add(box); field.Children.Add(hint);
            var glass = Ui.Glyph("\uE721", 14, Theme.Sub); glass.Margin = new Thickness(4, 0, 8, 0);
            var line = new DockPanel(); line.Children.Add(glass); line.Children.Add(field);
            var card = new Border { Background = Theme.Card, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(14, 0, 14, 8), Child = line };
            card.MouseLeftButtonDown += (s, e) => { e.Handled = true; FocusLauncher(); };

            launchBody = new StackPanel { Margin = new Thickness(14, 0, 14, 14) };
            var all = new DockPanel();
            DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(card, Dock.Top); all.Children.Add(head); all.Children.Add(card);
            launchScroll = Scroll(launchBody, true); launchScroll.ScrollChanged += (s, e) => LoadSeen(e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0); all.Children.Add(launchScroll);
            OpenFlyout(all, opening);
            FocusLauncher();
            if (slideClock == null && offset == 0) FillApps(); // otherwise once the panel stands still
            if (await Apps.Refresh() && launchOpen && slideClock == null && offset == 0) FillApps();
        }
        void FocusLauncher() { var box = launchInput; FocusBox(box, () => launchOpen && box == launchInput); }

        void FillApps()
        {
            var body = launchBody; body.Children.Clear(); hits.Clear(); unseen.Clear(); hit = 0; launchScroll.ScrollToTop();
            string q = query.Trim();
            if (q.Length > 0)
            {
                var rows = new StackPanel { Margin = new Thickness(3) };
                foreach (var a in Apps.Find(q)) rows.Children.Add(AppView(a, true));
                if (hits.Count > 0) body.Children.Add(Plate(rows));
                else Note(body, Apps.All.Count == 0 ? "正在读取应用…" : "没找到「" + q + "」");
                Select(0); return;
            }
            if (Apps.All.Count == 0) { Note(body, "正在读取应用…"); return; }
            var recent = Apps.Recent(8);
            if (recent.Count > 0) { Label(body, "最近打开"); var w = new WrapPanel(); foreach (var a in recent) w.Children.Add(AppView(a, false)); body.Children.Add(Plate(w)); }
            Label(body, "全部应用"); var rest = new WrapPanel(); body.Children.Add(Plate(rest));
            var list = Apps.All; int next = 0; Action more = null;
            more = () =>
            {
                if (!launchOpen || !launchBody.IsAncestorOf(rest)) return;
                foreach (var a in list.Skip(next).Take(next == 0 ? 28 : 12)) rest.Children.Add(AppView(a, false));
                next = rest.Children.Count;
                if (next < list.Count) Dispatcher.BeginInvoke(more, DispatcherPriority.Background);
            };
            more();
        }
        // Pictures only for what is on the screen or close to it: there may be hundreds of programs.
        readonly List<Tuple<FrameworkElement, Image, string>> unseen = new List<Tuple<FrameworkElement, Image, string>>(); double seenAt;
        void LoadSeen(bool now)
        {
            double top = launchScroll.VerticalOffset;
            if (unseen.Count == 0 || !now && Math.Abs(top - seenAt) < 60) return;
            seenAt = top;
            foreach (var x in unseen.ToArray())
            {
                if (!launchBody.IsAncestorOf(x.Item1)) continue;
                double y = x.Item1.TranslatePoint(new Point(), launchBody).Y - top;
                if (y < -250 || y > launchScroll.ViewportHeight + 250) continue;
                Icons.Shell(x.Item2, x.Item3, 80); unseen.Remove(x);
            }
        }
        static Border Plate(UIElement e) { return new Border { Background = Theme.Card, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Child = e }; }
        static void Label(Panel p, string t) { var x = Ui.Text(t, 12, Theme.Sub, true); x.Margin = new Thickness(5, 8, 0, 6); p.Children.Add(x); }
        static void Note(Panel p, string t) { var x = Ui.Text(t, 13, Theme.Sub); x.HorizontalAlignment = HorizontalAlignment.Center; x.Margin = new Thickness(0, 40, 0, 0); p.Children.Add(x); }

        Border AppView(AppEntry a, bool row)
        {
            var img = Ui.Img(row ? 28 : 40); if (row) Icons.Shell(img, a.Open, 80);
            var name = Ui.Text(a.Name, row ? 13.5 : 11.5, Theme.Text); Border b;
            if (row)
            {
                var d = new DockPanel(); img.Margin = new Thickness(0, 0, 11, 0); d.Children.Add(img); d.Children.Add(name);
                b = Ui.Hoverable(d, 10); b.Padding = new Thickness(9, 7, 9, 7);
                int n = hits.Count; hits.Add(Tuple.Create(a, b));
                b.MouseLeave += (s, e) => { if (hit == n) b.Background = Theme.Active; };
            }
            else
            {
                var p = new StackPanel(); img.Margin = new Thickness(0, 0, 0, 5);
                name.TextWrapping = TextWrapping.Wrap; name.TextAlignment = TextAlignment.Center; name.MaxHeight = 32 * Theme.FontScale;
                p.Children.Add(img); p.Children.Add(name);
                b = Ui.Hoverable(p, 12); b.Width = 84; b.Height = 60 + 32 * Theme.FontScale; b.Padding = new Thickness(4, 8, 4, 2);
                b.CacheMode = new BitmapCache { RenderAtScale = K, SnapsToDevicePixels = true };
                Ui.Tip(b, a.Name, PlacementMode.Bottom); unseen.Add(Tuple.Create((FrameworkElement)b, img, a.Open));
            }
            Ui.Click(b, () => OpenApp(a));
            var m = Menu();
            m.Items.Add(Ui.Item("打开", () => OpenApp(a)));
            m.Items.Add(Ui.Item("固定到面板", () =>
            {
                var i = new AppItem { Name = a.Name, Path = a.File, Exe = a.File, Aumid = a.File == null ? a.Id : null };
                if (a.File != null && a.File.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) i = Util.AppFromFile(a.File) ?? i;
                if (Store.C.Apps.Any(x => x.Key == i.Key)) return;
                Store.C.Apps.Add(i); Store.Save(); RebuildGrid();
            }));
            if (a.File != null) m.Items.Add(Ui.Item("打开所在位置", () => Reveal(a.File)));
            b.ContextMenu = m;
            return b;
        }

        void Select(int i)
        {
            if (hits.Count == 0) return;
            hits[hit].Item2.Background = Brushes.Transparent;
            hit = Math.Max(0, Math.Min(hits.Count - 1, i));
            var b = hits[hit].Item2; b.Background = Theme.Active;
            if (i != 0) b.BringIntoView();
        }

        void OpenApp(AppEntry a) { Apps.Used(a); Util.Start(a.Open); Leave(); if (shown && launchOpen) launchInput.Text = ""; }
    }
}
