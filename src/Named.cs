using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace EdgeDock
{
    // What people call a program. Files often carry an internal or foreign name (WeChatAppEx, Weixin, NetEase Cloud Music), and
    // helpers are nothing anybody knows. So: the name in the start menu, for a helper that of the program it belongs to, then the file.
    public static class Named
    {
        // For those that are not in the start menu under this name, and helpers whose program cannot be found out.
        static readonly Dictionary<string, string> Known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "wechatappex", "微信" }, { "wechat", "微信" }, { "weixin", "微信" }, { "wechatbrowser", "微信" }, { "wxwork", "企业微信" }, { "wxworkweb", "企业微信" }, { "qq", "QQ" }, { "tim", "TIM" },
            { "dingtalk", "钉钉" }, { "feishu", "飞书" }, { "cloudmusic", "网易云音乐" }, { "qqmusic", "QQ音乐" }, { "lark", "飞书" }, { "telegram", "Telegram" }, { "discord", "Discord" }, { "slack", "Slack" }, { "ms-teams", "Teams" }, { "aliworkbench", "千牛" }, { "aliim", "阿里旺旺" }, { "kugou", "酷狗音乐" }, { "kwmusic", "酷我音乐" }, { "sodamusic", "汽水音乐" }, { "potplayermini64", "PotPlayer" }, { "potplayermini", "PotPlayer" }, { "baidunetdisk", "百度网盘" }, { "360se", "360安全浏览器" }, { "360se6", "360安全浏览器" }, { "360chrome", "360极速浏览器" }, { "360chromex", "360极速浏览器X" }, { "qqbrowser", "QQ浏览器" }, { "sogouexplorer", "搜狗浏览器" }, { "quark", "夸克" }, { "doubao", "豆包" }, { "wemeetapp", "腾讯会议" }, { "wps", "WPS Office" }, { "wpp", "WPS 演示" }, { "et", "WPS 表格" }, { "wpscloudsvr", "WPS Office" }, { "explorer", "文件资源管理器" }
        };
        // They run something of others, so their own name says nothing.
        static readonly HashSet<string> Hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "java", "javaw", "python", "pythonw", "node", "electron", "wscript", "cscript", "mshta", "rundll32", "msedgewebview2", "applicationframehost" };
        static readonly ConcurrentDictionary<string, string> names = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase); static List<AppEntry> from;

        static string Stem(string exe) { return Path.GetFileNameWithoutExtension(exe); }
        public static bool IsHost(string exe) { return Hosts.Contains(Stem(exe)); }
        // The same program, also after an update has put it into another folder.
        public static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase) || a != null && b != null && !IsHost(a) && string.Equals(Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase); }

        public static string Of(string exe, uint pid = 0, string aumid = null, IntPtr window = default(IntPtr))
        {
            var all = Apps.All; if (all != from) { names.Clear(); from = all; } // the start menu has been read meanwhile
            string key = !string.IsNullOrEmpty(aumid) ? aumid : IsHost(exe) ? exe + "|" + pid : exe, n;
            if (names.TryGetValue(key, out n)) return n;
            try { n = Find(exe, pid, aumid, window); } catch (Exception e) { Util.Log(e); n = Stem(exe); }
            return names[key] = n;
        }

        static string Find(string exe, uint pid, string aumid, IntPtr window)
        {
            string n = Listed(exe); if (n != null) return n;
            if (!string.IsNullOrEmpty(aumid)) { n = Native.AppTitle(aumid); if (n != null) return n; }
            if (Known.TryGetValue(Stem(exe), out n)) return n;
            string own = Described(exe);
            if (pid != 0 && (IsHost(exe) || own == null || Inner(own, exe)))
            {
                n = Owner(exe, pid); if (n != null) return n;
                if (IsHost(exe) && window != IntPtr.Zero) { n = Native.Title(window); if (n.Trim().Length > 0) return n.Trim(); }
            }
            return own ?? Stem(exe);
        }

        static string Listed(string exe)
        {
            if (IsHost(exe)) return null;
            var a = Apps.All.Where(x => x.Sort != 3 && (string.Equals(x.To, exe, StringComparison.OrdinalIgnoreCase) || string.Equals(x.File, exe, StringComparison.OrdinalIgnoreCase)))
                .OrderBy(x => x.Name.Any(c => c > 0x2E80) ? 0 : 1).ThenBy(x => x.Id != null ? 0 : 1).ThenBy(x => x.Name.Length).FirstOrDefault();
            return a == null ? null : a.Name;
        }
        // The program a helper belongs to, for its picture: the one of that name in the start menu.
        public static string Main(string exe, string name)
        {
            if (name == null || Listed(exe) != null) return exe;
            var a = Apps.All.FirstOrDefault(x => x.Name == name && x.To.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(x.To)); return a == null ? exe : a.To;
        }
        static string Described(string exe)
        {
            string n = null; try { n = FileVersionInfo.GetVersionInfo(exe).FileDescription; } catch (IOException) { }
            if (string.IsNullOrWhiteSpace(n)) return null;
            n = n.Trim(); return n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n.Substring(0, n.Length - 4) : n;
        }
        static string Letters(string s) { return new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant(); }
        static bool Inner(string own, string exe) { return Letters(own) == Letters(Stem(exe)) || System.Text.RegularExpressions.Regex.IsMatch(own, @"sub ?process|helper|\bhost\b|service program|服务程序", System.Text.RegularExpressions.RegexOptions.IgnoreCase); }
        static string Company(string exe)
        {
            string c = null; try { c = FileVersionInfo.GetVersionInfo(exe).CompanyName; } catch (IOException) { }
            return string.IsNullOrWhiteSpace(c) ? null : c.Trim().Split(' ', ',')[0].ToLowerInvariant();
        }

        // Up through the programs that started it, as long as they are by the same maker or it lies in their folder.
        static string Owner(string exe, uint pid)
        {
            var up = Parents(); string company = Company(exe), found = null; bool web = Stem(exe).Equals("msedgewebview2", StringComparison.OrdinalIgnoreCase);
            for (int n = 0; n < 8 && up.TryGetValue(pid, out pid) && pid > 4; n++)
            {
                string p = PathOf(pid); if (p == null) break;
                if (string.Equals(p, exe, StringComparison.OrdinalIgnoreCase)) continue;
                string dir = Path.GetDirectoryName(p) + "\\", c = Company(p);
                if (!web && !(company != null && company == c) && !(dir.Length > 12 && !dir.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase) && exe.StartsWith(dir, StringComparison.OrdinalIgnoreCase))) break;
                string s; if ((s = Listed(p)) != null || Known.TryGetValue(Stem(p), out s)) return s;
                s = Described(p); if (s != null && !IsHost(p)) found = s;
                if (web) break; // whoever shows the page
            }
            return found;
        }

        public static string PathOf(uint pid)
        {
            IntPtr p = Native.OpenProcess(0x1000, false, pid); if (p == IntPtr.Zero) return null;
            try { int n = 1024; var s = new StringBuilder(n); return Native.QueryFullProcessImageName(p, 0, s, ref n) ? s.ToString() : null; } finally { Native.CloseHandle(p); }
        }
        public static string AumidOf(uint pid)
        {
            IntPtr p = Native.OpenProcess(0x1000, false, pid); if (p == IntPtr.Zero) return null;
            try { int n = 256; var s = new StringBuilder(n); return Native.GetApplicationUserModelId(p, ref n, s) == 0 ? s.ToString() : null; } finally { Native.CloseHandle(p); }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ENTRY { public int size, usage; public uint pid; public IntPtr heap; public int module, threads; public uint parent; public int pri, flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string file; }
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint what, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr h, ref ENTRY e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr h, ref ENTRY e);
        static Dictionary<uint, uint> Parents()
        {
            var d = new Dictionary<uint, uint>(); IntPtr h = CreateToolhelp32Snapshot(2, 0); if (h == new IntPtr(-1)) return d;
            try { var e = new ENTRY { size = Marshal.SizeOf(typeof(ENTRY)) }; for (bool more = Process32FirstW(h, ref e); more; more = Process32NextW(h, ref e)) d[e.pid] = e.parent; } finally { Native.CloseHandle(h); }
            return d;
        }
    }
}