using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Stats.Monitoring;

namespace Stats
{
    // Only the explicit public fields below cross the network. No process lists,
    // file paths, adapter addresses, preferences or sensor controls.
    internal sealed class Dashboard : IDisposable
    {
        [Serializable] sealed class Card
        {
            public string name, kind, detail, extra;
            public double? value, temp;
            public double?[] trend;
        }
        [Serializable] sealed class State
        {
            public string lang, time, uptime, down, up, read, write;
            public bool paused;
            public Card[] cards;
            public string[] fans;
        }
        static readonly Lazy<byte[]> Page = new Lazy<byte[]>(() => {
            using (var stream = typeof(Dashboard).Assembly.GetManifestResourceStream("Stats.Dashboard.html"))
            using (var buffer = new MemoryStream()) { stream.CopyTo(buffer); return buffer.ToArray(); }
        });
        volatile TcpListener listener;
        volatile byte[] snapshot = Encoding.UTF8.GetBytes("null");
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
            snapshot = Encoding.UTF8.GetBytes("null");
        }

        public void Publish(History h, bool paused)
        {
            var s = h.Latest;
            if (!Running || s == null) return;
            var frames = h.Frames.Skip(Math.Max(0, h.Frames.Count - 60)).ToArray();
            var cards = new System.Collections.Generic.List<Card>();
            cards.Add(new Card { name = s.CpuName ?? "CPU", kind = "CPU", value = s.Cpu, temp = s.CpuTemperature,
                detail = Display.Ghz(s.FrequencyMHz), extra = s.Cores.Length + "T", trend = frames.Select(f => f.Get(Metric.Cpu, null)).ToArray() });
            cards.Add(new Card { name = L.T("物理内存"), kind = "RAM", value = s.Memory,
                detail = Display.Bytes(s.RamUsed) + " / " + Display.Bytes(s.RamTotal), trend = frames.Select(f => f.Get(Metric.Memory, null)).ToArray() });
            foreach (var g in s.Gpus)
                cards.Add(new Card { name = g.Label(s), kind = "GPU", value = g.Load, temp = g.Temperature,
                    detail = Display.Bytes(g.MemoryUsed) + " / " + Display.Bytes(g.MemoryTotal), extra = Display.Number(g.Watts,"0.#"," W"),
                    trend = frames.Select(f => f.Get(Metric.Gpu, g.Id)).ToArray() });
            foreach (var v in s.Volumes)
                cards.Add(new Card { name = v.Name, kind = "DISK", value = v.Total > 0 ? (double?)v.Percent : null,
                    detail = Display.Bytes(v.Used) + " / " + Display.Bytes(v.Total),
                    trend = frames.Select(f => f.Get(Metric.DiskUsed, null, v.Name)).ToArray() });
            var state = new State { lang = L.Culture.Name, paused = paused, time = s.LocalTime.ToString("HH:mm:ss"),
                uptime = Display.Uptime(s.Uptime), down = Display.Rate(s.Download), up = Display.Rate(s.Upload),
                read = Display.Rate(s.DiskRead), write = Display.Rate(s.DiskWrite), cards = cards.ToArray(),
                fans = s.Fans.Where(f => f.Rpm.HasValue).Select(f => f.Name + "   " + Display.Number(f.Rpm, "0", " RPM")).ToArray() };
            using (var buffer = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(State)).WriteObject(buffer, state);
                snapshot = buffer.ToArray();
            }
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
                bool ok = valid && (page || lines[0] == "GET /metrics HTTP/1.1");
                if (listener != server) return;
                var data = ok ? (page ? Page.Value : snapshot) : new byte[0];
                var header = Encoding.ASCII.GetBytes("HTTP/1.1 " + (ok ? "200 OK" : "404 Not Found") +
                    "\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nContent-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'\r\nContent-Type: " +
                    (page ? "text/html" : "application/json") + "; charset=utf-8\r\nContent-Length: " + data.Length + "\r\n\r\n");
                await stream.WriteAsync(header, 0, header.Length).ConfigureAwait(false);
                await stream.WriteAsync(data, 0, data.Length).ConfigureAwait(false);
            }
            catch (IOException) { }
            catch (SocketException) { }
            catch (InvalidOperationException) { }
            finally { Interlocked.Decrement(ref clients); }
        }
    }
}
