using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace EdgeDock
{
    public enum Stage { Idle, Checking, Loading, Ready, Latest, Failed }

    // Looks for a newer release on GitHub, fetches it, and swaps the program file. Everything here runs on the UI
    // thread except Look and Fetch.
    public static class Updater
    {
        public const string Home = "https://github.com/JaneHidos555/EdgeDock";
#if TESTFEED
        const string Feed = "http://127.0.0.1:8377/latest", Files = "http://127.0.0.1:8377/";
#else
        const string Feed = "https://api.github.com/repos/JaneHidos555/Portside/releases/latest";
        const string OriginalFeed = "https://api.github.com/repositories/1508829625/releases/latest";
        const string Files = Home + "/releases/download/";
        const string PortsideFiles = "https://github.com/JaneHidos555/Portside/releases/download/";
#endif
#if WIN7
        const string Kind = "windows7";
#else
        const string Kind = "windows-x64";
#endif
        const int Largest = 60000000;

        public static Stage State;
        public static string Error;   // why the last try failed, for people
        public static Version Found;
        public static event Action Changed;

        static string Folder { get { return Path.Combine(Store.Dir, "update"); } }
        static string Fresh { get { return Path.Combine(Folder, "EdgeDock.new.exe"); } }
        static Version Mine { get { return Short(Assembly.GetExecutingAssembly().GetName().Version); } }
        static Version Short(Version v) { return new Version(v.Major, v.Minor, Math.Max(0, v.Build)); }

        // A message that is meant to be read.
        class Plain : Exception { public Plain(string s) : base(s) { } }
        class Offer { public Version Version; public string Url, Sha; public long Size; }

        static void Now(Stage s, string error = null) { State = s; Error = error; if (Changed != null) Changed(); }

        public static async Task Check()
        {
            if (State == Stage.Checking || State == Stage.Loading || State == Stage.Ready) return;
            Now(Stage.Checking);
            try
            {
                var o = await Task.Run(() => Look());
                if (o == null) { Now(Stage.Latest); return; }
                Found = o.Version;
                Now(Stage.Loading);
                await Task.Run(() => Fetch(o));
                Now(Stage.Ready);
            }
            catch (Plain e) { Now(Stage.Failed, e.Message); }
            catch (WebException e)
            {
                var r = e.Response as HttpWebResponse; int code = r == null ? 0 : (int)r.StatusCode;
                Now(Stage.Failed, code == 404 ? "GitHub 上还没有发布版本。" : code == 403 || code == 429 ? "检查得太频繁了，过一会儿再试。" : "连不上 GitHub，请检查网络或代理后再试。");
            }
            catch (IOException e) { Util.Log(e); Now(Stage.Failed, "下载没有完成：" + e.Message); }
            catch (Exception e) { Util.Log(e); Now(Stage.Failed, "更新出错：" + e.Message); }
        }

        static byte[] Get(string url, int most)
        {
            var q = (HttpWebRequest)WebRequest.Create(url);
            q.UserAgent = "EdgeDock"; q.Timeout = q.ReadWriteTimeout = 30000;
            using (var r = q.GetResponse())
            using (var s = r.GetResponseStream())
            using (var m = new MemoryStream())
            {
                var part = new byte[65536]; int n;
                while ((n = s.Read(part, 0, part.Length)) > 0) { m.Write(part, 0, n); if (m.Length > most) throw new Plain("下载的文件大得不正常，没有安装。"); }
                return m.ToArray();
            }
        }

        // The newest release if it is newer than this program, otherwise null.
        static byte[] Latest()
        {
#if TESTFEED
            return Get(Feed, 5000000);
#else
            try { return Get(Feed, 5000000); }
            catch (WebException ex)
            {
                var response = ex.Response as HttpWebResponse;
                if (response == null || response.StatusCode != HttpStatusCode.NotFound) throw;
                response.Close();
                return Get(OriginalFeed, 5000000);
            }
#endif
        }

        static bool ProjectAsset(string url)
        {
            if (String.IsNullOrEmpty(url)) return false;
            if (url.StartsWith(Files, StringComparison.OrdinalIgnoreCase)) return true;
#if TESTFEED
            return false;
#else
            return url.StartsWith(PortsideFiles, StringComparison.OrdinalIgnoreCase);
#endif
        }

        static Offer Look()
        {
            var d = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(Latest()));
            Version v;
            if (!Version.TryParse(((string)d["tag_name"]).TrimStart('v', 'V'), out v)) throw new Plain("看不懂最新版本的版本号。");
            v = Short(v);
            if (v <= Mine) return null;
            foreach (Dictionary<string, object> a in (IEnumerable)d["assets"])
            {
                string name = (string)a["name"];
                if (name.IndexOf(Kind, StringComparison.OrdinalIgnoreCase) < 0 || !name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                object sha; a.TryGetValue("digest", out sha);
                string url = (string)a["browser_download_url"];
                // Only a file of this project, and only one that can be checked.
                if (!ProjectAsset(url) || !(sha is string) || !((string)sha).StartsWith("sha256:")) break;
                return new Offer { Version = v, Url = url, Sha = ((string)sha).Substring(7), Size = Convert.ToInt64(a["size"]) };
            }
            throw new Plain("发现新版本 v" + v + "，但没有适合这台电脑的安装包，请到下载页看看。");
        }

        static void Fetch(Offer o)
        {
            if (o.Size > Largest) throw new Plain("下载的文件大得不正常，没有安装。");
            byte[] zip = Get(o.Url, Largest); string sum;
            using (var h = SHA256.Create()) sum = BitConverter.ToString(h.ComputeHash(zip)).Replace("-", "");
            if (!sum.Equals(o.Sha, StringComparison.OrdinalIgnoreCase)) throw new Plain("下载的文件不完整或被改动过，没有安装。请再试一次。");
            Directory.CreateDirectory(Folder);
            using (var z = new ZipArchive(new MemoryStream(zip)))
            {
                var e = z.Entries.FirstOrDefault(x => x.Name.Equals("EdgeDock.exe", StringComparison.OrdinalIgnoreCase));
                if (e == null || e.Length > Largest) throw new Plain("安装包里没有找到程序，没有安装。");
                using (var from = e.Open()) using (var to = File.Create(Fresh)) from.CopyTo(to);
            }
            // The version inside has to be the one announced, or it would be fetched again and again.
            AssemblyName n;
            try { n = AssemblyName.GetAssemblyName(Fresh); } catch (BadImageFormatException) { throw new Plain("安装包里的程序打不开，没有安装。"); }
            if (n.Name != "EdgeDock" || Short(n.Version) != o.Version) throw new Plain("安装包里的程序版本不对，没有安装。");
        }

        // A name for the old file. An earlier one may still be in use, for example by this very program if somebody has
        // put a new file in its place while it was running; then it stays, and the next name is taken.
        static string Free(string stem)
        {
            for (int n = 1; ; n++)
            {
                string f = stem + ".old" + (n == 1 ? "" : n.ToString()) + ".exe";
                try { File.Delete(f); return f; }
                catch (IOException) { if (n == 9) return f; }
                catch (UnauthorizedAccessException) { if (n == 9) return f; }
            }
        }

        // Windows lets a running program be renamed, not replaced. The old file stays as a way back.
        public static bool Install(bool quiet)
        {
            string exe = Assembly.GetExecutingAssembly().Location;
            string old = Free(Path.Combine(Path.GetDirectoryName(exe), Path.GetFileNameWithoutExtension(exe)));
            bool away = false, placed = false;
            try
            {
                File.Move(exe, old); away = true;
                File.Move(Fresh, exe); placed = true;
                Process.Start(new ProcessStartInfo(exe, "--updated " + Process.GetCurrentProcess().Id + (quiet ? " quiet" : "")) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) });
            }
            catch (Exception e)
            {
                Util.Log(e);
                try { if (placed) File.Delete(exe); if (away) File.Move(old, exe); } catch (Exception x) { Util.Log(x); }
                Now(Stage.Failed, "没能换上新版本：" + e.Message);
                return false;
            }
            Application.Current.Shutdown();
            return true;
        }

        // Started by the version before: wait until it is gone. True if it should stay out of sight.
        public static bool Arrive()
        {
            var a = Environment.GetCommandLineArgs(); int id;
            if (a.Length < 3 || a[1] != "--updated" || !int.TryParse(a[2], out id)) return false;
            try { using (var p = Process.GetProcessById(id)) p.WaitForExit(20000); } catch (ArgumentException) { } // already gone
            return a.Length > 3 && a[3] == "quiet";
        }

        public static void Clean() { try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }

    public partial class PanelWindow
    {
        FrameworkElement updateMark;
        DateTime hiddenAt = DateTime.UtcNow, nextCheck = DateTime.UtcNow.AddMinutes(1);
        bool autoFailed; // tried once and could not: leave it to the user

        public void StartUpdates()
        {
            Updater.Clean();
            Updater.Changed += () =>
            {
                if (updateMark != null) updateMark.Visibility = Updater.State == Stage.Ready ? Visibility.Visible : Visibility.Collapsed;
                if (settingsOpen && settingsPage == Pages.Length - 1) ShowSettings();
            };
            var t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(20) };
            t.Tick += (s, e) => UpdateTick();
            t.Start();
        }

        async void UpdateTick()
        {
            if (Store.C.NoUpdate) return;
            if (Updater.State == Stage.Ready)
            {
                if (!autoFailed && Idle()) autoFailed = !Updater.Install(true);
                return;
            }
            if (autoFailed || DateTime.UtcNow < nextCheck) return;
            nextCheck = DateTime.UtcNow.AddHours(3);
            await Updater.Check();
            if (Updater.State == Stage.Failed) nextCheck = DateTime.UtcNow.AddMinutes(30); // perhaps the network was not up yet
        }

        // Nobody is using it and nothing would be lost: no text half written, no dialog open, no film or game on the screen.
        bool Idle()
        {
            return !shown && !pinned && hold == 0 && editing == null && draft.Trim().Length == 0 && (DateTime.UtcNow - hiddenAt).TotalSeconds >= 60
                && !System.Windows.Forms.Screen.AllScreens.Any(x => Native.ForegroundIsFullscreen(x.Bounds));
        }

        // A red dot on the corner of something.
        static Ellipse Dot(bool on) { return new Ellipse { Width = 8, Height = 8, Fill = Brushes.Red, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 7, 7, 0), IsHitTestVisible = false, Visibility = on ? Visibility.Visible : Visibility.Collapsed }; }

        void UpdateLines(Panel p)
        {
            var c = Store.C;
            Heading(p, "更新");
            var g = Group(p);
            Toggle(g, "自动更新", !c.NoUpdate, v => { c.NoUpdate = !v; if (v) { autoFailed = false; nextCheck = DateTime.UtcNow; } Store.Save(); ShowSettings(); },
                "每 3 小时检查一次，在后台下载；面板收起 1 分钟没人用时自动安装并重启。");
            string note; FrameworkElement act = null;
            switch (Updater.State)
            {
                case Stage.Checking: note = "正在检查…"; break;
                case Stage.Loading: note = "发现新版本 v" + Updater.Found + "，正在下载…"; break;
                case Stage.Ready: note = "新版本 v" + Updater.Found + " 已下载好" + (editing != null || draft.Trim().Length > 0 ? "。暂存里还有没存的字，先处理好再安装。" : ""); act = Act("安装并重启", () => Updater.Install(false)); break;
                case Stage.Failed: note = Updater.Error; act = CheckButton("重试"); break;
                case Stage.Latest: note = "已是最新版本"; act = CheckButton("检查更新"); break;
                default: note = "当前版本 " + Program.Version + "，有新版本会直接安装并重启"; act = CheckButton("检查更新"); break;
            }
            Line(g, "检查更新", act, note);
            if (Updater.State == Stage.Failed) Line(g, "手动下载", Act("打开下载页", () => { Util.Start(Updater.Home + "/releases/latest"); Leave(); }), "下载后解压，用新的 EdgeDock.exe 换掉旧的，data 文件夹留着。");
        }
        Border CheckButton(string text) { return Act(text, CheckNow); }

        // Asked for by hand: a new version goes in at once. Only something half written keeps it waiting for the button.
        async void CheckNow()
        {
            nextCheck = DateTime.UtcNow.AddHours(3);
            await Updater.Check();
            if (Updater.State == Stage.Ready && editing == null && draft.Trim().Length == 0) autoFailed = !Updater.Install(false);
        }
    }
}
