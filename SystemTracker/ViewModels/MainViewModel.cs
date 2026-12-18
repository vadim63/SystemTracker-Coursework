using CommunityToolkit.Mvvm.ComponentModel;
using SystemTracker.Services;

namespace SystemTracker.ViewModels;

public sealed partial class NavItem : ObservableObject
{
    private readonly Action<NavItem> _select;
    public NavItem(string title, string icon, Func<PageViewModel> factory, Action<NavItem> select)
    { Title = title; Icon = icon; Factory = factory; _select = select; }

    public string Title { get; }
    public string Icon { get; }
    public Func<PageViewModel> Factory { get; }

    [ObservableProperty] private bool _isSelected;
    partial void OnIsSelectedChanged(bool value) { if (value) _select(this); }
}

public sealed partial class MainViewModel : ObservableObject
{
    private readonly MonitoringService _monitoring;
    private readonly Dictionary<string, PageViewModel> _cache = new();

    [ObservableProperty] private PageViewModel? _currentPage;
    [ObservableProperty] private string _status = "Мониторинг запущен";
    [ObservableProperty] private bool _statusIsError;
    [ObservableProperty] private int _openAlerts;

    public List<NavItem> Items { get; }
    public string UserName => Session.User.FullName;
    public string UserRole => Session.User.RoleTitle;
    public string HostName => Session.Computer.HostName;

    public MainViewModel(MonitoringService monitoring)
    {
        _monitoring = monitoring;
        Items = new List<NavItem>
        {
            new("Обзор", "◧", () => new DashboardViewModel(monitoring), Select),
            new("Процессы", "☰", () => new ProcessesViewModel(monitoring), Select),
            new("Сеть", "⇄", () => new NetworkViewModel(monitoring), Select),
            new("Диски", "▣", () => new DisksViewModel(monitoring), Select),
            new("История", "◔", () => new HistoryViewModel(monitoring), Select),
            new("Отчёты", "▤", () => new ReportsViewModel(), Select),
            new("Оповещения", "⚠", () => new AlertsViewModel(monitoring), Select),
            new("Инциденты", "✎", () => new IncidentsViewModel(), Select),
            new("Оборудование", "▦", () => new HardwareViewModel(), Select),
            new("Обслуживание", "✓", () => new MaintenanceViewModel(), Select),
            new("Настройки", "⚙", () => new SettingsViewModel(monitoring), Select),
        };
        if (Session.User.IsDbAdmin)
        {
            Items.Add(new("Администрирование", "♛", () => new AdminViewModel(), Select));
            Items.Add(new("Журнал входов", "⚿", () => new SecurityViewModel(), Select));
        }

        _monitoring.StatusChanged += (text, isError) => OnUi(() => { Status = text; StatusIsError = isError; });
        _monitoring.OpenAlertsChanged += n => OnUi(() => OpenAlerts = n);
        OpenAlerts = _monitoring.OpenAlerts;
        Items[0].IsSelected = true;
    }

    private void Select(NavItem item)
    {
        foreach (var other in Items.Where(i => i != item && i.IsSelected)) other.IsSelected = false;
        CurrentPage?.Deactivate();
        if (!_cache.TryGetValue(item.Title, out var page)) _cache[item.Title] = page = item.Factory();
        CurrentPage = page;
        page.Activate();
    }

    private static void OnUi(Action a) => System.Windows.Application.Current.Dispatcher.BeginInvoke(a);

    public void Shutdown() => CurrentPage?.Deactivate();
}
