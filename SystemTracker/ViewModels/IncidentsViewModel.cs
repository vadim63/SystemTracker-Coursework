using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SystemTracker.Data;
using SystemTracker.Infrastructure;
using SystemTracker.Models;
using SystemTracker.Services;

namespace SystemTracker.ViewModels;

public sealed partial class IncidentsViewModel : PageViewModel
{
    private readonly IncidentRepository _repo = new();
    private readonly LookupRepository _lookup = new();

    public override string Title => "Инциденты";

    public ObservableCollection<IncidentRow> Items { get; } = new();
    public ObservableCollection<IncidentSummaryRow> SummaryRows { get; } = new();
    public ObservableCollection<LookupItem> Statuses { get; } = new();
    public ObservableCollection<LookupItem> Priorities { get; } = new();
    public ObservableCollection<LookupItem> Admins { get; } = new();

    public LookupItem[] Filters { get; } =
    {
        new() { Code = "open", Title = "Открытые" },
        new() { Code = "overdue", Title = "Просроченные" },
        new() { Code = "closed", Title = "Закрытые" },
        new() { Code = "all", Title = "Все" },
    };

    [ObservableProperty] private string _filter = "open";
    [ObservableProperty] private IncidentRow? _selected;
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private int _summaryDays = 30;

    [ObservableProperty] private string _newTitle = "";
    [ObservableProperty] private string _newDescription = "";
    [ObservableProperty] private string _newPriority = "normal";

    [ObservableProperty] private string _statusCode = "in_progress";
    [ObservableProperty] private string _resolution = "";
    [ObservableProperty] private int? _assigneeId;

    partial void OnFilterChanged(string value) => _ = LoadAsync();
    partial void OnSelectedChanged(IncidentRow? value) => Resolution = value?.Resolution ?? "";

    public override void Activate() => _ = InitAsync();

    private async Task InitAsync()
    {
        try
        {
            if (Statuses.Count == 0) Ui.Fill(Statuses, await _lookup.IncidentStatusesAsync());
            if (Priorities.Count == 0) Ui.Fill(Priorities, await _lookup.IncidentPrioritiesAsync());
            var keep = AssigneeId;
            Ui.Fill(Admins, await _lookup.ActiveAdminsAsync());
            AssigneeId = Admins.Any(a => a.Id == keep) ? keep : null;
            await LoadAsync();
        }
        catch (Exception ex) { Message = Ui.Error(ex); }
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            var keep = Selected?.IncidentId;
            var cid = Session.Computer.ComputerId;
            Ui.Fill(Items, await _repo.ListAsync(cid, Filter));
            Ui.Fill(SummaryRows, await _repo.SummaryAsync(cid, DateTime.UtcNow.AddDays(-Math.Clamp(SummaryDays, 1, 3650)), DateTime.UtcNow.AddMinutes(1)));
            Selected = Items.FirstOrDefault(i => i.IncidentId == keep);
        }
        catch (Exception ex) { Message = Ui.Error(ex); }
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        var check = new Input();
        var title = check.Text(NewTitle, "Краткое описание", 200, 5);
        var description = check.Optional(NewDescription, "Подробности", 2000, true) ?? "";
        var priority = check.OneOf(NewPriority, "Приоритет", Priorities.Select(p => p.Code).ToArray());
        if (!check.Ok) { Message = check.Error!; return; }
        try
        {
            var id = await _repo.CreateAsync(Session.User.AdminId, Session.Computer.ComputerId, title,
                description, priority);
            Message = $"Зарегистрирован инцидент № {id}.";
            NewTitle = NewDescription = "";
            Filter = "open";
            await LoadAsync();
        }
        catch (Exception ex) { Message = Ui.Error(ex); }
    }

    [RelayCommand]
    private async Task ChangeStatusAsync()
    {
        if (Selected is null) { Message = "Выберите инцидент."; return; }
        var check = new Input();
        var status = check.OneOf(StatusCode, "Новое состояние", Statuses.Select(s => s.Code).ToArray());
        var resolution = check.Optional(Resolution, "Решение", 2000, true);
        if (!check.Ok) { Message = check.Error!; return; }
        try
        {
            await _repo.ChangeStatusAsync(Session.User.AdminId, Selected.IncidentId, status, resolution);
            Message = "Состояние инцидента изменено.";
            await LoadAsync();
        }
        catch (Exception ex) { Message = Ui.Error(ex); }
    }

    [RelayCommand]
    private async Task AssignAsync()
    {
        if (Selected is null || AssigneeId is null) { Message = "Выберите инцидент и ответственного."; return; }
        try
        {
            await _repo.AssignAsync(Session.User.AdminId, Selected.IncidentId, AssigneeId.Value);
            Message = "Ответственный назначен.";
            await LoadAsync();
        }
        catch (Exception ex) { Message = Ui.Error(ex); }
    }
}
