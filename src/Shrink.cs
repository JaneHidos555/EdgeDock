using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using WF = System.Windows.Forms;

namespace EdgeDock
{
    // Before a window is minimized or brought back Windows asks the programs that show windows where the button of this one is, and
    // draws the movement to that place. The taskbar answers first and this answers last, so a window goes to the panel instead of
    // to the bottom. A thread of its own, because the window waits for the answer.
    public static class Shrink
    {
        [DllImport("user32.dll")] static extern bool RegisterShellHookWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool DeregisterShellHookWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string s);
        [StructLayout(LayoutKind.Sequential)] struct INFO { public IntPtr Window; public short L, T, R, B; }
        const int GetMinRect = 5;

        class Goal { public IntPtr Window; public Rectangle At; public DateTime When; }
        static volatile Goal goal; static Thread thread;

        // The place of a row or a symbol the user has just clicked.
        public static void To(IntPtr window, FrameworkElement e)
        {
            if (window == IntPtr.Zero || e == null || PresentationSource.FromVisual(e) == null) return;
            var a = e.PointToScreen(new System.Windows.Point(0, 0)); var b = e.PointToScreen(new System.Windows.Point(e.ActualWidth, e.ActualHeight));
            int high = Math.Max(8, (int)(b.Y - a.Y)); // the picture at the front of the row, not all of it
            goal = new Goal { Window = window, At = new Rectangle((int)a.X, (int)a.Y, Math.Min(high, Math.Max(8, (int)(b.X - a.X))), high), When = DateTime.UtcNow };
        }

        static Rectangle? Place(IntPtr window)
        {
            var g = goal;
            if (g != null && g.Window == window && (DateTime.UtcNow - g.When).TotalSeconds < 2) return g.At;
            if (!Store.C.HideTaskbar) return null; // the taskbar is there: its own answer is right
            var s = WF.Screen.FromHandle(window).Bounds;
            int at = PanelWindow.Side; if (at >= PanelWindow.AtTop) return new Rectangle(s.Left + s.Width / 2 - 20, at == PanelWindow.AtTop ? s.Top : s.Bottom - 40, 40, 40);
            return new Rectangle(at == PanelWindow.AtRight ? s.Right - 40 : s.Left, s.Top + s.Height / 2 - 20, 40, 40);
        }

        public static void Start()
        {
            if (thread != null) return;
            thread = new Thread(() =>
            {
                try { var l = new Listener(); l.CreateHandle(new WF.CreateParams { Caption = "" }); RegisterShellHookWindow(l.Handle); WF.Application.Run(); GC.KeepAlive(l); }
                catch (Exception e) { Util.Log(e); }
            }) { IsBackground = true, Name = "shrink" };
            thread.SetApartmentState(ApartmentState.STA); thread.Start();
        }

        class Listener : WF.NativeWindow
        {
            readonly int hook = RegisterWindowMessage("SHELLHOOK"), again = RegisterWindowMessage("TaskbarCreated"); WF.Timer late;
            protected override void WndProc(ref WF.Message m)
            {
                if (m.Msg == hook && m.WParam.ToInt64() == 1 && m.LParam != IntPtr.Zero) Alerts.Expect(m.LParam); // a new window
                if (m.Msg == hook && m.LParam != IntPtr.Zero) { long what = m.WParam.ToInt64() & 0xFFFF; if (what == 1 || what == 2 || what == 4 || what == 0x8004) Alerts.Stir(m.LParam, what == 4 || what == 0x8004); } // opened, put away, in front
                if (m.Msg == hook && (m.WParam.ToInt64() & 0xFFFF) == 0x8006 && m.LParam != IntPtr.Zero) Alerts.Flash(m.LParam); // the button of a window blinks
                if (m.Msg == hook && (m.WParam.ToInt64() & 0x7FFF) == GetMinRect && m.LParam != IntPtr.Zero)
                    try
                    {
                        var i = (INFO)Marshal.PtrToStructure(m.LParam, typeof(INFO)); var at = Place(i.Window);
                        if (at != null)
                        {
                            var r = at.Value; i.L = (short)r.Left; i.T = (short)r.Top; i.R = (short)r.Right; i.B = (short)r.Bottom;
                            Marshal.StructureToPtr(i, m.LParam, false); m.Result = new IntPtr(1); return;
                        }
                    }
                    catch (Exception e) { Util.Log(e); }
                if (m.Msg == again) // a new taskbar would answer after this one: go to the end of the line
                {
                    if (late == null) { late = new WF.Timer { Interval = 3000 }; late.Tick += (s, e) => { late.Stop(); DeregisterShellHookWindow(Handle); RegisterShellHookWindow(Handle); }; }
                    late.Stop(); late.Start();
                }
                base.WndProc(ref m);
            }
        }
    }
}
