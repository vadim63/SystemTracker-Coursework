using System.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using SystemTracker.Services;

namespace SystemTracker.ViewModels;

public sealed record ReportOption(ReportKind Kind, string Title);

public sealed partial class ReportsViewModel : PageViewModel
{
    private readonly ReportService _service = new();
    private ReportResult? _last;

    public override string Title => "Отчёты";

    public static IReadOnlyList<ReportOption> Kinds { get; } = new ReportOption[]
    {
        new(ReportKind.LoadSummary, "Сводка нагрузки"),
        new(ReportKind.TopProcesses, "Самые ресурсоёмкие программы"),
        new(ReportKind.PeakIntervals, "Интервалы повышенной нагрузки"),
    };
    public static IReadOnlyList<string> SortModes { get; } = new[] { "cpu", "ram", "disk" };
    public IReadOnlyList<MetricOption> Metrics => HistoryViewModel.Metrics;

    [ObservableProperty] private ReportOption _kind = Kinds[0];
    [ObservableProperty] private DateTime _from = Infrastructure.DateLimits.Clamp(DateTime.Today.AddDays(-1), Infrastructure.DateLimits.FirstSnapshot, Infrastructure.DateLimits.Tomorrow);
    [ObservableProperty] private DateTime _to = Infrastructure.DateLimits.Tomorrow;
    [ObservableProperty] private MetricOption _metric = HistoryViewModel.Metrics[0];
    [ObservableProperty] private string _sort = "cpu";
    [ObservableProperty] private int _limit = 10;
    [ObservableProperty] private string _threshold = "";
    [ObservableProperty] private DataView? _rows;
    [ObservableProperty] private string _caption = "Выберите параметры и нажмите «Сформировать».";
    [ObservableProperty] private bool _hasData;

    public bool ShowSort => Kind.Kind == ReportKind.TopProcesses;
    public bool ShowPeak => Kind.Kind == ReportKind.PeakIntervals;

    partial void OnKindChanged(ReportOption value)
    {
        OnPropertyChanged(nameof(ShowSort));
        OnPropertyChanged(nameof(ShowPeak));
    }

    [RelayCommand]
    private async Task BuildAsync()
    {
        var check = new Infrastructure.Input();
        check.Date(From, "Начало периода", Infrastructure.DateLimits.FirstSnapshot, Infrastructure.DateLimits.Tomorrow, true);
        check.Date(To, "Конец периода", Infrastructure.DateLimits.FirstSnapshot, Infrastructure.DateLimits.Tomorrow, true);
        if (check.Ok && To <= From) check.Fail("Конец периода должен быть позже начала.");
        check.Int(Limit, "Число программ", 1, 100);
        check.OneOf(Sort, "Сортировка", SortModes.ToArray());
        var thr = check.Number(Threshold, "Порог", 0, 1_000_000);
        if (!check.Ok) { Dialogs.Error(check.Error!); return; }

        try
        {
            _last = await _service.BuildAsync(new ReportRequest
            {
                Kind = Kind.Kind, FromLocal = From, ToLocal = To, MetricCode = Metric.Code,
                Sort = Sort, Limit = Math.Clamp(Limit, 1, 100), Threshold = thr,
            });
            Rows = _last.Table.DefaultView;
            HasData = _last.Table.Rows.Count > 0;
            Caption = HasData ? $"{_last.Title}: строк — {_last.Table.Rows.Count}" : "За выбранный период данных нет.";
        }
        catch (Exception ex) { Dialogs.Error("Не удалось сформировать отчёт: " + Infrastructure.Ui.Error(ex)); }
    }

    [RelayCommand]
    private void ExportCsv() => Export("CSV (Excel, точка с запятой)|*.csv|CSV (UTF-8, запятая, без заголовка отчёта)|*.csv", ".csv", ExportService.ToCsv);

    [RelayCommand]
    private void ExportPdf() => Export("PDF|*.pdf", ".pdf", ExportService.ToPdf);

    private void Export(string filter, string ext, Action<ReportResult, string> write)
    {
        if (_last is null || _last.Table.Rows.Count == 0) { Dialogs.Info("Сначала сформируйте отчёт с данными."); return; }
        var dlg = new SaveFileDialog { Filter = filter, FileName = $"Отчёт_{DateTime.Now:yyyyMMdd_HHmm}{ext}" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            if (ext == ".csv" && dlg.FilterIndex == 2)
                ExportService.WriteCsv(_last, dlg.FileName, ',', false);
            else write(_last, dlg.FileName);
            Dialogs.Info("Файл сохранён:\n" + dlg.FileName);
        }
        catch (Exception ex) { Dialogs.Error("Не удалось сохранить файл: " + Infrastructure.Ui.Error(ex)); }
    }
}
