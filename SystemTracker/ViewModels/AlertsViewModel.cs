using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SystemTracker.Data;
using SystemTracker.Models;
using SystemTracker.Services;

namespace SystemTracker.ViewModels;

public sealed partial class AlertsViewModel : PageViewModel
{
    private readonly MonitoringService _mon;
    private readonly AlertRepository _repo = new();

    public override string Title => "Оповещения";

    public ObservableCollection<AlertRow> Items { get; } = new();
    [ObservableProperty] private AlertRow? _selected;
    [ObservableProperty] private string _summary = "";

    public AlertsViewModel(MonitoringService mon) => _mon = mon;

    public override void Activate() => _ = LoadAsync();

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            var rows = await _repo.OpenAsync(Session.Computer.ComputerId);
            Items.Clear();
            foreach (var r in rows) Items.Add(r);
            Summary = Items.Count == 0 ? "Неподтверждённых оповещений нет." :
                $"Неподтверждённых: {Items.Count}, критичных: {Items.Count(a => a.Severity == "critical")}";
        }
        catch (Exception ex) { Dialogs.Error("Не удалось загрузить оповещения: " + Infrastructure.Ui.Error(ex)); }
    }

    [RelayCommand]
    private async Task AcknowledgeSelectedAsync()
    {
        if (Selected is null) return;
        await AckAsync(null, Selected.AlertId);
    }

    [RelayCommand]
    private async Task AcknowledgeAllAsync()
    {
        if (Items.Count == 0 || !Dialogs.Confirm($"Подтвердить все оповещения ({Items.Count})?")) return;
        await AckAsync(Session.Computer.ComputerId, null);
    }

    private async Task AckAsync(int? computerId, long? alertId)
    {
        try
        {
            await _repo.AcknowledgeAsync(Session.User.AdminId, computerId, alertId);
            await LoadAsync();
            _mon.NotifyAlertsChanged(Items.Count);
        }
        catch (Exception ex) { Dialogs.Error(Infrastructure.Ui.Error(ex)); }
    }
}
