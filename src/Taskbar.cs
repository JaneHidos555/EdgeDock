using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace EdgeDock
{
    // Hides the Windows taskbar on every screen and brings it back the way it was.
    // Auto-hide is switched on as well, because otherwise its strip would stay reserved and empty.
    public static class Taskbar
    {
        [StructLayout(LayoutKind.Sequential)]
        struct APPBARDATA { public int cb; public IntPtr h; public int msg, edge; public Native.RECT rc; public IntPtr l; }
        [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(int m, ref APPBARDATA d);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        const int GetState = 4, SetState = 10, AutoHide = 1;

        static volatile bool active;

        static List<IntPtr> Bars()
        {
            var r = new List<IntPtr>();
            foreach (string c in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
                for (IntPtr h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, c, null); h != IntPtr.Zero; h = FindWindowEx(IntPtr.Zero, h, c, null)) if (Tray.IsReal(h)) r.Add(h);
#if WIN7
            // The start button is a window of its own, owned by the taskbar.
            foreach (var bar in r.ToArray())
                for (IntPtr h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Button", null); h != IntPtr.Zero; h = FindWindowEx(IntPtr.Zero, h, "Button", null))
                    if (Native.GetWindow(h, 4) == bar) r.Add(h);
#endif
            return r;
        }

        static int State
        {
            get { var d = new APPBARDATA { cb = Marshal.SizeOf(typeof(APPBARDATA)) }; return (int)SHAppBarMessage(GetState, ref d); }
            set { var d = new APPBARDATA { cb = Marshal.SizeOf(typeof(APPBARDATA)), l = new IntPtr(value) }; SHAppBarMessage(SetState, ref d); }
        }

        public static void Set(bool hide)
        {
            var c = Store.C;
            if (hide && !c.HideTaskbar) c.TaskbarState = State; // what to return to, also after a crash
            c.HideTaskbar = hide; Store.Save();
            if (hide) Apply(); else Restore();
        }

        public static void Apply()
        {
            active = true;
            if ((State & AutoHide) == 0) State = State | AutoHide;
            foreach (var h in Bars()) Native.ShowWindow(h, 0);
        }

        // Also called when the program ends: nobody should be left without a taskbar.
        public static void Restore()
        {
            if (!active) return;
            active = false;
            State = Store.C.TaskbarState;
            foreach (var h in Bars()) Native.ShowWindow(h, 8);
        }

        // Windows shows the taskbar again now and then, for example after Explorer restarts.
        public static void Keep()
        {
            if (!active) return;
            foreach (var h in Bars()) if (Native.IsWindowVisible(h)) { Apply(); return; }
        }
    }
}
