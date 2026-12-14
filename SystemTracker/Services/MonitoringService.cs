using SystemTracker.Collectors;
using SystemTracker.Data;
using SystemTracker.Infrastructure;
using SystemTracker.Models;

namespace SystemTracker.Services;

public sealed class MonitoringService : IDisposable
{
    private readonly AppSettings _settings;
    private readonly MetricsCollector _metrics = new();
    private readonly ProcessCollector _processes = new();
    private readonly ComputerRepository _computers = new();
    private readonly SnapshotRepository _snapshots = new();
    private readonly AlertRepository _alerts = new();
    private readonly object _lock = new();
    private readonly object _procLock = new();
    private readonly List<LiveSample> _history = new();
    private CancellationTokenSource? _cts;

    private List<ProcessItem> _procCache = new();
    private DateTime _procCacheAt = DateTime.MinValue;

    public MonitoringService(AppSettings settings) => _settings = settings;

    public event Action<LiveSample>? SampleReady;
    public event Action<string, bool>? StatusChanged;
    public event Action<int>? OpenAlertsChanged;

    public LiveSample Last { get; private set; } = new();

    public void NotifyAlertsChanged(int count)
    {
        OpenAlerts = count;
        OpenAlertsChanged?.Invoke(count);
    }
    public int OpenAlerts { get; private set; }

    public IReadOnlyList<LiveSample> History()
    {
        lock (_lock) return _history.ToArray();
    }

    public async Task InitializeAsync()
    {
        var info = SystemInfoCollector.Collect();
        info.ComputerId = await _computers.UpsertAsync(info);
        Session.Computer = info;
        await _computers.SyncVolumesAsync(info.ComputerId, DiskCollector.Collect());
        Session.Policy = await _computers.GetPolicyAsync(info.ComputerId);
        OpenAlerts = await _alerts.CountOpenAsync(info.ComputerId);
    }

    public void Start()
    {
        if (_cts is not null) return;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _ = Task.Run(() => LiveLoopAsync(ct), ct);
        _ = Task.Run(() => ArchiveLoopAsync(ct), ct);
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }

    private async Task LiveLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(_settings.LiveIntervalMs));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                try
                {
                    var s = _metrics.Collect();
                    Last = s;
                    lock (_lock)
                    {
                        _history.Add(s);
                        if (_history.Count > _settings.LiveHistoryPoints) _history.RemoveAt(0);
                    }
                    SampleReady?.Invoke(s);
                }
                catch (Exception ex) { Log.Error("LiveLoop", ex); }
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task ArchiveLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, Session.Policy.IntervalSec)), ct);
                await SaveSnapshotAsync("auto", null);
            }
        }
        catch (OperationCanceledException) { }
    }

    public async Task<bool> SaveSnapshotAsync(string kind, int? adminId)
    {
        try
        {
            var snap = CaptureSnapshot();
            await _snapshots.SaveAsync(Session.Computer.ComputerId, adminId, kind, snap, Session.Policy);
            OpenAlerts = await _alerts.CountOpenAsync(Session.Computer.ComputerId);
            OpenAlertsChanged?.Invoke(OpenAlerts);
            StatusChanged?.Invoke($"Снимок сохранён: {snap.TakenUtc.ToLocalTime():HH:mm:ss}", false);
            return true;
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke("Ошибка сохранения снимка: " + ex.Message, true);
            return false;
        }
    }

    public SystemSnapshot CaptureSnapshot()
    {
        var procs = Session.Policy.CollectProcesses ? GetProcesses() : new List<ProcessItem>();
        var names = procs.GroupBy(p => p.Pid).ToDictionary(g => g.Key, g => g.First().Name);
        return new SystemSnapshot
        {
            TakenUtc = DateTime.UtcNow,
            Sample = Last,
            Processes = procs,
            Connections = Session.Policy.CollectNetwork ? NetworkCollector.Collect(names) : new List<ConnectionItem>(),
            Disks = DiskCollector.Collect(),
        };
    }

    public List<ProcessItem> GetProcesses()
    {
        lock (_procLock)
        {
            if ((DateTime.UtcNow - _procCacheAt).TotalMilliseconds < _settings.ProcessCacheMs) return _procCache;
            _procCache = _processes.Collect();
            _procCacheAt = DateTime.UtcNow;
            return _procCache;
        }
    }

    public List<ConnectionItem> GetConnections()
    {
        var names = GetProcesses().GroupBy(p => p.Pid).ToDictionary(g => g.Key, g => g.First().Name);
        return NetworkCollector.Collect(names);
    }

    public List<DiskItem> GetDisks() => DiskCollector.Collect();

    public void Dispose()
    {
        Stop();
        _metrics.Dispose();
    }
}
