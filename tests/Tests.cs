using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Stats;
using Stats.Monitoring;
using Stats.UI;

internal static class Tests
{
    static int checks;
    static bool preview;
    static void Check(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException(reason);
        checks++;
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            if (args.Contains("--check-running-strip")) return TaskbarPixels.CheckRunning() ? 0 : 1;
            preview = args.Contains("--preview");
            if (args.Contains("--gallery"))
            {
                preview = true;
                Program.CreateApp();
                TestGraphicPresets();
                TestLanguages(true);
                return 0;
            }
            if (args.Contains("--test-left"))
            {
                Program.CreateApp();
                var prefs = new Preferences { TaskbarLeft = true };
                foreach (var m in prefs.Modules) m.Enabled = m.Id == "Memory" || m.Id == "Cpu";
                prefs.Find("Memory").Style = TileStyle.Ring;
                var readings = PresetSamples.Create(prefs.Find("Memory"));
                readings.Latest.Apps.Add(new AppUsage { Name = "Demo", Ram = 5000000000 });
                using (var strip = new TaskbarStrip(readings, prefs, cell => {}, () => {}, cell => {}))
                {
                    strip.Update(true, false);
                    for (int i = 0; i < 50 && !strip.Attached; i++) PumpFor(100);
                    PumpFor(450);
                    Console.WriteLine("Left strip X={0}, {1}", strip.Offset, strip.Status);
                    Check(strip.Attached && strip.HitTest() && TaskbarPixels.Visible(strip.Handle, false), "Left strip visibility");
                }
                return 0;
            }
            if (args.Contains("--web-demo"))
            {
                if (preview) Program.CreateApp();
                var demos = new List<Dashboard>();
                foreach (string language in L.Options.Skip(1))
                {
                    L.Use(language);
                    var web = new Dashboard();
                    int port = 38176 + demos.Count;
                    demos.Add(web);
                    var options = new Preferences { Language = language };
                    var h = GalleryHistory(options);
                    var sample = new LoadSnapshot(h, "RAM ≥ 50%", 5);
                    web.Start("127.0.0.1", port);
                    if (preview)
                    {
                        var window = new MainWindow(options, h, "obj/previews/demo.ini");
                        window.Log.Items.Add(sample);
                        foreach (var page in new[] { "Overview", "Processes", "LoadLog", "Cpu", "Cooling", "Memory", "Gpu", "Disk", "Network", "Power" })
                        {
                            window.Navigate(page);
                            Render(window.Root, "Desktop" + page + "-" + language, 1130, 959);
                        }
                        window.Exiting = true;
                        window.Close();
                    }
                    web.Publish(h, false, new[] { sample }, options);
                    Console.WriteLine(language + " http://127.0.0.1:" + port + "/");
                }
                Thread.Sleep(120000);
                foreach (var web in demos) web.Dispose();
                return 0;
            }
            TestCalculations(); TestLoadLog(); TestDashboard();
            TestTaskbarLayout();
            TestCooling();
            TestPreferences();
            TestUpdates();
            var history = TestSampling();
            var app = Program.CreateApp();
            if (args.Contains("--taskbar")) TestTaskbar(history);
            TestReadouts(); TestGraphicPresets(); TestMultiGpu(); TestBadges("Memory"); TestBadges("Cpu"); TestSettings(history);
            TestViews(history);
            TestLanguages(false);
            TestLoop(app.Dispatcher);
            TestTraySession(app);
            Console.WriteLine("PASS: {0} checks", checks);
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    // Public screenshots use generated readings, never the local sampler or personal settings.
    static History GalleryHistory(Preferences p)
    {
        var h = PresetSamples.Create(p.Find("Gpu"));
        var s = h.Latest;
        s.CpuName = "AMD Ryzen 7 7700X"; s.Uptime = TimeSpan.FromHours(5.35);
        s.LocalTime = new DateTime(2026, 6, 12, 16, 30, 0);
        s.Cache = 5410652160; s.Threads = 2156; s.Processes = 186;
        s.Profile = new HardwareProfile(false) { Board = "B650 Gaming", Bios = "F12", Processor = "8C / 16T" };
        s.Profile.Drives.Add("NVMe SSD   ·   512 GB");
        foreach (string bank in new[] { "A2", "B2" })
            s.Profile.Modules.Add(new[] { "DIMM " + bank, "DDR5 UDIMM", "16 GB", "DDR5   6000 MT/s" });
        s.Gpus[0].Source = s.Gpus[1].Source = "NVIDIA NVML";
        s.Gpus[0].Location = "PCI 01:00.0"; s.Gpus[1].Location = "PCI 03:00.0";
        s.Gpus[0].Fan = 56; s.Gpus[0].Clock = 2460;
        s.Gpus[2].Source = "Windows WDDM"; s.Gpus[2].Temperature = 48;
        s.Sent = 783643117; s.Received = 5327338973;
        s.Links.Add(new Link { Name = "Ethernet", Description = "2.5 GbE", Download = s.Download, Upload = s.Upload, Speed = 2500000000, Included = true });
        s.Fans.Add(new FanSensor { Name = "AIO_PUMP", Hardware = "Super I/O", Rpm = 2140 });
        s.Fans.Add(new FanSensor { Name = "SYS_FAN1", Hardware = "Super I/O", Rpm = 840 });
        s.Fans[0].Name = "CPU_FAN"; s.Fans[0].Hardware = "Super I/O"; s.HardwareStatus = "CPU Package";
        foreach (string name in new[] { "Blender", "Code", "Browser", "Explorer", "Terminal", "Stats" })
        {
            int n = s.Apps.Count + 1;
            s.Apps.Add(new AppUsage { Name = name, Id = 1024 * n, Cpu = 18.5 / (n * n), Ram = 3500000000.0 / n });
        }
        return h;
    }

    static void TestLanguages(bool gallery)
    {
        Check(L.Resolve("auto", new System.Globalization.CultureInfo("zh-HK")) == "zh-Hant" &&
            L.Resolve("auto", new System.Globalization.CultureInfo("de-DE")) == "en", "System language fallback");
        var path = Path.GetTempFileName();
        try
        {
            foreach (string language in L.Options.Skip(1))
            {
                L.Use(language);
                Check(L.T("设置") == (language == "en" ? "Settings" : language == "zh-Hant" ? "設定" : "设置"),
                    "Language selection resolves to the intended resource column");
                var p = new Preferences { Lite = true, Language = language };
                p.Find("Gpu").Style = TileStyle.Device;
                p.Save(path);
                Check(Preferences.Read(path).Language == language, "Language preference");
                var h = GalleryHistory(p);
                var s = h.Latest;
                var w = new MainWindow(p, h, path);
                var output = "Demo-" + language + "-";
                if (gallery && language == "en")
                {
                    var rows = Ui.Stack();
                    var tiles = new TaskbarTiles(p, 900, h);
                    foreach (bool light in new[] { false, true })
                    {
                        var bar = new Image { Source = tiles.Render(h, tiles.Width * 2, 76, false, light), Width = tiles.Width * 2, Height = 76 };
                        var bg = new LinearGradientBrush(light ? Color.FromRgb(226, 241, 255) : Color.FromRgb(20, 34, 50),
                            light ? Color.FromRgb(245, 237, 255) : Color.FromRgb(37, 32, 56), 0);
                        rows.Children.Add(new Border { Background = bg, Padding = new Thickness(30, 14, 30, 14), Child = bar });
                    }
                    Render(rows, "Demo-Taskbar", tiles.Width * 2 + 60, 208);
                }
                Render(w.Root, output + "Overview", 1130, 890);
                Check(Descendants<RadioButton>(w.Root).Any(b => L.T("系统概览").Equals(b.Content)), "Localized XAML navigation");
                Descendants<RadioButton>(w.Body).Single(b => L.T("硬件信息").Equals(b.Content)).IsChecked = true;
                Render(w.Root, output + "Hardware", 1130, 810);
                w.SetLiteStatus(L.T("已嵌入主任务栏右侧"));
                w.ConfigureModule("Gpu");
                Render(w.Root, output + "Settings", 1130, 860);
                Descendants<RadioButton>(w.Body).Single(b => L.T("左侧").Equals(b.Content)).IsChecked = true;
                Check(Preferences.Read(path).TaskbarLeft, "Persist left alignment");
                w.Navigate("LoadLog");
                Render(w.Root, output + "Empty", 900, 620);
                p.RecordLoad = true;
                w.Log.Items.Add(new LoadSnapshot(h, "RAM ≥ 50%", 5));
                w.Navigate("LoadLog");
                Render(w.Root, output + "History", 1060, 840);
                Descendants<RadioButton>(w.Body).Single(b => L.T("记录条件").Equals(b.Content)).IsChecked = true;
                Render(w.Root, output + "Thresholds", 900, 620);
                w.Navigate("Memory");
                Render(w.Root, output + "Ram", 990, 820);
                w.OpenSettingsTab(2);
                Render(w.Root, output + "Language", 960, 740);
                Check(Descendants<TextBlock>(w.Body).Any(t => t.Text.Contains(L.T("界面语言"))), "Language selection");
                Descendants<RadioButton>(w.Body).Single(b => "English".Equals(b.Content)).IsChecked = true;
                Check(Preferences.Read(path).Language == "en", "Language selector saves the choice");
                w.DemoAddresses = true;
                w.OpenSettingsTab(4);
                Render(w.Root, output + "Web", 960, 710);
                Check(Descendants<Button>(w.Body).Any(b => L.T("打开浏览器").Equals(b.Content)), "Dashboard tab");
                w.ShowUpdates();
                Render(w.Root, output + "Updates", 960, 680);
                Check(Descendants<Button>(w.Body).Any(b => L.T("检查更新").Equals(b.Content)) &&
                    Descendants<Button>(w.Body).Any(b => L.T("访问项目主页").Equals(b.Content)), "Update controls");
                int reminders = 0;
                w.ReleaseChecked += (version, notify) => { if (notify) reminders++; };
                var future = new Version(ReleaseUpdates.Current.Major, ReleaseUpdates.Current.Minor + 1, 0);
                p.AutoCheck = false;
                w.ApplyRelease(future, false);
                p.AutoCheck = true;
                w.ApplyRelease(future, true);
                Check(reminders == 0 && w.UpdateBadge.Visibility == Visibility.Visible, "Manual and disabled checks");
                w.ApplyRelease(future, false);
                w.ApplyRelease(future, false);
                Check(reminders == 1 && Preferences.Read(path).Notified == future.ToString(), "One reminder per release");
                w.ApplyRelease(ReleaseUpdates.Current, false);
                Check(w.UpdateBadge.Visibility == Visibility.Collapsed, "Clear update badge");
                w.Exiting = true; w.Close();
                if (!gallery) continue;
                TestMultiGpu();
                foreach (var id in new[] { "Cpu", "Gpu", "Memory", "Network", "Disk", "Cooling" })
                {
                    var popup = new Widget(h, p, false, page => {}, () => {}, () => {});
                    popup.SelectCard(id); popup.Update(false);
                    popup.Panel.Measure(new Size(popup.Width, double.PositiveInfinity));
                    Render(popup.Panel, output + id, (int)popup.Width, (int)Math.Ceiling(popup.Panel.DesiredSize.Height));
                    popup.Exiting = true; popup.Close();
                }
            }
        }
        finally { L.Use("zh-Hans"); File.Delete(path); }
    }

    static void TestDashboard()
    {
        var prefs = new Preferences();
        Check(!prefs.WebEnabled && prefs.WebIp == "127.0.0.1", "Private default");
        Check(Dashboard.Valid("0.0.0.0", 8765) && !Dashboard.Valid("*", 80) && !Dashboard.Valid("127.0.0.1", 65536), "IP validation");
        var free = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        free.Start();
        int port = ((System.Net.IPEndPoint)free.LocalEndpoint).Port;
        free.Stop();
        string url = "http://127.0.0.1:" + port + "/";
        var h = PresetSamples.Create(prefs.Find("Gpu"));
        h.Latest.Apps.Add(new AppUsage { Name = "private-process" });
        using (var web = new Dashboard())
        using (var client = new System.Net.WebClient { Proxy = null, Encoding = System.Text.Encoding.UTF8 })
        {
            web.Start(prefs.WebIp, port);
            web.Publish(h, true, new[] { new LoadSnapshot(h, "CPU", 0) });
            var page = client.DownloadString(url);
            Check(page.Contains("Stats for Windows") && !page.Contains("/*desktop*/"), "Embedded dashboard");
            Check(page.Contains("GPU 利用率") && page.Contains(L.T("专用显存")) && page.Contains(Glyph.Svg("Gpu")), "Desktop labels and GPU glyph");
            string json = client.DownloadString(url + "metrics");
            Check(client.DownloadString(url + "processes").Contains("private-process"), "Read-only processes");
            Check(client.DownloadString(url + "history").Contains("Trend"), "Snapshot history");
            Check(json.Contains("4060") && json.Contains("\"paused\":true") && !json.Contains("private-process"), "Public metrics only");
            try { web.Start("127.0.0.1", port); using (var other = new Dashboard()) other.Start(prefs.WebIp, port); throw new Exception("Port conflict"); }
            catch (System.Net.Sockets.SocketException) { Check(web.Running, "Port already bound"); }
            try { client.UploadString(url + "metrics", "POST", "{}"); throw new Exception("Unexpected write"); }
            catch (System.Net.WebException e) { Check(e.Response != null && ((System.Net.HttpWebResponse)e.Response).StatusCode == System.Net.HttpStatusCode.NotFound, "Reject POST"); }
            try { client.DownloadString(url + "preferences.ini"); throw new Exception("Unexpected route"); }
            catch (System.Net.WebException e) { Check(((System.Net.HttpWebResponse)e.Response).StatusCode == System.Net.HttpStatusCode.NotFound, "Restricted routes"); }
            web.Dispose();
            try { client.DownloadString(url); throw new Exception("Still listening"); }
            catch (System.Net.WebException) { checks++; }
        }
    }

    static void TestLoadLog()
    {
        int left, right;
        var end = TaskbarStrip.Measure(new[] { new System.Drawing.Rectangle(640,0,80,40),
            new System.Drawing.Rectangle(0,0,140,40), new System.Drawing.Rectangle(720,0,60,40) }, out left, out right);
        Check(left == 140 && right == 640 && end == 780, "Avoid widgets and centered apps");
        var layout = new TaskbarLayout();
        layout.Update(new IntPtr(123), 1920, 96, 1650, 710);
        layout.Record(layout.Revision, end, left, right);
        layout.Record(layout.Revision, 0);
        Check(layout.LeftRoom == 500, "Start menu preserves left space");
        var path = Path.GetTempFileName();
        var p = new Preferences();
        var log = new LoadLog(path);
        var h = new History();
        var s = new Reading { Cpu = 99, RamTotal = 100, RamAvailable = 25, LocalTime = DateTime.Now };
        s.Apps.Add(new AppUsage { Name = "Code", Ram = 25, Cpu = 80, Id = 3 });
        s.Apps.Add(new AppUsage { Name = "code", Ram = 10, Id = 4 });
        var mix = MemoryChart.Split(s);
        Check(mix.Length == 2 && mix[0].Bytes == 35 && mix[1].Bytes == 40 && mix.Sum(m => m.Percent) == 75, "Memory groups and residual");
        s.Apps.Add(new AppUsage { Name = "Huge", Ram = 99 });
        Check(Math.Abs(MemoryChart.Split(s).Sum(m => m.Percent) - 75) < .001, "Bound asynchronous counters");
        var a = new GraphicsCard { Id = "a", Name = "GPU A", Load = 94 };
        var b = new GraphicsCard { Id = "b", Name = "GPU B", Load = 10 };
        s.Gpus.Add(a); s.Gpus.Add(b);
        Func<int,bool> tick = n => { s.Time = n; h.Add(s); return log.Capture(h, p, false); };
        try
        {
            Check(!tick(0) && !p.RecordLoad && !p.TaskbarLeft, "Upgrade defaults");
            p.RecordLoad = true; p.CpuLimit = 0; p.GpuLimit = 85; p.KeepCount = 30;
            p.Save(path);
            var q = Preferences.Read(path);
            Check(q.RecordLoad && q.CpuLimit == 0 && q.GpuLimit == 85 && q.KeepCount == 30, "Snapshot settings");
            Check(!tick(1), "Duration filter");
            a.Load = null; b.Load = 93;
            Check(!tick(6) && tick(11) && !tick(12), "Independent GPU timers and throttle");
            p.RamLimit = 70;
            Check(!tick(13) && tick(18), "RAM triggers during GPU cooldown");
            h.Add(s, true);
            Check(!log.Capture(h, p, true) && !tick(19), "Reset duration on interruption");
            log.Flush();
            var copy = new LoadLog(path);
            Check(!log.Failed && !copy.Failed && copy.Items.Count == 2 && copy.Items[0].Reason.Contains("RAM") &&
                copy.Items[1].Cards.Length == 2 && copy.Items[0].Trend.Length > 1 && copy.Items[1].Apps[0].Name == "Code", "Persistence");
            s.Gpus.Clear(); p.RamLimit = 0; p.CpuLimit = 95; p.HoldSeconds = 0;
            for (int i = 1; i <= 31; i++) Check(tick(i * 60), "Repeat CPU captures");
            log.Flush();
            Check(new LoadLog(path).Items.Count == 30, "Retention limit");
            var full = new LoadSnapshot(h, "CPU", 0);
            full.Trend = Enumerable.Repeat(full.Trend.Last(), 31).ToArray();
            full.Apps = Enumerable.Repeat(full.Apps.First(), 10).ToArray();
            log.Items.AddRange(Enumerable.Repeat(full, 301));
            log.Limit(300); log.Flush();
            Check(new LoadLog(path).Items.Count == 300, "Read full snapshot archive");
            log.Clear(); log.Flush();
            Check(!log.Failed && !File.Exists(path + ".load.json"), "Delete local snapshots");
        }
        finally { log.Flush(); File.Delete(path); File.Delete(path + ".load.json"); }
    }

    static void TestCalculations()
    {
        var s = new Reading { RamTotal = 1024, RamAvailable = 256 };
        Measures.CpuTimes(s, 60, 75, 25);
        Check(s.Cpu == 40 && s.CpuKernel == 15 && s.CpuUser == 25, "Kernel time includes idle time");
        Check(s.Memory == 75 && s.RamUsed == 768, "Physical usage");
        Check(s.Disk == null && s.DiskUsed == null, "No disk must not look like 0% used");
        s.Volumes.Add(new Volume { Total = 100, Free = 60 });
        s.Volumes.Add(new Volume { Total = 300, Free = 40 });
        Check(s.Disk == 75 && s.DiskUsed == 300, "Weighted volume capacity");
        Check(Measures.Rate(500, 800, 1.5) == 200, "Rate must use real elapsed time");
        Check(Measures.Rate(1000, 0, 1) == null && Measures.Rate(0, 10, 0) == null, "Counter reset and zero elapsed time");
        Check(Display.Rate(1024) == "1.00 KB/s" && Display.Bytes(0) == "0 B" && Display.Percent(null) == "—", "Value formatting");
        Check(Display.Uptime(TimeSpan.FromHours(25)) == "1 天 01:00:00", "Multi-day uptime");
        var engines = GraphicsMeter.Loads(new Dictionary<string, double> {
            {"pid_1_luid_A_phys_0_eng_0_engtype_3D", 20}, {"pid_2_luid_A_phys_0_eng_0_engtype_3D", 50},
            {"pid_2_luid_A_phys_0_eng_1_engtype_Copy", 60}, {"pid_2_luid_B_phys_0_eng_1_engtype_Copy", 120}
        });
        Check(engines["luid_A"] == 70 && engines["luid_B"] == 100, "Busiest engine per adapter");
        var history = new History { CardId = "B" };
        for (int i = 0; i < 1000; i++)
        {
            var r = new Reading { Time = i, Cpu = i == 910 ? 99 : 30 };
            r.Gpus.Add(new GraphicsCard { Id = "A", Name = "same name", Load = 40 });
            r.Gpus.Add(new GraphicsCard { Id = "B", Name = "same name", Load = 10 });
            history.Add(r, i == 999);
        }
        Check(history.Frames.Count <= 906 && history.Frames.Last().BreakBefore, "History retention and gap");
        Check(history.Peak(Metric.Cpu) == 30 && history.Peak(Metric.Gpu) == 10, "Selected GPU and one-minute peak");
        history.CardId = "A"; history.Range = 300;
        Check(history.Peak(Metric.Cpu) == 99 && history.Peak(Metric.Gpu) == 40, "Switch GPU and time window");
        Check(history.Peak(Metric.Download) == null, "Missing rates remain missing");
        Check(history.Peak(Metric.Cpu, 60) == 30, "Taskbar peak stays at one minute regardless of the detail range");
        var disk = new Reading { Time = 1000, DiskBusy = 5 };
        disk.Volumes.Add(new Volume { Total = 400, Free = 100 });
        history.Add(disk);
        Check(history.Peak(Metric.DiskUsed) == 75 && history.Peak(Metric.Disk) == 5, "Disk space and activity are separate trends");
    }

    // A new snapshot on each tick, backed exclusively by in-memory test callbacks.
    sealed class SimulatedFan
    {
        public readonly FanRegulator Regulator = new FanRegulator();
        public int Writes, Resets, Last;
        public bool FailSet, FailReset, Missing, Manual, ReadOnly, Gpu;
        public int Min = 40, Max = 100;
        public double? Temperature = 52;
        public double Now;
        public FanSensor Tick(FanCommand command = null, double delay = 0, bool cancelled = false)
        {
            var sample = new Reading { Time = Now };
            var channels = new List<FanChannel>();
            if (!Missing) channels.Add(new FanChannel {
                Info = new FanSensor { Id = "test", Name = "Test fan", CanControl = !ReadOnly,
                    Min = Min, Max = Max, ExternalManual = Manual, GpuId = Gpu ? "nv:0" : null, Temperature = Temperature },
                Set = value => { Writes++; Last = value; if (FailSet) throw new InvalidOperationException(); },
                Reset = () => { Resets++; if (FailReset) throw new InvalidOperationException(); }
            });
            Regulator.Update(channels, sample, command, Now + delay, cancelled);
            return sample.Fans.SingleOrDefault();
        }
        public FanSensor Request(int? target, double age = 0)
        {
            return Tick(new FanCommand { Id = "test", Percent = target, IssuedAt = Now - age });
        }
    }

    static void TestCooling()
    {
        int rank = 0;
        var sample = new Reading();
        CpuThermometer.Consider(sample, "Ambient", 52, ref rank);
        CpuThermometer.Consider(sample, "CPU Core #1 Distance to TjMax", 41, ref rank);
        foreach (var t in new double?[] { null, 0, -5, 121, double.NaN, double.PositiveInfinity })
            CpuThermometer.Consider(sample, "CPU Package", t, ref rank);
        Check(sample.CpuTemperature == null && rank == 0, "Reject non-temperature and invalid readings");
        CpuThermometer.Consider(sample, "Core #1", 54, ref rank);
        CpuThermometer.Consider(sample, "Core #2", 64, ref rank);
        CpuThermometer.Consider(sample, "Core #3", 60, ref rank);
        Check(sample.CpuTemperature == 64 && sample.TemperatureSource == "Core #2", "Hottest CPU core");
        CpuThermometer.Consider(sample, "CPU Package", 61.5, ref rank);
        CpuThermometer.Consider(sample, "CPU Core Max", 70, ref rank);
        Check(sample.CpuTemperature == 61.5 && sample.TemperatureSource == "CPU Package", "Package takes priority");
        var history = new History(); history.Add(sample);
        sample = new Reading { Time = 1 }; rank = 0;
        CpuThermometer.Consider(sample, "Core (Tctl/Tdie)", 62.5, ref rank);
        CpuThermometer.Consider(sample, "CPU CCD1 (Tdie)", 85, ref rank);
        history.Add(sample); history.Add(new Reading { Time = 2 });
        Check(history.Peak(Metric.CpuTemperature) == 62.5 && history.Get(history.Frames.Last(), Metric.CpuTemperature) == null, "CPU temperature history with a gap");
        Check(Display.Temperature(null) == "—" && Display.Temperature(sample.CpuTemperature) == "62.5 °C", "Temperature labelling");

        var fan = new SimulatedFan();
        fan.Tick(); fan.Request(null);
        Check(fan.Writes == 0 && fan.Resets == 0, "Never change unowned channels on startup or reset");
        fan.Temperature = null; fan.Request(60);
        fan.Temperature = double.NaN; fan.Request(60);
        fan.Temperature = 85; fan.Request(60);
        Check(fan.Writes == 0, "Refuse to set without a safe temperature");
        fan.Temperature = 50; fan.Min = 0; fan.Max = 110;
        fan.Request(39); fan.Request(101);
        fan.Min = 50; fan.Max = 90; fan.Request(49); fan.Request(91);
        Check(fan.Writes == 0, "Respect both driver limits and software limits");
        fan.Manual = true; fan.Request(60); fan.Manual = false;
        fan.ReadOnly = true; fan.Request(60); fan.ReadOnly = false;
        fan.Request(60, 7); fan.Missing = true; fan.Request(60); fan.Missing = false;
        Check(!fan.Regulator.Active && fan.Writes == 0 && fan.Resets == 0, "Reject external, read-only, expired and absent channels");
        var command = new FanCommand { Id = "test", Percent = 60, IssuedAt = fan.Now };
        fan.Tick(command, 4); fan.Tick(command, 0, true);
        Check(fan.Writes == 0, "Do not apply if collection was slow or interrupted by pause/exit");
        var start = fan.Request(60);
        Check(fan.Writes == 1 && fan.Last == 60 && start.Target == 60 && start.SecondsLeft == 600, "Manual speed with a ten-minute limit");
        fan.Now = 599; fan.Manual = true;
        Check(fan.Tick().SecondsLeft == 1 && fan.Writes == 1 && fan.Resets == 0, "Do not reapply on every sample");
        fan.Now = 600; fan.Tick(); fan.Manual = false;
        Check(!fan.Regulator.Active && fan.Resets == 1, "Automatic release at expiry");
        fan.Request(65);
        var restored = fan.Request(null);
        Check(restored.RestoreRequested && !restored.SafeToSet && fan.Tick().SafeToSet, "Wait for a fresh sample after handing back control");
        Check(!fan.Regulator.Active && fan.Resets == 2, "Explicit restore");
        fan.Request(60); fan.Temperature = 85; fan.Tick();
        Check(!fan.Regulator.Active && fan.Resets == 3, "CPU temperature cutoff");
        fan.Gpu = true; fan.Temperature = 77; fan.Request(60); fan.Temperature = 78; fan.Tick();
        Check(!fan.Regulator.Active && fan.Resets == 4, "GPU temperature cutoff");
        fan.Temperature = 44; fan.Request(60); fan.Temperature = null; fan.Tick();
        Check(!fan.Regulator.Active && fan.Resets == 5, "Release if temperature is lost");
        fan.Temperature = 48; fan.Request(60); fan.Missing = true; fan.Tick(); fan.Missing = false;
        Check(!fan.Regulator.Active && fan.Resets == 6, "Use saved handle if device disappears");
        fan.Request(70); fan.Regulator.RestoreAll("pause"); fan.Regulator.RestoreAll("exit");
        Check(!fan.Regulator.Active && fan.Resets == 7, "Shutdown and pause are idempotent");
        fan.FailSet = true; fan.Request(70); fan.FailSet = false;
        Check(!fan.Regulator.Active && fan.Resets == 8, "Roll back partial fan writes");
        fan.Request(60); fan.FailReset = true;
        var failed = fan.Request(null);
        Check(failed.RestorePending && !failed.SafeToSet && fan.Regulator.Active && fan.Resets == 9, "Keep ownership on reset failure");
        fan.FailReset = false; fan.Tick();
        Check(!fan.Regulator.Active && fan.Resets == 10, "Retry reset until successful");
        fan.Request(65); fan.Tick(null, 4);
        Check(!fan.Regulator.Active && fan.Resets == 11, "Do not continue manual control with stale sensor data");
    }

    static void TestUpdates()
    {
        string prefix = ReleaseUpdates.Home + "/releases/tag/";
        Check(ReleaseUpdates.ParseRelease(prefix + "v1.10.0") > new Version(1, 9, 9), "Numeric release order");
        foreach (string bad in new[] { null, prefix + "v1.9.0-beta", prefix + "v1.02.3", prefix + "v1.2.3/extra",
            "https://example.org/releases/tag/v2.0.0", prefix + "v1.2", prefix + "v2.0.0?x=y" })
            Check(ReleaseUpdates.ParseRelease(bad) == null, "Reject unexpected release redirect");
        try { ReleaseUpdates.Verify(new byte[] { 42 }, "bad checksum", "Stats.zip"); throw new Exception("Bad digest accepted"); }
        catch (InvalidDataException) { checks++; }
        Check(new Preferences().AutoCheck, "Automatic checks default on");
        int attempts = 0;
        Check(ReleaseUpdates.Retry(() => {
            if (++attempts == 1) throw new System.Net.WebException("TLS", System.Net.WebExceptionStatus.SendFailure);
            return 42;
        }, CancellationToken.None) == 42 && attempts == 2, "Recover after TLS interruption");
        attempts = 0;
        try { ReleaseUpdates.Retry<int>(() => { attempts++; throw new InvalidDataException(); }, CancellationToken.None); }
        catch (InvalidDataException) { Check(attempts == 1, "Do not retry invalid data"); }
        using (var stop = new CancellationTokenSource())
        {
            try { ReleaseUpdates.Retry<int>(() => { stop.Cancel(); throw new EndOfStreamException(); }, stop.Token); }
            catch (OperationCanceledException) { checks++; }
        }
    }
    static void TestPreferences()
    {
        string path = Path.Combine(Path.GetFullPath("obj"), Guid.NewGuid().ToString("N") + ".ini");
        try
        {
            Check(Preferences.Read(path).Interval == 1, "Default settings");
            var p = new Preferences { Interval = 2, Tray = "Gpu", Range = 300, StartHidden = true, Lite = true, ToTray = false, GpuId = "nv:1" };
            Check(p.Modules.Count == 10 && p.Modules.Count(m => m.Enabled) == 6 && !p.Find("Overview").Enabled,
                "Fresh configurations do not duplicate CPU and RAM in the overview");
            p.AutoCheck = false; p.Notified = "1.9.0";
            p.Monochrome = true; p.Modules.Reverse(); p.Modules[0].Enabled = true;
            p.Modules.Last().Style = TileStyle.Graph;
            p.Badge = TrayStyle.Accent;
            var disk = p.Find("Disk"); disk.SelectData("Free"); disk.Volume = "D"; disk.Style = TileStyle.Ring;
            disk.Accent = "Blue"; disk.Range = 900; disk.Timeline = false; disk.Details = false; disk.Refresh = 5;
            p.Find("Clock").Seconds = true; p.Find("Network").Invert = p.Find("Network").Bits = true;
            p.Find("Cpu").Rows = 8; p.Find("Cpu").RankingRefresh = 10; p.Find("Cpu").Precise = true;
            p.Find("Cpu").CoreLimit = 32; p.Find("Cpu").WithValue = true; p.Find("Gpu").GraphWidth = 72;
            p.Find("Memory").Style = TileStyle.Dial;
            p.Save(path); p.Interval = 5; p.Save(path);
            var q = Preferences.Read(path);
            Check(!q.AutoCheck && q.Notified == "1.9.0", "Persist update settings");
            Check(q.Badge == p.Badge && string.Join(",", p.Modules) == string.Join(",", q.Modules), "All module details persist");
            var old = Module.Parse("Network:1:Icon,Overview:0:Icon,Memory:1:Value,Cpu:1:Graph");
            Check(old[0].Style == TileStyle.Compact && old[0].Id == "Network" && !old[1].Enabled && old[1].Style == TileStyle.Compact &&
                old[2].Style == TileStyle.Value && old[3].Style == TileStyle.Graph, "Migrate icon-only without changing module order or visibility");
            Check(old[3].CoreLimit == 16 && !old[3].WithValue && old[3].GraphWidth == 48, "Older graphic settings use hover and standard width");
            var bad = Module.Parse("Cpu:1:Heat:Load::0:60:4:0:False:False:False:False:True:True::True:-1:9999")[0];
            Check(bad.Style == TileStyle.Heat && bad.WithValue && bad.GraphWidth == 48 && bad.CoreLimit == 16, "Validate gallery preferences");
            Check(q.Monochrome && q.Modules[0].Id == "Clock" && q.Modules[0].Enabled && q.Modules.Last().Style == TileStyle.Graph, "Save tile order, style and palette");
            Check(Module.Parse("Cpu:1:Graph,Cpu:0:Icon,Fake:0:Icon,Clock:1:Graph").Count == 10, "Discard duplicate and unrecognized modules");
            Check(q.Interval == 5 && q.Tray == "Gpu" && q.Range == 300 && q.StartHidden && q.Lite && !q.ToTray && q.GpuId == "nv:1", "Preferences round-trip");
            File.WriteAllText(path, "Interval=0\nRange=45\nTray=other\ninvalid");
            q = Preferences.Read(path);
            Check(q.Interval == 1 && q.Range == 60 && q.Tray == "Cpu" && !q.Lite, "Invalid preferences fall back to defaults");
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    static History TestSampling()
    {
        var history = new History();
        using (var monitor = new Sampler())
        {
            int count = preview ? 35 : 3;
            for (int i = 0; i < count; i++)
            {
                if (i != 0) Thread.Sleep(preview ? 650 : 1000);
                var s = monitor.Sample(true);
                history.Add(s);
                Check(s.Memory >= 0 && s.Memory <= 100 && s.Processes > 0, "Real memory sample");
                Check(i == 0 ? !s.Cpu.HasValue : (s.Cpu >= 0 && s.Cpu <= 100), "CPU warm-up and bounds");
                Check(s.Gpus.All(g => !g.Load.HasValue || g.Load >= 0 && g.Load <= 100), "GPU bounds");
                Check(s.Apps.All(p => !p.Cpu.HasValue || p.Cpu >= 0 && p.Cpu <= 100), "Process CPU bounds");
                Check(s.Links.All(l => !(l.Upload < 0 || l.Download < 0)), "Network rate bounds");
            }
            var sample = history.Latest;
            Console.WriteLine("Sensors: {0}, CPU {1}, {2} fan channels ({3} with controls)", sample.HardwareStatus, Display.Temperature(sample.CpuTemperature), sample.Fans.Count, sample.Fans.Count(f => f.CanControl));
            Check(!string.IsNullOrWhiteSpace(sample.HardwareStatus) && !sample.HardwareStatus.Contains("加载失败"), "Embedded sensor module loaded");
            Console.WriteLine("Fan readouts: {0}", string.Join(", ", sample.Fans.Select(f => f.Name + " " + Display.Number(f.Rpm, "0", " RPM") + " / " + Display.Percent(f.Percent))));
            Check(sample.Fans.Select(f => f.Id).Distinct().Count() == sample.Fans.Count, "Fan identities must be distinct");
            Check(sample.Fans.All(f => f.Target == null), "No automatic fan writes on startup");
            Console.WriteLine("Live sample: {0} threads, {1} process rows, {2} adapters, {3} volumes, {4} active links.",
                sample.Cores.Length, sample.Apps.Count, sample.Gpus.Count, sample.Volumes.Count, sample.Links.Count);
            Console.WriteLine("CPU {0}, memory {1}, disk read {2}, download {3}", Display.Percent(sample.Cpu), Display.Percent(sample.Memory), Display.Rate(sample.DiskRead), Display.Rate(sample.Download));
            foreach (var card in sample.Gpus)
                Console.WriteLine("{0} {1}: {2}, {3}, {4}", card.Id, card.Caption, Display.Percent(card.Load), Display.Bytes(card.MemoryUsed), Display.Number(card.Temperature, "0", " C"));
            Check(sample.Gpus.Select(g => g.Key).Distinct().Count() == sample.Gpus.Count, "Unique taskbar adapter identities");
            var beforePause = monitor.Sample(true, rankingSeconds: 10);
            if (sample.Apps.Any(a => a.Cpu.HasValue))
                Check(sample.Apps == beforePause.Apps, "Reuse stable process sample within configured ranking period");
            monitor.ResetBaseline();
            var reset = monitor.Sample(false);
            Check(reset.Apps.Count == 0 && reset.Download == null && reset.Cpu == null && reset.DiskRead == null, "Background mode and resume baselines");
            Check(reset.Sent == beforePause.Sent && reset.Received == beforePause.Received, "Keep totals across pause");
        }
        return history;
    }

    static void Render(FrameworkElement element, string name, int width, int height)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
        Check(element.ActualWidth > 0 && element.ActualHeight > 0, "Layout: " + name);
        if (!preview) return;
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory("obj/previews");
        using (var stream = File.Create("obj/previews/" + name + ".png")) encoder.Save(stream);
    }

    static void PumpFor(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
        timer.Start(); Dispatcher.PushFrame(frame);
    }

    static void TestTaskbarLayout()
    {
        var layout = new TaskbarLayout();
        var bar = new IntPtr(1);
        layout.Update(bar, 3440, 96, 3155, 1742);
        layout.Record(layout.Revision, 0);
        Check(layout.ButtonEnd == 0, "Never guess a free area on startup");
        layout.Record(layout.Revision, 1875);
        int old = layout.Revision;
        for (int i = 0; i < 8; i++)
        {
            layout.Record(layout.Revision, 0); // Start can suppress all taskbar buttons for multiple polls.
            Check(layout.ButtonEnd == 1875, "Opening Start must preserve the taskbar strip");
            layout.Update(bar, 3440, 96, 3155 + (i % 2) * 28, 1742);
            Check(layout.ButtonEnd == 1875, "Tray movement must not discard the measured app edge");
        }
        layout.Record(old, 3000);
        Check(layout.ButtonEnd == 1875, "Ignore stale probes");
        layout.Update(bar, 3440, 96, 3155, 1800);
        Check(layout.ButtonEnd == 1933, "Reserve button area growth while waiting for a new sample");
        layout.Record(layout.Revision, 3090);
        Check(new TaskbarTiles(new Preferences(), 3155 - layout.ButtonEnd - 18).Collapsed, "Prioritize taskbar buttons over expanded tiles");
        layout.Record(layout.Revision, 1900);
        Check(layout.ButtonEnd == 1900, "Recover free space on the next valid sample");
        layout.Update(bar, 2560, 96, 2300, 1300);
        Check(layout.ButtonEnd == 0, "Forget previous size on resolution change");
        layout.Record(layout.Revision, 1420);
        layout.Update(bar, 2560, 120, 2300, 1300);
        Check(layout.ButtonEnd == 0, "Forget previous scale on DPI change");
        layout.Record(layout.Revision, 1520);
        layout.Update(new IntPtr(2), 2560, 120, 2300, 1300);
        Check(layout.ButtonEnd == 0, "Never reuse another Explorer window's measurements");
    }

    static void TestTaskbar(History history)
    {
        var prefs = new Preferences();
        var panel = new Widget(history, prefs, false, p => {}, () => {}, () => {}) { ShowActivated = false };
        Action click = () => panel.ToggleQuick(false, fromTray: false);
        using (var strip = new TaskbarStrip(history, prefs, cell => panel.ToggleQuick(false, false, cell.Id, cell.Adapter), () => {}, cell => {}))
        {
            strip.Update(true, false);
            var start = Stopwatch.StartNew();
            while (!strip.Attached && start.ElapsedMilliseconds < 6000) PumpFor(100);
            PumpFor(400);
            Console.WriteLine("Taskbar: {0}, child={1}, hit-test={2}", strip.Status, strip.Attached, strip.HitTest());
            Check(strip.Attached && strip.HitTest(), "Taskbar child missing or covered");
            Check(TaskbarPixels.Visible(strip.Handle, false), "Stats is attached, but its live text is not visible on the display");
            IntPtr child = strip.Handle;
            if (history.Latest.Gpus.Count > 1)
            {
                var module = prefs.Find("Gpu");
                var original = module.Style;
                foreach (var style in module.Styles)
                {
                    module.Style = style;
                    strip.Update(true, false);
                    Check(strip.Handle == child && strip.HitTest(), "Switch GPU preset in place: " + style);
                }
                module.Style = original;
                strip.Update(true, false);
                var targets = Enumerable.Range(0, 4200).Select(x => strip.CellAt(x)).Where(c => c != null && c.Id == "Gpu").Distinct().ToArray();
                Check(targets.Length == history.Latest.Gpus.Count, "All GPUs have native taskbar targets");
                foreach (var cell in targets)
                {
                    panel.ToggleQuick(false, false, cell.Id, cell.Adapter);
                    PumpFor(60);
                    Check(panel.IsVisible && panel.InspectedGpu == cell.Adapter && Descendants<Trend>(panel.Panel).Single().Adapter == cell.Adapter,
                        "Switch popup directly between taskbar adapters");
                }
                panel.DismissQuick();
            }
            click();
            for (int i = 0; i < 4; i++)
            {
                panel.DismissQuick();
                panel.ToggleQuick(false, fromTray: true);
                Check(!panel.IsVisible, "Tray mouse-up should not reopen a popup it just dismissed");
                click();
                Check(panel.IsVisible && strip.Handle == child, "Rapid taskbar click should reopen the popup without replacing the strip");
            }
            click();
            Check(!panel.IsVisible, "Clicking the strip again closes the popup");
            foreach (var module in prefs.Modules)
            {
                panel.ToggleQuick(false, false, module.Id);
                PumpFor(60);
                Check(panel.IsVisible && panel.CardId == module.Id, "Switch to " + module.Id);
                Check(panel.WantsProcesses == (module.Id == "Cpu" || module.Id == "Memory"), "Request processes on demand");
            }
            prefs.Find("Cpu").Rows = 0;
            panel.ToggleQuick(false, false, "Cpu");
            Check(panel.IsVisible && !panel.WantsProcesses, "Disabling ranking releases process demand");
            panel.DismissQuick();
            Check(!panel.WantsProcesses && strip.Attached && strip.Handle == child, "Card dismissal preserved native strip");
            prefs.Modules.Reverse();
            strip.Update(true, false);
            Check(strip.ModuleAt(0) == "Network" && strip.Handle == child, "Update live module order");
            prefs.Modules.Reverse();
            panel.Exiting = true;
            panel.Close();
            strip.Update(true, true);
            PumpFor(350);
            Check(TaskbarPixels.Visible(strip.Handle, true), "Pause indicator did not reach the display");
            strip.Update(true, false);
            PumpFor(4500); // Verify a redraw and the next Explorer layout probe.
            Check(strip.Attached && strip.HitTest() && TaskbarPixels.Visible(strip.Handle, false), "Live metrics did not return after resume");
            prefs.Modules = FourGraphics().Modules;
            foreach (var style in prefs.Find("Cpu").Styles)
            {
                prefs.Find("Cpu").Style = style;
                strip.Update(true, false);
                Check(strip.Handle == child && strip.ModuleAt(0) == "Cpu" && strip.HitTest(), "Switch CPU preset in the existing strip: " + style);
            }
            prefs.Find("Cpu").Style = TileStyle.Cores;
            strip.Update(true, false); PumpFor(500);
            Check(TaskbarPixels.Visible(strip.Handle, false), "Four graphic modules visible in Explorer");
            strip.Update(false, false);
            Check(!strip.Attached, "Taskbar child removed");
        }
    }

    static void TestReadouts()
    {
        var p = new Preferences();
        var h = new History();
        var time = new DateTime(2026, 12, 13, 14, 12, 3);
        var s = new Reading { Time = 1, LocalTime = time, Cpu = 38, CpuKernel = 11, CpuUser = 27, FrequencyMHz = 3250,
            RamTotal = 200, RamAvailable = 20, Commit = 20, CommitLimit = 80, Download = 125000, Upload = 250000,
            DiskRead = 1024, DiskWrite = 4096, DiskBusy = 79, Cores = new double?[] { 45, 31 } };
        s.Volumes.Add(new Volume { Name = "C:", Free = 30, Total = 100 });
        s.Volumes.Add(new Volume { Name = "D:", Free = 90, Total = 300 });
        s.Gpus.Add(new GraphicsCard { Id = "g1", Name = "GPU A", MemoryUsed = 120, MemoryTotal = 800, Load = 50, Temperature = 65, Watts = 135 });
        s.Gpus.Add(new GraphicsCard { Id = "g2", Name = "GPU B", MemoryUsed = 320, MemoryTotal = 800, Load = 35 });
        h.Add(s);
        Func<string, string, TileReadout> read = (id, data) => {
            var m = p.Find(id); m.SelectData(data); return TileReadout.Read(m, h, time);
        };
        Check(read("Cpu", "User").Value == "27%" && read("Cpu", "Kernel").Level == 11 && read("Cpu", "Clock").Value == "3.25 GHz", "CPU modes");
        Check(read("Memory", "Free").Level == 10 && read("Memory", "Commit").Value == "25%", "Free vs committed memory");
        Check(read("Gpu", "Vram").Level == 15 && read("Cooling", "Auto").Title == "GPU" && read("Cooling", "CpuTemp").Value == Display.Missing, "Sensor selection and missing temperatures");
        h.CardId = "g2";
        Check(read("Gpu", "Vram").Value == "40%" && read("Gpu", "Watts").Value == Display.Missing, "No mixing adapters");
        var disk = p.Find("Disk"); disk.Volume = "C";
        Check(read("Disk", "Free").Value == "30 B" && read("Disk", "Load").Level == 70, "Specific volume");
        disk.Volume = "D";
        Check(read("Disk", "Used").Value == "210 B" && h.Frames.Last().Get(Metric.DiskFree, null, disk.Volume) == 90, "Match text to disk history");
        disk.Volume = "X";
        Check(read("Disk", "Load").Value == Display.Missing && read("Disk", "Busy").Level == 79 && read("Disk", "IO").SecondValue == "4.00 KB/s", "Disconnected volume and aggregate I/O");
        p.Find("Network").Bits = p.Find("Network").Invert = true;
        var pair = read("Network", "Both");
        Check(pair.Value == "2.00 Mb/s" && pair.SecondValue == "1.00 Mb/s" && pair.Field == Metric.Upload && pair.Other == Metric.Download, "Bit rates and ordering");
        p.Find("Clock").Seconds = true;
        Check(read("Clock", "Time").Value == "14:12:03" && read("Overview", "CpuGpu").SecondValue == "35%", "Time and paired overview");
        foreach (var m in p.Modules)
        {
            foreach (string data in m.Choices)
            {
                var t = read(m.Id, data);
                Check(!string.IsNullOrEmpty(t.Value) && m.Styles.Contains(m.Style), "Each field has a reading and usable default " + data);
                foreach (var style in m.Styles)
                {
                    var tiles = new TaskbarTiles(m, style, false);
                    Check(tiles.Render(h, tiles.Width, 38, false, true).PixelWidth == tiles.Width, "Render " + m.Id + ":" + data + ":" + style);
                }
            }
        }
        var cpu = p.Find("Cpu"); cpu.SelectData("Load"); cpu.Style = TileStyle.Cores; cpu.Refresh = 5;
        var cell = new TaskbarTiles(cpu, cpu.Style, false).Cells[0];
        Check(cell.Current(h, time).Level == 38, "Initial interval reading");
        h.Add(new Reading { Time = 2, Cpu = 80, Gpus = s.Gpus });
        Check(cell.Current(h, time).Level == 38, "Hold reading until next interval");
        h.Add(new Reading { Time = 6, Cpu = 57, Gpus = s.Gpus });
        Check(cell.Current(h, time).Level == 57, "Update reading on interval");
        cpu.SelectData("Clock"); Check(cpu.Style == TileStyle.Compact, "Replace unsupported styles when changing metric");
        p.Find("Overview").Enabled = false;
        var expected = p.Modules.Where(m => m.Enabled).Select(m => m.Id).ToArray();
        for (int width = 0; width <= 800; width++)
        {
            var bar = new TaskbarTiles(p, width);
            Check(bar.Width <= width && bar.Cells.Sum(c => c.Width) == bar.Width && bar.Cells.Select(c => c.Id).SequenceEqual(expected.Take(bar.Cells.Count)) &&
                bar.Cells.All(c => c.Left >= 0 && c.Left + c.Width <= width && c.Width >= 36), "No hidden modules or clipped tiles at width " + width);
        }
    }
    static void TestMultiGpu()
    {
        var p = new Preferences { Modules = Module.Parse("Gpu:1:Device:Load") };
        foreach (var m in p.Modules) m.Enabled = m.Id == "Gpu";
        var gpu = p.Find("Gpu");
        var now = DateTime.Now;
        var h = PresetSamples.Create(gpu);
        var s = h.Latest;
        var a = s.Gpus[0]; var b = s.Gpus[1]; var c = s.Gpus[2];
        a.Name = b.Name = "Identical GPU"; c.Name = "Integrated";
        a.DeviceKey = "pci-00000000:01:00.0"; b.DeviceKey = "pci-00000000:03:00.0";
        Check(a.Label(s).EndsWith("A") && b.Label(s).EndsWith("B") && c.Label(s, true) == L.T("核显"), "Card roles and duplicate labels");
        s.Gpus.Reverse();
        Check(a.Label(s).EndsWith("A") && b.Label(s).EndsWith("B"), "PCI labels survive enumeration order");
        s.Gpus.Reverse();
        a.Name = "NVIDIA GeForce RTX 4060"; b.Name = "NVIDIA GeForce RTX 4070 Ti";
        Check(a.Label(s, true) == "4060" && b.Label(s, true) == "4070Ti" && b.Badge(s) == "4070Ti", "Distinct compact models");
        b.Name = a.Name;
        Check(Ui.HeatKey(null) == "Muted" && Ui.HeatKey(49) == "Blue" && Ui.HeatKey(50) == "Mint" &&
            Ui.HeatKey(70) == "Gold" && Ui.HeatKey(85) == "Coral", "Temperature thresholds");
        Check(new FanSensor { Name = "CPU_FAN" }.Category == L.T("CPU 风扇") && new FanSensor { Name = "AIO_PUMP" }.Category == L.T("水泵") &&
            new FanSensor { Name = "Fan 2" }.Category == L.T("其他通道"), "Keep unidentified headers separate");
        h.CardId = b.Id;
        Func<int, TaskbarTiles> layout = width => new TaskbarTiles(p, width, h);
        var all = layout(600);
        Check(all.Cells[0].Badge == "A" && all.Cells[1].Badge == "B" && all.Cells[2].Badge == "" &&
            all.Cells[2].Integrated == true && !all.Cells[2].Model.Contains("核显"), "No role text on taskbar");
        var comparison = Ui.Stack();
        foreach (bool mono in new[] { false, true })
        {
            p.Monochrome = mono;
            var strip = layout(600);
            var shot = strip.Render(h, strip.Width, 38, false, false);
            comparison.Children.Add(new Image { Source = shot, Width = strip.Width, Height = 38 });
            var discrete = layout(600);
            discrete.Cells[2].Integrated = false;
            Check(!strip.Matches(discrete) && !Pixels(shot).SequenceEqual(Pixels(discrete.Render(h, strip.Width, 38, false, false))),
                "Same vendor and reading, different silhouette");
        }
        p.Monochrome = false;
        Render(new Border { Background = Ui.Color("Surface"), Child = comparison, Padding = new Thickness(8) }, "GPU-Identity", all.Width + 16, 92);
        Check(!gpu.Cards.Follow && all.Cells.Select(t => t.Adapter).SequenceEqual(s.Gpus.Select(g => g.Id)), "Legacy multi-GPU now has parallel displays");
        Check(all.Cells.Select(t => t.Current(h, now).Level).SequenceEqual(s.Gpus.Select(g => g.Load)), "Each tile gets its own load");
        Check(all.Cells.Select(t => t.Settings.Tint).Distinct().Count() == 3, "Independent GPU accents");
        Check(all.Cells.Select(t => t.Current(h, now).ExtraValue).SequenceEqual(s.Gpus.Select(g => Display.Bytes(g.MemoryUsed))), "Per-device VRAM readout");
        gpu.Cards.Secondary = "GpuTemp";
        gpu.Cards.Colors[b.Key] = "Coral";
        gpu.Cards.Hidden.Add(a.Key);
        var chosen = layout(500);
        Check(chosen.Cells.Select(t => t.Number).SequenceEqual(new[] { 1, 2 }) && chosen.Cells.First().Settings.Tint == "Coral", "Hidden slot keeps remaining card numbers");
        Check(chosen.Cells[1].Current(h, now).ExtraValue == Display.Missing && chosen.Cells[0].Current(h, now).ExtraValue != Display.Missing, "Absent sensor stays absent");
        gpu.Cards.Follow = true;
        var copy = Module.Parse(string.Join(",", p.Modules)).First();
        Check(copy.Cards.Follow && copy.Cards.Secondary == "GpuTemp" && copy.Cards.Hidden.Contains(a.Key) &&
            copy.Cards.Colors[b.Key] == "Coral", "Persist PCI address, per-card colour and visibility");
        var follow = layout(500);
        h.CardId = a.Id;
        var other = layout(500);
        Check(follow.Cells.Single().Adapter == b.Id && other.Cells.Single().Adapter == a.Id && !other.Matches(follow), "Follow main card changes layout target");
        gpu.Cards.Follow = false;
        gpu.Cards.Hidden.Clear(); gpu.Cards.Colors.Clear(); gpu.Cards.Secondary = "VramUsed";
        for (int width = 0; width <= 420; width++)
        {
            var tiles = layout(width);
            Check(tiles.Width <= width && tiles.Cells.Count == Math.Min(3, width / 36) &&
                (tiles.Cells.Count == 0 || tiles.Cells.Last().More == 3 - tiles.Cells.Count) &&
                tiles.Cells.All(t => t.Width >= 36 && t.Width == tiles.Cells[0].Width && t.Style == tiles.Cells[0].Style), "Responsive parallel GPU layout " + width);
        }
        var gallery = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        var titles = new[] { "显卡面板", "双行读数", "负载与显存", "趋势图", "分段条", "指针表" };
        int next = 0;
        foreach (var style in new[] { TileStyle.Device, TileStyle.GpuPair, TileStyle.GpuRings, TileStyle.Graph, TileStyle.Bar, TileStyle.Dial })
        {
            gpu.Style = style;
            var tiles = layout(500);
            var image = tiles.Render(h, tiles.Width, 38, false, false);
            var label = Ui.Label(L.T(titles[next++]), 12, "Muted", true);
            var column = Ui.Stack(label, new Image { Source = image, Width = tiles.Width, Height = 38, HorizontalAlignment = HorizontalAlignment.Left }.Gap(-3, 3));
            gallery.Children.Add(new Border { Background = Ui.Color("Surface"), CornerRadius = new CornerRadius(8), Child = column, Padding = new Thickness(14, 9, 8, 7), Margin = new Thickness(4) });
        }
        Render(new Border { Background = Ui.Color("Canvas"), Padding = new Thickness(7), Child = gallery }, "GPU-Presets-" + L.Culture.Name, 610, 270);
        foreach (string data in gpu.Choices)
        {
            gpu.SelectData(data);
            foreach (var style in gpu.Styles)
            {
                gpu.Style = style;
                foreach (bool mono in new[] { false, true })
                {
                    p.Monochrome = mono;
                    var tiles = layout(600);
                    int width = (int)(tiles.Width * 1.5);
                    var pixels = Pixels(tiles.Render(h, width, 57, false, mono));
                    foreach (var cell in tiles.Cells)
                    {
                        Check(tiles.At((int)((cell.Left + cell.Width * .5) * 1.5), width) == cell, "Scaled mouse target per GPU");
                        var hover = Pixels(tiles.Render(h, width, 57, false, mono, cell.Target));
                        Check(pixels.Where((v, i) => v != hover[i]).Any() && !pixels.Where((v, i) => v != hover[i] &&
                            tiles.At(i / 4 % width, width) != cell).Any(), "Hover never affects adjacent card " + data + style);
                    }
                }
            }
        }
        gpu.SelectData("Load"); gpu.Style = TileStyle.Graph;
        var prior = layout(600);
        h.Add(new Reading { Time = 62, Gpus = { a, c } });
        Check(!prior.Matches(layout(600)) && prior.Cells[1].Current(h, now).Value == Display.Missing, "Missing GPU never falls back to another device");
        gpu.Cards.Hidden.Add(a.Key); gpu.Cards.Hidden.Add(c.Key);
        Check(layout(600).Cells.Single().Current(h, now).Value == Display.Missing, "No silent fallback to hidden GPUs");
    }

    static void TestBadges(string metric)
    {
        var examples = new StackPanel();
        foreach (bool light in new[] { false, true })
        foreach (TrayStyle style in Enum.GetValues(typeof(TrayStyle)))
        {
            var row = Ui.Row();
            foreach (var str in new[] { "0", "1", "9", "10", "23", "54", "67", "88", "99", "100", Display.Missing })
            {
                using (var badge = Tray.Digits(str, metric, style, light, 16))
                {
                    int ink = 0;
                    for (int y = 0; y < 14; y++) for (int x = 0; x < 16; x++) if (badge.GetPixel(x, y).A > 140) ink++;
                    Check(ink >= 10 && ink < 150 && badge.GetPixel(0, 0).A == 0 && badge.GetPixel(15, 15).A == 0, "Visible transparent badge " + style + str);
                }
                var source = Tray.Preview(str, metric, style, light, 16);
                var icon = new Image { Width = 16, Height = 16, Source = source, Margin = new Thickness(6) };
                row.Children.Add(icon);
            }
            examples.Children.Add(new Border { Background = light ? Brushes.WhiteSmoke : Ui.Color("Canvas"), Child = row });
        }
        Render(examples, metric == "Memory" ? "Tray-16px" : "Tray-Cpu-16px", 308, 168);
    }
    static void TestSettings(History h)
    {
        string path = Path.Combine(Path.GetFullPath("obj"), Guid.NewGuid().ToString("N") + ".ini");
        var prefs = new Preferences { Tray = "Memory" };
        var w = new MainWindow(prefs, h, path);
        var pop = new Widget(h, prefs, false, p => {}, () => {}, () => {});
        try
        {
            Action arrange = () => { w.Root.Measure(new Size(1130, 810)); w.Root.Arrange(new Rect(0, 0, 1130, 810)); w.Root.UpdateLayout(); };
            Action<string> click = name => {
                arrange();
                var button = Descendants<Button>(w.Body).SingleOrDefault(b => System.Windows.Automation.AutomationProperties.GetName(b) == name || name.Equals(b.Content));
                Check(button != null && button.IsEnabled, "Missing settings button " + name);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            Action<string> select = name => {
                arrange(); Descendants<RadioButton>(w.Body).Single(b => name.Equals(b.Content)).IsChecked = true;
            };
            w.ConfigureModule("Cpu"); click("逐核负载"); select("8 项"); select("5 分钟");
            Check(prefs.Find("Cpu").Style == TileStyle.Cores && prefs.Find("Cpu").Rows == 8 && prefs.Find("Cpu").Range == 300, "CPU editor actions");
            select("32 列"); select("始终显示"); click("核心热图");
            Check(prefs.Find("Cpu").WithValue && prefs.Find("Cpu").CoreLimit == 32 && prefs.Find("Cpu").Style == TileStyle.Heat, "Keep precise values across graphic changes");
            click("负载构成"); arrange();
            Check(Descendants<TextBlock>(w.Body).Any(t => t.Text == "空闲"), "CPU pie key visible");
            click("趋势图"); select("宽");
            Check(Preferences.Read(path).Find("Cpu").GraphWidth == 72 && prefs.Find("Memory").GraphWidth == 48, "Per-module graph width");
            click("逐核负载"); select("16 列"); select("悬停显示");
            if (h.Latest.Cores.Any(v => v.HasValue))
            {
                arrange();
                var real = Pixels((BitmapSource)Descendants<Image>(w.Body).First().Source);
                select("示例数据"); arrange();
                Check(real.SequenceEqual(Pixels((BitmapSource)Descendants<Image>(w.Body).First().Source)), "Samples never replace the combined preview");
                select("实时");
            }
            pop.SelectCard("Cpu"); pop.Update(false);
            Action layout = () => { pop.Panel.Measure(new Size(pop.Width, 1500)); pop.Panel.Arrange(new Rect(0, 0, pop.Width, pop.Panel.DesiredSize.Height)); pop.Panel.UpdateLayout(); };
            layout();
            Check(Descendants<TextBlock>(pop.Panel).Any(t => t.Text == "08") && Descendants<Trend>(pop.Panel).Single().RangeSeconds == 300, "Popup row count and timeline");
            var cpu = prefs.Find("Cpu"); cpu.Details = cpu.Timeline = false; cpu.Rows = 0;
            pop.Update(false); layout();
            Check(!Descendants<Trend>(pop.Panel).Any() && !Descendants<CoreBars>(pop.Panel).Any() && !Descendants<TextBlock>(pop.Panel).Any(t => t.Text.Contains("占用最高")), "Hide optional sections on live card");
            click("配置磁盘"); select("读 / 写"); click("趋势图"); click("上移磁盘");
            Check(prefs.Modules[3].Id == "Disk" && prefs.Find("Disk").Style == TileStyle.Graph && prefs.Find("Disk").Data == "IO", "Disk field, style and order");
            if (h.Latest.Gpus.Count > 1)
            {
                var main = h.Gpu;
                var second = h.Latest.Gpus[1];
                var gpu = prefs.Find("Gpu");
                click("配置显卡"); click("显卡面板"); click("GPU 1 · 珊瑚");
                Check(Preferences.Read(path).Find("Gpu").Cards.Colors[second.Key] == "Coral", "Per-card colour saved by hardware key");
                arrange();
                var toggle = Descendants<CheckBox>(w.Body).Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == "显示 GPU 1");
                toggle.IsChecked = false;
                toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(Preferences.Read(path).Find("Gpu").Cards.Hidden.Contains(second.Key) && h.Gpu == main, "Toggle taskbar device without affecting main GPU");
                select("跟随主卡"); select("并排显示");
                Check(!gpu.Cards.Follow && gpu.Cards.Hidden.Contains(second.Key), "Remember parallel list across mode switch");
                click("双行读数"); click("负载与显存"); click("显卡面板");
                Check(gpu.Style == TileStyle.Device, "Multi-GPU preset buttons");
                pop.SelectCard("Gpu"); pop.Update(false); layout();
                Descendants<Button>(pop.Panel).Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == "查看 GPU 1")
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                layout();
                Check(h.Gpu == main && pop.InspectedGpu == second.Id && Descendants<Trend>(pop.Panel).Single().Adapter == second.Id,
                    "View even a hidden adapter without changing the tray or the history source");
                Check(Descendants<TextBlock>(pop.Panel).Any(t => t.Text == second.Caption), "Popup labels the physical adapter");
                w.InspectGpu(second.Id); arrange();
                Check(h.Gpu == main && Descendants<Trend>(w.Body).Single(t => t.Height > 50).Adapter == second.Id &&
                    Descendants<Trend>(w.Body).Where(t => t.Height == 38).Select(t => t.Adapter).SequenceEqual(h.Latest.Gpus.Select(g => g.Id)) &&
                    Descendants<TextBlock>(w.Body).Any(t => t.Text == second.Caption), "Dashboard opens the clicked GPU without changing the main card");
                pop.SelectCard("Cpu");
            }
            w.OpenSettingsTab(1); click("纯数字");
            var stored = Preferences.Read(path);
            Check(stored.Badge == TrayStyle.Plain && stored.Tray == "Memory" && stored.Find("Disk").Data == "IO", "Tray and taskbar configured independently");
            w.OpenSettingsTab(0); click("恢复默认"); pop.Update(false); layout();
            Check(Descendants<Trend>(pop.Panel).Count() == 1 && Descendants<CoreBars>(pop.Panel).Any(), "Card uses replaced module list after reset");
        }
        finally
        {
            w.Exiting = pop.Exiting = true; pop.Close(); w.Close();
            if (File.Exists(path)) File.Delete(path);
        }
    }

    static byte[] Pixels(BitmapSource image)
    {
        var data = new byte[image.PixelWidth * image.PixelHeight * 4];
        image.CopyPixels(data, image.PixelWidth * 4, 0);
        return data;
    }
    static Preferences FourGraphics()
    {
        return new Preferences { Modules = Module.Parse("Cpu:1:Cores,Memory:1:Graph,Gpu:1:Graph,Cooling:0:Value,Disk:0:Ring,Network:1:Graph,Overview:0:Compact") };
    }
    static void TestGraphicPresets()
    {
        var prefs = FourGraphics();
        var cpu = prefs.Find("Cpu");
        var h = PresetSamples.Create(cpu);
        var low = new History(); var high = new History();
        foreach (var data in new[] { low, high })
        {
            double level = data == low ? 0 : 100;
            data.Add(new Reading { Time = 1, Cpu = level, CpuKernel = 0, Cores = Enumerable.Repeat((double?)level, 16).ToArray() });
            data.Add(new Reading { Time = 2, Cpu = level, CpuKernel = level / 4, Cores = Enumerable.Repeat((double?)level, 16).ToArray() });
        }
        Check(cpu.Styles.Count() == 10 && cpu.Styles.First() == TileStyle.Compact, "CPU has a label-first gallery");
        Check(TileGraphic.GroupPeak(new double?[] { 20, null, 77, 5, 34 }, 2, 1) == 77 &&
            !TileGraphic.GroupPeak(new double?[] { null, 0 }, 2, 0).HasValue, "Group peaks preserve unavailable cores");
        var gallery = new StackPanel();
        int sheetWidth = 0;
        foreach (bool light in new[] { false, true })
        {
            var row = Ui.Row();
            var shapes = new List<byte[]>();
            int width = 0;
            foreach (var style in cpu.Styles)
            {
                var tiles = new TaskbarTiles(cpu, style, false);
                var rendered = tiles.Render(h, tiles.Width, 38, false, light);
                var pixels = Pixels(rendered);
                Check(!shapes.Any(other => pixels.SequenceEqual(other)), "Distinct CPU preset " + style);
                shapes.Add(pixels);
                var idle = Pixels(tiles.Render(low, tiles.Width, 38, false, light));
                var busy = Pixels(tiles.Render(high, tiles.Width, 38, false, light));
                Check(!idle.SequenceEqual(busy), "Data-driven, never a static CPU icon: " + style);
                Check(!idle.SequenceEqual(Pixels(tiles.Render(new History(), tiles.Width, 38, false, light))), "Missing is distinct from zero " + style);
                if (style != TileStyle.Value && style != TileStyle.Compact)
                {
                    var hover = Pixels(tiles.Render(h, tiles.Width, 38, false, light, "Cpu"));
                    Check(!pixels.Take(pixels.Length - 12 * tiles.Width).SequenceEqual(hover.Take(hover.Length - 12 * tiles.Width)),
                        "Hover changes graphic to a reading within the existing hit area " + style);
                    var example = PresetSamples.Read(cpu, h);
                    example.Title = "not part of the silhouette";
                    example.Value = "not part of the silhouette";
                    var graph = new TaskbarTiles(cpu, style, false, example);
                    Check(pixels.SequenceEqual(Pixels(graph.Render(h, graph.Width, 38, false, light))), "Standalone graphic omits text " + style);
                }
                row.Children.Add(new Image { Source = rendered, Width = tiles.Width, Height = 38, Margin = new Thickness(5, 0, 5, 0) });
                width += tiles.Width + 10;
            }
            sheetWidth = width + 16;
            gallery.Children.Add(new Border { Background = light ? Brushes.WhiteSmoke : Ui.Color("Canvas"), Padding = new Thickness(8), Child = row });
        }
        Render(gallery, "CPU-Presets", sheetWidth, 108);
        var examples = new StackPanel();
        var strip = new TaskbarTiles(prefs, 1200);
        var visible = strip.Cells.Select(c => c.Id).ToArray();
        Check(visible.SequenceEqual(new[] { "Cpu", "Memory", "Gpu", "Network" }), "Keep the four configured modules");
        foreach (bool monochrome in new[] { false, true })
        {
            prefs.Monochrome = monochrome;
            var bar = new TaskbarTiles(prefs, 1200);
            foreach (bool light in new[] { false, true })
            {
                var view = bar.Render(h, bar.Width, 38, false, light);
                examples.Children.Add(new Border { Background = light ? Brushes.WhiteSmoke : Ui.Color("Canvas"), Padding = new Thickness(8),
                    Child = new Image { Width = bar.Width, Height = 38, Source = view } });
                var pixels = new byte[bar.Width * 38 * 4];
                view.CopyPixels(pixels, bar.Width * 4, 0);
                foreach (var c in bar.Cells)
                {
                    var hovered = Pixels(bar.Render(h, bar.Width, 38, false, light, c.Id));
                    Check(pixels.Where((value, i) => value != hovered[i]).Any(), "Hover exposes " + c.Id);
                    Check(!pixels.Where((value, i) => value != hovered[i] && bar.At(i / 4 % bar.Width, bar.Width) != c).Any(), "Adjacent tiles do not shift");
                }
                if (monochrome) Check(Enumerable.Range(0, bar.Width * 38).All(i => pixels[i*4] == pixels[i*4+1] &&
                    pixels[i*4] == pixels[i*4+2]), "All graphic layers respect monochrome");
            }
        }
        Render(examples, "Taskbar-Four", strip.Width + 16, 216);
        prefs.Monochrome = false;
        foreach (var m in prefs.Modules.Where(m => m.Enabled)) m.WithValue = true;
        var pinned = new TaskbarTiles(prefs, 1200);
        Check(pinned.Width > strip.Width && pinned.Cells.All(c => c.WithValue), "Pin precise readings alongside graphic");
        Check(new TaskbarTiles(prefs, strip.Width).Matches(new TaskbarTiles(prefs, strip.Width)) &&
            new TaskbarTiles(prefs, strip.Width).Cells.All(c => c.Style == c.Settings.Style && !c.WithValue), "Keep all shapes when pinned numbers no longer fit");
        foreach (int width in new[] { 36, 46, 99, 160, 256, 310, 460, 500, 1200 })
        {
            var bar = new TaskbarTiles(prefs, width);
            Check(bar.Width <= width && bar.Cells.Select(c => c.Id).SequenceEqual(visible.Take(bar.Cells.Count)), "Stable tile priorities");
            foreach (var c in bar.Cells)
                Check(bar.Render(h, bar.Width, 38, false, false, c.Id).PixelWidth == bar.Width &&
                    bar.At(c.Left + c.Width - 1, bar.Width) == c, "Preserve hover layout on narrow taskbars");
        }
    }

    static void TestStripStyles(History history)
    {
        // Mirror a six-item v1.2 configuration without reading or writing user settings.
        var settings = new Preferences { Modules = Module.Parse("Cpu:1:Value,Memory:1:Value,Gpu:1:Value,Cooling:1:Value,Disk:1:Value,Network:1:Value,Overview:0:Icon") };
        var original = new TaskbarTiles(settings, 900);
        settings.Find("Cpu").Style = TileStyle.Cores;
        settings.Find("Memory").Style = TileStyle.Ring;
        settings.Find("Gpu").Style = TileStyle.Bar;
        settings.Find("Cooling").SelectData("Rpm");
        settings.Find("Disk").SelectData("IO");
        settings.Find("Disk").Style = TileStyle.Compact;
        settings.Find("Network").Style = TileStyle.Graph;
        var mixed = new TaskbarTiles(settings, 900);
        Check(original.Cells.Count == 6 && original.Cells.All(c => c.Style == TileStyle.Value), "Migration preserves six active readings");
        Check(mixed.Cells.Count == 6 && mixed.Cells.Select(c => c.Style).Distinct().Count() == 6, "Each reading can have its own presentation");
        var sheet = new StackPanel();
        foreach (bool light in new[] { false, true })
        foreach (var tiles in new[] { original, mixed })
        {
            var source = tiles.Render(history, tiles.Width, 38, false, light);
            foreach (var c in tiles.Cells)
            {
                var pixels = new byte[c.Width * 38 * 4];
                source.CopyPixels(new Int32Rect(c.Left, 0, c.Width, 38), pixels, c.Width * 4, 0);
                Check(pixels.Where((b, i) => i % 4 == 3 && b > 140).Count() > 10, "Visible reading or data graphic: " + c.Id);
            }
            sheet.Children.Add(new Border { Background = light ? Brushes.WhiteSmoke : Ui.Color("Canvas"), Padding = new Thickness(12, 6, 12, 6),
                Child = new Image { Source = source, Width = tiles.Width, Height = 38, Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Left } });
        }
        Render(sheet, "Taskbar-Styles", Math.Max(original.Width, mixed.Width) + 24, 200);
    }

    static void TestViews(History history)
    {
        TestStripStyles(history);
        var settings = new Preferences();
        foreach (int space in new[] { -10, 35, 36, 100, 215, 265, 380, 900 })
        {
            var tiles = new TaskbarTiles(settings, space);
            Check(tiles.Width <= Math.Max(0, space) && (space >= 36) == (tiles.Width > 0), "Bounded taskbar width");
            if (tiles.Width == 0) continue;
            var enabled = settings.Modules.Where(m => m.Enabled).Select(m => m.Id);
            Check(tiles.Cells.Select(c => c.Id).SequenceEqual(enabled.Take(tiles.Cells.Count)) &&
                tiles.Collapsed == (tiles.Cells.Count < enabled.Count()), "Preserve enabled modules and their priority");
            foreach (double scale in new[] { 1.0, 1.25, 2.0 })
            {
                int width = (int)Math.Round(tiles.Width * scale);
                foreach (var cell in tiles.Cells)
                    Check(tiles.At((int)((cell.Left + cell.Width / 2) * scale), width) == cell, "DPI hit test for " + cell.Id);
                Check(tiles.At(-1, width) == null && tiles.At(width, width) == null, "Reject clicks outside strip");
                var image = tiles.Render(history, width, (int)(38 * scale), false, false);
                byte[] pixels = new byte[width * 4 * image.PixelHeight];
                image.CopyPixels(pixels, width * 4, 0);
                int faint = 0, ink = 0;
                for (int i = 3; i < pixels.Length; i += 4) { if (pixels[i] == 1) faint++; if (pixels[i] > 140) ink++; }
                Check(faint > width * image.PixelHeight * .5 && ink > 18, "Transparent but clickable background, visible ink");
            }
        }
        foreach (var m in settings.Modules) { m.Enabled = true; if (m.SupportsGraph) m.Style = TileStyle.Graph; }
        var all = new TaskbarTiles(settings, 1600);
        Check(all.Render(history, all.Width, 38, false, true) != null && all.Cells.Count == 10, "Light theme and graph style");
        settings.Monochrome = true;
        Check(!all.Matches(new TaskbarTiles(settings, 1600)), "Changing the palette requires redraw");
        var window = new MainWindow(new Preferences(), history);
        var panel = new Widget(history, settings, false, p => {}, () => {}, () => {});
        var mini = new Widget(history, settings, true, p => {}, () => {}, () => {});
        foreach (var widget in new[] { panel, mini })
        {
            widget.Update(false);
            widget.Panel.Measure(new Size(widget.Width, double.PositiveInfinity));
            Render(widget.Panel, widget == panel ? "QuickPanel" : "Mini", (int)widget.Width, (int)Math.Ceiling(widget.Panel.DesiredSize.Height));
            widget.Update(true);
        }
        foreach (var m in settings.Modules)
        {
            panel.SelectCard(m.Id); panel.Update(false);
            panel.Panel.Measure(new Size(panel.Width, double.PositiveInfinity));
            int height = (int)Math.Ceiling(panel.Panel.DesiredSize.Height);
            Check(height >= (m.Id == "Clock" || m.Id == "Cpu" ? 450 : 150) && height < 830, "Bounded popup size " + m.Id + " " + height);
            Render(panel.Panel, "Card-" + m.Id, (int)panel.Width, height);
            Check(Math.Abs(height - panel.Panel.ActualHeight) <= 1, "Popup height after layout " + m.Id);
            Check(Descendants<TextBlock>(panel.Panel).Any(t => t.Text == m.Name), "Card heading " + m.Id);
        }
        foreach (string page in new[] { "Overview", "Gpu", "Cpu", "Cooling", "Power", "Memory", "Network", "Disk", "Processes", "Settings" })
        {
            window.Navigate(page);
            Render(window.Root, page, 1130, 810);
            if (page == "Overview")
            {
                Descendants<RadioButton>(window.Body).Single(b => "硬件信息".Equals(b.Content)).IsChecked = true;
                Render(window.Root, "Hardware", 1130, 810);
                Check(Descendants<TextBlock>(window.Body).Any(t => t.Text == "物理内存条"), "Overview hardware tab");
                Descendants<RadioButton>(window.Body).Single(b => "实时概览".Equals(b.Content)).IsChecked = true;
            }
            Check(window.Page == page && window.Body.Content != null, "Page: " + page);
        }
        foreach (var module in settings.Modules)
        {
            window.ConfigureModule(module.Id);
            Render(window.Root, "Settings-" + module.Id, 1130, 810);
            Check(Descendants<Image>(window.Body).Count() == module.Styles.Count() + 1, "Live preview per style: " + module.Id);
        }
        window.ConfigureModule("Cpu");
        Render(window.Root, "Settings-Small", 900, 620);
        window.OpenSettingsTab(1);
        Render(window.Root, "Settings-Tray", 1130, 810);
        Check(Descendants<Image>(window.Body).Count() == 18, "Three badge styles in dark and light");
        window.OpenSettingsTab(2);
        Render(window.Root, "Settings-Startup", 1130, 810);
        window.Navigate("Cooling");
        Render(window.Root, "SmallCooling", 900, 620);
        window.Navigate("Overview");
        Render(window.Root, "Small", 900, 620);
        window.TogglePaused();
        Check(window.Paused && window.StatusText.Text == "已暂停", "Pause status");
        window.TogglePaused();
        Check(!window.Paused && window.StatusText.Text == "实时监控", "Resume status");
        history.Add(new Reading { Time = history.Latest.Time + 1, LocalTime = DateTime.Now, HasBattery = true, Charge = 80, RemainingSeconds = 3000 });
        window.Navigate("Power");
        Check(window.RangeBox.Visibility == Visibility.Visible, "Battery chart when present");
        window.Navigate("Gpu"); window.Refresh();
        Check(window.Page == "Gpu", "No GPU path");
        panel.Exiting = mini.Exiting = window.Exiting = true;
        panel.Close(); mini.Close(); window.Close();
        TestCoolingView();
        using (var badge = Tray.Badge("100", "Gpu")) Check(badge.Width == 32 && badge.Height == 32, "Native tray icon");
    }

    static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T) yield return (T)child;
            foreach (var item in Descendants<T>(child)) yield return item;
        }
    }
    static void TestCoolingView()
    {
        var history = new History();
        for (int i = 0; i < 31; i++)
        {
            var s = new Reading { Time = i * 2, LocalTime = DateTime.Today.AddSeconds(i * 2),
                CpuTemperature = 55 + 8 * Math.Sin(i * .5), HardwareStatus = "测试数据 · CPU Package" };
            s.Fans.Add(new FanSensor { Id = "board:demo", Name = "CPU Fan", Hardware = "测试通道",
                CanControl = true, Min = 40, Max = 100, Percent = 65, Target = 65, SecondsLeft = 490, Temperature = s.CpuTemperature });
            s.Fans.Add(new FanSensor { Id = "rpm:demo", Name = "CPU Fan", Hardware = "测试通道", Rpm = 1250 });
            history.Add(s);
        }
        var window = new MainWindow(new Preferences(), history);
        window.Navigate("Cooling");
        Render(window.Root, "CoolingSimulation", 1050, 750);
        var text = Descendants<TextBlock>(window.Body).Select(t => t.Text).ToArray();
        Check(text.Contains(Display.Temperature(history.Latest.CpuTemperature)) && text.Contains("1250 RPM"), "Live CPU temperature and RPM labels");
        var slider = Descendants<Slider>(window.Body).Single();
        Check(slider.IsEnabled && slider.Value == 65 && slider.Minimum == 40, "Manual control reflects running lease");
        Check(Descendants<Trend>(window.Body).Single().Visibility == Visibility.Visible, "Temperature curve visible");
        int requests = 0;
        window.FanRequested += (id, value) => { if (id == "board:demo" && !value.HasValue) requests++; };
        slider.Value = 70;
        window.Refresh();
        Check(requests == 0 && slider.Value == 70, "Dragging does not send a command and sampling preserves edits");
        var reset = Descendants<Button>(window.Body).Single(b => (b.Content as string) == "恢复自动");
        reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(requests == 1, "Restore button targets the selected fan");
        window.TogglePaused();
        Check(!slider.IsEnabled && !reset.IsEnabled, "No manual control on pause");
        window.Exiting = true; window.Close();
    }

    static void TestLoop(Dispatcher dispatcher)
    {
        var frame = new DispatcherFrame();
        var samples = new List<Reading>();
        var boundaries = new List<bool>();
        string error = null;
        var deadline = Stopwatch.StartNew();
        var tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        using (var loop = new MonitorLoop(dispatcher, 1, (s, gap) => { samples.Add(s); boundaries.Add(gap); }, message => error = message))
        {
            int paused = -1;
            tick.Tick += delegate
            {
                if (error != null || deadline.ElapsedMilliseconds > 13000) { frame.Continue = false; return; }
                if (samples.Count == 2 && paused == -1)
                {
                    loop.Configure(1, true, false);
                    paused = (int)deadline.ElapsedMilliseconds;
                }
                if (paused >= 0 && deadline.ElapsedMilliseconds - paused > 1250)
                {
                    Check(samples.Count == 2, "No samples during pause");
                    loop.Configure(1, false, false); paused = -2;
                }
                if (samples.Count >= 4 && paused == -2) frame.Continue = false;
            };
            loop.Start(true); tick.Start(); Dispatcher.PushFrame(frame); tick.Stop();
            Check(!loop.FanMayBeManual, "Monitoring never takes control without confirmation");
        }
        Check(error == null && samples.Count >= 4, "Sampling loop failed: " + error);
        Check(boundaries[0] && !boundaries[1] && boundaries[2] && !boundaries[3], "Gap after resume");
        Check(!samples[2].Cpu.HasValue && samples[3].Cpu.HasValue && samples[3].Apps.Count == 0, "Fresh CPU delta after resume");
    }

    static void TestTraySession(Application app)
    {
        using (var session = new Session(app, new Preferences()))
        {
            session.Start(true);
            var clock = Stopwatch.StartNew();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            timer.Tick += delegate
            {
                if (clock.ElapsedMilliseconds < 2500) return;
                timer.Stop();
                Check(!app.MainWindow.IsVisible, "Start in tray");
                session.Exit();
            };
            timer.Start(); app.Run();
        }
        Check(app.Dispatcher.HasShutdownFinished, "Application shutdown");
    }
}

