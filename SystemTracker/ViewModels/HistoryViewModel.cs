using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SystemTracker.Controls;
using SystemTracker.Data;
using SystemTracker.Infrastructure;
using SystemTracker.Models;
using SystemTracker.Services;

namespace SystemTracker.ViewModels;

public sealed record MetricOption(string Code, string Title, string Unit);

public sealed partial class HistoryViewModel : PageViewModel
{
    private readonly MonitoringService _mon;
    private readonly SnapshotRepository _repo = new();
    private int _detailsVersion;

    public override string Title => "История";

    public static IReadOnlyList<MetricOption> Metrics { get; } = new MetricOption[]
    {
        new("CPU_LOAD", "Загрузка процессора", "%"),
        new("RAM_LOAD", "Загрузка памяти", "%"),
        new("RAM_USED_MB", "Занято памяти", "МБ"),
        new("DISK_ACTIVITY", "Загрузка диска", "%"),
        new("DISK_READ", "Чтение с диска", "КБ/с"),
        new("DISK_WRITE", "Запись на диск", "КБ/с"),
        new("NET_RECV", "Сеть: приём", "КБ/с"),
        new("NET_SENT", "Сеть: отдача", "КБ/с"),
    };

    [ObservableProperty] private DateTime _from = DateLimits.Clamp(DateTime.Today.AddDays(-1), DateLimits.FirstSnapshot, DateLimits.Tomorrow);
    [ObservableProperty] private DateTime _to = DateLimits.Tomorrow;
    [ObservableProperty] private MetricOption _metric = Metrics[0];
    [ObservableProperty] private IReadOnlyList<ChartSeries>? _series;
    [ObservableProperty] private string _unit = "%";
    [ObservableProperty] private double _maxY = double.NaN;
    [ObservableProperty] private string _info = "";
    [ObservableProperty] private SnapshotRow? _selected;
    [ObservableProperty] private bool _isBusy;

    public ObservableCollection<SnapshotRow> Snapshots { get; } = new();
    public ObservableCollection<ProcessItem> Processes { get; } = new();
    public ObservableCollection<DiskItem> Disks { get; } = new();

    public HistoryViewModel(MonitoringService mon) => _mon = mon;

    public override void Activate() { if (Snapshots.Count == 0) _ = LoadAsync(); }

    partial void OnSelectedChanged(SnapshotRow? value) => _ = LoadDetailsAsync(value);

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (IsBusy) return;
        var check = new Input();
        check.Date(From, "Начало периода", DateLimits.FirstSnapshot, DateLimits.Tomorrow, true);
        check.Date(To, "Конец периода", DateLimits.FirstSnapshot, DateLimits.Tomorrow, true);
        if (check.Ok && To <= From) check.Fail("Конец периода должен быть позже начала.");
        if (!check.Ok) { Info = check.Error!; return; }
        IsBusy = true;
        try
        {
            var id = Session.Computer.ComputerId;
            var from = Infrastructure.Fmt.ToUtc(From);
            var to = Infrastructure.Fmt.ToUtc(To);
            var timeline = _repo.TimelineAsync(id, Metric.Code, from, to);
            var rows = _repo.ListAsync(id, from, to);
            await Task.WhenAll(timeline, rows);

            Unit = Metric.Unit;
            MaxY = Metric.Unit == "%" ? 100 : double.NaN;
            Series = new[] { new ChartSeries { Name = Metric.Title, Color = Color.FromRgb(0x4F, 0x8C, 0xFF), Values = timeline.Result.Select(p => p.Value).ToArray() } };

            Snapshots.Clear();
            foreach (var r in rows.Result) Snapshots.Add(r);
            Info = $"Снимков за период: {Snapshots.Count}";
            Processes.Clear(); Disks.Clear();
        }
        catch (Exception ex) { Dialogs.Error("Не удалось загрузить историю: " + Infrastructure.Ui.Error(ex)); }
        finally { IsBusy = false; }
    }

    private async Task LoadDetailsAsync(SnapshotRow? row)
    {
        var version = ++_detailsVersion;
        Processes.Clear(); Disks.Clear();
        if (row is null) return;
        try
        {
            var p = _repo.ProcessesAsync(row.SnapshotId);
            var d = _repo.DisksAsync(row.SnapshotId);
            await Task.WhenAll(p, d);
            if (version != _detailsVersion) return;
            foreach (var x in p.Result) Processes.Add(x);
            foreach (var x in d.Result) Disks.Add(x);
        }
        catch (Exception ex) { if (version == _detailsVersion) Dialogs.Error(Infrastructure.Ui.Error(ex)); }
    }

    [RelayCommand]
    private async Task ManualSnapshotAsync()
    {
        if (await _mon.SaveSnapshotAsync("manual", Session.User.AdminId))
        {
            try { await new AdminRepository().LogActionAsync(Session.User.AdminId, Session.Computer.ComputerId, "manual_snapshot", null, null, true, null); } catch (Exception ex) { Infrastructure.Log.Error("Audit.Snapshot", ex); Dialogs.Error("Снимок сохранён, но запись в журнал действий не удалась."); }
            await LoadAsync();
        }
        else Dialogs.Error("Снимок не сохранён. Подробности — в строке состояния.");
    }
}
