using System;
using System.Threading;
using System.Windows.Threading;

namespace Stats.Monitoring
{
    // The sampler and native handles belong exclusively to this worker. Wake on configuration
    // changes and reject stale deliveries if a pause or resume occurred during a sample.
    internal sealed class MonitorLoop : IDisposable
    {
        readonly Dispatcher dispatcher;
        readonly Action<Reading, bool> publish;
        readonly Action<string> error;
        readonly Thread worker;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        volatile int interval, processInterval;
        volatile bool paused, stop, includeProcesses, pending;
        int generation;
        FanCommand requested;
        volatile bool fanMayBeManual;
        internal bool FanMayBeManual { get { return fanMayBeManual; } }
        internal event Action<string> FanMessage;

        internal void RequestFan(string id, int? percent)
        {
            if (paused || stop) return;
            var command = new FanCommand { Id = id, Percent = percent, IssuedAt = Sampler.Now };
            if (Interlocked.CompareExchange(ref requested, command, null) != null)
                ReportFan(L.T("上一个操作仍在处理中，请稍后重试。"));
            wake.Set();
        }
        void ReportFan(string message)
        {
            if (!stop && !dispatcher.HasShutdownStarted) dispatcher.BeginInvoke(new Action(delegate
            {
                if (!stop && FanMessage != null) FanMessage(message);
            }));
        }

        public MonitorLoop(Dispatcher dispatcher, int seconds, Action<Reading, bool> publish, Action<string> error)
        {
            this.dispatcher = dispatcher; this.publish = publish; this.error = error;
            interval = seconds;
            worker = new Thread(Run) { IsBackground = true, Name = "Stats sampler", Priority = ThreadPriority.BelowNormal };
        }
        public void Start(bool processes) { includeProcesses = processes; worker.Start(); }
        public void Configure(int seconds, bool pause, bool processes, int rankingSeconds = 0)
        {
            bool restart = paused != pause;
            if (interval == seconds && processes == includeProcesses && processInterval == rankingSeconds && !restart) return;
            processInterval = rankingSeconds;
            interval = seconds; includeProcesses = processes; paused = pause;
            if (restart) { Interlocked.Increment(ref generation); Interlocked.Exchange(ref requested, null); }
            wake.Set();
        }
        void Run()
        {
            Sampler sampler = null;
            int active = -1;
            double last = 0;
            try
            {
                while (!stop)
                {
                    if (paused)
                    {
                        if (sampler != null)
                        {
                            sampler.Fans.RestoreAll(L.T("（暂停采集）"));
                            fanMayBeManual = sampler.Fans.Active;
                        }
                        wake.WaitOne(sampler != null && sampler.Fans.Active ? 1000 : Timeout.Infinite);
                        continue;
                    }
                    int revision = Volatile.Read(ref generation);
                    double start = Sampler.Now;
                    if (sampler != null && sampler.Fans.Active && start - last > 3)
                        sampler.Fans.RestoreAll(pending ? L.T("（界面未响应）") : L.T("（采集中断）"));
                    if (!pending)
                    {
                        try
                        {
                            if (sampler == null) { sampler = new Sampler(); sampler.Fans.Notify = ReportFan; }
                            bool gap = active != revision || start - last > 12;
                            if (gap) { sampler.Fans.RestoreAll(L.T("（采集中断）")); sampler.ResetBaseline(); }
                            var command = Interlocked.Exchange(ref requested, null);
                            if (paused || stop || revision != Volatile.Read(ref generation)) continue;
                            if (command != null && command.Percent.HasValue) fanMayBeManual = true;
                            var sample = sampler.Sample(includeProcesses, command,
                                () => paused || stop || revision != Volatile.Read(ref generation), processInterval);
                            fanMayBeManual = sampler.Fans.Active;
                            active = revision; last = start;
                            if (!stop)
                            {
                                pending = true;
                                dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                                {
                                    pending = false;
                                    if (!stop && !paused && generation == revision) publish(sample, gap);
                                }));
                            }
                        }
                        catch (Exception ex)
                        {
                            // Keep live driver handles until a failed restore has succeeded.
                            if (sampler != null)
                            {
                                sampler.Fans.RestoreAll(L.T("（采集失败）"));
                                fanMayBeManual = sampler.Fans.Active;
                                if (!fanMayBeManual) { sampler.Dispose(); sampler = null; }
                            }
                            active = -1;
                            if (!stop) dispatcher.BeginInvoke(new Action(() => error(ex.Message)));
                        }
                    }
                    int seconds = sampler != null && sampler.Fans.Active ? 1 : interval;
                    int remaining = (int)(seconds * 1000 - (Sampler.Now - start) * 1000);
                    wake.WaitOne(Math.Max(100, remaining));
                }
            }
            finally
            {
                if (sampler != null)
                {
                    sampler.Dispose();
                    fanMayBeManual = sampler.Fans.Active;
                }
            }
        }
        public void Dispose()
        {
            stop = true;
            wake.Set();
            if (!worker.IsAlive || worker.Join(4000)) wake.Dispose();
        }
    }
}
