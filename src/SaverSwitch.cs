using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace EdgeDock
{
    // The switch on Windows' own settings page, asked directly. It also works while plugged in. It is not described by Microsoft,
    // so it runs in a second, short-lived EdgeDock: should a future Windows change it, only that one fails.
    static class SaverSwitch
    {
        const string Word = "--energy-saver";
        [ComImport, Guid("40C037CC-D8BF-489E-8697-D66BAA3221BF"), InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
        interface ISettingItem
        {
            void Id(); void Type(); void Policy(); [PreserveSig] int IsEnabled([MarshalAs(UnmanagedType.U1)] out bool b); void Applicable(); void Description(); void Updating();
            [PreserveSig] int GetValue([MarshalAs(UnmanagedType.HString)] string name, [MarshalAs(UnmanagedType.IInspectable)] out object v);
            [PreserveSig] int SetValue([MarshalAs(UnmanagedType.HString)] string name, [MarshalAs(UnmanagedType.IInspectable)] object v);
        }
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Find([MarshalAs(UnmanagedType.HString)] string id, out IntPtr item, IntPtr none);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryEx(string f, IntPtr h, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr h, string n);

        // ---------- what it is now ----------

        delegate uint Told(IntPtr c, uint t, IntPtr s);
        [StructLayout(LayoutKind.Sequential)] struct TELL { public Told Call; public IntPtr Context; }
        [DllImport("powrprof.dll")] static extern uint PowerSettingRegisterNotification(ref Guid g, int f, ref TELL r, out IntPtr h);
        static volatile int now = -1; static readonly ManualResetEvent changed = new ManualResetEvent(false);
        static readonly Told keep = (c, t, s) => { now = Marshal.ReadInt32(s, 20); changed.Set(); return 0; };
        static bool watching;
        // 0 off, 1 or 2 on, -1 when this Windows has no such state.
        public static int Now
        {
            get
            {
                if (!watching)
                {
                    watching = true; IntPtr h; var g = new Guid("550e8400-e29b-41d4-a716-446655440000"); var r = new TELL { Call = keep };
                    if (PowerSettingRegisterNotification(ref g, 2, ref r, out h) == 0) changed.WaitOne(300);
                }
                return now;
            }
        }

        // ---------- the helper ----------

        // True when this start was only meant to turn the switch.
        public static bool Handle(string[] args)
        {
            if (args.Length != 3 || args[1] != Word) return false;
            int code = 1;
            var t = new Thread(() => { try { code = Turn(args[2] == "1") ? 0 : 1; } catch (Exception) { } });
            t.SetApartmentState(ApartmentState.MTA); t.Start(); t.Join(6000);
            Environment.Exit(code); return true;
        }
        static bool Turn(bool on)
        {
            if (Now < 0) return false;
            var h = LoadLibraryEx("SettingsHandlers_OneCore_BatterySaver.dll", IntPtr.Zero, 0x800); if (h == IntPtr.Zero) return false;
            var f = GetProcAddress(h, "GetSetting"); IntPtr p; if (f == IntPtr.Zero) return false;
            if (((Find)Marshal.GetDelegateForFunctionPointer(f, typeof(Find)))("SystemSettings_BatterySaver_LandingPage_OverrideControl", out p, IntPtr.Zero) != 0 || p == IntPtr.Zero) return false;
            var item = (ISettingItem)Marshal.GetObjectForIUnknown(p); object v = null; bool may = false;
            for (int i = 0; i < 20 && !(v is bool && may); i++) { Thread.Sleep(50); item.IsEnabled(out may); item.GetValue("Value", out v); }
            if (!may || !(v is bool)) return false;
            if ((bool)v != on && item.SetValue("Value", on) != 0) return false;
            for (int i = 0; i < 30; i++) { if (Now > 0 == on) return true; Thread.Sleep(100); }
            return false;
        }

        public static bool Set(bool on)
        {
#if WIN7
            return false;
#else
            if (Now < 0) return false;
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, Word + " " + (on ? "1" : "0")) { UseShellExecute = false, CreateNoWindow = true }))
                {
                    if (!p.WaitForExit(8000)) { p.Kill(); return false; }
                    return p.ExitCode == 0;
                }
            }
            catch (Exception e) { Util.Log(e); return false; }
#endif
        }
    }
}
