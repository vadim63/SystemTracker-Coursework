using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SystemTracker.Infrastructure;
using SystemTracker.Models;
using SystemTracker.Services;

namespace SystemTracker.ViewModels;

public sealed partial class LoginViewModel : ObservableObject
{
    private readonly AuthService _auth = new();

    [ObservableProperty] private string _login = "";
    [ObservableProperty] private string _error = "";
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _dbState = "Проверка подключения к БД…";

    public event Func<UserSession, Task>? LoggedIn;

    public async Task CheckDbAsync()
    {
        var ok = await Db.PingAsync();
        DbState = ok ? "● База данных доступна" : "● Нет связи с базой данных — проверьте appsettings.json";
    }

    public async Task SignInAsync(string password)
    {
        if (IsBusy) return;
        Error = "";
        var login = Input.Clean(Login, false);
        if (login.Length == 0 || password.Length == 0) { Error = "Введите логин и пароль."; return; }
        if (!Input.LoginPattern.IsMatch(login) || System.Text.Encoding.UTF8.GetByteCount(password) > 72)
        { Error = "Неверный логин или пароль, либо учётная запись отключена."; return; }
        IsBusy = true;
        try
        {
            var user = await _auth.LoginAsync(login, password);
            if (user is not null) { if (LoggedIn is not null) await LoggedIn(user); return; }

            var lockedUntil = await _auth.LockedUntilAsync(login);
            Error = lockedUntil is null
                ? "Неверный логин или пароль, либо учётная запись отключена."
                : $"Учётная запись заблокирована до {Fmt.Time(lockedUntil.Value)} из-за повторных неудачных попыток входа.";
        }
        catch (Exception ex) { Error = Ui.Error(ex); }
        finally { IsBusy = false; }
    }
}
