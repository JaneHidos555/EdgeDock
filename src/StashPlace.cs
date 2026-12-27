using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using WF = System.Windows.Forms;

namespace EdgeDock
{
    // Where the pictures and copies of the stash are kept, how much room they take and when old ones go.
    public partial class PanelWindow
    {
        const string PlaceName = "Portside 暂存", PlaceBefore = "EdgeDock 暂存";
        static readonly int[] StashAges = { 0, 30, 90, 365 };
        bool stashMoving; DateTime swept;

        void StashPage(Panel p)
        {
            var c = Store.C;
            ClipSettings(p);
            Heading(p, "暂存占用");
            var g = Group(p);
            int n = StashStore.Chats.Sum(x => x.Items.Count); var own = StashStore.OwnFiles(); long size = 0;
            foreach (string f in own) try { size += new FileInfo(f).Length; } catch (IOException) { }
            Line(g, "现在有 " + n + " 条", Ui.Text(Amount(size), 13, Theme.Text, true), "截图、粘贴的图片会存一份在电脑上。拖进来的文件只记住位置，不会再占一份空间。");
            Choice(g, "自动清理", new[] { "不清理", "30 天", "90 天", "1 年" }, Math.Max(0, Array.IndexOf(StashAges, c.StashDays)), i => SetStashDays(StashAges[i]));
            var why = Note("只清理超过这个时间的内容，加了书签或打了 ✕ 的会留下。拖进来的原文件不会被删。"); why.Margin = new Thickness(9, 0, 9, 9); g.Children.Add(why);

            Heading(p, "存放位置");
            g = Group(p);
            var acts = new StackPanel { Orientation = Orientation.Horizontal };
            if (stashMoving) acts.Children.Add(Ui.Text("正在搬…", 12.5, Theme.Sub));
            else
            {
                acts.Children.Add(Act("打开", () => { try { Directory.CreateDirectory(StashStore.Dir); OpenPath(StashStore.Dir); } catch (Exception e) { Held(() => Ui.Say("打不开这个位置：" + e.Message)); } }));
                acts.Children.Add(Act("更改…", ChooseStashDir));
            }
            Line(g, "图片和文件", acts, StashStore.Dir);
            if (!string.IsNullOrEmpty(c.StashDir) && !stashMoving) Link(g, "\uE72C", "恢复默认位置", () => MoveStashTo(null));
            why = Note("更改时，已经存下的图片会一起搬过去。文字很小，和设置一起留在配置文件夹里。"); why.Margin = new Thickness(9, 2, 9, 9); g.Children.Add(why);
        }

        static string Amount(long b) { return b < 1024 ? (b == 0 ? "0" : "1") + " KB" : b < 1048576 ? b / 1024 + " KB" : b < 1073741824 ? (b / 1048576.0).ToString("0.0") + " MB" : (b / 1073741824.0).ToString("0.0") + " GB"; }

        void SetStashDays(int days)
        {
            Held(() =>
            {
                int n = StashStore.Old(days).Count;
                if (n > 0 && !Ui.Sure("清理 " + n + " 条旧内容？", "超过 " + days + " 天、没加书签也没打 ✕ 的内容现在就会删除，找不回来。以后到时间的也会自动清理。\n拖进来的原文件不受影响。", "清理")) return;
                Store.C.StashDays = days; Store.Save(); swept = DateTime.MinValue; SweepStash();
            });
            ShowSettings();
        }

        // Once a day, never while something is being written or moved.
        void SweepStash()
        {
            if (Store.C.StashDays <= 0 || stashMoving || editing != null || (DateTime.UtcNow - swept).TotalHours < 24) return;
            swept = DateTime.UtcNow;
            var old = StashStore.Old(Store.C.StashDays);
            if (old.Count > 0) StashStore.RemoveAll(old);
        }

        void ChooseStashDir()
        {
            string to = null;
            Held(() =>
            {
                using (var d = new WF.FolderBrowserDialog { Description = "选择暂存放在哪里，会在里面建一个「" + PlaceName + "」文件夹" })
                    if (d.ShowDialog() == WF.DialogResult.OK) to = d.SelectedPath;
            });
            if (to == null) return;
            MoveStashTo(Util.FileTitle(to) == PlaceName || Util.FileTitle(to) == PlaceBefore ? to : Path.Combine(to, PlaceName));
        }

