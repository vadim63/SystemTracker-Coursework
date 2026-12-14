using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SystemTracker.Data;
using SystemTracker.Infrastructure;
using SystemTracker.Models;
using SystemTracker.Services;

namespace SystemTracker.ViewModels;

public sealed partial class MaintenanceViewModel : PageViewModel
{
    private readonly MaintenanceRepository _repo = new();
    private readonly LookupRepository _lookup = new();

    public override string Title => "Обслуживание";

    public ObservableCollection<MaintenanceRow> Records { get; } = new();
    public ObservableCollection<MaintenanceSummaryRow> SummaryRows { get; } = new();
    public ObservableCollection<LookupItem> Types { get; } = new();
    public ObservableCollection<LookupItem> Components { get; } = new();

    [ObservableProperty] private string _message = "";
    [ObservableProperty] private string _summary = "";

    [ObservableProperty] private string? _formWorkType;
    [ObservableProperty] private int? _formComponentId;
    [ObservableProperty] private int _formDuration = 15;
    [ObservableProperty] private string _formNotes = "";

    public override void Activate() => _ = LoadAsync();

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            var cid = Session.Computer.ComputerId;
            if (Types.Count == 0) Ui.Fill(Types, await _lookup.MaintenanceTypesAsync());
            var keep = FormComponentId;
            Ui.Fill(Components, await _lookup.InstalledComponentsAsync(cid));
            FormComponentId = Components.Any(c => c.Id == keep) ? keep : null;
            Ui.Fill(Records, await _repo.ListAsync(cid));
            Ui.Fill(SummaryRows, await _repo.SummaryAsync(cid, DateTime.UtcNow.AddYears(-1), DateTime.UtcNow.AddMinutes(1)));
            Summary = $"За год выполнено работ: {SummaryRows.Sum(r => r.Works)}, " +
                      $"затрачено времени: {SummaryRows.Sum(r => r.TotalMinutes)} мин";
        }
        catch (Exception ex) { Message = Ui.Error(ex); }
    }

    [RelayCommand]
    private async Task LogAsync()
    {
        var check = new Input();
        if (FormWorkType is null || Types.All(t => t.Code != FormWorkType)) check.Fail("Выберите вид работы из списка.");
        if (FormComponentId is not null && Components.All(c => c.Id != FormComponentId)) check.Fail("Выберите комплектующее из списка.");
        var duration = check.Int(FormDuration, "Длительность, мин", 0, 1440);
        var notes = check.Optional(FormNotes, "Примечание", 1000);
        if (!check.Ok) { Message = check.Error!; return; }
        try
        {
            await _repo.LogAsync(Session.User.AdminId, Session.Computer.ComputerId, FormWorkType!,
                FormComponentId, duration, notes);
            Message = "Работа записана в журнал обслуживания.";
            FormNotes = "";
            FormComponentId = null;
            await LoadAsync();
        }
        catch (Exception ex) { Message = Ui.Error(ex); }
    }
}
