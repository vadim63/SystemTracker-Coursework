using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SystemTracker.Data;
using SystemTracker.Infrastructure;
using SystemTracker.Models;
using SystemTracker.Services;

namespace SystemTracker.ViewModels;

public sealed partial class SecurityViewModel : PageViewModel
{
    private readonly SecurityRepository _repo = new();

    public override string Title => "Журнал входов";

    public ObservableCollection<LoginAttemptRow> Attempts { get; } = new();
    public ObservableCollection<LoginSummaryRow> SummaryRows { get; } = new();
    public ObservableCollection<LockedAccountRow> Locked { get; } = new();

    [ObservableProperty] private bool _onlyFailed;
    [ObservableProperty] private string _loginFilter = "";
    [ObservableProperty] private int _days = 7;
    [ObservableProperty] private LockedAccountRow? _selectedLocked;
    [ObservableProperty] private string _message = "";

    partial void OnOnlyFailedChanged(bool value) => _ = LoadAsync();

    public override void Activate() => _ = LoadAsync();

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            Ui.Fill(Attempts, await _repo.AttemptsAsync(OnlyFailed, Input.Clean(LoginFilter, false)));
            Ui.Fill(SummaryRows, await _repo.SummaryAsync(DateTime.UtcNow.AddDays(-Math.Clamp(Days, 1, 3650)), DateTime.UtcNow.AddMinutes(1)));
            Ui.Fill(Locked, await _repo.LockedAsync());
            Message = Locked.Count == 0 ? "" : $"Заблокировано учётных записей: {Locked.Count}";
        }
        catch (Exception ex) { Message = Ui.Error(ex); }
    }

    [RelayCommand]
    private async Task UnlockAsync()
    {
        if (SelectedLocked is null) { Message = "Выберите заблокированную учётную запись."; return; }
        try
        {
            var login = SelectedLocked.Login;
            await _repo.UnlockAsync(Session.User.AdminId, SelectedLocked.AdminId);
            await LoadAsync();
            Message = $"Блокировка с «{login}» снята.";
        }
        catch (Exception ex) { Message = Ui.Error(ex); }
    }
}
