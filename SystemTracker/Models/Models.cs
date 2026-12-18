namespace SystemTracker.Models;

public sealed class UserSession
{
    public int AdminId { get; init; }
    public string FullName { get; init; } = "";
    public string RoleCode { get; init; } = "";
    public bool CanKillProcesses => RoleCode == "sysadmin" && AdminId > 0;
    public bool IsDbAdmin => RoleCode == "dbadmin";
    public string RoleTitle => IsDbAdmin ? "Администратор БД" : "Системный администратор";
}

public sealed record ComputerInfo
{
    public int ComputerId { get; init; }
    public string HostName { get; init; } = "";
    public string OsName { get; init; } = "";
    public string OsVersion { get; init; } = "";
    public string OsArchitecture { get; init; } = "";
    public string CpuModel { get; init; } = "";
    public int CpuCores { get; init; }
    public int CpuMaxMhz { get; init; }
    public int RamTotalMb { get; init; }
}

public sealed class MonitoringPolicy
{
    public int ComputerId { get; init; }
    public int IntervalSec { get; init; } = 10;
    public int RetentionDays { get; init; } = 30;
    public bool CollectProcesses { get; init; } = true;
    public bool CollectNetwork { get; init; } = true;
}

public sealed class LiveSample
{
    public DateTime TimeUtc { get; init; } = DateTime.UtcNow;
    public double Cpu { get; init; }
    public double RamLoad { get; init; }
    public double RamUsedMb { get; init; }
    public double DiskActivity { get; init; }
    public double DiskReadKbps { get; init; }
    public double DiskWriteKbps { get; init; }
    public double NetRecvKbps { get; init; }
    public double NetSentKbps { get; init; }
}

public sealed class ProcessItem
{
    public DateTime Started { get; init; }
    public int Pid { get; init; }
    public string Name { get; init; } = "";
    public string Path { get; init; } = "";
    public string Owner { get; init; } = "";
    public double CpuPercent { get; init; }
    public double RamMb { get; init; }
    public double DiskReadKbps { get; init; }
    public double DiskWriteKbps { get; init; }
    public int Threads { get; init; }
    public double DiskTotalKbps => DiskReadKbps + DiskWriteKbps;
}

public sealed class ConnectionItem
{
    public int Pid { get; init; }
    public string ProcessName { get; set; } = "";
    public string Protocol { get; init; } = "";
    public string LocalAddress { get; init; } = "";
    public int LocalPort { get; init; }
    public string? RemoteAddress { get; init; }
    public int RemotePort { get; init; }
    public string State { get; init; } = "";
    public string Local => $"{LocalAddress}:{LocalPort}";
    public string Remote => RemoteAddress is null ? "—" : $"{RemoteAddress}:{RemotePort}";
}

public sealed class DiskItem
{
    public string MountPoint { get; init; } = "";
    public string Label { get; init; } = "";
    public string FileSystem { get; init; } = "";
    public double TotalGb { get; init; }
    public double FreeGb { get; init; }
    public double UsedGb => TotalGb - FreeGb;
    public double UsedPercent => TotalGb <= 0 ? 0 : Math.Round(UsedGb / TotalGb * 100, 1);
}

public sealed class SystemSnapshot
{
    public DateTime TakenUtc { get; init; } = DateTime.UtcNow;
    public LiveSample Sample { get; init; } = new();
    public IReadOnlyList<ProcessItem> Processes { get; init; } = Array.Empty<ProcessItem>();
    public IReadOnlyList<ConnectionItem> Connections { get; init; } = Array.Empty<ConnectionItem>();
    public IReadOnlyList<DiskItem> Disks { get; init; } = Array.Empty<DiskItem>();
}

public sealed class SnapshotRow
{
    public long SnapshotId { get; init; }
    public DateTime TakenAt { get; init; }
    public string Kind { get; init; } = "";
    public double? CpuLoad { get; init; }
    public double? RamLoad { get; init; }
    public double? DiskActivity { get; init; }
    public double? NetRecvKbps { get; init; }
    public double? NetSentKbps { get; init; }
    public string TakenAtText => Infrastructure.Fmt.Time(TakenAt);
    public string KindText => Kind == "manual" ? "ручной" : "авто";
}

public sealed class TimelinePoint
{
    public DateTime TakenAt { get; init; }
    public double Value { get; init; }
}

public sealed class AlertRow
{
    public long AlertId { get; init; }
    public int ComputerId { get; init; }
    public string HostName { get; init; } = "";
    public DateTime TakenAt { get; init; }
    public string MetricTitle { get; init; } = "";
    public string Unit { get; init; } = "";
    public string Severity { get; init; } = "";
    public double MetricValue { get; init; }
    public double Threshold { get; init; }
    public string SeverityText => Severity == "critical" ? "Критично" : "Предупреждение";
    public string TimeText => Infrastructure.Fmt.Time(TakenAt);
}

public sealed class AdminRow
{
    public int AdminId { get; init; }
    public string Login { get; init; } = "";
    public string FullName { get; init; } = "";
    public string? Email { get; init; }
    public string RoleTitle { get; init; } = "";
    public bool IsActive { get; init; }
    public DateTime? LastLoginAt { get; init; }
    public string ActiveText => IsActive ? "активна" : "отключена";
    public string LastLoginText => LastLoginAt is null ? "—" : Infrastructure.Fmt.Time(LastLoginAt.Value);
}

public sealed class ActionRow
{
    public long ActionId { get; init; }
    public DateTime PerformedAt { get; init; }
    public string AdminLogin { get; init; } = "";
    public string? HostName { get; init; }
    public string ActionType { get; init; } = "";
    public string? TargetName { get; init; }
    public bool IsSuccess { get; init; }
    public string? Details { get; init; }
    public string TimeText => Infrastructure.Fmt.Time(PerformedAt);
    public string ResultText => IsSuccess ? "успешно" : "ошибка";
}

public sealed class DbStatRow
{
    public string TableName { get; init; } = "";
    public long RowEstimate { get; init; }
    public string TotalSize { get; init; } = "";
}
