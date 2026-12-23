using System;
using System.Runtime.InteropServices;

namespace EdgeDock
{
    // Energy saver has no switch for programs. On battery Windows turns it on below a certain charge, so the switch
    // moves that limit and puts it back afterwards. Plugged in, Windows ignores the limit.
    public static class Saver
    {
        static readonly Guid Sub = new Guid("de830923-a562-41af-a086-e3a2c6bad2da"), Limit = new Guid("e69653ca-cf7f-4f05-aa73-cb833fa90ad4");
        [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr key, out IntPtr scheme);
        [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr key, IntPtr scheme);
        [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(IntPtr key, IntPtr scheme, ref Guid sub, ref Guid setting, out uint v);
        [DllImport("powrprof.dll")] static extern uint PowerWriteDCValueIndex(IntPtr key, IntPtr scheme, ref Guid sub, ref Guid setting, uint v);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

        static bool Use(Func<IntPtr, uint> a)
        {
            IntPtr s;
            if (PowerGetActiveScheme(IntPtr.Zero, out s) != 0) return false;
            try { return a(s) == 0; } finally { LocalFree(s); }
        }
        public static int Read()
        {
            uint v = 0; Guid a = Sub, b = Limit;
            return Use(s => PowerReadDCValueIndex(IntPtr.Zero, s, ref a, ref b, out v)) ? (int)v : -1;
        }
        static bool Write(int v)
        {
            Guid a = Sub, b = Limit;
            return Use(s => { uint r = PowerWriteDCValueIndex(IntPtr.Zero, s, ref a, ref b, (uint)v); return r != 0 ? r : PowerSetActiveScheme(IntPtr.Zero, s); });
        }

        public static bool Set(bool on, int battery)
        {
            var c = Store.C; int now = Read();
            if (now < 0) return false;
            int own = c.SaverLimit >= 0 ? c.SaverLimit : now; // what the user has set in Windows
            int want = on ? 100 : battery > own ? own : 0;
            if (!Write(want)) return false;
            c.SaverLimit = want == own ? -1 : own; Store.Save();
            return true;
        }
        // Back to the user's own limit: when the charger is connected and when the program ends.
        public static void Restore()
        {
            var c = Store.C;
            if (c == null || c.SaverLimit < 0) return;
            if (Write(c.SaverLimit)) { c.SaverLimit = -1; Store.Save(); }
        }
    }
}