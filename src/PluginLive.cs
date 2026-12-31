using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace EdgeDock
{
    // A plugin that stays open, to keep in touch with a device for instance. It prints its rows as one line of JSON whenever something
    // changes, and is told line by line what was done with them. When its input ends it has to go; what does not go is ended.
    public class Live
    {
        const int MostLine = 400000, MostMail = 300;
        public readonly Plugin P; public readonly DateTime Born = DateTime.UtcNow;
        readonly Process q; readonly Stream to; readonly Action<Live, string> heard; readonly Action<Live> gone;
        readonly List<KeyValuePair<string, string>> mail = new List<KeyValuePair<string, string>>(); readonly Queue<string> bad = new Queue<string>(); bool closing;

        public Live(Plugin p, Process q, Action<Live, string> heard, Action<Live> gone)
        {
            P = p; this.q = q; this.heard = heard; this.gone = gone; to = q.StandardInput.BaseStream; Cage.Put(q);
            q.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (bad) { bad.Enqueue(e.Data.Length > 500 ? e.Data.Substring(0, 500) : e.Data); if (bad.Count > 60) bad.Dequeue(); } }; q.BeginErrorReadLine();
            new Thread(Write, 262144) { IsBackground = true }.Start(); new Thread(Read, 262144) { IsBackground = true }.Start();
        }

        // Only plain letters go out, so that it does not matter which code page the other side reads with.
        internal static string Plain(string json) { var b = new StringBuilder(json.Length + 8); foreach (char c in json) if (c < 128) b.Append(c); else b.Append("\\u").Append(((int)c).ToString("x4")); return b.ToString(); }
        // With a key: takes the place of what is still waiting under the same one.
        public void Say(string json, string key = null)
        {
            lock (mail)
            {
                if (closing) return; int i = key == null ? -1 : mail.FindIndex(m => m.Key == key); if (i >= 0) mail.RemoveAt(i); else if (mail.Count >= MostMail) mail.RemoveAt(0);
                mail.Add(new KeyValuePair<string, string>(key, Plain(json))); Monitor.Pulse(mail);
            }
        }
        void Write()
        {
            try
            {
                for (; ; )
                {
                    string s; lock (mail) { while (mail.Count == 0 && !closing) Monitor.Wait(mail); if (mail.Count == 0) break; s = mail[0].Value; mail.RemoveAt(0); }
                    var b = Encoding.ASCII.GetBytes(s + "\n"); to.Write(b, 0, b.Length); to.Flush();
                }
            }
            catch (Exception) { } // it is gone, the reader notices
            try { to.Close(); } catch (Exception) { }
        }
        void Read()
        {
            var b = new StringBuilder(); var part = new char[8192]; int n; bool over = false;
            try
            {
                while ((n = q.StandardOutput.Read(part, 0, part.Length)) > 0)
                    for (int i = 0; i < n; i++)
                    {
                        if (part[i] != '\n') { if (b.Length < MostLine) b.Append(part[i]); else over = true; continue; }
                        string s = b.ToString().Trim().TrimStart('\uFEFF'); b.Clear(); if (over) s = null; over = false; if (s == null || s.Length > 0) heard(this, s);
                    }
            }
            catch (Exception) { }
            End(1500); gone(this);
        }
        public void Close() { lock (mail) { closing = true; Monitor.Pulse(mail); } }
        public void End(int ms)
        {
            Close();
            try { if (!q.WaitForExit(ms)) { q.Kill(); q.WaitForExit(1000); } } catch (Exception) { }
        }
        // What it said about its trouble, kept beside its data for the one who writes it.
        public void Note()
        {
            try
            {
                string[] all; lock (bad) all = bad.ToArray(); int code = 0; try { code = q.ExitCode; } catch (Exception) { }
                File.WriteAllText(Path.Combine(Plugins.Own(P.Id), "error.txt"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  代码 " + code + "\r\n" + string.Join("\r\n", all) + "\r\n", new UTF8Encoding(true));
            }
            catch (Exception e) { Util.Log(e); }
        }

        // Whatever happens to Portside, these programs end with it. What they start themselves may stay.
        static class Cage
        {
            [StructLayout(LayoutKind.Sequential)] struct Limits { public long A, B; public uint Flags; public UIntPtr C, D; public uint E; public UIntPtr F; public uint G, H; public ulong I1, I2, I3, I4, I5, I6; public UIntPtr J, K, L, M; }
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr a, string name);
            [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int kind, ref Limits l, int size);
            [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
            static readonly IntPtr job = Make();
            static IntPtr Make() { var j = CreateJobObject(IntPtr.Zero, null); var l = new Limits { Flags = 0x3000 }; SetInformationJobObject(j, 9, ref l, Marshal.SizeOf(typeof(Limits))); return j; }
            public static void Put(Process q) { try { AssignProcessToJobObject(job, q.Handle); } catch (Exception) { } }
        }
    }

    public partial class Plugin
    {
        public bool Stay; public Live Live; public int Fails; internal string Heard; internal int Told; internal DateTime Redrawn;
        // What was just set by hand counts until the plugin had time to answer.
        internal readonly Dictionary<string, KeyValuePair<DateTime, object>> Touch = new Dictionary<string, KeyValuePair<DateTime, object>>();
        internal bool Touched(Row r) { KeyValuePair<DateTime, object> t; return Touch.TryGetValue(r.Name, out t) && (DateTime.UtcNow - t.Key).TotalSeconds < (!Stay && Busy ? 16 : 1.5); }
        internal object Now(Row r) { return Touched(r) ? Touch[r.Name].Value : r.Value; }
        internal bool Dials { get { return Rows.Any(r => r.Kind != null); } }
    }

    public static partial class Plugins
    {
        static readonly List<Live> lives = new List<Live>(); static bool over, seen; static readonly int[] Pauses = { 2, 5, 15, 60 };
        public static event Action<Plugin> Stirred; // the same rows with new values
        static void OnUi(Action a) { var app = Application.Current; if (app != null) app.Dispatcher.BeginInvoke(a, System.Windows.Threading.DispatcherPriority.Background); }

        // Sees to it that those that stay are open, and only those.
        public static void Keep()
        {
            bool may = !over && !Store.C.Light;
            foreach (var x in lives.ToList()) if (!may || !x.P.On || !All.Contains(x.P)) { var l = x; Drop(l); Task.Run(() => l.End(2000)); }
            if (may) foreach (var p in All.ToList()) if (p.Stay && p.On && p.Live == null && !p.Busy && p.Fails <= Pauses.Length && DateTime.UtcNow >= p.Next) Open(p);
        }
        static void Drop(Live l) { lives.Remove(l); if (l.P.Live == l) l.P.Live = null; }
        // Before its files are touched.
        public static void Halt(string id) { foreach (var l in lives.Where(x => x.P.Id == id).ToList()) { Drop(l); l.End(1500); } }
        public static void End()
        {
            over = true; var all = lives.ToList(); lives.Clear(); foreach (var l in all) l.Close();
            var end = DateTime.UtcNow.AddMilliseconds(1000); foreach (var l in all) l.End(Math.Max(0, (int)(end - DateTime.UtcNow).TotalMilliseconds));
        }
        public static void Again(Plugin p) { Halt(p.Id); p.Fails = 0; p.Next = DateTime.MinValue; Keep(); }

        static async void Open(Plugin p)
        {
            p.Busy = true; Process q = null; string fault = null;
            try { q = await Task.Run(() => Run(p, new string[0], true)); }
            catch (Plain e) { fault = e.Message; }
            catch (Exception e) { Util.Log(e); fault = "没能运行：" + e.Message; }
            p.Busy = false;
            if (fault != null) { p.Fails = Pauses.Length + 1; Trouble(p, fault); return; }
            var l = new Live(p, q, Heard, x => OnUi(() => Gone(x))); p.Live = l; p.Last = null; lives.Add(l); l.Say("{\"type\":\"show\",\"open\":" + (seen ? "true" : "false") + "}", "show"); Keep(); // it may have been switched off meanwhile
        }
        static void Gone(Live l)
        {
            if (!lives.Contains(l)) return; var p = l.P; Drop(l); l.Note(); if ((DateTime.UtcNow - l.Born).TotalSeconds > 60) p.Fails = 0;
            p.Fails++; if (p.Fails > Pauses.Length) { Trouble(p, "插件停了，点一下再试"); return; }
            int s = Pauses[p.Fails - 1]; p.Next = DateTime.UtcNow.AddSeconds(s); Trouble(p, "插件停了，正在重新打开"); Task.Delay(s * 1000 + 50).ContinueWith(t => OnUi(Keep));
        }
        static void Trouble(Plugin p, string say) { p.Last = null; Take(p, new List<Row> { Fault(p, say) }); }

        // From the thread that reads. However much a plugin prints, only the last line of a moment is looked at, and still less while nobody looks.
        static void Heard(Live l, string s)
        {
            l.P.Heard = s; if (Interlocked.Exchange(ref l.P.Told, 1) == 0) Task.Delay(!seen ? 1000 : (DateTime.UtcNow - l.P.Redrawn).TotalMilliseconds < 400 ? 300 : 50).ContinueWith(t => OnUi(() => Look(l)));
        }
        static void Look(Live l)
        {
            var p = l.P; Interlocked.Exchange(ref p.Told, 0); string s = p.Heard; if (p.Live != l || s != null && s == p.Last) return; p.Last = s; List<Row> rows;
            try { if (s == null) throw new Plain("输出太多了"); rows = Read(p, s); } catch (Plain e) { rows = new List<Row> { Fault(p, e.Message) }; } catch (Exception) { rows = new List<Row> { Fault(p, "输出的不是正确的 JSON") }; }
            Take(p, rows);
        }
        static string Shape(Row r)
        {
            return string.Join("\u0001", r.Key, r.Title, r.Kind, r.Name, r.Glyph, r.Icon, r.Short, r.Button, r.Acts, r.Remind, r.Warn, r.Idle, r.Stay, r.Button ? r.Time : r.Time == null ? "" : "x", r.Until == null, r.From == null, r.Part < 0, r.Min, r.Max, r.Step, r.Unit, r.Tint, r.SubTint, r.Of == null ? "" : string.Join("\u0002", r.Of.Select(o => o[0] + "\u0003" + o[1])));
        }
        // The same rows with other values are filled into what is there, so that nothing is drawn anew under the mouse.
        static void Take(Plugin p, List<Row> now)
        {
            Listen(p, now);
            var was = p.Rows; bool same = was.Count == now.Count; for (int i = 0; same && i < now.Count; i++) same = Shape(was[i]) == Shape(now[i]);
            if (!same) { p.Rows = now; p.Redrawn = DateTime.UtcNow; Tell(); return; }
            for (int i = 0; i < now.Count; i++) { var a = was[i]; var b = now[i]; a.Time = b.Time; a.Part = b.Part; a.Until = b.Until; a.Wake = b.Wake; a.Remind = b.Remind; a.From = b.From; a.Value = b.Value; a.Open = b.Open; a.Set = b.Set; }
            if (Stirred != null) Stirred(p);
        }
        // The panel came out or went away.
        public static void Seen(bool now)
        {
            if (seen == now) return; seen = now; foreach (var l in lives.ToList()) { l.Say("{\"type\":\"show\",\"open\":" + (now ? "true" : "false") + "}", "show"); if (now && l.P.Told != 0) Look(l); }
        }

        // ---------- what can be set in a row ----------

        static double Num(IDictionary<string, object> r, string k, double other) { double n; return double.TryParse(Str(r, k), NumberStyles.Float, CultureInfo.InvariantCulture, out n) && Math.Abs(n) < 1e9 ? n : other; }
        static void Dial(Plugin p, Row row, IDictionary<string, object> r)
        {
            string kind = Str(r, "type"); if (kind != "number" && kind != "switch" && kind != "choice") return;
            string key = Str(r, "key", 60); if (key == null) throw new Plain("「" + row.Title + "」没有写 key"); row.Kind = kind; row.Name = key; row.Button = row.Acts = false; row.Idle = true; row.Open = () => { }; row.Until = row.From = null; row.Part = -1;
            if (kind == "number")
            {
                row.Min = Num(r, "min", 0); row.Max = Num(r, "max", 100); if (row.Max <= row.Min) throw new Plain("「" + row.Title + "」的 max 要比 min 大");
                row.Step = Num(r, "step", 1); if (row.Step <= 0 || row.Step > row.Max - row.Min) throw new Plain("「" + row.Title + "」的 step 不对"); row.Unit = Str(r, "unit", 8); row.Value = Snap(row, Num(r, "value", row.Min));
            }
            else if (kind == "switch") { object v; row.Value = r.TryGetValue("value", out v) && v is bool && (bool)v; }
            else
            {
                object o; r.TryGetValue("options", out o); row.Of = new List<string[]>(); var l = o as System.Collections.IEnumerable; if (l != null && !(o is string)) foreach (object x in l.Cast<object>().Take(50))
                { var d = x as IDictionary<string, object>; string v = d == null ? Convert.ToString(x, CultureInfo.InvariantCulture) : Str(d, "value"); if (v != null) row.Of.Add(new[] { v, d == null ? v : Str(d, "name", 40) ?? v }); }
                if (row.Of.Count == 0) throw new Plain("「" + row.Title + "」没有写 options"); row.Value = Str(r, "value") ?? "";
            }
            DateTime last = DateTime.MinValue;
            row.Set = (v, done) =>
            {
                p.Touch[key] = new KeyValuePair<DateTime, object>(DateTime.UtcNow, v); if (!done && (!p.Stay || (DateTime.UtcNow - last).TotalMilliseconds < 40)) return; last = DateTime.UtcNow;
                if (!p.Stay) { Ask(p, new[] { key, v is bool ? (bool)v ? "true" : "false" : Convert.ToString(v, CultureInfo.InvariantCulture) }, true); return; }
                if (p.Live != null) p.Live.Say(new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "type", "set" }, { "key", key }, { "value", v }, { "done", done } }), "set:" + key);
            };
        }
        internal static double Snap(Row r, double v) { v = Math.Max(r.Min, Math.Min(r.Max, v)); return Math.Max(r.Min, Math.Min(r.Max, Math.Round(r.Min + Math.Round((v - r.Min) / r.Step) * r.Step, 6))); }
    }

    public partial class PanelWindow
    {
        readonly List<KeyValuePair<Plugin, Action>> plugMoves = new List<KeyValuePair<Plugin, Action>>(), popMoves = new List<KeyValuePair<Plugin, Action>>(), listMoves = new List<KeyValuePair<Plugin, Action>>(); // listMoves: in the list of windows
        void Stirred(Plugin p) { foreach (var m in plugMoves.Concat(popMoves).Concat(listMoves).Where(x => x.Key == p).ToList()) m.Value(); }
        Slide plugHeld; bool plugLate, listLate;
        // A slider is being pulled: nothing is drawn anew until it is let go.
        bool PlugHeld() { return plugHeld != null && plugHeld.IsMouseCaptured && (plugCards.IsAncestorOf(plugHeld) || dockLayer != null && dockLayer.IsAncestorOf(plugHeld)); }

        bool ListHeld() { return plugHeld != null && plugHeld.IsMouseCaptured && sections.IsAncestorOf(plugHeld); }
        static Brush Ink(Row r) { return Theme.Ink(r.Tint, Theme.Text); }
        static Brush SubInk(Row r) { return Theme.Ink(r.SubTint, Theme.Sub); }

        static string DialSays(Row r, double v) { return v.ToString("0.######", CultureInfo.InvariantCulture) + (r.Unit == null ? "" : r.Unit == "%" || r.Unit == "°" ? r.Unit : " " + r.Unit); }
        static string PickSays(Row r, object v) { string s = v as string; var o = r.Of.FirstOrDefault(x => x[0] == s); return o == null ? "选择" : o[1]; }

        FrameworkElement Dial(Plugin p, Row r, List<KeyValuePair<Plugin, Action>> moves)
        {
            Action<Action> follow = a => { moves.Add(new KeyValuePair<Plugin, Action>(p, a)); if (moves == plugMoves) plugTicks.Add(a); };
            var name = Ui.Text(r.Title, 12.5, Ink(r)); name.VerticalAlignment = VerticalAlignment.Center; var line = new DockPanel { Background = Brushes.Transparent };
            if (r.Kind == "number")
            {
                Func<double, double> part = v => (v - r.Min) / (r.Max - r.Min); double at = Convert.ToDouble(p.Now(r)); var num = Ui.Text(DialSays(r, at), 11.5, SubInk(r)); num.Margin = new Thickness(8, 0, 0, 0); num.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(num, Dock.Right); line.Children.Add(num); line.Children.Add(name);
                var s = new Slide { Value = part(at), Step = Math.Max(0.02, r.Step / (r.Max - r.Min)), Margin = new Thickness(-7, 1, -7, 1) };
                s.Changed = (v, done) => { double n = Plugins.Snap(r, r.Min + v * (r.Max - r.Min)); s.Set(part(n)); num.Text = DialSays(r, n); plugHeld = s; r.Set(n, done); if (done && plugLate) Dispatcher.BeginInvoke(new Action(DrawPlugins)); if (done && listLate) { listLate = false; Dispatcher.BeginInvoke(new Action(Redraw)); } };
                follow(() => { if (s.IsMouseCaptured) return; double v = Convert.ToDouble(p.Now(r)); s.Set(part(v)); string t = DialSays(r, v); if (num.Text != t) num.Text = t; });
                var all = new StackPanel(); all.Children.Add(line); all.Children.Add(s); return all;
            }
            if (r.Kind == "switch")
            {
                bool on = (bool)p.Now(r); var hold = new Border { Child = Knob(on), Margin = new Thickness(8, 1, 0, 1), VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(hold, Dock.Right); line.Children.Add(hold); line.Children.Add(name); line.Cursor = Cursors.Hand;
                Action<bool> show = v => { if (v == on) return; on = v; hold.Child = Knob(v); }; Ui.Click(line, () => { show(!on); r.Set(on, true); }); follow(() => show((bool)p.Now(r))); return line;
            }
            var say = Ui.Text(PickSays(r, p.Now(r)) + "  ▾", 12, Theme.Text); say.MaxWidth = Math.Max(70, CardW * 0.5); Border b = null;
            b = Ui.Hoverable(say, 8, Theme.Well); b.Padding = new Thickness(8, 2, 8, 3); b.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(b, Dock.Right); line.Children.Add(b); line.Children.Add(name);
            Ui.Click(b, () => { var m = Menu(); foreach (var x in r.Of) { var o = x; m.Items.Add(Ui.Item(o[1], () => { r.Set(o[0], true); say.Text = o[1] + "  ▾"; }, o[0] == p.Now(r) as string)); } Pop(m, b); });
            follow(() => { string t = PickSays(r, p.Now(r)) + "  ▾"; if (say.Text != t) say.Text = t; }); return line;
        }

        // The same in the menu that the icon of a plugin opens.
        MenuItem DialItem(Plugin p, Row r)
        {
            if (r.Kind != "choice") { var d = Dial(p, r, popMoves); d.Width = 230; if (r.Kind == "number") d.Margin = new Thickness(0, 3, 0, 2); return new MenuItem { Header = d, StaysOpenOnClick = true }; }
            var line = new DockPanel { MinWidth = 210 }; var say = Ui.Text(PickSays(r, p.Now(r)), 11.5, SubInk(r)); say.Margin = new Thickness(18, 0, 0, 0); say.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(say, Dock.Right); line.Children.Add(say); line.Children.Add(Ui.Text(r.Title, 12.5, Ink(r)));
            var it = new MenuItem { Header = line }; foreach (var x in r.Of) { var o = x; it.Items.Add(Ui.Item(o[1], () => r.Set(o[0], true), o[0] == p.Now(r) as string)); } return it;
        }
    }
}
