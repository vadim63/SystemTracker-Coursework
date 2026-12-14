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

public static class Dialogs
{
    public static void Error(string text) =>
        MessageBox.Show(text, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);

    public static void Info(string text) =>
        MessageBox.Show(text, "Системный монитор", MessageBoxButton.OK, MessageBoxImage.Information);

    public static bool Confirm(string text) =>
        MessageBox.Show(text, "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
}
