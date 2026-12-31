using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace EdgeDock
{
    // One thing that can be set for a plugin. The plugin names it in its plugin.json, Portside draws it and hands over what was chosen.
    public class Want
    {
        public string Key, Name, Note, Kind, Start = "", Unit; public int Min, Max = 100; public List<string[]> Of = new List<string[]>(); // Of: value and name

        public static List<Want> Read(IDictionary<string, object> d)
        {
            var res = new List<Want>(); object all; if (!d.TryGetValue("settings", out all) || all == null) return res;
            var list = all as object[]; if (list == null) throw new Plugins.Plain("settings 要写成一个数组");
            foreach (object x in list)
            {
                string at = "settings 第 " + (res.Count + 1) + " 项："; var s = x as IDictionary<string, object>; if (s == null) throw new Plugins.Plain(at + "格式不对");
                var w = new Want { Key = Plugins.Str(s, "key"), Name = Plugins.Str(s, "name", 30), Note = Plugins.Str(s, "note"), Kind = Plugins.Str(s, "type"), Unit = Plugins.Str(s, "unit", 10) ?? "" };
                if (w.Key == null || !Regex.IsMatch(w.Key, "^[A-Za-z][A-Za-z0-9_]{0,40}$") || res.Any(y => y.Key == w.Key)) throw new Plugins.Plain(at + "key 要用字母开头，只能有字母、数字和 _，不能重复");
                w.Name = w.Name ?? w.Key; object v; s.TryGetValue("default", out v); string start = Plugins.Str(s, "default", 2000);
                switch (w.Kind)
                {
                    case "switch": w.Start = v is bool && (bool)v ? "1" : "0"; break;
                    case "number":
                        w.Min = Whole(s, "min", 0); w.Max = Whole(s, "max", 100); if (w.Max <= w.Min) throw new Plugins.Plain(at + "max 要比 min 大");
                        w.Start = Math.Max(w.Min, Math.Min(w.Max, Whole(s, "default", w.Min))).ToString(); break;
                    case "choice":
                        object of; s.TryGetValue("options", out of); var o = of as object[]; if (o == null || o.Length < 2) throw new Plugins.Plain(at + "options 至少要写两个");
                        foreach (object y in o.Take(30))
                        {
                            var e = y as IDictionary<string, object>; string value = e == null ? Convert.ToString(y) : Plugins.Str(e, "value"); if (string.IsNullOrEmpty(value)) throw new Plugins.Plain(at + "options 里有空的");
                            w.Of.Add(new[] { value, e == null ? value : Plugins.Str(e, "name", 30) ?? value });
                        }
                        w.Start = w.Of.Any(y => y[0] == start) ? start : w.Of[0][0]; break;
                    case "text": w.Start = start ?? ""; break;
                    case "list": var l = v as object[]; w.Start = l == null ? "" : string.Join("\n", l.Select(Convert.ToString)); break;
                    default: throw new Plugins.Plain(at + "type 只能是 switch、number、choice、text 或 list");
                }
                res.Add(w); if (res.Count == 30) break;
            }
            return res;
        }
        static int Whole(IDictionary<string, object> s, string k, int other) { int n; return int.TryParse(Plugins.Str(s, k), out n) ? Math.Max(-1000000, Math.Min(1000000, n)) : other; }

        // What was chosen, as long as it is still possible: the plugin may have changed since.
        public string Now(Plugin p)
        {
            string v = p.Get(Key); int n; if (v == null) return Start;
            if (Kind == "number") return int.TryParse(v, out n) ? Math.Max(Min, Math.Min(Max, n)).ToString() : Start;
            return Kind == "choice" && !Of.Any(o => o[0] == v) ? Start : v;
        }
        public static string[] Lines(string s) { return s.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries); }
        public object Typed(Plugin p)
        {
            string v = Now(p); return Kind == "switch" ? v == "1" : Kind == "number" ? int.Parse(v) : Kind == "list" ? (object)Lines(v) : v;
        }
    }

    public partial class Plugin
    {
        public string Get(string key) { Dictionary<string, string> d; string v; return Store.C.PluginSet.TryGetValue(Id, out d) && d != null && d.TryGetValue(key, out v) ? v : null; }
        // Null, or what it would be anyway: nothing to keep.
        public void Set(string key, string v)
        {
            Dictionary<string, string> d; if (!Store.C.PluginSet.TryGetValue(Id, out d) || d == null) d = Store.C.PluginSet[Id] = new Dictionary<string, string>();
            var w = Wants.FirstOrDefault(x => x.Key == key); if (v == null || w != null && v == w.Start) d.Remove(key); else d[key] = v;
            if (d.Count == 0) Store.C.PluginSet.Remove(Id); Plugins.Renew(this);
        }
        int Number(string key) { int n; return int.TryParse(Get(key), out n) ? n : 0; }
        public int Most { get { return Number("@rows"); } } // 0: all
        public int Slowly { get { return Number("@every"); } } // 0: as the plugin wants it
        public int Pace { get { int n = Slowly; return n > 0 ? Math.Max(5, Math.Min(86400, n)) : Every; } }
        public string Chosen()
        {
            string s = new JavaScriptSerializer().Serialize(Wants.ToDictionary(w => w.Key, w => w.Typed(this)));
            if (s.Length > 30000) throw new Plugins.Plain("设置里的内容太多了，删掉一些"); return s;
        }
    }

    public partial class PanelWindow
    {
        string plugOpen; // the plugin whose settings are unfolded

        void DropPlugin(Plugin it)
        {
            Held(() =>
            {
                if (!Ui.Sure("删除「" + it.Name + "」？", "插件的文件会放进回收站，它自己存的数据和设置会留着。", "删除")) return;
                if (it.Fault == null) { Plugins.Halt(it.Id); Plugins.Switch(it, false); } Recycle(it.Dir); Plugins.Scan(); ShowSettings();
            });
        }

        static string Often(int s) { return s < 60 ? s + " 秒" : s < 3600 ? (s % 60 == 0 ? s / 60 + " 分钟" : s + " 秒") : s % 3600 == 0 ? s / 3600 + " 小时" : s / 60 + " 分钟"; }

        void PluginChoices(Panel g, Plugin it)
        {
            var own = g;
            if (it.HasUi) // optional embedded view: the link only works while the plugin is on, like every other way of running it
            {
                if (it.On) Link(own, "\uE8A7", "打开界面", () => OpenPluginUi(it));
                else { var off = Note("打开这个插件以后，可以在这里进入它的界面。"); off.Margin = new Thickness(9, 4, 9, 6); own.Children.Add(off); }
            }
            Action<string, string> set = (k, v) => { it.Set(k, v); ShowSettings(); };
            foreach (var x in it.Wants)
            {
                var w = x; string now = w.Now(it);
                if (w.Kind == "switch") { Toggle(own, w.Name, now == "1", v => set(w.Key, v ? "1" : "0"), w.Note); continue; }
                if (w.Kind == "number") Range(own, w.Name, int.Parse(now), w.Min, w.Max, int.Parse(w.Start), n => n + (w.Unit.Length > 0 ? " " + w.Unit : ""), n => set(w.Key, n.ToString()));
                else if (w.Kind == "choice") Pick(own, w.Name, w.Of.Select(o => o[1]).ToArray(), w.Of.FindIndex(o => o[0] == now), i => set(w.Key, w.Of[i][0]));
                else if (w.Kind == "text")
                {
                    string say = now.Length == 0 ? "填写…" : now.Length > 14 ? now.Substring(0, 13) + "…" : now;
                    Line(own, w.Name, Act(say, () => Held(() => { var r = Ui.Ask(w.Name, new[] { w.Note ?? it.Name }, new[] { now }); if (r != null) set(w.Key, r[0].Length > 2000 ? r[0].Substring(0, 2000) : r[0]); })));
                }
                else
                {
                    var l = Want.Lines(now).ToList(); Action save = () => set(w.Key, string.Join("\n", l)); Line(own, w.Name, null);
                    for (int k = 0; k < l.Count; k++)
                    {
                        int i = k; Entry(own, l[i], () => Held(() => { var r = Ui.Ask(w.Name, new[] { w.Note ?? it.Name }, new[] { l[i] }); if (r == null) return; if (r[0].Length == 0) l.RemoveAt(i); else l[i] = r[0]; save(); }), () => { l.RemoveAt(i); save(); });
                    }
                    Link(own, "\uE710", "添加…", () => Held(() => { var r = Ui.Ask(w.Name, new[] { w.Note ?? it.Name }, new[] { "" }); if (r != null && r[0].Length > 0) { l.Add(r[0]); save(); } }));
                }
                if (w.Note != null) { var t = Note(w.Note); t.Margin = new Thickness(9, w.Kind == "number" ? -2 : 0, 9, 8); own.Children.Add(t); }
            }
            // These every plugin has, whether its author thought of settings or not.
            PlaceChoice(own, it, set);
            if (it.Stay) { var on = Note("这个插件一直开着，不用定时刷新。"); on.Margin = new Thickness(9, 2, 9, 6); own.Children.Add(on); if (it.On) Link(own, "\uE72C", "重新启动它", () => Plugins.Again(it)); }
            else {
            var paces = new List<int> { 0, 10, 60, 600, 3600 }; if (!paces.Contains(it.Slowly)) paces.Add(it.Slowly);
            Pick(own, "多久刷新一次", paces.Select(n => n == 0 ? "默认（" + Often(it.Every) + "）" : Often(n)).ToArray(), paces.IndexOf(it.Slowly), i => set("@every", paces[i] == 0 ? null : paces[i].ToString()));
            }
            var rows = new List<int> { 3, 5, 10, 0 }; if (!rows.Contains(it.Most)) rows.Insert(0, it.Most);
            Choice(own, "最多显示几行", rows.Select(n => n == 0 ? "全部" : n.ToString()).ToArray(), rows.IndexOf(it.Most), i => set("@rows", rows[i] == 0 ? null : rows[i].ToString()));
            if (it.Wants.Count == 0) { var none = Note("作者没有给这个插件写别的选项。"); none.Margin = new Thickness(9, 2, 9, 6); own.Children.Add(none); }
            if (Store.C.PluginSet.ContainsKey(it.Id)) Link(own, "\uE7A7", "恢复默认设置", () => { Store.C.PluginSet.Remove(it.Id); Plugins.Renew(it); ShowSettings(); });
            Link(own, "\uE838", "打开它的数据文件夹", () => { string d = Plugins.Own(it.Id); Directory.CreateDirectory(d); Util.Start(d); });
            Link(own, "\uE74D", "删除插件", () => DropPlugin(it));
        }

        // Side by side as long as there is room, otherwise a menu.
        void Pick(Panel g, string label, string[] names, int current, Action<int> set)
        {
            if (names.Length <= 4 && names.Sum(n => n.Length) + label.Length <= 15) { Choice(g, label, names, current, set); return; }
            Border b = null; b = Act(names[current] + "  ▾", () =>
            {
                var m = Menu(); for (int k = 0; k < names.Length; k++) { int i = k; m.Items.Add(Ui.Item(names[i], () => { if (i != current) set(i); }, i == current)); }
                m.PlacementTarget = b; m.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; m.IsOpen = true;
            });
            Line(g, label, b);
        }
    }
}
