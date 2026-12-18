using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SystemTracker.Data;
using SystemTracker.Infrastructure;
using SystemTracker.Models;
using SystemTracker.Services;

namespace SystemTracker.ViewModels;

public sealed partial class AdminViewModel : PageViewModel
{
    private readonly AdminRepository _repo = new();

    public override string Title => "Администрирование";

    public ObservableCollection<AdminRow> Admins { get; } = new();
    public ObservableCollection<ActionRow> Actions { get; } = new();
    public ObservableCollection<DbStatRow> Stats { get; } = new();
    public string[] Roles { get; } = { "sysadmin", "dbadmin" };

    [ObservableProperty] private AdminRow? _selected;
    [ObservableProperty] private string _newLogin = "";
    [ObservableProperty] private string _newPassword = "";
    [ObservableProperty] private string _newFullName = "";
    [ObservableProperty] private string _newEmail = "";
    [ObservableProperty] private string _newRole = "sysadmin";
    [ObservableProperty] private string _resetPassword = "";
    [ObservableProperty] private int _archiveDays = 30;
    [ObservableProperty] private string _message = "";

    public override void Activate() => _ = ReloadAsync();

    [RelayCommand]
    private async Task ReloadAsync()
    {
        try
        {
            var a = _repo.ListAdminsAsync(); var x = _repo.ActionsAsync(); var s = _repo.StatsAsync();
            await Task.WhenAll(a, x, s);
            Ui.Fill(Admins, a.Result); Ui.Fill(Actions, x.Result); Ui.Fill(Stats, s.Result);
        }
        catch (Exception ex) { Message = Ui.Error(ex); }
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        var check = new Input();
        var login = check.Pattern(NewLogin, "Логин", 40, Input.LoginPattern, "от 3 до 40 латинских букв, цифр, «_», «.», «-»");
        CheckPassword(check, NewPassword);
        var fullName = check.Pattern(NewFullName, "ФИО", 120, Input.NamePattern, "только буквы, пробелы, дефисы и апострофы");
        var email = check.OptionalPattern(NewEmail, "Почта", 120, Input.EmailPattern, "адрес вида name@example.ru");
        var role = check.OneOf(NewRole, "Роль", Roles);
        if (!check.Ok) { Message = check.Error!; return; }
        try
        {
            await _repo.CreateAdminAsync(Session.User.AdminId, login, NewPassword, fullName, email ?? "", role);
            Message = $"Пользователь «{login}» создан.";
            NewLogin = NewPassword = NewFullName = NewEmail = "";
            await ReloadAsync();
        }
        catch (Exception ex) { Message = Ui.Error(ex); }
    }

    [RelayCommand]
    private async Task ToggleActiveAsync()
    {
        if (Selected is null) { Message = "Выберите пользователя в таблице."; return; }
        if (Selected.AdminId == Session.User.AdminId) { Message = "Нельзя отключить собственную учётную запись."; return; }
        try
        {
            await _repo.SetActiveAsync(Session.User.AdminId, Selected.AdminId, !Selected.IsActive);
            await ReloadAsync();
            Message = "Статус учётной записи изменён.";
        }
        catch (Exception ex) { Message = Ui.Error(ex); }
    }

    [RelayCommand]
    private async Task ResetPasswordAsync()
    {
        if (Selected is null) { Message = "Выберите пользователя в таблице."; return; }
        var check = new Input();
        CheckPassword(check, ResetPassword);
        if (!check.Ok) { Message = check.Error!; return; }
        try
        {
            var target = Selected.AdminId;
            await _repo.SetPasswordAsync(Session.User.AdminId, target, ResetPassword);
            ResetPassword = "";
            if (target == Session.User.AdminId)
            {
                Message = "Пароль изменён. Перезапустите приложение и войдите с новым паролем.";
                return;
            }
            Message = "Пароль изменён.";
            await ReloadAsync();
        }
        catch (Exception ex) { Message = Ui.Error(ex); }
    }

    [RelayCommand]
    private async Task ArchiveAsync()
    {
        var check = new Input();
        check.Int(ArchiveDays, "Возраст архива, сут.", 1, 3650);
        if (!check.Ok) { Message = check.Error!; return; }
        if (!Dialogs.Confirm($"Свернуть детальные снимки старше {ArchiveDays} сут. в суточную статистику и удалить их?")) return;
        try
        {
            await _repo.ArchiveAsync(Session.User.AdminId, Session.Computer.ComputerId, ArchiveDays);
            await DateLimits.LoadAsync();
            Message = "Архивация выполнена.";
            await ReloadAsync();
        }
        catch (Exception ex) { Message = Ui.Error(ex); }
    }

    private static void CheckPassword(Input check, string password)
    {
        if (password.Length < 8 || System.Text.Encoding.UTF8.GetByteCount(password) > 72) check.Fail("Пароль: от 8 символов до 72 байт UTF-8.");
        else if (password.Any(char.IsControl) || password.Any(char.IsWhiteSpace)) check.Fail("Пароль не должен содержать пробелов и служебных символов.");
        else if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit)) check.Fail("Пароль должен содержать хотя бы одну букву и одну цифру.");
    }
}
