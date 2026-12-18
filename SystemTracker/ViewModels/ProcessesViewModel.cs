using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SystemTracker.Models;
using SystemTracker.Services;

namespace SystemTracker.ViewModels;

public sealed partial class ProcessesViewModel : PageViewModel
{
    private readonly MonitoringService _mon;
    private readonly ProcessControlService _control = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _busy;

    public override string Title => "Процессы";

    public ObservableCollection<ProcessItem> Items { get; } = new();
    public ICollectionView View { get; }

    [ObservableProperty] private string _search = "";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(KillCommand))] private ProcessItem? _selected;
    [ObservableProperty] private string _summary = "";

    public ProcessesViewModel(MonitoringService mon)
    {
        _mon = mon;
        View = CollectionViewSource.GetDefaultView(Items);
        View.SortDescriptions.Add(new SortDescription(nameof(ProcessItem.CpuPercent), ListSortDirection.Descending));
        View.Filter = o => o is ProcessItem p && Matches(p);
        _timer.Tick += async (_, _) => await RefreshAsync();
    }

    partial void OnSearchChanged(string value) => View.Refresh();

    private bool Matches(ProcessItem p) =>
        Search.Length == 0 ||
        p.Name.Contains(Search, StringComparison.OrdinalIgnoreCase) ||
        p.Owner.Contains(Search, StringComparison.OrdinalIgnoreCase) ||
        p.Pid.ToString() == Search.Trim();

    public override void Activate() { _ = RefreshAsync(); _timer.Start(); }
    public override void Deactivate() => _timer.Stop();

    private async Task RefreshAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var data = await Task.Run(() => _mon.GetProcesses());
            var previous = Selected;
            Items.Clear();
            foreach (var p in data) Items.Add(p);
            if (previous is not null)
                Selected = Items.FirstOrDefault(p => p.Pid == previous.Pid && p.Started == previous.Started);
            Summary = $"Процессов: {data.Count} · потоков: {data.Sum(p => p.Threads)} · " +
                      $"ОЗУ процессов: {Infrastructure.Fmt.Mb(data.Sum(p => p.RamMb))}";
        }
        catch (Exception ex) { Infrastructure.Log.Error("Processes", ex); }
        finally { _busy = false; }
    }

    private bool CanKill() => Selected is not null &&
        ProcessControlService.Check(Session.User, Selected) is null;

    [RelayCommand(CanExecute = nameof(CanKill))]
    private async Task KillAsync()
    {
        if (Selected is null) return;
        var p = Selected;
        if (!Dialogs.Confirm($"Завершить процесс «{p.Name}» (PID {p.Pid})?\nНесохранённые данные программы будут потеряны.")) return;
        var error = await _control.KillAsync(p);
        if (error.Length > 0) { Dialogs.Error(error); return; }
        Items.Remove(p);
        Selected = null;
    }
}
