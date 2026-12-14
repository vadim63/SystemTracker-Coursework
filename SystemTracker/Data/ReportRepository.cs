using SystemTracker.Infrastructure;

namespace SystemTracker.Data;

public sealed class TopProcessRow
{
    public string ProgramName { get; init; } = "";
    public double AvgCpu { get; init; }
    public double MaxCpu { get; init; }
    public double AvgRamMb { get; init; }
    public double MaxRamMb { get; init; }
    public double AvgDiskKbps { get; init; }
    public long Appearances { get; init; }
}

public sealed class LoadSummaryRow
{
    public string MetricTitle { get; init; } = "";
    public string Unit { get; init; } = "";
    public double AvgValue { get; init; }
    public double MinValue { get; init; }
    public double MaxValue { get; init; }
    public double P95Value { get; init; }
    public long Samples { get; init; }
}

public sealed class PeakIntervalRow
{
    public DateTime IntervalStart { get; init; }
    public DateTime IntervalEnd { get; init; }
    public int DurationSec { get; init; }
    public double PeakValue { get; init; }
    public double AvgValue { get; init; }
    public long Points { get; init; }
}

public sealed class ReportRepository
{
    public Task<IReadOnlyList<TopProcessRow>> TopProcessesAsync(int computerId, DateTime from, DateTime to, string sort, int limit) =>
        Db.QueryAsync<TopProcessRow>(
            "SELECT program_name::text AS program_name, avg_cpu::float8 AS avg_cpu, max_cpu::float8 AS max_cpu, " +
            "avg_ram_mb::float8 AS avg_ram_mb, max_ram_mb::float8 AS max_ram_mb, avg_disk_kbps::float8 AS avg_disk_kbps, " +
            "appearances FROM fn_report_top_processes(@computerId, @from, @to, @sort, @limit)",
            new { computerId, from, to, sort, limit });

    public Task<IReadOnlyList<LoadSummaryRow>> LoadSummaryAsync(int computerId, DateTime from, DateTime to) =>
        Db.QueryAsync<LoadSummaryRow>(
            "SELECT metric_title::text AS metric_title, unit::text AS unit, avg_value::float8 AS avg_value, " +
            "min_value::float8 AS min_value, max_value::float8 AS max_value, p95_value::float8 AS p95_value, samples " +
            "FROM fn_report_load_summary(@computerId, @from, @to)",
            new { computerId, from, to });

    public Task<IReadOnlyList<PeakIntervalRow>> PeakIntervalsAsync(int computerId, DateTime from, DateTime to, string metricCode, double? threshold, int maxGapSec) =>
        Db.QueryAsync<PeakIntervalRow>(
            "SELECT interval_start, interval_end, duration_sec, peak_value::float8 AS peak_value, " +
            "avg_value::float8 AS avg_value, points FROM fn_report_peak_intervals(@computerId, @from, @to, @metricCode, @threshold::numeric, @maxGapSec)",
            new { computerId, from, to, metricCode, threshold, maxGapSec });
}
