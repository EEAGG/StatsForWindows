using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Web.Script.Serialization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Stats.Monitoring;

namespace Stats
{
    internal sealed class Dashboard : IDisposable
    {
        static readonly Lazy<byte[]> Page = new Lazy<byte[]>(() => {
            using (var stream = typeof(Dashboard).Assembly.GetManifestResourceStream("Stats.Dashboard.html"))
            using (var reader = new StreamReader(stream))
            {
                var html = reader.ReadToEnd();
                var serializer = new JavaScriptSerializer();
                var glyphs = "Overview Processes LoadLog Cpu Cooling Memory Gpu Disk Network Power Bluetooth Clock Pause Play Chevron Logo Search Down Up"
                    .Split(' ').ToDictionary(key => key, UI.Glyph.Svg);
                var marks = new uint[] { 4318, 4098, 32902, 0 }.ToDictionary(id => id.ToString(),
                    UI.Ui.MarkPath);
                return Encoding.UTF8.GetBytes(html.Replace("/*desktop*/{}", serializer.Serialize(new {
                    glyphs, marks, labels = L.DashboardText(html)
                })));
            }
        });
        volatile TcpListener listener;
        static readonly Lazy<byte[]> Empty = new Lazy<byte[]>(() => Encoding.UTF8.GetBytes("null"));
        volatile Lazy<byte[]> snapshot = Empty, processes = Empty, archive = Empty;
        LoadSnapshot[] previousLog;
        static Lazy<byte[]> Json(Func<object> build)
        {
            return new Lazy<byte[]>(() => Encoding.UTF8.GetBytes(
                new JavaScriptSerializer { MaxJsonLength = 16777216 }.Serialize(build())));
        }
        int clients;
        public bool Running { get { return listener != null; } }
        public static bool Valid(string ip, int port)
        {
            IPAddress address;
            return port > 0 && port <= 65535 && IPAddress.TryParse(ip, out address) &&
                address.AddressFamily == AddressFamily.InterNetwork && address.ToString() == ip &&
                (address.Equals(IPAddress.Any) || (address.GetAddressBytes()[0] > 0 && address.GetAddressBytes()[0] < 224));
        }

        public void Start(string ip, int port)
        {
            if (!Valid(ip, port)) throw new ArgumentException();
            if (Running && listener.LocalEndpoint.Equals(new IPEndPoint(IPAddress.Parse(ip), port))) return;
            var next = new TcpListener(IPAddress.Parse(ip), port);
            var previous = Running ? (IPEndPoint)listener.LocalEndpoint : null;
            bool overlap = previous != null && previous.Port == port &&
                (previous.Address.Equals(IPAddress.Any) || ip == "0.0.0.0");
            if (overlap) Dispose();
            try { next.ExclusiveAddressUse = true; next.Start(16); }
            catch
            {
                next.Stop();
                if (overlap) Start(previous.Address.ToString(), previous.Port);
                throw;
            }
            Dispose();
            listener = next;
            Accept(next);
        }
        public void Dispose()
        {
            var old = listener;
            listener = null;
            if (old != null) old.Stop();
            snapshot = processes = archive = Empty;
            previousLog = null;
        }

