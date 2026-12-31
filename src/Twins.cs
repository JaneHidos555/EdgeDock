using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace EdgeDock
{
    // A program is started by one file and runs as another, or names itself in two ways. It still has one icon only.
    public partial class PanelWindow
    {
        static bool Web(string exe, string aumid) { return !string.IsNullOrEmpty(aumid) && (aumid.IndexOf("_crx_", StringComparison.OrdinalIgnoreCase) >= 0 || Scanner.IsBrowser(exe) && Util.IsPage(aumid)); }
        static bool Within(string a, string b) // the folder of a is that of b, or around it; not a folder where everything lies
        {
            string d = Path.GetDirectoryName(a), e = Path.GetDirectoryName(b); if (d == null || e == null || d.Split('\\').Length < 3) return false; string leaf = Path.GetFileName(d);
            if (d.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase) || new[] { "Programs", "Desktop", "Downloads" }.Contains(leaf, StringComparer.OrdinalIgnoreCase)) return false;
            return (e + "\\").StartsWith(d + "\\", StringComparison.OrdinalIgnoreCase);
        }
        internal static bool Twins(string exe, string name, string aumid, RunningApp r)
        {
            if (string.IsNullOrEmpty(exe) || string.IsNullOrEmpty(r.Exe) || Named.IsHost(exe) || Named.IsHost(r.Exe) || Web(exe, aumid) || Web(r.Exe, r.Aumid)) return false;
            bool called = string.Equals(name, r.Name, StringComparison.OrdinalIgnoreCase) || File.Exists(exe) && string.Equals(Named.Of(exe), r.Name, StringComparison.OrdinalIgnoreCase);
            if (Named.Same(exe, r.Exe)) return called || !File.Exists(exe);
            return called && (Within(exe, r.Exe) || Within(r.Exe, exe));
        }
        static RunningApp Joined(List<RunningApp> l) { return l.Count == 0 ? null : l.Count == 1 ? l[0] : new RunningApp { Key = l[0].Key, Name = l[0].Name, Exe = l[0].Exe, Aumid = l[0].Aumid, Windows = l.SelectMany(x => x.Windows).ToList() }; }
        // What runs of something that is pinned. What is pinned by itself belongs to that.
        RunningApp Runs(AppItem a, List<AppItem> pins)
        {
            return Joined(snap.Apps.Where(r => r.Key == a.Key || !pins.Any(p => p.Key == r.Key) && pins.FirstOrDefault(p => Twins(p.Exe ?? p.Path, p.Name, p.Aumid, r)) == a).OrderBy(r => r.Key == a.Key ? 0 : 1).ToList());
        }
        List<RunningApp> Loose(List<AppItem> pins)
        {
            var l = new List<List<RunningApp>>();
            foreach (var r in snap.Apps.Where(r => !pins.Any(p => p.Key == r.Key || Twins(p.Exe ?? p.Path, p.Name, p.Aumid, r))))
            { var with = l.FirstOrDefault(g => Twins(g[0].Exe, g[0].Name, g[0].Aumid, r)); if (with != null) with.Add(r); else l.Add(new List<RunningApp> { r }); }
            return l.Select(Joined).ToList();
        }
    }
}