        // Copies first, then changes the list, and only when that is safely written the old files go.
        // Whatever fails on the way leaves everything as it was.
        async void MoveStashTo(string dir)
        {
            string to = dir ?? StashStore.DefaultDir;
            if (stashMoving || string.Equals(to.TrimEnd('\\'), StashStore.Dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;
            stashMoving = true; if (settingsOpen) ShowSettings();
            string error = await StashStore.Relocate(dir, to);
            stashMoving = false; if (settingsOpen) ShowSettings();
            if (error != null) Held(() => Ui.Say("没有搬成，内容都还在原来的位置。\n" + error));
        }
    }

    public static partial class StashStore
    {
        public static readonly string DefaultDir = Path.Combine(Store.Dir, "stash");
        public static string Dir { get { return Store.C == null || string.IsNullOrEmpty(Store.C.StashDir) ? DefaultDir : Store.C.StashDir; } }
        static bool Below(string f, string dir) { return f.StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }
        static bool Own(string f) { return Below(f, Dir) || Below(f, DefaultDir); }

        public static List<string> OwnFiles()
        {
            return Chats.SelectMany(c => c.Items).Where(i => i.File != null && Own(i.File)).Select(i => i.File).Distinct(StringComparer.OrdinalIgnoreCase).Where(File.Exists).ToList();
        }

        public static List<StashItem> Old(int days)
        {
            if (days <= 0) return new List<StashItem>();
            long before = DateTime.Now.AddDays(-days).Ticks;
            return Chats.SelectMany(c => c.Items).Where(i => !i.Mark && (i.Signs == null || !i.Signs.Contains(Emoji.Open)) && i.Ticks > 0 && i.Ticks < before).ToList();
        }

        // Deletes a file only when it is our own copy and nothing else refers to it.
        public static void RemoveAll(ICollection<StashItem> list)
        {
            var gone = new HashSet<StashItem>(list);
            foreach (var c in Chats) c.Items.RemoveAll(gone.Contains);
            Save();
            var used = new HashSet<string>(Chats.SelectMany(c => c.Items).Where(i => i.File != null).Select(i => i.File), StringComparer.OrdinalIgnoreCase);
            foreach (string f in gone.Where(i => i.File != null && Own(i.File) && !used.Contains(i.File)).Select(i => i.File).Distinct(StringComparer.OrdinalIgnoreCase)) Delete(f);
        }
        static void Delete(string f) { try { File.Delete(f); } catch (IOException e) { Util.Log(e); } catch (UnauthorizedAccessException e) { Util.Log(e); } }

        static string Copy(string f, string to)
        {
            string t = Free(to, Path.GetFileName(f));
            try { File.Copy(f, t); if (new FileInfo(t).Length != new FileInfo(f).Length) throw new IOException("复制后大小不一致：" + Path.GetFileName(f)); }
            catch { if (File.Exists(t)) Delete(t); throw; }
            return t;
        }

        // Returns what went wrong, or null.
        public static async Task<string> Relocate(string setting, string to)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); string was = Store.C.StashDir;
            try
            {
                var files = OwnFiles();
                await Task.Run(() =>
                {
                    Directory.CreateDirectory(to);
                    string probe = Free(to, "test.tmp"); File.WriteAllText(probe, ""); File.Delete(probe);
                    foreach (string f in files) map[f] = Copy(f, to);
                });
                foreach (string f in OwnFiles()) if (!map.ContainsKey(f)) map[f] = Copy(f, to); // came in meanwhile
                var moved = Chats.SelectMany(c => c.Items).Where(i => i.File != null && map.ContainsKey(i.File)).Select(i => Tuple.Create(i, i.File)).ToList();
                foreach (var m in moved) m.Item1.File = map[m.Item2];
                Store.C.StashDir = setting; Save(); Store.Save();
                var check = Store.Read<StashBook>(FilePath); var conf = Store.Read<Config>(Store.FilePath);
                if (check == null || conf == null || (conf.StashDir ?? "") != (setting ?? "") || check.Chats.SelectMany(c => c.Items).Count(i => i.File != null && Below(i.File, to)) < moved.Count)
                {
                    foreach (var m in moved) m.Item1.File = m.Item2;
                    Store.C.StashDir = was; Save(); Store.Save();
                    throw new IOException("新位置没能记下来");
                }
            }
            catch (Exception e)
            {
                Util.Log(e);
                foreach (string f in map.Values) Delete(f);
                return e.Message;
            }
            var used = new HashSet<string>(Chats.SelectMany(c => c.Items).Where(i => i.File != null).Select(i => i.File), StringComparer.OrdinalIgnoreCase);
            foreach (var m in map) { if (!used.Contains(m.Key)) Delete(m.Key); if (!used.Contains(m.Value)) Delete(m.Value); } // the second: removed from the list meanwhile
            return null;
        }
    }
}
