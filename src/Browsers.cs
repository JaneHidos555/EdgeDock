using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace EdgeDock
{
    // Which program a web site opens in: one for all of them, and another for a single one if wanted.
    public partial class PanelWindow
    {
        // Name and file of every browser Windows knows, and of those that run or are pinned without being registered.
        static List<KeyValuePair<string, string>> Browsers(Snapshot now)
        {
            var l = new List<KeyValuePair<string, string>>();
            Action<string, string> add = (name, exe) =>
            {
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe) || l.Any(x => string.Equals(x.Value, exe, StringComparison.OrdinalIgnoreCase))) return;
                if (exe.EndsWith("\\iexplore.exe", StringComparison.OrdinalIgnoreCase) && Environment.OSVersion.Version.Major >= 10) return; // only opens Edge
                l.Add(new KeyValuePair<string, string>(string.IsNullOrWhiteSpace(name) ? BrowserName(exe) : name, exe));
            };
            foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
                foreach (string path in new[] { @"SOFTWARE\Clients\StartMenuInternet", @"SOFTWARE\WOW6432Node\Clients\StartMenuInternet" })
                    using (var k = root.OpenSubKey(path))
                    {
                        if (k == null) continue;
                        foreach (string n in k.GetSubKeyNames())
                            using (var one = k.OpenSubKey(n)) using (var c = one == null ? null : one.OpenSubKey(@"shell\open\command"))
                                if (c != null) add(one.GetValue("") as string, Program1(c.GetValue("") as string));
                    }
            foreach (var a in now.Apps) if (Scanner.IsBrowser(a.Exe)) add(null, a.Exe);
            foreach (var a in Store.C.Apps) if (Scanner.IsBrowser(a.Exe)) add(null, a.Exe);
            // Several of the same name are told apart by their folder.
            return l.Select(x => l.Count(y => y.Key == x.Key) < 2 ? x : new KeyValuePair<string, string>(x.Key + "（" + Path.GetFileName(Path.GetDirectoryName(x.Value)) + "）", x.Value)).OrderBy(x => x.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        static string Program1(string command)
        {
            if (string.IsNullOrEmpty(command)) return null;
            command = command.Trim();
            if (command[0] == '"') { int e = command.IndexOf('"', 1); return e < 0 ? null : command.Substring(1, e - 1); }
            int x = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); return x < 0 ? null : command.Substring(0, x + 4);
        }
        static string BrowserName(string exe)
        {
            string n = null;
            try { n = FileVersionInfo.GetVersionInfo(exe).FileDescription; } catch (IOException) { }
            return string.IsNullOrWhiteSpace(n) ? Path.GetFileNameWithoutExtension(exe) : n.Trim();
        }

        void OpenSite(SiteItem site)
        {
            string exe = site.Browser ?? Store.C.SiteBrowser;
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) { Util.Start(site.Url); return; } // removed meanwhile: that of Windows
            Uri u; string url = Uri.TryCreate(site.Url, UriKind.Absolute, out u) ? u.AbsoluteUri : site.Url; // has no quotes left in it
            Util.Start(exe, "\"" + url + "\"");
        }

        // site == null: the common one.
        ContextMenu BrowserMenu(SiteItem site, Action after)
        {
            var m = Menu(); var c = Store.C; string now = site == null ? c.SiteBrowser : site.Browser;
            Action<string> set = exe => { if (site == null) c.SiteBrowser = exe; else site.Browser = exe; Store.Save(); after(); };
            m.Items.Add(Ui.Item(site == null ? "Windows 的默认浏览器" : "跟随默认", () => set(null), string.IsNullOrEmpty(now)));
            var all = Browsers(snap);
            if (!string.IsNullOrEmpty(now) && File.Exists(now) && !all.Any(x => string.Equals(x.Value, now, StringComparison.OrdinalIgnoreCase))) all.Add(new KeyValuePair<string, string>(BrowserName(now), now));
            foreach (var x in all) { string exe = x.Value; m.Items.Add(Ui.Item(x.Key, () => set(exe), string.Equals(exe, now, StringComparison.OrdinalIgnoreCase))); }
            m.Items.Add(Ui.Item("选别的程序…", () => Held(() =>
            {
                var d = new OpenFileDialog { Title = "选择浏览器", Filter = "程序|*.exe" };
                if (d.ShowDialog() == true) set(d.FileName);
            })));
            return m;
        }

        // In the settings: the browser's name, or a globe where the common one is used.
        FrameworkElement BrowserPick(SiteItem site)
        {
            string exe = site == null ? Store.C.SiteBrowser : site.Browser; Border b;
            if (site != null && string.IsNullOrEmpty(exe)) { b = Ui.Hoverable(Ui.Glyph("\uE774", 12, Theme.Sub), 8); b.Width = b.Height = 28; Ui.Tip(b, "用哪个浏览器打开：跟随默认", System.Windows.Controls.Primitives.PlacementMode.Bottom); }
            else if (site != null)
            {
                var i = Ui.Img(16); Icons.Shell(i, exe);
                b = Ui.Hoverable(i, 8); b.Width = b.Height = 28; Ui.Tip(b, "用 " + (File.Exists(exe) ? BrowserName(exe) : "已经不在的浏览器") + " 打开", System.Windows.Controls.Primitives.PlacementMode.Bottom);
            }
            else b = Pill(string.IsNullOrEmpty(exe) ? "Windows 默认" : File.Exists(exe) ? BrowserName(exe) : "已经不在了");
            b.Tag = "browser";
            Ui.Click(b, () => Pop(BrowserMenu(site, ShowSettings), b));
            return b;
        }
    }
}
