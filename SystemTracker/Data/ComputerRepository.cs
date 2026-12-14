using System.Text.Json;
using SystemTracker.Infrastructure;
using SystemTracker.Models;

namespace SystemTracker.Data;

public sealed class ComputerRepository
{
    public Task<int> UpsertAsync(ComputerInfo c) =>
        Db.ScalarAsync<int>(
            "SELECT fn_upsert_computer(@HostName, @OsName, @OsVersion, @OsArchitecture, @CpuModel, @CpuCores, @CpuMaxMhz, @RamTotalMb)", c);

    public Task SyncVolumesAsync(int computerId, IEnumerable<DiskItem> disks)
    {
        var json = JsonSerializer.Serialize(disks.Select(d => new
        {
            mount_point = d.MountPoint, label = d.Label, file_system = d.FileSystem, total_gb = d.TotalGb,
        }));
        return Db.ScalarAsync<int>("SELECT fn_sync_volumes(@id, @json::jsonb)", new { id = computerId, json });
    }

    public async Task<MonitoringPolicy> GetPolicyAsync(int computerId) =>
        await Db.QueryFirstAsync<MonitoringPolicy>(
            "SELECT computer_id, interval_sec, retention_days, collect_processes, collect_network " +
            "FROM monitoring_policies WHERE computer_id = @computerId", new { computerId })
        ?? new MonitoringPolicy { ComputerId = computerId };

    public Task SavePolicyAsync(MonitoringPolicy p, int adminId) =>
        Db.ExecuteAsync(
            "UPDATE monitoring_policies SET interval_sec = @IntervalSec, retention_days = @RetentionDays, " +
            "collect_processes = @CollectProcesses, collect_network = @CollectNetwork, updated_by = @adminId " +
            "WHERE computer_id = @ComputerId",
            new { p.IntervalSec, p.RetentionDays, p.CollectProcesses, p.CollectNetwork, p.ComputerId, adminId });
}
