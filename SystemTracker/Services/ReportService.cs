using System.Data;
using SystemTracker.Data;
using SystemTracker.Infrastructure;

namespace SystemTracker.Services;

public enum ReportKind { LoadSummary, TopProcesses, PeakIntervals }

public sealed class ReportResult
{
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public DataTable Table { get; init; } = new();
}

public sealed class ReportRequest
{
    public ReportKind Kind { get; init; }
    public DateTime FromLocal { get; init; }
    public DateTime ToLocal { get; init; }
    public string MetricCode { get; init; } = "CPU_LOAD";
    public string Sort { get; init; } = "cpu";
    public int Limit { get; init; } = 10;
    public double? Threshold { get; init; }
}

public sealed class ReportService
{
    private readonly ReportRepository _repo = new();

    public async Task<ReportResult> BuildAsync(ReportRequest r)
    {
        var from = Fmt.ToUtc(r.FromLocal);
        var to = Fmt.ToUtc(r.ToLocal);
        var id = Session.Computer.ComputerId;
        var period = $"Компьютер {Session.Computer.HostName}, период {r.FromLocal:dd.MM.yyyy HH:mm} — {r.ToLocal:dd.MM.yyyy HH:mm}";
        var t = new DataTable();

        switch (r.Kind)
        {
            case ReportKind.LoadSummary:
                foreach (var c in new[] { "Показатель", "Ед.", "Среднее", "Минимум", "Максимум", "95-й процентиль", "Замеров" }) t.Columns.Add(c);
                foreach (var x in await _repo.LoadSummaryAsync(id, from, to))
                    t.Rows.Add(x.MetricTitle, x.Unit, N(x.AvgValue), N(x.MinValue), N(x.MaxValue), N(x.P95Value), x.Samples);
                return new ReportResult { Title = "Сводка нагрузки", Subtitle = period, Table = t };

            case ReportKind.TopProcesses:
                foreach (var c in new[] { "Программа", "Ср. ЦП, %", "Макс. ЦП, %", "Ср. ОЗУ, МБ", "Макс. ОЗУ, МБ", "Ср. диск, КБ/с", "Появлений" }) t.Columns.Add(c);
                foreach (var x in await _repo.TopProcessesAsync(id, from, to, r.Sort, r.Limit))
                    t.Rows.Add(x.ProgramName, N(x.AvgCpu), N(x.MaxCpu), N(x.AvgRamMb), N(x.MaxRamMb), N(x.AvgDiskKbps), x.Appearances);
                return new ReportResult { Title = "Самые ресурсоёмкие программы", Subtitle = period, Table = t };

            default:
                foreach (var c in new[] { "Начало", "Окончание", "Длительность", "Пик", "Среднее", "Замеров" }) t.Columns.Add(c);
                foreach (var x in await _repo.PeakIntervalsAsync(id, from, to, r.MetricCode, r.Threshold,
                             Math.Max(120, Session.Policy.IntervalSec * 3)))
                    t.Rows.Add(Fmt.Time(x.IntervalStart), Fmt.Time(x.IntervalEnd), Fmt.Duration(x.DurationSec),
                        N(x.PeakValue), N(x.AvgValue), x.Points);
                return new ReportResult { Title = $"Интервалы повышенной нагрузки ({r.MetricCode})", Subtitle = period, Table = t };
        }
    }

    private static string N(double v) => v.ToString("0.##", Fmt.Ru);
}
