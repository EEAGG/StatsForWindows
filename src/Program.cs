using System;
using System.Linq;
using System.Threading;
using System.Windows;
using Stats.Monitoring;
using Stats.UI;

namespace Stats
{
    internal static class Program
    {
        internal static Application CreateApp()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources = (ResourceDictionary)Application.LoadComponent(new Uri("/Stats;component/src/UI/Theme.xaml", UriKind.Relative));
            return app;
        }
        [STAThread]
        static void Main(string[] args)
        {
            bool sensors = args.Contains("--sensors");
            bool restart = args.Contains("--restart");
            if ((sensors || restart) && args.Length == 2)
            {
                int pid;
                if (int.TryParse(args[1], out pid) && pid > 0)
                {
                    try { using (var previous = System.Diagnostics.Process.GetProcessById(pid)) previous.WaitForExit(15000); }
                    catch (ArgumentException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                }
            }
            bool first;
            using (var activate = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\StatsForWindows.F031C2C4.Show", out first))
            {
                if (!first) { activate.Set(); return; }
                var prefs = Preferences.Read(Preferences.FileName);
                L.Use(prefs.Language);
                var app = CreateApp();
                if (args.Contains("--lite")) prefs.Lite = true;
                using (var session = new Session(app, prefs))
                {
                    var listener = ThreadPool.RegisterWaitForSingleObject(activate, delegate
                    {
                        app.Dispatcher.BeginInvoke(new Action(() => session.Open(null)));
                    }, null, Timeout.Infinite, false);
                    try
                    {
                        session.Start(args.Contains("--tray") || ((prefs.StartHidden || args.Contains("--lite")) && !args.Contains("--show")));
                        if (sensors) session.Open("Cooling");
                        if (restart) session.Open("Settings");
                        app.Run();
                    }
                    finally { listener.Unregister(null); }
                }
            }
        }
    }

    internal sealed class Session : IDisposable
    {
        readonly Application app;
        readonly Preferences preferences;
        readonly History history = new History();
        readonly MainWindow main;
        readonly Widget panel, mini;
        readonly Tray tray;
        readonly TaskbarStrip strip;
        readonly MonitorLoop loop;
        bool exiting, userExit;

        internal Session(Application app, Preferences prefs)
        {
            this.app = app;
            preferences = prefs;
            main = new MainWindow(prefs, history);
            app.MainWindow = main;
            panel = new Widget(history, prefs, false, Open, main.TogglePaused, ToggleMini);
            mini = new Widget(history, prefs, true, Open, main.TogglePaused, ToggleMini);
            tray = new Tray(() => panel.ToggleQuick(main.Paused, fromTray: true), () => Open("Overview"), ToggleMini, main.TogglePaused,
                () => Open("Settings"), Exit, () => mini.IsVisible, main.ToggleLite, () => preferences.Lite, () => Open("Cooling"),
                () => { Open("Settings"); main.ShowUpdates(); });
            strip = new TaskbarStrip(history, prefs, cell => panel.ToggleQuick(main.Paused, false, cell.Id, cell.Adapter), tray.ShowMenu, cell =>
            {
                string id = cell.Id;
                if (id == "Clock" || id == "Bluetooth") panel.ShowCard(id, main.Paused);
                else if (id == "Gpu") OpenAdapter(cell.Adapter);
                else Open(id);
            });
            strip.StatusChanged += main.SetLiteStatus;
            loop = new MonitorLoop(app.Dispatcher, prefs.Interval, OnSample, main.Error);
            main.FanBusy = () => loop.FanMayBeManual;
            main.ReleaseChecked += tray.NotifyUpdate;
            main.UpdateBadge.Click += delegate { main.ShowUpdates(); };
            main.FanRequested += loop.RequestFan;
            loop.FanMessage += message =>
            {
                main.SetFanMessage(message);
                if (message.Contains(L.T("恢复失败"))) tray.Warn(message);
            };
            main.OptionsChanged += OnPreferences;
            main.PauseChanged += OnPreferences;
            main.DemandChanged += UpdateDemand;
            panel.DemandChanged += UpdateDemand;
            panel.SettingsChanged += main.Save;
            panel.ConfigureModule += id => { main.ConfigureModule(id); Open("Settings"); };
            panel.GpuSelected += main.SelectGpu;
            panel.GpuDetails += OpenAdapter;
            main.MiniRequested += ToggleMini;
            main.PreviewRequested += id => panel.ShowCard(id, main.Paused);
            mini.IsVisibleChanged += delegate { main.MiniMode.ToolTip = mini.IsVisible ? L.T("隐藏悬浮窗") : L.T("打开悬浮监控窗"); };
            main.QuitRequested += Exit;
            main.RestartRequested += delegate(bool elevated)
            {
                if (loop.FanMayBeManual) { MessageBox.Show(main, L.T("请先将手动调速通道恢复自动控制，再重启检测。"), "Stats"); return; }
                try
                {
                    using (var current = System.Diagnostics.Process.GetCurrentProcess())
                    using (var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                        System.Reflection.Assembly.GetExecutingAssembly().Location, (elevated ? "--sensors " : "--restart ") + current.Id)
                        { Verb = elevated ? "runas" : "", UseShellExecute = true }))
                    {
                        if (child != null) Exit();
                    }
                }
                catch (System.ComponentModel.Win32Exception) { MessageBox.Show(main, elevated ? L.T("未完成管理员授权，继续以当前权限监控。") : L.T("无法重新启动，请手动退出并重新打开 Stats。"), "Stats"); }
            };
            app.SessionEnding += delegate { exiting = main.Exiting = panel.Exiting = mini.Exiting = true; };
        }
        public void Start(bool hidden)
        {
            strip.Update(preferences.Lite, main.Paused);
            loop.Start(!hidden);
            main.StartUpdates();
            main.StartDashboard();
            UpdateDemand();
            if (!hidden) Open(null);
        }
        void UpdateDemand()
        {
            if (exiting) return;
            bool light = preferences.Lite && (!main.IsVisible || main.WindowState == WindowState.Minimized);
            var memory = preferences.Find("Memory");
            bool record = preferences.RecordLoad && (preferences.CpuLimit + preferences.RamLimit + preferences.GpuLimit > 0);
            bool ring = preferences.Lite && !preferences.Monochrome && memory.Enabled && memory.Style == TileStyle.Ring &&
                (memory.Data == "Load" || memory.Data == "Used");
            loop.Configure(light ? Math.Max(2, preferences.Interval) : preferences.Interval, main.Paused, main.Web.Running || record || ring || main.WantsProcesses || panel.WantsProcesses,
                !main.Web.Running && !record && panel.WantsProcesses && !main.WantsProcesses ? preferences.Find(panel.CardId).RankingRefresh : 0);
        }
        void OnPreferences() { main.PublishDashboard(); UpdateDemand(); RefreshWidgets(); }
        void OnSample(Reading sample, bool gap)
        {
            history.Add(sample, gap);
            main.CaptureLoad(gap);
            main.PublishDashboard();
            if (main.IsVisible && main.WindowState != WindowState.Minimized) main.Refresh();
            RefreshWidgets();
        }
        void RefreshWidgets()
        {
            strip.Update(preferences.Lite, main.Paused);
            tray.Update(history, preferences, main.Paused);
            if (mini.IsVisible) mini.Update(main.Paused);
            if (panel.IsVisible) panel.Update(main.Paused);
        }
        void OpenAdapter(string id)
        {
            main.InspectGpu(id);
            Open("Gpu");
        }
        public void Open(string page)
        {
            if (exiting) return;
            if (panel.IsVisible) panel.Hide();
            if (page != null && main.Page != page) main.Navigate(page);
            if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal;
            main.Show(); if (main.ShowActivated) main.Activate();
        }
        void ToggleMini()
        {
            if (mini.IsVisible) mini.Hide(); else mini.Open(main.Paused);
        }
        internal void Exit()
        {
            if (exiting) return;
            exiting = main.Exiting = panel.Exiting = mini.Exiting = true;
            userExit = true;
            app.Shutdown();
        }
        public void Dispose()
        {
            exiting = true;
            main.StopUpdates();
            main.Web.Dispose();
            main.Log.Flush();
            loop.Dispose(); strip.Dispose(); tray.Dispose();
            if (userExit && loop.FanMayBeManual)
                System.Windows.Forms.MessageBox.Show(L.T("退出时无法确认风扇已恢复自动控制。请立即检查风扇及温度，必要时重启电脑。"),
                    L.T("Stats · 风扇控制"), System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Warning);
        }
    }
}
