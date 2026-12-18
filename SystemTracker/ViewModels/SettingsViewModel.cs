using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SystemTracker.Data;
using SystemTracker.Models;
using SystemTracker.Services;

namespace SystemTracker.ViewModels;

public sealed partial class SettingsViewModel : PageViewModel
{
    private readonly MonitoringService _monitor;
    public SettingsViewModel(MonitoringService monitor) => _monitor = monitor;

    private readonly ComputerRepository _repo = new();

    public override string Title => "Настройки";

    [ObservableProperty] private int _intervalSec;
    [ObservableProperty] private int _retentionDays;
    [ObservableProperty] private bool _collectProcesses;
    [ObservableProperty] private bool _collectNetwork;
    [ObservableProperty] private string _message = "";

    public bool CanEditRetention => Session.User.IsDbAdmin;
    public ComputerInfo Computer => Session.Computer;

    public override void Activate()
    {
        var p = Session.Policy;
        IntervalSec = p.IntervalSec; RetentionDays = p.RetentionDays;
        CollectProcesses = p.CollectProcesses; CollectNetwork = p.CollectNetwork;
        Message = "";
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IntervalSec is < 1 or > 3600) { Message = "Период сохранения — от 1 до 3600 секунд."; return; }
        if (RetentionDays is < 1 or > 3650) { Message = "Срок хранения — от 1 до 3650 суток."; return; }
        if (!CanEditRetention && RetentionDays != Session.Policy.RetentionDays)
        { Message = "Срок хранения меняет администратор БД."; return; }
        var policy = new MonitoringPolicy
        {
            ComputerId = Session.Computer.ComputerId, IntervalSec = IntervalSec, RetentionDays = RetentionDays,
            CollectProcesses = CollectProcesses, CollectNetwork = CollectNetwork,
        };
        try
        {
            await _repo.SavePolicyAsync(policy, Session.User.AdminId);
            _monitor.ApplyPolicy(policy);
            Message = "Настройки сохранены и применены.";
        }
        catch (Exception ex) { Message = "Не удалось сохранить: " + Infrastructure.Ui.Error(ex); }
    }
}
