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
        public string To = "";          // what a shortcut leads to
        public bool Disk, Folder;       // a file or folder that was found, no program
        public int Kind { get { int k; return Store.C.AppKinds.TryGetValue(Open, out k) && (k < Apps.Kinds.Length || Store.C.AppGroups.Any(g => g.Id == k)) ? k : Sort; } }
        public int Sort;                // where it belongs by itself: Apps.Kinds
        public string Open { get { return Id != null ? "shell:AppsFolder\\" + Id : File; } }
        public string Low, Pinyin, Initials, Words, Exe; // what the search looks at
    }

    // Everything the start menu knows, plus what lies on the desktop.
    public static class Apps
    {
        public static List<AppEntry> All = new List<AppEntry>();
        static DateTime read; static Task<bool> busy;

        // Something installed or removed changes the start menu or the desktop: then the list is read anew at once, and once more a little
        // later, since Windows itself takes a while to notice. The panel hears of it when it is another one.
        public static Action Changed; static readonly List<FileSystemWatcher> watch = new List<FileSystemWatcher>(); static int wave; static bool watching;
        static void Watch()
        {
            if (watching) return; watching = true;
            foreach (var f in new[] { Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.CommonStartMenu, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory })
                try
                {
                    string dir = Environment.GetFolderPath(f); if (!Directory.Exists(dir)) continue; bool menu = f == Environment.SpecialFolder.StartMenu || f == Environment.SpecialFolder.CommonStartMenu;
                    var w = new FileSystemWatcher(dir) { IncludeSubdirectories = menu, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName };
                    FileSystemEventHandler hit = (s, e) => { if (menu || Regex.IsMatch(e.Name ?? "", @"\.(lnk|url|exe)$", RegexOptions.IgnoreCase)) Touched(); };
                    w.Created += hit; w.Deleted += hit; w.Renamed += (s, e) => Touched(); w.EnableRaisingEvents = true; watch.Add(w);
                }
                catch (Exception e) { Util.Log(e); }
        }
        static void Touched()
        {
            int mine = Interlocked.Increment(ref wave);
            Task.Run(async () => { foreach (int ms in new[] { 600, 4000 }) { await Task.Delay(ms); if (mine != wave) return; read = DateTime.MinValue; if (await Refresh() && Changed != null) Changed(); } });
        }
        // What a shortcut leads to is no longer there. Only said of the disks that are built in: one that is unplugged comes back.
        internal static bool Gone(string p)
        {
            if (string.IsNullOrEmpty(p) || p.Length < 4 || !char.IsLetter(p[0]) || p[1] != ':' || p[2] != '\\' || p.IndexOf("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase) >= 0 || System.IO.File.Exists(p) || Directory.Exists(p)) return false;
            try { var d = new DriveInfo(p.Substring(0, 1)); return d.IsReady && d.DriveType == DriveType.Fixed; } catch (Exception) { return false; }
        }

        internal static string Called(string f) { return Tail.Replace(System.IO.Path.GetFileNameWithoutExtension(f), ""); }
        public static async Task Anew() { if (busy != null && !busy.IsCompleted) await busy; read = DateTime.MinValue; await Refresh(); }

        // True when the list has changed.
        public static Task<bool> Refresh()
        {
            if (busy != null && !busy.IsCompleted) return busy; Watch();
            if (All.Count > 0 && (DateTime.UtcNow - read).TotalSeconds < 10) return Task.FromResult(false);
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

        public static readonly string[] Kinds = { "我的应用", "游戏", "Windows 自带", "附带小工具" };
        // As they stand in the launcher: the user's own ones right after the first.
        public static List<KeyValuePair<int, string>> AllKinds()
        {
            var l = new List<KeyValuePair<int, string>> { new KeyValuePair<int, string>(0, Kinds[0]) }; l.AddRange(Store.C.AppGroups.Select(g => new KeyValuePair<int, string>(g.Id, g.Name)));
            for (int k = 1; k < Kinds.Length; k++) l.Add(new KeyValuePair<int, string>(k, Kinds[k])); return l;
        }
        static readonly Regex Play = new Regex(@"^(steam|com\.epicgames\.launcher|uplay|origin2?|battlenet|goggalaxy)://|\\steamapps\\common\\|\\WeGameApps\\|\\Epic Games\\(?!Launcher)|\\Riot Games\\|\\XboxGames\\|\\GOG Games\\|\\(miHoYo|HoYoPlay|Genshin Impact|Star Rail|ZenlessZoneZero|Wuthering Waves)\\", RegexOptions.IgnoreCase);
        // Made by Microsoft but nothing that comes with Windows: people choose these.
        static readonly Regex Chosen = new Regex(@"^(Microsoft\.Todos|MSTeams|MicrosoftTeams|Microsoft\.Office|Microsoft\.OutlookForWindows|Microsoft\.MicrosoftOfficeHub|Microsoft\.VisualStudio|Microsoft\.PowerToys|Microsoft\.Whiteboard|Microsoft\.OneDrive|Microsoft\.PowerBI|Microsoft\.Copilot|Microsoft\.WindowsTerminal)", RegexOptions.IgnoreCase);
        // Set-up, help and maintenance programs that come along with others.
        static readonly Regex Side = new Regex(@"\b(setup|set-up|config|configuration|recovery|troubleshooter|selector|tester|wizard|updater?|help|readme|manuals?|docs|tutorials?|forum|system info|restore|back ?up manager|command prompt|activate|install additional|language preferences|safe mode)\b|帮助|手册|模块文档|命令行|许可证|首选项|配置工具|修复工具|诊断工具|使用说明|TAP virtual|\(x86\)$", RegexOptions.IgnoreCase);
        static readonly Regex Host = new Regex(@"\\(cmd|powershell|msiexec|rundll32|wscript|cscript|mshta|explorer)\.exe$", RegexOptions.IgnoreCase);
        static readonly string Win = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";

        static int SortOf(string name, string id, string file, string to)
        {
            id = id ?? ""; string t = !string.IsNullOrEmpty(to) ? to : file ?? "";
            if (Play.IsMatch(t) || Play.IsMatch(id)) return 1;
            if (id.StartsWith("Microsoft.Windows.", StringComparison.OrdinalIgnoreCase) && !id.Contains("_")) return 2;
            if (Regex.IsMatch(id, @"_(8wekyb3d8bbwe|cw5n1h2txyewy)!")) return Chosen.IsMatch(id) ? 0 : 2;
            if (Regex.IsMatch(t, @"\\(Internet Explorer|Windows Media Player|Windows NT\\Accessories|Windows Photo Viewer|Windows Defender|Windows Sidebar|DVD Maker|Windows Journal)\\", RegexOptions.IgnoreCase)) return 2;
            if (t.StartsWith(Win, StringComparison.OrdinalIgnoreCase))
                // Many programs start something of theirs by way of the command line.
                return Host.IsMatch(t) && (id.StartsWith("Menuinst.") || id.StartsWith("Microsoft.AutoGenerated") || id == "" && !Regex.IsMatch(name, @"windows|命令提示符|资源管理器", RegexOptions.IgnoreCase)) ? 3 : 2;
            if (Regex.IsMatch(t, @"\.(bat|cmd|xlsm?|msc|reg|vbs|ps1)$", RegexOptions.IgnoreCase) || Side.IsMatch(name)) return 3;
            return 0;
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
                    if (Junk.IsMatch(name) || Papers.IsMatch(to) || Directory.Exists(to) || Gone(to) || !names.Add(name)) continue;
                    l.Add(new AppEntry { Name = name, File = f, To = to, Sort = SortOf(name, null, f, to) });
                }
#else
            foreach (dynamic i in shell.NameSpace("shell:AppsFolder").Items())
            {
                string name = Tail.Replace((string)i.Name, ""), id = i.Path;
                string to = Target(i);
                // A web page kept as an app gives way to the program of the same name.
                int web = id.StartsWith("Chromium.") ? -1 : l.FindIndex(a => a.Id != null && a.Id.StartsWith("Chromium.") && string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
                if (web >= 0) { l.RemoveAt(web); names.Remove(name); }
                if (Junk.IsMatch(name) || Papers.IsMatch(id) || Papers.IsMatch(to) || to.Length > 3 && Directory.Exists(to) || Gone(to) || Gone(FullOf(id)) || !names.Add(name)) continue;
                string file = PathOf(id); l.Add(new AppEntry { Name = name, Id = id, File = file, To = to, Sort = SortOf(name, id, file, to) });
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
                    string to = ""; try { to = ext == ".url" ? Address(f) : ext == ".lnk" ? Target(shell.NameSpace(dir).ParseName(System.IO.Path.GetFileName(f))) : f; } catch (Exception e) { Util.Log(e); }
                    if (Gone(to)) { names.Remove(name); continue; }
                    int sort = SortOf(name, null, f, to); l.Add(new AppEntry { Name = name, File = f, To = to, Sort = sort == 3 ? 0 : sort }); // on the desktop it has been put on purpose
                }
            }
            foreach (string f in Store.C.OwnApps.ToArray()) // dragged in by hand
            {
                string ext = System.IO.Path.GetExtension(f).ToLowerInvariant(), name = Called(f); if (!System.IO.File.Exists(f) || !names.Add(name)) continue;
                string to = ""; try { to = ext == ".url" ? Address(f) : ext == ".lnk" ? Target(shell.NameSpace(System.IO.Path.GetDirectoryName(f)).ParseName(System.IO.Path.GetFileName(f))) : f; } catch (Exception e) { Util.Log(e); }
                int sort = SortOf(name, null, f, to); l.Add(new AppEntry { Name = name, File = f, To = to, Sort = sort == 1 ? 1 : 0 });
            }
            Pinyin.Fill(l);
            return l.OrderBy(a => char.IsLetter(a.Pinyin.FirstOrDefault()) ? 0 : 1).ThenBy(a => a.Pinyin, StringComparer.OrdinalIgnoreCase).ToList();
        }

        static string Target(dynamic item) { try { return item == null ? "" : item.ExtendedProperty("System.Link.TargetParsingPath") as string ?? ""; } catch (COMException) { return ""; } }
        static string Address(string url) { var m = Regex.Match(System.IO.File.ReadAllText(url), @"^\s*URL=(.+?)\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase); return m.Success ? m.Groups[1].Value : ""; }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);
        static string PathOf(string id) { id = FullOf(id); return id != null && id.Length > 3 && id[1] == ':' && System.IO.File.Exists(id) ? id : null; }
        static string FullOf(string id)
        {
            var m = Regex.Match(id, @"^(\{[0-9A-Fa-f-]{36}\})(\\.+)$");
            if (m.Success)
            {
                IntPtr p;
                if (SHGetKnownFolderPath(new Guid(m.Groups[1].Value), 0, IntPtr.Zero, out p) != 0) return null;
                id = Marshal.PtrToStringUni(p) + m.Groups[2].Value; Marshal.FreeCoTaskMem(p);
            }
            return id;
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
                .OrderBy(x => x.r - (x.u == null ? 0 : Math.Min(3, x.u.Count)) + (x.a.Kind == 2 || x.a.Kind == 3 ? 1.5 : 0)).ThenByDescending(x => x.u == null ? 0 : x.u.Count).ThenBy(x => x.a.Name.Length)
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

        // The first letter of how every common character is read, from U+4E00 on. Made once.
        static char[] first;
        public static char[] Letters()
        {
            if (first != null) return first; var r = new char[0x5200];
#if WIN7
            for (int i = 0; i < r.Length; i++) { string y; if (table.TryGetValue((char)(0x4E00 + i), out y) && y.Length > 0) r[i] = char.ToLowerInvariant(y[0]); }
#else
            IntPtr t = IntPtr.Zero; int status = 0;
            try { t = utrans_openU("Han-Latin; Latin-ASCII", -1, 0, IntPtr.Zero, 0, IntPtr.Zero, ref status); } catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
            if (t == IntPtr.Zero) return first = r;
            for (int at = 0; at < r.Length; at += 512)
            {
                int many = Math.Min(512, r.Length - at); string s = string.Join("|", Enumerable.Range(at, many).Select(i => ((char)(0x4E00 + i)).ToString()));
                var buf = new char[s.Length * 8 + 64]; s.CopyTo(0, buf, 0, s.Length); int n = s.Length, end = n; status = 0; utrans_transUChars(t, buf, ref n, buf.Length, 0, ref end, ref status); if (status > 0) continue;
                var w = new string(buf, 0, n).Split('|'); if (w.Length != many) continue;
                for (int i = 0; i < many; i++) { string y = w[i].Trim(); if (y.Length > 0 && y[0] < 128) r[at + i] = char.ToLowerInvariant(y[0]); }
            }
            utrans_close(t);
#endif
            return first = r;
        }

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
        readonly List<Tuple<AppEntry, Border>> hits = new List<Tuple<AppEntry, Border>>(); int hit, appKind;

        FrameworkElement LaunchIcon()
        {
            FrameworkElement face = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(12), Child = Ui.Glyph("\uE721", 19, Theme.Text) };
            var b = Ui.Hoverable(face, 12);
            b.Width = b.Height = 44; b.Margin = new Thickness(0, 0, 0, 4);
            Ui.Tip(b, "启动台：搜索应用和文件" + (Store.C.AppKey != 0 && AppKeyWorks ? "（" + KeyName(Store.C.AppMods, Store.C.AppKey) + "）" : ""), PlacementMode.Right);
            Ui.Click(b, () => { if (launchOpen) CloseFlyout(); else ShowLauncher(); });
            TakesApps(b, () => 0); b.DragOver += (s, e) => { if (AppFiles(e).Length > 0) Spring("launcher", () => { if (!launchOpen) ShowLauncher(); }); }; b.DragLeave += (s, e) => Spring(null, null); b.Drop += (s, e) => Spring(null, null);
            return b;
        }

        // From the shortcut: straight to typing, wherever the panel is.
        void Launch()
        {
            wasIn = false; if (shown && launchOpen) { if (hold == 0) HidePanel(); return; } if (alone) { entered = false; outSince = null; } // the mouse may be anywhere
            if (!shown)
            {
                Native.POINT c; Native.GetCursorPos(out c);
                ShowPanel(WF.Screen.FromPoint(new System.Drawing.Point(c.X, c.Y)));
                entered = false;
            }
            ShowLauncher();
        }

        // Enter in a search box. While letters are still being put together it is the input method that wants it: it writes them down as they are.
        // Some take the key although nothing is being written; then nothing changes, and it was meant for the box.
        static Func<KeyEventArgs, bool> OnEnter(TextBox box, Action go)
        {
            bool busy = false; DateTime ended = DateTime.MinValue;
            Action<TextCompositionEventArgs> look = e => { bool now = e.TextComposition != null && !string.IsNullOrEmpty(e.TextComposition.CompositionText); if (busy && !now) ended = DateTime.UtcNow; busy = now; };
            box.AddHandler(TextCompositionManager.PreviewTextInputStartEvent, new TextCompositionEventHandler((s, e) => look(e)), true);
            box.AddHandler(TextCompositionManager.PreviewTextInputUpdateEvent, new TextCompositionEventHandler((s, e) => look(e)), true);
            box.AddHandler(TextCompositionManager.PreviewTextInputEvent, new TextCompositionEventHandler((s, e) => { if (busy) ended = DateTime.UtcNow; busy = false; }), true);
            return e =>
            {
                if (e.Key == Key.Enter) { e.Handled = true; go(); return true; }
                if (e.Key != Key.ImeProcessed || e.ImeProcessedKey != Key.Enter) return false;
                if (busy || (DateTime.UtcNow - ended).TotalMilliseconds < 200) return true;
                string was = box.Text; DateTime then = ended; var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                t.Tick += (s, x) => { t.Stop(); if (!busy && ended == then && box.Text == was && box.IsKeyboardFocused) go(); }; t.Start(); return true;
            };
        }

        async void ShowLauncher()
        {
            bool opening = !flyShown;
            if (!launchOpen) query = "";
            Disk.Need(); launchOpen = true; settingsOpen = stashOpen = centerOpen = notesOpen = false; flyItem = skinFor = null;

            var head = new DockPanel { Margin = new Thickness(18, 14, 12, 8) };
            var close = Ui.Button("\uE711", "关闭", CloseFlyout, 30, 12); DockPanel.SetDock(close, Dock.Right);
            head.Children.Add(close); head.Children.Add(Ui.Text("启动台", 15, Theme.Text, true));

            var box = launchInput = new TextBox
            {
                Text = query, FontSize = 14 * Theme.FontScale, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Theme.Text, CaretBrush = Theme.Text,
                VerticalContentAlignment = VerticalAlignment.Center, MinHeight = 26, ContextMenu = null, MaxLength = 400
            };
            InputMethod.SetPreferredImeConversionMode(box, ImeConversionModeValues.Alphanumeric); // letters are enough for Chinese names too
            var hint = Ui.Text(Disk.On ? "搜应用和文件，拼音首字母也行" : "搜应用，拼音或首字母也行", 13.5, Theme.Sub); hint.IsHitTestVisible = false; hint.Margin = new Thickness(4, 0, 0, 0);
            hint.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            box.TextChanged += (s, e) => { wrote = DateTime.UtcNow; query = box.Text; hint.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed; FillApps(); };
            box.PreviewMouseLeftButtonDown += (s, e) => FocusLauncher();
            var enter = OnEnter(box, () => { if (hits.Count > 0 && query.Trim().Length > 0) OpenApp(hits[hit].Item1, true); else findWaits = query.Trim().Length > 0; });
            box.PreviewKeyDown += (s, e) =>
            {
                wrote = DateTime.UtcNow;
                if (enter(e)) { }
                else if (e.Key == Key.Down || e.Key == Key.Up) { e.Handled = true; if (query.Trim().Length > 0) Select(hit + (e.Key == Key.Down ? 1 : -1)); }
                else if (e.Key == Key.Escape) { e.Handled = true; if (query.Length > 0) box.Text = ""; else if (!pinned) HidePanel(); }
                else if ((e.Key == Key.C || e.Key == Key.X) && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; if (box.SelectionLength > 0) TypeCopy(box, e.Key == Key.X); }
            };
            var field = new Grid(); field.Children.Add(box); field.Children.Add(hint);
            var glass = Ui.Glyph("\uE721", 14, Theme.Sub); glass.Margin = new Thickness(4, 0, 8, 0);
            var line = new DockPanel(); line.Children.Add(glass); line.Children.Add(field);
            var card = new Border { Background = Theme.Card, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(14, 0, 14, 8), Child = line };
            card.MouseLeftButtonDown += (s, e) => { e.Handled = true; FocusLauncher(); };

            launchBody = new StackPanel { Margin = new Thickness(14, 0, 14, 14) };
            var all = new DockPanel { Background = Brushes.Transparent }; TakesApps(all, () => appKind);
            DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(card, Dock.Top); all.Children.Add(head); all.Children.Add(card);
            launchScroll = Scroll(launchBody, true); launchScroll.ScrollChanged += (s, e) => LoadSeen(e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0); all.Children.Add(launchScroll);
            OpenFlyout(all, opening);
            FocusLauncher();
            if (!moving) FillApps(); // otherwise once the panel stands still
            if (Apps.Changed == null) Apps.Changed = () => Dispatcher.BeginInvoke(new Action(() => { if (shown && launchOpen && !moving) FillApps(); }));
            if (await Apps.Refresh() && launchOpen && !moving) FillApps();
        }
        void FocusLauncher() { var box = launchInput; FocusBox(box, () => launchOpen && box == launchInput); }

        void FillApps()
        {
            var body = launchBody; body.Children.Clear(); hits.Clear(); unseen.Clear(); hit = 0; launchScroll.ScrollToTop();
            string q = query.Trim();
            if (q.Length > 0)
            {
                var rows = new StackPanel { Margin = new Thickness(3) };
                foreach (var a in Apps.Find(q).Take(Disk.On ? 6 : 30)) rows.Children.Add(AppView(a, true));
                if (hits.Count > 0) body.Children.Add(Plate(rows));
                Select(0); SeekFiles(q); return;
            }
            findRun++; findWaits = false;
            if (Apps.All.Count == 0) { Note(body, "正在读取应用…"); return; }
            var recent = Apps.Recent(8);
            if (recent.Count > 0) { Label(body, "最近打开"); var w = new WrapPanel(); foreach (var a in recent) w.Children.Add(AppView(a, false)); body.Children.Add(Plate(w)); }
            if (appKind < 100 ? !Apps.All.Any(a => a.Kind == appKind) : !Store.C.AppGroups.Any(g => g.Id == appKind)) appKind = 0;
            var tabs = new WrapPanel { Margin = new Thickness(0, 10, 0, 7) };
            foreach (var kind in Apps.AllKinds())
            {
                int n = kind.Key, many = Apps.All.Count(a => a.Kind == n); var own = Store.C.AppGroups.FirstOrDefault(g => g.Id == n); if (many == 0 && own == null) continue;
                var b = Ui.Hoverable(Ui.Text(kind.Value + " " + many, 12, n == appKind ? Theme.Text : Theme.Sub, n == appKind), 9, n == appKind ? Theme.Active : null);
                b.Padding = new Thickness(9, 4, 9, 5); b.Margin = new Thickness(0, 0, 3, 3); b.Tag = n; if (own != null) b.ContextMenu = KindMenu(own);
                // A program is dropped here to belong here.
                b.AllowDrop = true; b.DragOver += (s, e) => { if (AppFiles(e).Length > 0) { b.Background = Theme.Hover; return; } bool fits = dragItem is AppEntry && !((AppEntry)dragItem).Disk && ((AppEntry)dragItem).Kind != n; e.Effects = fits ? DragDropEffects.Move : DragDropEffects.None; e.Handled = true; if (fits) b.Background = Theme.Hover; };
                TakesApps(b, () => n);
                b.DragLeave += (s, e) => b.Background = n == appKind ? Theme.Active : Brushes.Transparent;
                b.Drop += (s, e) => { if (e.Handled) return; e.Handled = true; var a = dragItem as AppEntry; if (a != null && !a.Disk && a.Kind != n) Dispatcher.BeginInvoke(new Action(() => PutKind(a, n))); };
                Ui.Click(b, () => { if (n == appKind) return; double at = launchScroll.VerticalOffset; appKind = n; FillApps(); launchScroll.ScrollToVerticalOffset(at); });
                tabs.Children.Add(b);
            }
            var plus = Ui.Button("\uE710", "新建分组", () => NewKind(null), 26, 11); plus.Margin = new Thickness(0, 0, 0, 3); tabs.Children.Add(plus);
            var chosen = Store.C.AppGroups.FirstOrDefault(g => g.Id == appKind); if (chosen != null) { Border pen = null; pen = Ui.Button("\uE70F", "编辑这个分组", () => Pop(KindMenu(chosen), pen), 26, 11); pen.Margin = new Thickness(1, 0, 0, 3); tabs.Children.Add(pen); }
            body.Children.Add(tabs); var rest = new WrapPanel(); body.Children.Add(Plate(rest));
            if (appKind >= 100 && !Apps.All.Any(a => a.Kind == appKind))
            {
                var mine = Store.C.AppGroups.First(g => g.Id == appKind); var add = Pill("添加应用…"); Ui.Click(add, () => { Held(() => FillKind(mine)); KeepApps(); }); add.HorizontalAlignment = HorizontalAlignment.Center; add.Margin = new Thickness(0, 12, 0, 18);
                var empty = new StackPanel { Width = 336 }; Note(empty, "把快捷方式拖进来，或者点下面挑选"); empty.Children.Add(add); rest.Children.Add(empty); return;
            }
            var list = Apps.All.Where(a => a.Kind == appKind).ToList(); int next = 0; Action more = null;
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
                Icons.Shell(x.Item2, x.Item3); unseen.Remove(x);
            }
        }
        static Border Plate(UIElement e) { return new Border { Background = Theme.Card, BorderBrush = Theme.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Child = e }; }
        static void Label(Panel p, string t) { var x = Ui.Text(t, 12, Theme.Sub, true); x.Margin = new Thickness(5, 8, 0, 6); p.Children.Add(x); }
        static void Note(Panel p, string t) { var x = Ui.Text(t, 13, Theme.Sub); x.HorizontalAlignment = HorizontalAlignment.Center; x.Margin = new Thickness(0, 40, 0, 0); p.Children.Add(x); }

        Border AppView(AppEntry a, bool row)
        {
            var img = Ui.Img(row ? 28 : 40); if (row) Icons.Shell(img, a.Open);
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
            if (row) Ui.Click(b, () => OpenApp(a)); else Draggable(b, a, () => new DataObject(DragFormat, "1"), DragDropEffects.Move, () => OpenApp(a));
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
            m.Items.Add(KindsFor(a)); if (a.File != null && Store.C.OwnApps.Contains(a.File, StringComparer.OrdinalIgnoreCase)) m.Items.Add(Ui.Item("从启动台移除", () => DropApp(a)));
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

        void OpenApp(AppEntry a, bool typed = false) { if (a.Disk) { OpenFound(a, typed); return; } Apps.Used(a); var it = TeamItem(a); Recall.Or(it.Exe, it.Aumid, () => Util.Start(a.Open)); if (typed && !pinned) HidePanel(); else Leave(); if (shown && launchOpen) launchInput.Text = ""; }
    }
}
