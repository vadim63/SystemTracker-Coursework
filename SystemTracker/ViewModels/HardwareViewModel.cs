using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SystemTracker.Data;
using SystemTracker.Infrastructure;
using SystemTracker.Models;
using SystemTracker.Services;

namespace SystemTracker.ViewModels;

public sealed partial class HardwareViewModel : PageViewModel
{
    private readonly HardwareRepository _repo = new();
    private readonly LookupRepository _lookup = new();

    public override string Title => "Оборудование";

    public ObservableCollection<HardwareRow> Items { get; } = new();
    public ObservableCollection<ExpiringRow> Expiring { get; } = new();
    public ObservableCollection<LookupItem> Types { get; } = new();
    public ObservableCollection<LookupItem> Vendors { get; } = new();

    [ObservableProperty] private HardwareRow? _selected;
    [ObservableProperty] private bool _showRemoved;
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string _message = "";

    [ObservableProperty] private LookupItem? _formType;
    [ObservableProperty] private string _formVendor = "";
    [ObservableProperty] private string _formModel = "";
    [ObservableProperty] private string _formSerial = "";
    [ObservableProperty] private string _formSpec = "";
    [ObservableProperty] private DateTime? _formInstalledOn = DateTime.Today;
    [ObservableProperty] private DateTime? _formWarranty;
    [ObservableProperty] private string _formPrice = "";
    [ObservableProperty] private string _formReason = "";

    partial void OnShowRemovedChanged(bool value) => _ = LoadAsync();

    partial void OnFormTypeChanged(LookupItem? value) => _ = LoadVendorsAsync(value?.Code);

    private async Task LoadVendorsAsync(string? typeCode)
    {
        try
        {
            var list = await _lookup.VendorsAsync(typeCode);
            var keep = FormVendor;
            Ui.Fill(Vendors, list);
            FormVendor = keep;
        }
        catch (Exception ex) { Message = Ui.Error(ex); }
    }

    public override void Activate() => _ = InitAsync();

    private async Task InitAsync()
    {
        try
        {
            if (Types.Count == 0) Ui.Fill(Types, await _lookup.ComponentTypesAsync());
            await LoadVendorsAsync(FormType?.Code);
            await LoadAsync();
        }
        catch (Exception ex) { Message = Ui.Error(ex); }
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            var cid = Session.Computer.ComputerId;
            Ui.Fill(Items, await _repo.ListAsync(cid, ShowRemoved));
            Ui.Fill(Expiring, await _repo.ExpiringAsync(cid, 90));
            var onPc = Items.Where(i => i.IsOnComputer).ToList();
            Summary = $"Установлено: {onPc.Count}, неисправно: {onPc.Count(i => i.Status == "faulty")}, " +
                      $"стоимость: {onPc.Sum(i => i.PriceRub ?? 0).ToString("N0", Fmt.Ru)} ₽";
        }
        catch (Exception ex) { Message = Ui.Error(ex); }
    }

    [RelayCommand]
    private async Task AddAsync()
    {
        if (FormType is null) { Message = "Выберите тип комплектующего."; return; }
        if (!ReadForm(true, out var f)) return;
        try
        {
            await _repo.AddAsync(Session.User.AdminId, Session.Computer.ComputerId, FormType.Code, f.Vendor,
                f.Model, f.Serial, f.Spec, f.InstalledOn, f.Warranty, f.Price);
            Message = $"Комплектующее «{f.Model}» добавлено.";
            ClearForm();
            await LoadAsync();
        }
        catch (Exception ex) { Message = Ui.Error(ex); }
    }

    [RelayCommand]
    private async Task ReplaceAsync()
    {
        if (Selected is null || !Selected.IsOnComputer) { Message = "Выберите установленное комплектующее."; return; }
        if (!ReadForm(false, out var f)) return;
        if (!Dialogs.Confirm($"Заменить «{Selected.Model}» на «{f.Model}»?")) return;
        try
        {
            await _repo.ReplaceAsync(Session.User.AdminId, Selected.ComponentId, f.Vendor, f.Model,
                f.Serial, f.Spec, f.Warranty, f.Price, f.Reason);
            Message = "Замена оформлена: старое комплектующее снято, работа записана в журнал обслуживания.";
            ClearForm();
            await LoadAsync();
        }
        catch (Exception ex) { Message = Ui.Error(ex); }
    }

    [RelayCommand] private Task MarkFaultyAsync() => SetStatusAsync("faulty", "Комплектующее отмечено как неисправное, создан инцидент.", "installed");
    [RelayCommand] private Task MarkInstalledAsync() => SetStatusAsync("installed", "Комплектующее снова в работе.", "faulty", "removed");
    [RelayCommand] private Task MarkRemovedAsync() => SetStatusAsync("removed", "Комплектующее снято с компьютера.", "installed", "faulty");

    private async Task SetStatusAsync(string status, string done, params string[] allowedFrom)
    {
        if (Selected is null) { Message = "Выберите комплектующее в таблице."; return; }
        if (!allowedFrom.Contains(Selected.Status))
        {
            Message = $"Комплектующее в состоянии «{Selected.StatusText}»: это действие к нему неприменимо.";
            return;
        }
        try
        {
            await _repo.SetStatusAsync(Session.User.AdminId, Selected.ComponentId, status);
            Message = done;
            await LoadAsync();
        }
        catch (Exception ex) { Message = Ui.Error(ex); }
    }

    partial void OnSelectedChanged(HardwareRow? value)
    {
        if (value is null) return;
        FormType = Types.FirstOrDefault(t => t.Code == value.TypeCode);
        FormSpec = value.Specification;
        FormVendor = value.VendorName ?? "";
    }

    private sealed record HardwareForm(string? Vendor, string Model, string? Serial, string? Spec, DateTime? InstalledOn,
        DateTime? Warranty, decimal? Price, string? Reason);

    private bool ReadForm(bool isNew, out HardwareForm form)
    {
        var check = new Input();
        var vendor = check.Optional(FormVendor, "Производитель", 100);
        if (FormType is not null && !LookupRepository.VendorAllowed(FormType.Code, vendor))
            check.Fail("Процессоры выпускают только Intel и AMD — выберите производителя из списка.");
        var model = check.Text(FormModel, "Модель", 150);
        var serial = check.OptionalPattern(FormSerial, "Серийный номер", 60, Input.SerialPattern,
            "латинские буквы, цифры, точка, дефис, косая черта и пробел");
        var spec = check.Optional(FormSpec, "Характеристики", 200);
        var installed = isNew
            ? check.Date(FormInstalledOn, "Дата установки", DateLimits.FirstRecord, DateLimits.Today, true)
            : DateTime.Today;
        var warranty = check.Date(FormWarranty, "Гарантия до", installed ?? DateLimits.FirstRecord, DateLimits.Future, false);
        var price = check.Money(FormPrice, "Цена, руб.", 10_000_000m);
        var reason = check.Optional(FormReason, "Причина замены", 500);
        form = new HardwareForm(vendor, model, serial, spec, installed, warranty, price, reason);
        if (!check.Ok) Message = check.Error!;
        return check.Ok;
    }

    private void ClearForm()
    {
        FormVendor = FormModel = FormSerial = FormSpec = FormPrice = FormReason = "";
        FormWarranty = null;
        FormInstalledOn = DateTime.Today;
    }
}
