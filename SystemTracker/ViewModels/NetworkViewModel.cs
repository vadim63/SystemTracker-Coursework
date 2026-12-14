using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using SystemTracker.Models;
using SystemTracker.Services;

namespace SystemTracker.ViewModels;

public sealed partial class NetworkViewModel : PageViewModel
{
    private readonly MonitoringService _mon;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(3) };
    private bool _busy;

    public override string Title => "Сеть";

    public ObservableCollection<ConnectionItem> Items { get; } = new();
    public ICollectionView View { get; }
    public string[] Protocols { get; } = { "Все", "TCP", "UDP" };

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _protocol = "Все";
    [ObservableProperty] private bool _onlyEstablished;
    [ObservableProperty] private string _summary = "";

    public NetworkViewModel(MonitoringService mon)
    {
        _mon = mon;
        View = CollectionViewSource.GetDefaultView(Items);
        View.Filter = o => o is ConnectionItem c && Matches(c);
        _timer.Tick += async (_, _) => await RefreshAsync();
    }

    partial void OnSearchChanged(string value) => View.Refresh();
    partial void OnProtocolChanged(string value) => View.Refresh();
    partial void OnOnlyEstablishedChanged(bool value) => View.Refresh();

    private bool Matches(ConnectionItem c)
    {
        if (Protocol != "Все" && c.Protocol != Protocol) return false;
        if (OnlyEstablished && c.State != "ESTABLISHED") return false;
        if (Search.Length == 0) return true;
        return c.ProcessName.Contains(Search, StringComparison.OrdinalIgnoreCase)
            || c.Local.Contains(Search) || c.Remote.Contains(Search) || c.Pid.ToString() == Search.Trim();
    }

    public override void Activate() { _ = RefreshAsync(); _timer.Start(); }
    public override void Deactivate() => _timer.Stop();

    private async Task RefreshAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var data = await Task.Run(() => _mon.GetConnections());
            Items.Clear();
            foreach (var c in data) Items.Add(c);
            Summary = $"Соединений: {data.Count} · TCP: {data.Count(c => c.Protocol == "TCP")} · UDP: {data.Count(c => c.Protocol == "UDP")} · " +
                      $"установлено: {data.Count(c => c.State == "ESTABLISHED")} · прослушивание: {data.Count(c => c.State == "LISTEN")}";
        }
        catch (Exception ex) { Infrastructure.Log.Error("Network", ex); }
        finally { _busy = false; }
    }
}
