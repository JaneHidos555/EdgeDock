using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Win32;

namespace EdgeDock
{
    // The file used to be called EdgeDock.exe. Versions before 2.4 look for that name when they update, so an update from
    // them still arrives as EdgeDock.exe; on its first start it takes the new name and brings autostart and shortcuts along.
    public static class NewName
    {
        public const string Now = "Portside.exe", Before = "EdgeDock.exe";
        static readonly bool test = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("EDGEDOCK_INSTANCE")); // a test copy keeps away from the real autostart and shortcuts
        static string RunKey { get { return test ? @"Software\PortsideTest\Run" : @"Software\Microsoft\Windows\CurrentVersion\Run"; } }
        static string Me { get { return Assembly.GetExecutingAssembly().Location; } }
        static string Beside(string name) { return Path.Combine(Path.GetDirectoryName(Me), name); }

        public static bool Autostart
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && (k.GetValue("Portside") != null || k.GetValue("EdgeDock") != null); }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    k.DeleteValue("EdgeDock", false);
                    if (value) k.SetValue("Portside", "\"" + Me + "\""); else k.DeleteValue("Portside", false);
                }
            }
        }

        // True if the program goes on in a new process under its new name. That one waits until this one has ended.
        public static bool Take(bool quiet)
        {
            if (!Path.GetFileName(Me).Equals(Before, StringComparison.OrdinalIgnoreCase)) return false;
            string me = Me, to = Beside(Now), aside = null; bool moved = false;
            try
            {
                if (File.Exists(to))
                {
                    Version other = null; try { other = AssemblyName.GetAssemblyName(to).Version; } catch (BadImageFormatException) { }
                    if (other == null || other < Assembly.GetExecutingAssembly().GetName().Version) { aside = Updater.Free(Beside("Portside")); File.Move(to, aside); }
                }
                if (!File.Exists(to)) { File.Move(me, to); moved = true; }
                Process.Start(new ProcessStartInfo(to, "--updated " + Process.GetCurrentProcess().Id + (quiet ? " quiet" : " shown") + " renamed") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(to) });
                return true;
            }
            catch (Exception e)
            {
                // For example a folder that may not be written to: go on under the old name.
                Util.Log(e);
                try { if (moved) File.Move(to, me); if (aside != null) File.Move(aside, to); } catch (Exception x) { Util.Log(x); }
                return false;
            }
        }

        // The start under the new name: what still leads to the old one is turned to this file.
        public static void Settle()
        {
            if (!Path.GetFileName(Me).Equals(Now, StringComparison.OrdinalIgnoreCase)) return;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) if (k == null || k.GetValue("EdgeDock") == null) goto files;
                Autostart = true;
            }
            catch (Exception e) { Util.Log(e); }
        files:
            try
            {
                bool renamed = Environment.GetCommandLineArgs().Contains("renamed"); string old = Beside(Before);
                // Unpacked into the folder of an older version: that one stays as a way back, as with every update.
                if (File.Exists(old))
                {
                    AssemblyName n; try { n = AssemblyName.GetAssemblyName(old); } catch (BadImageFormatException) { return; }
                    if (n.Name != "EdgeDock" || n.Version > Assembly.GetExecutingAssembly().GetName().Version) return;
                    File.Move(old, Updater.Free(Beside("EdgeDock"))); renamed = true;
                }
                if (renamed) Links(old);
            }
            catch (Exception e) { Util.Log(e); }
        }

        static void Links(string old)
        {
            var places = new List<string>();
            if (test) places.Add(Beside("links"));
            else
            {
                places.Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
                places.Add(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu));
                places.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar"));
            }
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            foreach (string p in places.Where(Directory.Exists))
                // The desktop itself only, not everything people keep in folders there.
                foreach (string f in Directory.GetFiles(p, "*.lnk", p == places[0] ? SearchOption.TopDirectoryOnly : SearchOption.AllDirectories))
                    try
                    {
                        dynamic l = shell.CreateShortcut(f);
                        if (!((string)l.TargetPath).Equals(old, StringComparison.OrdinalIgnoreCase)) continue;
                        l.TargetPath = Me;
                        if (((string)l.IconLocation).StartsWith(old, StringComparison.OrdinalIgnoreCase)) l.IconLocation = Me + ",0";
                        l.Save();
                        string to = Path.Combine(Path.GetDirectoryName(f), Path.GetFileName(f).Replace("EdgeDock", "Portside"));
                        if (to != f && !File.Exists(to)) File.Move(f, to);
                    }
                    catch (Exception e) { Util.Log(e); }
        }
    }
}
