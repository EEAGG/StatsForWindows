using System;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using Stats.UI;

namespace Stats
{
    public partial class MainWindow
    {
        internal readonly Dashboard Web = new Dashboard();
        string webError;
        internal void StartDashboard()
        {
            if (prefs.WebEnabled) BindWeb(prefs.WebIp, prefs.WebPort);
        }
        internal void PublishDashboard() { if (Web.Running) { Monitoring.BluetoothMeter.Refresh(); Web.Publish(history, Paused, Log.Items.ToArray(), prefs); } }
        bool BindWeb(string ip, int port)
        {
            webError = null;
            try { Web.Start(ip, port); PublishDashboard(); return true; }
            catch (SocketException e)
            {
                webError = L.T("监听失败，请检查 IP 和端口占用。") + " (" + e.ErrorCode + ")";
                return false;
            }
        }
        static TextBox WebField(string value, int width)
        {
            return new TextBox { Text = value, Width = width, FontSize = 14, Padding = new Thickness(10,6,10,6),
                Background = Ui.Color("Canvas"), Foreground = Ui.Color("Text"), BorderBrush = Ui.Color("Raised"),
                CaretBrush = Ui.Color("Mint"), MaxLength = 15 };
        }
        internal bool DemoAddresses;
        FrameworkElement DashboardPage()
        {
            var ip = Named(WebField(prefs.WebIp, 165), L.T("监听地址"));
            var port = Named(WebField(prefs.WebPort.ToString(), 90), L.T("端口"));
            var status = Ui.Label("", 14, "Mint", true);
            var error = Ui.Label(webError, 13, "Coral");
            var url = "";
            var open = Ui.Action(L.T("打开浏览器"), () => ReleaseUpdates.Open(url));
            var copy = Ui.Action(L.T("复制地址"), () => {
                try { Clipboard.SetText(url); error.Text = ""; }
                catch (System.Runtime.InteropServices.COMException) { error.Text = url; }
            });
            var toggle = new CheckBox { Style = Ui.Style("Switch") };
            Action refresh = () => {
                toggle.IsChecked = prefs.WebEnabled;
                open.IsEnabled = copy.IsEnabled = Web.Running;
                url = "http://" + (prefs.WebIp == "0.0.0.0" ? "127.0.0.1" : prefs.WebIp) + ":" + prefs.WebPort + "/";
                status.Text = Web.Running ? url : L.T("未开启");
                status.Foreground = Ui.Color(Web.Running ? "Mint" : "Muted");
                error.Text = webError;
            };
            Action<bool> apply = enable => {
                int n;
                string address = ip.Text.Trim();
                webError = null;
                if (!int.TryParse(port.Text.Trim(), out n) || !Dashboard.Valid(address, n))
                    webError = L.T("请输入本机 IPv4 地址和 1–65535 的端口。");
                else if (!enable || BindWeb(address, n))
                {
                    prefs.WebIp = address; prefs.WebPort = n; prefs.WebEnabled = enable; Save();
                }
                refresh();
            };
            toggle.Click += delegate {
                if (toggle.IsChecked == true) apply(true);
                else { Web.Dispose(); prefs.WebEnabled = false; webError = null; Save(); refresh(); }
            };
            var addresses = new WrapPanel();
            var known = new System.Collections.Generic.List<string> { "127.0.0.1" };
            try
            {
                if (DemoAddresses) known.Add("192.0.2.10");
                else known.AddRange(NetworkInterface.GetAllNetworkInterfaces().Where(a => a.OperationalStatus == OperationalStatus.Up)
                    .SelectMany(a => a.GetIPProperties().UnicastAddresses).Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(a => a.Address.ToString()));
            }
            catch (NetworkInformationException) { }
            known.Add("0.0.0.0");
            foreach (var address in known.Distinct())
                addresses.Children.Add(Ui.Action(address, () => ip.Text = address, "Shortcut").Gap(0, 4, 8));
            refresh();
            return Ui.Stack(Ui.Panel(Ui.Stack(
                Option(L.T("浏览器监控"), L.T("只读共享包含进程名、PID、设备名称和高占用快照。"), toggle),
                Ui.Rule(), Ui.Pair(status, Ui.Row(copy, open.Gap(8))).Gap(0, 14))),
                Ui.Panel(Ui.Stack(Ui.Title(L.T("监听地址"), "Network", "Blue"),
                    Ui.Pair(Ui.Row(ip, Ui.Label(L.T("端口")).Gap(16,0,10), port), Ui.Action(L.T("应用"), () => apply(prefs.WebEnabled))).Gap(0,14),
                    addresses, error.Gap(0,8),
                    Hint(L.T("127.0.0.1 仅限本机。0.0.0.0 监听所有 IPv4 网卡，其他设备请使用本机的局域网 IP。")),
                    Hint(L.T("HTTP 未加密且无需登录。所有能连接此端口的设备均可查看监控数据，请仅在可信网络使用。")))).Gap(0,14));
        }
    }
}
