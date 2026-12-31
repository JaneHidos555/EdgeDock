using System;

namespace EdgeDock
{
    // A window that stays open for days can lose its place in front, after sleep for instance. It is put back then.
    class OnTop
    {
        IntPtr passed; // is above in spite of that: Windows keeps some of its own there

        public void Keep(IntPtr h, bool anyway = false)
        {
            if (Native.ForegroundIsFullscreen(System.Windows.Forms.Screen.FromHandle(h).Bounds)) return;
            var over = Over(h);
            if (!anyway && Topmost(h) && (over == IntPtr.Zero || over == passed)) return;
            Native.SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x13); passed = Over(h);
        }
        static bool Topmost(IntPtr h) { return (Native.GetWindowLong(h, -20) & 8) != 0; }
        // An ordinary window of another program that lies above.
        static IntPtr Over(IntPtr h)
        {
            uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id, pid; int n = 0;
            for (var x = Native.GetWindow(h, 3); x != IntPtr.Zero && n < 500; x = Native.GetWindow(x, 3), n++)
            {
                if (!Native.IsWindowVisible(x) || Topmost(x)) continue;
                Native.GetWindowThreadProcessId(x, out pid); if (pid != me) return x;
            }
            return IntPtr.Zero;
        }
    }

    public partial class PanelWindow
    {
        readonly OnTop front = new OnTop();
        void StayOnTop() { if (shown && !moving) front.Keep(hwnd); }
        // Back from sleep or from the lock screen: the other windows come back little by little.
        public async void Woken()
        {
            foreach (int ms in new[] { 800, 3000 })
            {
                await System.Threading.Tasks.Task.Delay(ms);
                if (shown && !moving) front.Keep(hwnd, true); if (strip != null && Lean) strip.Woken(); if (capsule != null) capsule.Woken();
            }
        }
    }
}
