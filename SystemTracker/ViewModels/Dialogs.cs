using System.Windows;

namespace SystemTracker.ViewModels;

public static class Dialogs
{
    public static void Error(string text) =>
        MessageBox.Show(text, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);

    public static void Info(string text) =>
        MessageBox.Show(text, "Системный монитор", MessageBoxButton.OK, MessageBoxImage.Information);

    public static bool Confirm(string text) =>
        MessageBox.Show(text, "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
}
