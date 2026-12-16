using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Stats.UI;

namespace Stats
{
    public partial class MainWindow
    {
        readonly DispatcherTimer updateTimer = new DispatcherTimer();
        readonly CancellationTokenSource updateStop = new CancellationTokenSource();
        internal event Action<Version, bool> ReleaseChecked;
        internal Func<bool> FanBusy;
        Version available;
        bool busy;
        string updateMessage;
        Button checkButton, installButton;
        TextBlock updateStatus;

        internal void StartUpdates()
        {
            updateTimer.Interval = TimeSpan.FromSeconds(20);
            updateTimer.Tick += delegate
            {
                updateTimer.Interval = TimeSpan.FromHours(6);
                if (prefs.AutoCheck) CheckForUpdates(false);
            };
            if (prefs.AutoCheck) updateTimer.Start();
        }

        internal void StopUpdates()
        {
            updateTimer.Stop();
            updateStop.Cancel();
        }

        internal void ShowUpdates()
        {
            OpenSettingsTab(3);
        }

        FrameworkElement UpdatesPage()
        {
            var auto = Switch(prefs.AutoCheck, enabled =>
            {
                prefs.AutoCheck = enabled;
                Save();
                if (enabled) { updateTimer.Start(); CheckForUpdates(false); }
                else updateTimer.Stop();
            });
            updateStatus = Ui.Label("", 13, "Muted");
            updateStatus.TextWrapping = TextWrapping.Wrap;
            checkButton = Ui.Action(L.T("检查更新"), () => CheckForUpdates(true));
            installButton = Ui.Action(L.T("下载并重启"), InstallUpdate);
            var release = Ui.Action(L.T("版本说明"), () => ReleaseUpdates.Open(available == null ?
                ReleaseUpdates.Latest : ReleaseUpdates.Home + "/releases/tag/v" + available));
            var card = Ui.Panel(Ui.Stack(
                Ui.Pair(Ui.Label("Stats for Windows   v" + ReleaseUpdates.Current, 17, "Text", true), checkButton),
                Ui.Pair(updateStatus.Gap(0, 0, 12), Ui.Row(release, installButton.Gap(8))).Gap(0, 12, 0, 16),
                Ui.Rule(), Option(L.T("自动检查更新"), L.T("启动后和每 6 小时查询 GitHub 正式版。仅在确认后下载。"), auto)));
            var home = Ui.Panel(Ui.Pair(Ui.Stack(Ui.Label("GitHub", 15, "Text", true),
                Ui.Label("EEAGG / StatsForWindows", 13, "Muted").Gap(0, 5)),
                Ui.Action(L.T("访问项目主页"), () => ReleaseUpdates.Open(ReleaseUpdates.Home))));
            RenderUpdateState();
            return Ui.Stack(card, home.Gap(0, 14));
        }

        void RenderUpdateState()
        {
            UpdateBadge.Visibility = available == null ? Visibility.Collapsed : Visibility.Visible;
            UpdateBadge.Content = available == null ? "" : L.T("发现新版") + "  v" + available;
            if (updateStatus == null) return;
            updateStatus.Text = updateMessage ?? L.T("尚未检查更新");
            updateStatus.Foreground = Ui.Color(available != null && !busy ? "Mint" : "Muted");
            checkButton.IsEnabled = installButton.IsEnabled = !busy;
            installButton.Visibility = UpdateBadge.Visibility;
        }

        internal async void CheckForUpdates(bool manual)
        {
            if (busy || Exiting) return;
            busy = true;
            updateMessage = L.T("正在检查更新…");
            RenderUpdateState();
            try
            {
                var remote = await Task.Run(() => ReleaseUpdates.Check());
                if (Exiting) return;
                ApplyRelease(remote, manual);
            }
            catch (Exception) { updateMessage = L.T("检查失败，请检查网络或打开版本说明。"); }
            finally { busy = false; if (!Exiting) RenderUpdateState(); }
        }

        internal void ApplyRelease(Version remote, bool manual)
        {
            available = remote > ReleaseUpdates.Current ? remote : null;
            updateMessage = available == null ? L.T("已是最新版本") : L.T("发现新版") + "  v" + remote;
            bool notify = available != null && prefs.AutoCheck && !manual && prefs.Notified != remote.ToString();
            RenderUpdateState();
            if (ReleaseChecked != null) ReleaseChecked(available, notify);
            if (!notify) return;
            prefs.Notified = remote.ToString();
            try { prefs.Save(settingsPath); }
            catch (System.IO.IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        bool CanUpgrade()
        {
            if (FanBusy == null || !FanBusy()) return true;
            updateMessage = L.T("请先将手动调速通道恢复自动控制，再重启检测。");
            RenderUpdateState();
            return false;
        }

        async void InstallUpdate()
        {
            if (busy || available == null || Exiting || !CanUpgrade()) return;
            var version = available;
            busy = true;
            try
            {
                if (MessageBox.Show(this, "Stats  v" + ReleaseUpdates.Current + "  →  v" + version + "\n\n" +
                    L.T("从 GitHub 下载并校验更新，备份当前程序后重启。保留个人设置，清空本次监控历史。"),
                    L.T("下载并重启"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                updateMessage = L.T("正在下载并校验…");
                RenderUpdateState();
                var cancel = updateStop.Token;
                var exe = await Task.Run(() => ReleaseUpdates.Download(version, cancel));
                if (Exiting || cancel.IsCancellationRequested || !CanUpgrade()) return;
                ReleaseUpdates.Install(Assembly.GetExecutingAssembly().Location, exe, version, path =>
                {
                    using (var current = Process.GetCurrentProcess())
                    using (var child = Process.Start(new ProcessStartInfo(path, "--restart " + current.Id) { UseShellExecute = false }))
                        if (child == null) throw new InvalidOperationException();
                });
                if (QuitRequested != null) QuitRequested();
            }
            catch (Exception) { updateMessage = L.T("升级未完成。请检查网络、文件权限或从版本说明下载便携包。"); }
            finally { busy = false; if (!Exiting) RenderUpdateState(); }
        }
    }
}
