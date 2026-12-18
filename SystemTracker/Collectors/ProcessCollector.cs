using System.Diagnostics;
using SystemTracker.Infrastructure;
using SystemTracker.Models;

namespace SystemTracker.Collectors;

public sealed class ProcessCollector
{
    private sealed record Prev(TimeSpan Cpu, ulong Read, ulong Write, DateTime Start);
    private sealed record Static(string Path, string Owner);

    private Dictionary<int, Prev> _prev = new();
    private readonly Dictionary<int, (DateTime Start, Static Info)> _static = new();
    private long _prevTick = Stopwatch.GetTimestamp();
    private readonly int _cores = Environment.ProcessorCount;

    public List<ProcessItem> Collect()
    {
        var tick = Stopwatch.GetTimestamp();
        var seconds = Math.Max(0.05, (tick - _prevTick) / (double)Stopwatch.Frequency);
        _prevTick = tick;

        var list = new List<ProcessItem>(256);
        var current = new Dictionary<int, Prev>(256);

        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    var pid = p.Id;
                    DateTime start;
                    TimeSpan cpuTime;
                    try { start = p.StartTime; cpuTime = p.TotalProcessorTime; }
                    catch (Exception failure) { SystemTracker.Infrastructure.Log.Occasional("ProcessCollector", failure); start = DateTime.MinValue; cpuTime = TimeSpan.Zero; }

                    ulong read = 0, write = 0;
                    var info = GetStatic(pid, start, ref read, ref write);
                    current[pid] = new Prev(cpuTime, read, write, start);

                    double cpu = 0, rKb = 0, wKb = 0;
                    if (_prev.TryGetValue(pid, out var old) && old.Start == start)
                    {
                        cpu = Math.Clamp((cpuTime - old.Cpu).TotalSeconds / seconds / _cores * 100, 0, 100);
                        rKb = read >= old.Read ? (read - old.Read) / 1024.0 / seconds : 0;
                        wKb = write >= old.Write ? (write - old.Write) / 1024.0 / seconds : 0;
                    }

                    list.Add(new ProcessItem
                    {
                        Pid = pid, Started = start,
                        Name = p.ProcessName,
                        Path = info.Path,
                        Owner = info.Owner,
                        CpuPercent = Math.Round(cpu, 1),
                        RamMb = Math.Round(p.WorkingSet64 / 1048576.0, 1),
                        DiskReadKbps = Math.Round(rKb, 1),
                        DiskWriteKbps = Math.Round(wKb, 1),
                        Threads = p.Threads.Count,
                    });
                }
                catch (Exception failure) { SystemTracker.Infrastructure.Log.Occasional("ProcessCollector", failure); }
            }
        }

        _prev = current;
        foreach (var dead in _static.Keys.Where(k => !current.ContainsKey(k)).ToList()) _static.Remove(dead);
        return list;
    }

    private Static GetStatic(int pid, DateTime start, ref ulong read, ref ulong write)
    {
        var ok = WinApi.TryGetProcessInfo(pid, out var io, out var path);
        if (ok) { read = io.ReadTransferCount; write = io.WriteTransferCount; }

        if (_static.TryGetValue(pid, out var cached) && cached.Start == start)
            return cached.Info;

        var owner = pid is 0 or 4 ? "SYSTEM" : WinApi.TryGetOwner(pid) ?? "—";
        var info = new Static(path, owner);
        _static[pid] = (start, info);
        return info;
    }
}
