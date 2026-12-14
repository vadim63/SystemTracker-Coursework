using System.Collections.ObjectModel;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using SystemTracker.Controls;
using SystemTracker.Infrastructure;
using SystemTracker.Models;
using SystemTracker.Services;

namespace SystemTracker.ViewModels;

public sealed partial class DashboardViewModel : PageViewModel
{
    private readonly MonitoringService _mon;
    private readonly DispatcherTimer _slow = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _slowBusy;

    public override string Title => "Обзор";

    [ObservableProperty] private string _cpuText = "—";
    [ObservableProperty] private string _ramText = "—";
    [ObservableProperty] private string _ramDetail = "";
    [ObservableProperty] private string _diskText = "—";
    [ObservableProperty] private string _diskDetail = "";
    [ObservableProperty] private string _netText = "—";
    [ObservableProperty] private string _netDetail = "";
    [ObservableProperty] private double _cpuValue;
    [ObservableProperty] private double _ramValue;
    [ObservableProperty] private double _diskValue;
    [ObservableProperty] private IReadOnlyList<ChartSeries>? _loadSeries;
    [ObservableProperty] private IReadOnlyList<ChartSeries>? _netSeries;
    [ObservableProperty] private int _openAlerts;

    public ObservableCollection<ProcessItem> TopProcesses { get; } = new();
    public ObservableCollection<DiskItem> Disks { get; } = new();

    public string HostName => Session.Computer.HostName;
    public string OsLine => $"{Session.Computer.OsName} ({Session.Computer.OsArchitecture}), версия {Session.Computer.OsVersion}";
    public string CpuLine => $"{Session.Computer.CpuModel} · {Session.Computer.CpuCores} ядер · {Session.Computer.CpuMaxMhz} МГц";
    public string RamLine => $"Установлено ОЗУ: {Fmt.Mb(Session.Computer.RamTotalMb)}";

    public DashboardViewModel(MonitoringService mon)
    {
        _mon = mon;
        _slow.Tick += async (_, _) => await RefreshSlowAsync();
    }

    public override void Activate()
    {
        _mon.SampleReady += OnSample;
        _mon.OpenAlertsChanged += OnAlerts;
        OpenAlerts = _mon.OpenAlerts;
        Apply(_mon.Last);
        _ = RefreshSlowAsync();
        _slow.Start();
    }

    public override void Deactivate()
    {
        _mon.SampleReady -= OnSample;
        _mon.OpenAlertsChanged -= OnAlerts;
        _slow.Stop();
    }

    private void OnAlerts(int n) => OnUi(() => OpenAlerts = n);
    private void OnSample(LiveSample s) => OnUi(() => Apply(s));

    private void Apply(LiveSample s)
    {
        CpuValue = s.Cpu; RamValue = s.RamLoad; DiskValue = s.DiskActivity;
        CpuText = Fmt.Percent(s.Cpu);
        RamText = Fmt.Percent(s.RamLoad);
        RamDetail = $"{Fmt.Mb(s.RamUsedMb)} из {Fmt.Mb(Session.Computer.RamTotalMb)}";
        DiskText = Fmt.Percent(s.DiskActivity);
        DiskDetail = $"чтение {Fmt.Rate(s.DiskReadKbps)} · запись {Fmt.Rate(s.DiskWriteKbps)}";
        NetText = "↓ " + Fmt.Rate(s.NetRecvKbps);
        NetDetail = "↑ " + Fmt.Rate(s.NetSentKbps);

        var h = _mon.History();
        LoadSeries = new[]
        {
            new ChartSeries { Name = "ЦП", Color = Color.FromRgb(0x4F, 0x8C, 0xFF), Values = h.Select(x => x.Cpu).ToArray() },
            new ChartSeries { Name = "ОЗУ", Color = Color.FromRgb(0x3D, 0xDC, 0x97), Values = h.Select(x => x.RamLoad).ToArray() },
            new ChartSeries { Name = "Диск", Color = Color.FromRgb(0xFF, 0xC8, 0x57), Values = h.Select(x => x.DiskActivity).ToArray() },
        };
        NetSeries = new[]
        {
            new ChartSeries { Name = "Приём", Color = Color.FromRgb(0x4F, 0x8C, 0xFF), Values = h.Select(x => x.NetRecvKbps).ToArray() },
            new ChartSeries { Name = "Отдача", Color = Color.FromRgb(0xFF, 0x5C, 0x73), Values = h.Select(x => x.NetSentKbps).ToArray() },
        };
    }

    private async Task RefreshSlowAsync()
    {
        if (_slowBusy) return;
        _slowBusy = true;
        try
        {
            var (top, disks) = await Task.Run(() =>
                (_mon.GetProcesses().OrderByDescending(p => p.CpuPercent).ThenByDescending(p => p.RamMb).Take(6).ToList(),
                 _mon.GetDisks()));
            TopProcesses.Clear(); foreach (var p in top) TopProcesses.Add(p);
            Disks.Clear(); foreach (var d in disks) Disks.Add(d);
        }
        catch (Exception ex) { Infrastructure.Log.Error("Dashboard", ex);  }
        finally { _slowBusy = false; }
    }
}
