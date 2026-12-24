using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace EdgeDock
{
    // While files are being dragged Windows keeps the wheel to itself. So for as long as something is dragged over the panel,
    // and no longer, the wheel is listened to before that, and turns the list under the mouse.
    public partial class PanelWindow
    {
        delegate IntPtr MouseHook(int code, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct MOUSEINFO { public Native.POINT At; public int Data, Flags, Time; public IntPtr Extra; }
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, MouseHook f, IntPtr module, int thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

        IntPtr wheelHook; MouseHook wheelCall; DispatcherTimer wheelEnd;

        void WheelWhileDragging()
        {
            if (wheelHook != IntPtr.Zero) return;
            if (wheelCall == null) wheelCall = OnWheelHook; // kept, or it would be cleared away while Windows still calls it
            wheelHook = SetWindowsHookEx(14, wheelCall, GetModuleHandle(null), 0); if (wheelHook == IntPtr.Zero) return;
            if (wheelEnd == null) { wheelEnd = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; wheelEnd.Tick += (s, e) => { if (!Pressed(1) && !Pressed(2)) NoWheel(); }; }
            wheelEnd.Start();
        }
        void NoWheel() { if (wheelEnd != null) wheelEnd.Stop(); if (wheelHook != IntPtr.Zero) UnhookWindowsHookEx(wheelHook); wheelHook = IntPtr.Zero; }

        IntPtr OnWheelHook(int code, IntPtr w, IntPtr l)
        {
            if (code == 0 && w == new IntPtr(0x20A))
            {
                var m = (MOUSEINFO)Marshal.PtrToStructure(l, typeof(MOUSEINFO)); Native.RECT r; Native.GetWindowRect(hwnd, out r);
                if (shown && m.At.X >= r.L && m.At.X < r.R && m.At.Y >= r.T && m.At.Y < r.B)
                {
                    int turn = m.Data >> 16; var at = new Point(m.At.X, m.At.Y);
                    Dispatcher.BeginInvoke(new Action(() => WheelAt(at, turn)), DispatcherPriority.Input);
                    return new IntPtr(1); // or it would turn twice
                }
            }
            return CallNextHookEx(wheelHook, code, w, l);
        }

        void WheelAt(Point screen, int turn)
        {
            if (!shown || PresentationSource.FromVisual(this) == null) return;
            var x = InputHitTest(PointFromScreen(screen)) as DependencyObject;
            for (; x != null; x = x is Visual ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
            {
                var v = x as ScrollViewer; if (v == null || v.ScrollableHeight <= 0 && v.ScrollableWidth <= 0) continue;
                Turn(v, turn); return;
            }
        }
        static void Turn(ScrollViewer v, int turn) { v.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, turn) { RoutedEvent = PreviewMouseWheelEvent, Source = v }); }
    }
}
