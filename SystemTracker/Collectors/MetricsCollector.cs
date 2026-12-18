using System.Diagnostics;
using System.Net.NetworkInformation;
using SystemTracker.Infrastructure;
using SystemTracker.Models;

namespace SystemTracker.Collectors;

public sealed class MetricsCollector : IDisposable
{
    private (long Idle, long Kernel, long User) _cpuPrev = WinApi.GetCpuTimes();
    private readonly PerformanceCounter? _diskTime, _diskRead, _diskWrite;
    private long _recvPrev, _sentPrev;
    private long _netTick;

    public MetricsCollector()
    {
        _diskTime = Create("% Disk Time");
        _diskRead = Create("Disk Read Bytes/sec");
        _diskWrite = Create("Disk Write Bytes/sec");
        (_recvPrev, _sentPrev) = ReadNetworkBytes();
        _netTick = Stopwatch.GetTimestamp();
        _diskTime?.NextValue(); _diskRead?.NextValue(); _diskWrite?.NextValue();
    }

    private static PerformanceCounter? Create(string name)
    {
        try { return new PerformanceCounter("PhysicalDisk", name, "_Total", true); }
        catch (Exception failure) { SystemTracker.Infrastructure.Log.Occasional("MetricsCollector", failure); return null; }
    }

    public LiveSample Collect()
    {
        var now = WinApi.GetCpuTimes();
        var dIdle = now.Idle - _cpuPrev.Idle;
        var dTotal = (now.Kernel - _cpuPrev.Kernel) + (now.User - _cpuPrev.User);
        _cpuPrev = now;
        var cpu = dTotal <= 0 ? 0 : Math.Clamp((dTotal - dIdle) * 100.0 / dTotal, 0, 100);

        var mem = WinApi.GetMemoryStatus();
        var usedMb = (mem.TotalPhys - mem.AvailPhys) / 1048576.0;

        var (recv, sent) = ReadNetworkBytes();
        var tick = Stopwatch.GetTimestamp();
        var seconds = Math.Max(0.001, (tick - _netTick) / (double)Stopwatch.Frequency);
        var recvKbps = Math.Max(0, (recv - _recvPrev) / 1024.0 / seconds);
        var sentKbps = Math.Max(0, (sent - _sentPrev) / 1024.0 / seconds);
        (_recvPrev, _sentPrev, _netTick) = (recv, sent, tick);

        return new LiveSample
        {
            TimeUtc = DateTime.UtcNow,
            Cpu = Math.Round(cpu, 1),
            RamLoad = mem.MemoryLoad,
            RamUsedMb = Math.Round(usedMb, 0),
            DiskActivity = Math.Round(Math.Clamp(Safe(_diskTime), 0, 100), 1),
            DiskReadKbps = Math.Round(Safe(_diskRead) / 1024.0, 1),
            DiskWriteKbps = Math.Round(Safe(_diskWrite) / 1024.0, 1),
            NetRecvKbps = Math.Round(recvKbps, 1),
            NetSentKbps = Math.Round(sentKbps, 1),
        };
    }

    private static double Safe(PerformanceCounter? c)
    {
        try { return c?.NextValue() ?? 0; }
        catch (Exception failure) { SystemTracker.Infrastructure.Log.Occasional("MetricsCollector", failure); return 0; }
    }

    private static (long Recv, long Sent) ReadNetworkBytes()
    {
        long r = 0, s = 0;
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up ||
                nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            try
            {
                var st = nic.GetIPv4Statistics();
                r += st.BytesReceived;
                s += st.BytesSent;
            }
            catch (Exception failure) { SystemTracker.Infrastructure.Log.Occasional("MetricsCollector", failure); }
        }
        return (r, s);
    }

    public void Dispose()
    {
        _diskTime?.Dispose(); _diskRead?.Dispose(); _diskWrite?.Dispose();
    }
}
