using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;

namespace EdgeDock
{
    public partial class Plugin { public bool Reminds; internal DateTime Belled; internal readonly HashSet<string> Rung = new HashSet<string>(); }

    // A plugin that reminds of something: it is run when its time has come, also while the panel is away, and a row with "remind" comes
    // out as a card. In between nothing of it runs.
    public static partial class Plugins
    {
        public static event Action<Plugin, Row> Rang; // null: what it reminded of is over
        static DispatcherTimer bell;
        static void Bells()
        {
            bool any = !Store.C.Light && All.Any(p => p.On && p.Reminds && !p.Stay);
            foreach (var p in All) if (!p.On && p.Rung.Count > 0) { p.Rung.Clear(); if (Rang != null) Rang(p, null); }
            if (!any) { if (bell != null) bell.Stop(); return; }
            if (bell == null) { bell = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(5) }; bell.Tick += (s, e) => { try { Bell(); } catch (Exception x) { Util.Log(x); } }; }
            bell.Start();
        }
        static void Bell()
        {
            var now = DateTime.UtcNow;
            foreach (var p in All.Where(x => x.On && x.Reminds && !x.Stay && !x.Busy && now >= x.Belled).ToList())
                if (p.Last == null || p.Rows.Any(r => r.Until <= now || r.Wake <= now)) { p.Belled = now.AddSeconds(15); Ask(p, null); }
        }
        // Each row calls once, as long as it is there.
        static void Listen(Plugin p, List<Row> now)
        {
            var calls = now.Where(r => r.Remind != null).ToList(); p.Rung.RemoveWhere(k => !calls.Any(r => r.Key == k)); if (Rang == null) return;
            if (calls.Count == 0) { Rang(p, null); return; }
            foreach (var r in calls) if (p.Rung.Add(r.Key)) Rang(p, r);
        }
    }
}
