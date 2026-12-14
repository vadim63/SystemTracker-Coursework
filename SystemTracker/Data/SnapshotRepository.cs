using System.Text.Json;
using SystemTracker.Infrastructure;
using SystemTracker.Models;

namespace SystemTracker.Data;

public sealed class SnapshotRepository
{
    public Task<long> SaveAsync(int computerId, int? adminId, string kind, SystemSnapshot s, MonitoringPolicy policy)
    {
        var m = s.Sample;
        var metrics = new object[]
        {
            new { code = "CPU_LOAD", value = m.Cpu },
            new { code = "RAM_LOAD", value = m.RamLoad },
            new { code = "RAM_USED_MB", value = m.RamUsedMb },
            new { code = "DISK_ACTIVITY", value = m.DiskActivity },
            new { code = "DISK_READ", value = m.DiskReadKbps },
            new { code = "DISK_WRITE", value = m.DiskWriteKbps },
            new { code = "NET_RECV", value = m.NetRecvKbps },
            new { code = "NET_SENT", value = m.NetSentKbps },
        };

        var processes = policy.CollectProcesses
            ? s.Processes.Select(p => new
            {
                pid = p.Pid, name = p.Name, path = p.Path, owner = p.Owner, cpu = p.CpuPercent,
                ram_mb = p.RamMb, disk_read = p.DiskReadKbps, disk_write = p.DiskWriteKbps, threads = p.Threads,
            }).Cast<object>().ToArray()
            : Array.Empty<object>();

        var connections = policy.CollectNetwork
            ? s.Connections.Select(c => new
            {
                pid = c.Pid, protocol = c.Protocol, local_address = c.LocalAddress, local_port = c.LocalPort,
                remote_address = c.RemoteAddress, remote_port = c.RemoteAddress is null ? (int?)null : c.RemotePort,
                state = c.State == "" ? null : c.State,
            }).Cast<object>().ToArray()
            : Array.Empty<object>();

        var disks = s.Disks.Select(d => new { mount_point = d.MountPoint, free_gb = d.FreeGb }).ToArray();

        return Db.ScalarAsync<long>(
            "SELECT fn_save_snapshot(@computerId, @adminId::int, @kind, @takenAt, @metrics::jsonb, " +
            "@processes::jsonb, @connections::jsonb, @disks::jsonb)",
            new
            {
                computerId, adminId, kind, takenAt = s.TakenUtc,
                metrics = JsonSerializer.Serialize(metrics),
                processes = JsonSerializer.Serialize(processes),
                connections = JsonSerializer.Serialize(connections),
                disks = JsonSerializer.Serialize(disks),
            });
    }

    public Task<IReadOnlyList<SnapshotRow>> ListAsync(int computerId, DateTime fromUtc, DateTime toUtc, int limit = 1000) =>
        Db.QueryAsync<SnapshotRow>(
            "SELECT v.snapshot_id, v.taken_at, s.kind::text AS kind, v.cpu_load::float8 AS cpu_load, " +
            "v.ram_load::float8 AS ram_load, v.disk_activity::float8 AS disk_activity, " +
            "v.net_recv_kbps::float8 AS net_recv_kbps, v.net_sent_kbps::float8 AS net_sent_kbps " +
            "FROM v_snapshot_metrics v JOIN snapshots s USING (snapshot_id) " +
            "WHERE v.computer_id = @computerId AND v.taken_at BETWEEN @fromUtc AND @toUtc " +
            "ORDER BY v.taken_at DESC LIMIT @limit",
            new { computerId, fromUtc, toUtc, limit });

    public Task<IReadOnlyList<TimelinePoint>> TimelineAsync(int computerId, string metricCode, DateTime fromUtc, DateTime toUtc, int maxPoints = 600) =>
        Db.QueryAsync<TimelinePoint>(
            "SELECT taken_at, value::float8 AS value FROM fn_metric_timeline(@computerId, @metricCode, @fromUtc, @toUtc, @maxPoints)",
            new { computerId, metricCode, fromUtc, toUtc, maxPoints });

    public Task<IReadOnlyList<ProcessItem>> ProcessesAsync(long snapshotId) =>
        Db.QueryAsync<ProcessItem>(
            "SELECT r.pid, pg.name::text AS name, pg.exe_path::text AS path, r.owner_name::text AS owner, " +
            "r.cpu_percent::float8 AS cpu_percent, r.ram_mb::float8 AS ram_mb, " +
            "r.disk_read_kbps::float8 AS disk_read_kbps, r.disk_write_kbps::float8 AS disk_write_kbps, r.thread_count AS threads " +
            "FROM process_records r JOIN programs pg USING (program_id) " +
            "WHERE r.snapshot_id = @snapshotId ORDER BY r.cpu_percent DESC, r.ram_mb DESC", new { snapshotId });

    public Task<IReadOnlyList<DiskItem>> DisksAsync(long snapshotId) =>
        Db.QueryAsync<DiskItem>(
            "SELECT v.mount_point::text AS mount_point, v.label::text AS label, v.file_system::text AS file_system, " +
            "v.total_gb::float8 AS total_gb, d.free_gb::float8 AS free_gb " +
            "FROM disk_states d JOIN disk_volumes v USING (volume_id) WHERE d.snapshot_id = @snapshotId ORDER BY v.mount_point",
            new { snapshotId });
}
