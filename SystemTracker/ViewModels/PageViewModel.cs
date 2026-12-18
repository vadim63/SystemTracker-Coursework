using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SystemTracker.ViewModels;

public abstract class PageViewModel : ObservableObject
{
    public abstract string Title { get; }

    public virtual void Activate() { }

    public virtual void Deactivate() { }

    protected static void OnUi(Action action)
    {
        var d = Application.Current?.Dispatcher;
        if (d is null || d.CheckAccess()) action();
        else d.BeginInvoke(action);
    }
}
