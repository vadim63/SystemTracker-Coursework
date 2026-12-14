using System.Collections.ObjectModel;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using SystemTracker.Controls;
using SystemTracker.Models;
using SystemTracker.Services;

namespace SystemTracker.ViewModels;

public sealed partial class DisksViewModel : PageViewModel
{
    private readonly MonitoringService _mon;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };

    public override string Title => "Диски";

    public ObservableCollection<DiskItem> Disks { get; } = new();
    [ObservableProperty] private IReadOnlyList<ChartSeries>? _activitySeries;
    [ObservableProperty] private IReadOnlyList<ChartSeries>? _rateSeries;

    public DisksViewModel(MonitoringService mon)
    {
        _mon = mon;
        _timer.Tick += (_, _) => LoadDisks();
    }

    public override void Activate()
    {
        _mon.SampleReady += OnSample;
        LoadDisks();
        Rebuild();
        _timer.Start();
    }

    public override void Deactivate() { _mon.SampleReady -= OnSample; _timer.Stop(); }

    private void OnSample(LiveSample _) => OnUi(Rebuild);

    private async void LoadDisks()
    {
        try
        {
            var disks = await Task.Run(() => _mon.GetDisks());
            Disks.Clear();
            foreach (var d in disks) Disks.Add(d);
        }
        catch (Exception ex) { Infrastructure.Log.Error("Disks", ex); }
    }

    private void Rebuild()
    {
        var h = _mon.History();
        ActivitySeries = new[]
        {
            new ChartSeries { Name = "Загрузка диска, %", Color = Color.FromRgb(0xFF, 0xC8, 0x57), Values = h.Select(x => x.DiskActivity).ToArray() },
        };
        RateSeries = new[]
        {
            new ChartSeries { Name = "Чтение", Color = Color.FromRgb(0x4F, 0x8C, 0xFF), Values = h.Select(x => x.DiskReadKbps).ToArray() },
            new ChartSeries { Name = "Запись", Color = Color.FromRgb(0xFF, 0x5C, 0x73), Values = h.Select(x => x.DiskWriteKbps).ToArray() },
        };
    }
}
