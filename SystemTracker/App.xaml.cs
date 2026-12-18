using System.Windows;
using SystemTracker.Infrastructure;
using SystemTracker.Services;
using SystemTracker.ViewModels;
using SystemTracker.Views;

namespace SystemTracker;

public partial class App : Application
{
    private MonitoringService? _monitoring;
    private AppSettings _settings = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            Dialogs.Error(Ui.Error(args.Exception));
            args.Handled = true;
        };

        try
        {
            _settings = AppSettings.Load();
            Db.Init(_settings);
        }
        catch (Exception ex)
        {
            Log.Error("Startup", ex);
            Dialogs.Error(ex is System.IO.InvalidDataException ? ex.Message : "Проверьте доступ к appsettings.json и настройки подключения.");
            Shutdown(1);
            return;
        }
        ShowLogin();
    }

    private void ShowLogin()
    {
        var vm = new LoginViewModel();
        var window = new LoginWindow { DataContext = vm };
        vm.LoggedIn += async _ =>
        {
            var monitoring = new MonitoringService(_settings);
            try
            {
                await monitoring.InitializeAsync();
                await DateLimits.LoadAsync();
            }
            catch (Exception ex)
            {
                monitoring.Dispose();
                vm.Error = "Не удалось запустить мониторинг: " + Ui.Error(ex);
                return;
            }
            _monitoring = monitoring;
            _monitoring.Start();
            var main = new MainWindow { DataContext = new MainViewModel(_monitoring) };
            main.Closed += (_, _) => Shutdown();
            main.Show();
            window.Close();
        };
        window.Closed += (_, _) => { if (_monitoring is null) Shutdown(); };
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _monitoring?.Dispose();
        base.OnExit(e);
    }
}
