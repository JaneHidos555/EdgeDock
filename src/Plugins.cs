using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace EdgeDock
{
    // A plugin is a folder with a plugin.json and a script or program that prints rows as JSON. It is somebody else's program: it runs
    // only after the user has said yes to exactly these files, and any change to them asks again.
    public class Plugin
    {
        public string Id, Name, Author, Version, About, Run, Glyph, Icon, Dir, Sum, Fault; public int Every = 60;
        public List<Row> Rows = new List<Row>(); public DateTime Next; public bool Busy; public string Last;
        public string Sec { get { return "plugin:" + Id; } }
        public bool On { get { string s; return Fault == null && Store.C.Plugins.TryGetValue(Id, out s) && s == Sum; } }
        public bool Changed { get { string s; return Store.C.Plugins.TryGetValue(Id, out s) && s != Sum; } }
    }
    public class Offered { public string Id, Name, Author, Version, About, File, Sha; }

    public static class Plugins
    {
        public class Plain : Exception { public Plain(string s) : base(s) { } }
        public static List<Plugin> All = new List<Plugin>(); public static int Stamp; public static event Action Fresh;
        public static string Home { get { return Path.Combine(Store.Dir, "plugins"); } }
        static string Own(string id) { return Path.Combine(Store.Dir, "plugin-data", id); }
#if TESTFEED
        static string Shelf(string repo) { return "http://127.0.0.1:8377/plugins/"; }
#else
        static string Shelf(string repo) { return "https://raw.githubusercontent.com/JaneHidos555/" + repo + "/main/plugins/"; }
#endif
        public const string Guide = Updater.Home + "/blob/main/plugins/README.md";
        const int Largest = 20000000, MostText = 400000, MostRows = 100, Patience = 15000;

        static object Parse(string s) { return new JavaScriptSerializer { MaxJsonLength = Largest, RecursionLimit = 20 }.DeserializeObject(s); }
        static string Str(IDictionary<string, object> d, string k, int most = 200)
        {
            object v; if (!d.TryGetValue(k, out v) || v == null || v is IDictionary || v is Array) return null;
            string s = Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture).Trim(); return s.Length == 0 ? null : s.Length > most ? s.Substring(0, most) : s;
        }
        // The number of a sign in the icon font of Windows, such as E787.
        static string Sign(string s)
        {
            int n; if (s == null) return null;
            return int.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out n) && n >= 0xE000 && n <= 0xF8FF ? ((char)n).ToString() : null;
        }
        // A file of the plugin itself, or null: no way out of its folder.
        static string Inside(string dir, string name)
        {
            if (name == null || name.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || name.Contains(":")) return null;
            string full = Path.GetFullPath(Path.Combine(dir, name));
            return full.StartsWith(Path.GetFullPath(dir) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(full) ? full : null;
        }

        static Plugin Load(string dir)
        {
            var p = new Plugin { Dir = dir, Id = Path.GetFileName(dir), Name = Path.GetFileName(dir) };
            try
            {
                string file = Path.Combine(dir, "plugin.json"); if (!File.Exists(file)) throw new Plain("文件夹里没有 plugin.json");
                var d = Parse(File.ReadAllText(file, Encoding.UTF8)) as IDictionary<string, object>; if (d == null) throw new Plain("plugin.json 的格式不对");
                string id = Str(d, "id"); if (id == null || !Regex.IsMatch(id, "^[a-z0-9][a-z0-9_-]{1,40}$")) throw new Plain("id 只能用小写字母、数字、- 和 _，2 到 41 个字");
                p.Id = id; p.Name = Str(d, "name", 30) ?? p.Id; p.Author = Str(d, "author", 40); p.Version = Str(d, "version", 20); p.About = Str(d, "description"); p.Run = Str(d, "run");
                if (Inside(dir, p.Run) == null) throw new Plain("找不到 run 写的文件");
                int n; if (int.TryParse(Str(d, "refresh"), out n)) p.Every = Math.Max(5, Math.Min(86400, n));
                p.Glyph = Sign(Str(d, "glyph")) ?? "\uEA86"; p.Icon = Inside(dir, Str(d, "icon"));
                p.Sum = Sum(dir);
            }
            catch (Plain e) { p.Fault = e.Message; }
            catch (Exception e) { Util.Log(e); p.Fault = "plugin.json 读不了，看看是不是少了逗号或引号"; }
            return p;
        }

        // One number for all files of a plugin, names included.
        static string Sum(string dir)
        {
            using (var h = SHA256.Create())
            {
                var all = new StringBuilder();
                foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                    using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) all.Append(f.Substring(dir.Length).ToLowerInvariant()).Append('|').Append(Hex(h.ComputeHash(s))).Append('\n');
                return Hex(h.ComputeHash(Encoding.UTF8.GetBytes(all.ToString())));
            }
        }
        static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }

        public static void Scan()
        {
            var old = All; var now = new List<Plugin>();
            if (Directory.Exists(Home)) foreach (string dir in Directory.GetDirectories(Home).OrderBy(x => x))
            {
                if (Path.GetFileName(dir).StartsWith(".")) continue;
                var p = Load(dir); var o = old.FirstOrDefault(x => x.Id == p.Id && x.Sum == p.Sum && x.Fault == null && x.Dir == p.Dir);
                if (p.Fault == null && now.Any(x => x.Id == p.Id && x.Fault == null)) p.Fault = "和另一个插件的 id 重复";
                now.Add(o != null && p.Fault == null ? o : p);
            }
            All = now; Tell();
        }
        static void Tell() { Stamp++; if (Fresh != null) Fresh(); }

        public static void Switch(Plugin p, bool on)
        {
            if (on) { Store.C.Plugins[p.Id] = p.Sum; p.Next = DateTime.MinValue; p.Last = null; } else { Store.C.Plugins.Remove(p.Id); p.Rows = new List<Row>(); }
            Store.Save(); Tell(); Tick();
        }

        // The parts of the list that come from plugins.
        public static IEnumerable<Section> Sections()
        {
            foreach (var p in All) if (p.On && p.Rows.Count > 0) yield return new Section { Title = p.Name, Kind = p.Sec, Icon = p.Icon, Glyph = p.Icon == null ? p.Glyph : null, Rows = p.Rows };
        }

        // Called every second while the panel is shown; nothing runs while it is hidden.
        public static void Tick() { foreach (var p in All.ToList()) if (p.On && !p.Busy && DateTime.UtcNow >= p.Next) Ask(p, null); }

        static async void Ask(Plugin p, string[] args)
        {
            if (p.Busy) return;
            p.Busy = true; string text = null, fault = null;
            try { text = await Task.Run(() => Work(p, args)); }
            catch (Plain e) { fault = e.Message; }
            catch (Exception e) { Util.Log(e); fault = "没能运行：" + e.Message; }
            p.Busy = false; p.Next = DateTime.UtcNow.AddSeconds(p.Every); if (!p.On || fault == null && text == p.Last) return;
            p.Last = text; List<Row> rows = null;
            if (fault == null) try { rows = Read(p, text); } catch (Exception) { fault = "输出的不是正确的 JSON"; }
            p.Rows = rows ?? new List<Row> { new Row { Title = fault, Glyph = "\uE7BA", Stay = true, Open = () => { p.Next = DateTime.MinValue; Tick(); }, Key = p.Sec + ":!", Home = p.Sec } };
            Tell();
        }

        static List<Row> Read(Plugin p, string text)
        {
            var o = text.Trim().Length == 0 ? new object[0] : Parse(text); var d = o as IDictionary<string, object>;
            object inner; if (d != null) o = d.TryGetValue("rows", out inner) ? inner : new object[] { d };
            var res = new List<Row>(); var keys = new HashSet<string>();
            foreach (object x in (IEnumerable)o)
            {
                var r = x as IDictionary<string, object>; string title = r == null ? x as string : Str(r, "title"); if (title == null) continue;
                r = r ?? new Dictionary<string, object>(); string key = p.Sec + ":" + (Str(r, "key") ?? title); while (!keys.Add(key)) key += "'";
                var row = new Row { Title = title.Replace('\n', ' ').Replace('\r', ' '), Time = Str(r, "sub", 40), Icon = Inside(p.Dir, Str(r, "icon")), Glyph = Sign(Str(r, "glyph")) ?? p.Glyph, Key = key, Home = p.Sec, Stay = true };
                string open = Str(r, "open", 2000), copy = Str(r, "copy", 100000); object run; r.TryGetValue("run", out run);
                var args = run is string ? new[] { (string)run } : run is IEnumerable ? ((IEnumerable)run).Cast<object>().Select(Convert.ToString).ToArray() : null;
                if (args != null) row.Open = () => Ask(p, args);
                else if (copy != null) row.Open = () => Copy(row, copy);
                else if (open != null) { row.Stay = false; row.Open = () => Util.Start(open); }
                else row.Open = () => { };
                res.Add(row); if (res.Count == MostRows) break;
            }
            return res;
        }

        public static IntPtr Owner; // the window that copies
        static async void Copy(Row r, string text)
        {
            if (r.Busy) return;
            string was = r.Time; r.Busy = true;
            r.Time = await ClipData.SetText(Owner, text) ? "已复制" : "没复制上，再点一下"; Tell(); await Task.Delay(1200);
            r.Time = was; r.Busy = false; Tell();
        }
        // ---------- running ----------

        // One argument the way programs on Windows take it apart again.
        static string Quote(string s)
        {
            var b = new StringBuilder("\""); int back = 0;
            foreach (char c in s)
            {
                if (c == '\\') { back++; continue; }
                b.Append('\\', c == '"' ? 2 * back + 1 : back).Append(c); back = 0;
            }
            return b.Append('\\', 2 * back).Append('"').ToString();
        }
        // The same for PowerShell, which also takes the curly quotes for quotes.
        static string Single(string s)
        {
            var b = new StringBuilder("'"); foreach (char c in s) { if (c == '\'' || c >= '\u2018' && c <= '\u201B') b.Append(c); b.Append(c); }
            return b.Append('\'').ToString();
        }

        static string Work(Plugin p, string[] args)
        {
            if (Sum(p.Dir) != p.Sum) throw new Plain("插件的文件变了，请到设置里重新打开它");
            args = args ?? new string[0]; string file = Inside(p.Dir, p.Run), all = string.Join(" ", args.Select(Quote)), need = null; if (file == null) throw new Plain("找不到 " + p.Run);
            var i = new ProcessStartInfo { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardInput = true, StandardOutputEncoding = Encoding.UTF8, WorkingDirectory = p.Dir };
            switch (Path.GetExtension(file).ToLowerInvariant())
            {
                case ".ps1":
                    need = "PowerShell"; i.FileName = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
                    string line = "$ProgressPreference='SilentlyContinue'; [Console]::OutputEncoding=New-Object Text.UTF8Encoding $false; & " + Single(file) + " " + string.Join(" ", args.Select(Single));
                    i.Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(line)); break;
                case ".py": need = "Python"; i.FileName = "python.exe"; i.Arguments = Quote(file) + " " + all; break;
                case ".js": need = "Node.js"; i.FileName = "node.exe"; i.Arguments = Quote(file) + " " + all; break;
                case ".exe": i.FileName = file; i.Arguments = all; break;
                default: throw new Plain("run 只支持 ps1、py、js 和 exe");
            }
            string own = Own(p.Id); Directory.CreateDirectory(own);
            i.EnvironmentVariables["PORTSIDE_DATA"] = own; i.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8"; i.EnvironmentVariables["PYTHONDONTWRITEBYTECODE"] = "1";
            Process q; try { q = Process.Start(i); } catch (System.ComponentModel.Win32Exception) { throw new Plain(need == null ? "这个程序打不开" : "电脑上没有装 " + need); }
            using (q)
            {
                q.StandardInput.Close(); bool much = false;
                var read = Task.Run(() =>
                {
                    var b = new StringBuilder(); var part = new char[8192]; int n;
                    while ((n = q.StandardOutput.Read(part, 0, part.Length)) > 0) { b.Append(part, 0, n); if (b.Length > MostText) { much = true; break; } }
                    return b.ToString();
                });
                var end = DateTime.UtcNow.AddMilliseconds(Patience);
                while (!q.WaitForExit(50) && !much && DateTime.UtcNow < end) { }
                if (!q.HasExited) { try { q.Kill(); } catch (Exception) { } throw new Plain(much ? "输出太多了" : "15 秒还没有结果，已停止"); }
                if (!read.Wait(2000)) throw new Plain("输出没有结束");
                if (much) throw new Plain("输出太多了");
                if (read.Result.Trim().Length == 0 && q.ExitCode != 0) throw new Plain("插件出错了（代码 " + q.ExitCode + "）");
                return read.Result.TrimStart('\uFEFF');
            }
        }

        // ---------- installing ----------

        // Takes a zip or a folder and puts the plugin where it belongs. It stays switched off.
        public static Plugin Install(string from, string id = null)
        {
            Directory.CreateDirectory(Home); string mark = Guid.NewGuid().ToString("N").Substring(0, 8), temp = Path.Combine(Home, "." + mark), work = Path.Combine(Path.GetTempPath(), "portside-" + mark); // unpacked where the paths are short
            try
            {
                string dir = from; Directory.CreateDirectory(temp);
                if (!Directory.Exists(from))
                {
                    if (new FileInfo(from).Length > Largest) throw new Plain("文件太大了，插件不能超过 20 MB");
                    Directory.CreateDirectory(work); string z = Path.Combine(work, "p.zip"); File.Copy(from, z);
                    try { dir = Zip.Unpack(z, new Zip.Job()); } catch (InvalidDataException) { throw new Plain("这个压缩包打不开"); }
                    if (!Directory.Exists(dir)) throw new Plain("里面没有 plugin.json，这不是插件");
                }
                if (!File.Exists(Path.Combine(dir, "plugin.json")))
                {
                    var sub = Directory.GetDirectories(dir); if (sub.Length != 1 || !File.Exists(Path.Combine(sub[0], "plugin.json"))) throw new Plain("里面没有 plugin.json，这不是插件");
                    dir = sub[0];
                }
                var p = Load(dir); if (p.Fault != null) throw new Plain(p.Fault); if (id != null && p.Id != id) throw new Plain("下载的插件和列表里的不是同一个");
                string to = Path.Combine(Home, p.Id), next = Path.Combine(temp, "next"), old = Path.Combine(temp, "old");
                var files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories); if (files.Sum(f => new FileInfo(f).Length) > 3L * Largest) throw new Plain("文件太大了");
                Directory.CreateDirectory(next);
                foreach (string f in files) { string t = next + f.Substring(dir.Length); Directory.CreateDirectory(Path.GetDirectoryName(t)); File.Copy(f, t); }
                bool had = Directory.Exists(to); if (had) Directory.Move(to, old);
                try { Directory.Move(next, to); } catch (Exception) { if (had) Directory.Move(old, to); throw; }
                Scan(); return All.First(x => x.Id == p.Id);
            }
            catch (Exception e)
            {
                if ((e is PathTooLongException || e is DirectoryNotFoundException) && Home.Length > 150) { Util.Log(e); throw new Plain("Portside 所在的文件夹太深了，换到浅一点的位置再装"); } throw;
            }
            finally { foreach (string x in new[] { temp, work }) try { if (Directory.Exists(x)) Directory.Delete(x, true); } catch (Exception e) { Util.Log(e); } }
        }

        public static List<Offered> Offers()
        {
            var res = new List<Offered>();
            foreach (object x in (IEnumerable)Parse(Encoding.UTF8.GetString(Updater.Project(r => Shelf(r) + "index.json", 2000000)).TrimStart('\uFEFF')))
            {
                var d = x as IDictionary<string, object>; if (d == null) continue;
                var o = new Offered { Id = Str(d, "id"), Name = Str(d, "name", 30), Author = Str(d, "author", 40), Version = Str(d, "version", 20), About = Str(d, "description"), File = Str(d, "file"), Sha = Str(d, "sha256") };
#if WIN7
                if (Str(d, "win7") == "False") continue;
#endif
                if (o.Id != null && o.Name != null && o.Sha != null && o.File != null && Regex.IsMatch(o.File, "^[A-Za-z0-9_-]+([.][A-Za-z0-9_-]+)*[.]zip$")) res.Add(o);
            }
            return res;
        }

        public static string Fetch(Offered o)
        {
            byte[] b = Updater.Project(r => Shelf(r) + o.File, Largest);
            using (var h = SHA256.Create()) if (!string.Equals(Hex(h.ComputeHash(b)), o.Sha, StringComparison.OrdinalIgnoreCase)) throw new Plain("下载的文件和列表里登记的不一样，没有安装。");
            string f = Path.Combine(Path.GetTempPath(), "portside-" + Guid.NewGuid().ToString("N") + ".zip"); File.WriteAllBytes(f, b); return f;
        }
    }

    // ---------- the page in the settings ----------

    public partial class PanelWindow
    {
        static List<Offered> offers; static string offerNote; static bool offering;
        const string Stranger = "插件是别人写的程序，打开后能像你自己运行的软件一样读写这台电脑上的文件、上网。只打开你信得过的人写的插件。";

        void StartPlugins()
        {
            try { Plugins.Scan(); } catch (Exception e) { Util.Log(e); }
            Plugins.Fresh += () => { if (IsLoaded) Apply(snap); };
        }

        bool AllowPlugin(Plugin p)
        {
            bool yes = false; Held(() => yes = Ui.Sure("打开「" + p.Name + "」？", (p.Author == null ? "" : "作者：" + p.Author + "\n") + Stranger, "打开")); return yes;
        }

        FrameworkElement PluginFace(string icon, string glyph)
        {
            FrameworkElement f; if (icon != null) { var i = Ui.Img(24); Icons.Shell(i, icon); f = i; } else f = Ui.Glyph(glyph, 17, Theme.Accent);
            f.HorizontalAlignment = HorizontalAlignment.Center; f.VerticalAlignment = VerticalAlignment.Center;
            return new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(10), Background = Theme.Well, Child = f, Margin = new Thickness(0, 0, 11, 0), VerticalAlignment = VerticalAlignment.Center };
        }
        static string By(string author, string version, string about)
        {
            string s = string.Join(" · ", new[] { author, version }.Where(x => x != null)); return about == null ? s : s.Length == 0 ? about : s + "\n" + about;
        }

        void PluginsPage(Panel p)
        {
            Heading(p, "已安装"); var g = Group(p);
            foreach (var x in Plugins.All)
            {
                var it = x; string note = it.Fault != null ? "用不了：" + it.Fault : (it.Changed ? "文件有变化，要重新打开才会运行。\n" : "") + By(it.Author, it.Version, it.About);
                DockPanel d = it.Fault != null ? Line(g, it.Name, null, note) : Toggle(g, it.Name, it.On, v => { if (v && !AllowPlugin(it)) return; Plugins.Switch(it, v); ShowSettings(); }, note);
                var bin = Ui.Button("\uE74D", "删除插件", () => Held(() =>
                {
                    if (!Ui.Sure("删除「" + it.Name + "」？", "插件的文件会放进回收站，它自己存的数据会留着。", "删除")) return;
                    if (it.Fault == null) Plugins.Switch(it, false); Recycle(it.Dir); Plugins.Scan(); ShowSettings();
                }), 28, 12);
                bin.Margin = new Thickness(0, 0, 6, 0); DockPanel.SetDock(bin, Dock.Right); d.Children.Insert(it.Fault != null ? 0 : 1, bin);
                d.Children.Insert(d.Children.Count - 1, PluginFace(it.Icon, it.Glyph ?? "\uE7BA"));
            }
            if (Plugins.All.Count == 0) { var none = Note("还没有插件。可以从下面的社区安装，也可以装别人发给你的压缩包。"); none.Margin = new Thickness(9, 9, 9, 10); g.Children.Add(none); }
            Link(g, "\uE8B7", "从压缩包安装…", () => Held(() =>
            {
                var d = new Microsoft.Win32.OpenFileDialog { Title = "选择插件压缩包", Filter = "插件压缩包|*.zip" }; if (d.ShowDialog(this) == true) TakePlugin(() => d.FileName, null);
            }));
            Link(g, "\uE838", "打开插件文件夹", () => { Directory.CreateDirectory(Plugins.Home); Util.Start(Plugins.Home); });

            Heading(p, "插件社区"); g = Group(p);
            if (offers == null && !offering && offerNote == null) SeekPlugins();
            if (offers != null) foreach (var x in offers)
            {
                var o = x; var have = Plugins.All.FirstOrDefault(q => q.Id == o.Id && q.Fault == null);
                FrameworkElement act = have != null && have.Version == o.Version ? (FrameworkElement)Ui.Text("已安装", 12, Theme.Sub) : Act(have == null ? "安装" : "更新", () => TakePlugin(() => Plugins.Fetch(o), o.Id));
                Line(g, o.Name, act, By(o.Author, o.Version, o.About));
            }
            string say = offering ? "正在读取…" : offerNote ?? (offers != null && offers.Count == 0 ? "社区里还没有插件。" : null);
            if (say != null) { var t = Note(say); t.Margin = new Thickness(9, 9, 9, 10); g.Children.Add(t); }
            Link(g, "\uE72C", "重新读取", () => { Plugins.Scan(); SeekPlugins(); ShowSettings(); });
            Link(g, "\uE943", "自己做一个插件", () => Util.Start(Plugins.Guide));
            var warn = Note(Stranger); warn.Margin = new Thickness(6, 10, 6, 0); p.Children.Add(warn);
        }

        static string NetFault(Exception e)
        {
            var w = e as WebException; if (w == null) return "读取插件列表时出错了。";
            var r = w.Response as HttpWebResponse; return r != null && r.StatusCode == HttpStatusCode.NotFound ? "社区还没有开放。" : "连不上 GitHub，请检查网络或代理后再试。";
        }

        async void SeekPlugins()
        {
            if (offering) return;
            offering = true; offerNote = null; List<Offered> got = null;
            try { got = await Task.Run(() => Plugins.Offers()); } catch (Exception e) { if (!(e is WebException)) Util.Log(e); offerNote = NetFault(e); }
            offering = false; if (got != null) offers = got; if (settingsOpen && settingsPage == PluginsAt) ShowSettings();
        }

        // Fetches if need be, installs, and asks whether to switch it on.
        async void TakePlugin(Func<string> from, string id)
        {
            string file = null; Plugin p = null; string fault = null;
            try { file = await Task.Run(from); p = Plugins.Install(file, id); }
            catch (Plugins.Plain e) { fault = e.Message; }
            catch (WebException) { fault = "连不上 GitHub，没有下载。"; }
            catch (Exception e) { Util.Log(e); fault = "没能安装：" + e.Message; }
            if (id != null && file != null) try { File.Delete(file); } catch (IOException) { }
            if (fault != null) { Held(() => Ui.Say(fault)); return; }
            if (AllowPlugin(p)) Plugins.Switch(p, true);
            if (settingsOpen) ShowSettings();
        }
    }
}