        // Freeze collection membership on the dispatcher. Build each response only
        // on demand and share its serialized bytes between simultaneous viewers.
        public void Publish(History h, bool paused, LoadSnapshot[] log = null, Preferences prefs = null)
        {
            if (!Running) return;
            if (previousLog == null || !previousLog.SequenceEqual(log ?? new LoadSnapshot[0]))
            {
                previousLog = log ?? new LoadSnapshot[0];
                archive = Json(() => log ?? new LoadSnapshot[0]);
            }
            var s = h.Latest;
            if (s == null) return;
            var frames = h.Frames.ToArray();
            var primary = h.CardId;
            var lang = L.Culture.Name;
            var module = prefs == null ? null : prefs.Find("Gpu");
            var colors = s.Gpus.Select((g, i) => module == null ? null : module.Cards.ColorFor(g, i, module.Tint)).ToArray();
            int initialRange = h.Range, keep = prefs == null ? 0 : prefs.KeepCount;
            var fanCategories = s.Fans.Select(f => f.Category).ToArray();
            var fanStates = s.Fans.Select(f => MainWindow.FanState(f, paused)).ToArray();
            var labels = s.Gpus.Select(g => g.Label(s)).ToArray();
            var devices = BluetoothMeter.Devices ?? new BluetoothMeter.Device[0];
            // Capture localized values before another display language can be selected.
            var other = L.T("其他已用");
            var uptime = Display.Uptime(s.Uptime);
            var remaining = s.RemainingSeconds.HasValue ? Display.Uptime(TimeSpan.FromSeconds(s.RemainingSeconds.Value)) : Display.Missing;
            processes = Json(() => new {
                apps = s.Apps.Select(a => new { a.Id, a.Name, a.Cpu, a.Ram, color = UI.ProcessTable.Accent(a.Name) }),
                slices = UI.MemoryChart.Split(s, other).Select(x => new { x.Name, x.Bytes, x.Percent, x.Color })
            });
            snapshot = Json(() => {
                Func<Metric,string,double?[]> series = (metric,id) => frames.Select(f => {
                    double? n = f.Get(metric, id);
                    return n.HasValue ? (double?)Math.Round(n.Value, 2) : null;
                }).ToArray();
                var p = s.Profile;
                return new {
                    lang, initialRange, keep, windows = Environment.OSVersion.Version.Build >= 22000 ? "Windows 11" : "Windows 10",
                    boot = s.LocalTime.Subtract(s.Uptime).ToString("yyyy-MM-dd HH:mm"),
                    remaining, date = s.LocalTime.ToString("yyyy-MM-dd"), paused, time = s.LocalTime.ToString("HH:mm:ss"), uptime,
                    s.CpuName, s.Cpu, s.CpuKernel, s.CpuUser, s.CpuTemperature, s.FrequencyMHz, s.Cores,
                    s.Memory, s.RamUsed, s.RamTotal, s.RamAvailable, s.Cache, s.Commit, s.CommitLimit,
                    s.Processes, s.Threads, s.Handles, s.TemperatureSource, s.HardwareStatus,
                    s.DiskBusy, s.DiskRead, s.DiskWrite, s.Download, s.Upload, s.Received, s.Sent,
                    s.Power, s.HasBattery, s.Charge, s.RemainingSeconds, s.Charging, s.Saving,
                    board = p == null ? null : p.Board, bios = p == null ? null : p.Bios, cpuInfo = p == null ? null : p.Processor,
                    modules = p == null ? null : p.Modules, drives = p == null ? null : p.Drives,
                    ages = frames.Select(f => Math.Round(s.Time - f.Time, 2)), gaps = frames.Select(f => f.BreakBefore),
                    trends = new[] { Metric.Cpu, Metric.Memory, Metric.CpuTemperature, Metric.Disk, Metric.Read,
                        Metric.Write, Metric.Download, Metric.Upload, Metric.Charge, Metric.FanRpm, Metric.Frequency,
                        Metric.User, Metric.Kernel, Metric.Commit }.ToDictionary(m => m.ToString(), m => series(m, null)),
                    gpus = s.Gpus.Select((g, i) => new { g.Id, color = colors[i], name = labels[i], g.Caption, g.Name, g.Location, g.Source, g.Vendor,
                        main = g.Id == primary, g.Load, g.Temperature, g.Watts, g.Clock, g.Fan, g.MemoryUsed, g.MemoryTotal,
                        load = series(Metric.Gpu,g.Id), temp = series(Metric.GpuTemperature,g.Id),
                        watts = series(Metric.Watts,g.Id), vram = series(Metric.Vram,g.Id) }),
                    volumes = s.Volumes.Select(v => new { v.Name, v.Format, v.Total, v.Free, v.Used,
                        trend = frames.Select(f => f.Get(Metric.DiskUsed,null,v.Name)) }),
                    links = s.Links.Select(l => new { l.Name, l.Description, l.Included, l.Speed, l.Download, l.Upload }),
                    fans = s.Fans.Select((f,i) => new { state = fanStates[i], board = f.GpuId == null, f.CanControl, Category = fanCategories[i], f.Hardware, f.Name, f.Rpm, f.Percent, f.Temperature, f.Target, f.ExternalManual, f.RestorePending }),
                    bluetooth = devices.Select(b => new { b.Name, b.Level })
                };
            });
        }

        async void Accept(TcpListener server)
        {
            while (listener == server)
            {
                try
                {
                    var client = await server.AcceptTcpClientAsync().ConfigureAwait(false);
                    if (Interlocked.Increment(ref clients) > 16)
                    { client.Close(); Interlocked.Decrement(ref clients); continue; }
                    Serve(client, server);
                    continue;
                }
                catch (InvalidOperationException) { return; }
                catch (SocketException) { }
                if (listener == server) await Task.Delay(500).ConfigureAwait(false);
            }
        }

        async void Serve(TcpClient client, TcpListener server)
        {
            using (client)
            using (var timeout = new Timer(_ => client.Close(), null, 5000, Timeout.Infinite))
            try
            {
                var socket = client.Client;
                if (socket == null) return;
                var endpoint = (IPEndPoint)socket.LocalEndPoint;
                var stream = client.GetStream();
                var buffer = new byte[8192];
                int length = 0;
                string request;
                do
                {
                    if (length == buffer.Length) return;
                    int n = await stream.ReadAsync(buffer, length, buffer.Length - length).ConfigureAwait(false);
                    if (n == 0) return;
                    length += n;
                    request = Encoding.ASCII.GetString(buffer, 0, length);
                } while (!request.Contains("\r\n\r\n"));
                var lines = request.Substring(0, request.IndexOf("\r\n\r\n", StringComparison.Ordinal)).Split(new[] {"\r\n"}, StringSplitOptions.None);
                var hosts = lines.Where(l => l.StartsWith("Host:", StringComparison.OrdinalIgnoreCase)).ToArray();
                string host = hosts.Length == 1 ? hosts[0].Substring(5).Trim() : "";
                string suffix = endpoint.Port == 80 ? "" : ":" + endpoint.Port;
                bool valid = host == endpoint.Address + suffix || (IPAddress.IsLoopback(endpoint.Address) && host == "localhost" + suffix);
                bool page = lines[0] == "GET / HTTP/1.1";
                var source = page ? Page : lines[0] == "GET /metrics HTTP/1.1" ? snapshot :
                    lines[0] == "GET /processes HTTP/1.1" ? processes : lines[0] == "GET /history HTTP/1.1" ? archive : null;
                bool ok = valid && source != null;
                if (listener != server) return;
                var data = ok ? source.Value : new byte[0];
                if (listener != server) return;
                var header = Encoding.ASCII.GetBytes("HTTP/1.1 " + (ok ? "200 OK" : "404 Not Found") +
                    "\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nContent-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'\r\nContent-Type: " +
                    (page ? "text/html" : "application/json") + "; charset=utf-8\r\nContent-Length: " + data.Length + "\r\n\r\n");
                await stream.WriteAsync(header, 0, header.Length).ConfigureAwait(false);
                await stream.WriteAsync(data, 0, data.Length).ConfigureAwait(false);
            }
            catch (IOException) { }
            catch (ArgumentException) { }
            catch (SocketException) { }
            catch (InvalidOperationException) { }
            finally { Interlocked.Decrement(ref clients); }
        }
    }
}
