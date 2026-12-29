using System;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Windows;
using Microsoft.Win32;
using WF = System.Windows.Forms;

// The program is called Portside. The assembly inside keeps the first name, EdgeDock: versions before 2.4 check it when they update (see NewName).
[assembly: AssemblyTitle("Portside")]
[assembly: AssemblyProduct("Portside")]
[assembly: AssemblyVersion("2.11.1.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")] // turns on scaling per screen

namespace EdgeDock
{
    public static class Program
    {
        public static string Version { get { return "v" + Assembly.GetExecutingAssembly().GetName().Version.ToString(3)
#if WIN7
            + " (Win7)"
#endif
            ; } }

        public static bool Autostart { get { return NewName.Autostart; } }
        public static void ToggleAutostart() { NewName.Autostart = !NewName.Autostart; }

#if WIN7
        // An older .NET lacks parts the panel needs. Say so instead of breaking down.
        [STAThread]
        public static void Main()
        {
            object v = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full", "Release", 0);
            if (!(v is int) || (int)v < 394802)
            {
                WF.MessageBox.Show("这台电脑的 .NET Framework 太旧，Portside 打不开。\n\n请先到微软官网下载安装 .NET Framework 4.8，再打开 Portside。\n（Windows 7 需要先装好 SP1）", "Portside");
                return;
            }
            try { Start(); }
            catch (Exception e) { Util.Log(e); WF.MessageBox.Show("Portside 没能启动：\n" + e.Message + "\n\n请把 data 文件夹里的 error.log 发给给你软件的人。", "Portside"); }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void Start()
        {
#else
        [STAThread]
        public static void Main()
        {
#endif
            if (SaverSwitch.Handle(Environment.GetCommandLineArgs()) || Memory.Handle(Environment.GetCommandLineArgs())) return;
            bool quiet = Updater.Arrive(), first;
            // Starting it a second time just opens the panel of the running one.
            var signal = new EventWaitHandle(false, EventResetMode.AutoReset, "EdgeDock.Show" + Environment.GetEnvironmentVariable("EDGEDOCK_INSTANCE"), out first);
            if (!first) { signal.Set(); return; }
            if (NewName.Take(quiet)) return;
            NewName.Settle();

            Store.Load();
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { Util.Log((Exception)e.ExceptionObject); Taskbar.Restore(); };
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;

            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (s, e) => { Util.Log(e.Exception); e.Handled = true; };
            var panel = new PanelWindow();

            var menu = new WF.ContextMenuStrip();
            var open = new WF.ToolStripMenuItem("打开面板", null, (s, e) => panel.Summon()); menu.Items.Add(open);
            var auto = new WF.ToolStripMenuItem("开机自动启动", null, (s, e) => ToggleAutostart());
            menu.Items.Add(auto);
            var bar = new WF.ToolStripMenuItem("隐藏系统任务栏", null, (s, e) => Taskbar.Set(!Store.C.HideTaskbar));
            menu.Items.Add(bar);
            menu.Items.Add("退出", null, (s, e) => app.Shutdown());
            menu.Opening += (s, e) => { open.Text = Store.C.Light ? "设置" : "打开面板"; auto.Checked = Autostart; bar.Checked = Store.C.HideTaskbar; };
            var tray = new WF.NotifyIcon
            {
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),
                Text = "Portside：鼠标碰屏幕左边缘唤出", ContextMenuStrip = menu, Visible = true
            };
            tray.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) panel.Summon(); };
            app.Exit += (s, e) => { Plugins.End(); tray.Dispose(); Taskbar.Restore(); Saver.Restore(); };
            SystemEvents.PowerModeChanged += (s, e) => { if (e.Mode == PowerModes.StatusChange && WF.SystemInformation.PowerStatus.PowerLineStatus == WF.PowerLineStatus.Online) app.Dispatcher.BeginInvoke(new Action(Saver.Restore)); };
            SystemEvents.PowerModeChanged += (s, e) => { if (e.Mode == PowerModes.Resume) app.Dispatcher.BeginInvoke(new Action(panel.Woken)); };
            SystemEvents.SessionSwitch += (s, e) => { if (e.Reason == SessionSwitchReason.SessionUnlock) app.Dispatcher.BeginInvoke(new Action(panel.Woken)); };
            if (Store.C.HideTaskbar) Taskbar.Apply();
            Shrink.Start();
            if (!Store.C.Hidden.Contains("tray")) Tray.Set(true);
            panel.StartLight();

            ThreadPool.RegisterWaitForSingleObject(signal, (s, t) => app.Dispatcher.BeginInvoke(new Action(panel.Summon)), null, -1, false);
            if (!quiet && !Store.C.Light) app.Dispatcher.BeginInvoke(new Action(panel.Summon));
            panel.StartUpdates();
            app.Run();
            GC.KeepAlive(signal);
        }
    }
}
