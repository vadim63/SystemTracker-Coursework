using System.Windows;
using System.Windows.Controls;
using SystemTracker.ViewModels;

namespace SystemTracker.Views;

public partial class AdminView : UserControl
{
    public AdminView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not AdminViewModel vm) return;
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(AdminViewModel.ResetPassword) && vm.ResetPassword.Length == 0) ResetBox.Clear();
                if (e.PropertyName == nameof(AdminViewModel.NewPassword) && vm.NewPassword.Length == 0) NewPassBox.Clear();
            };
        };
    }

    private void ResetBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is AdminViewModel vm) vm.ResetPassword = ResetBox.Password;
    }

    private void NewPassBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is AdminViewModel vm) vm.NewPassword = NewPassBox.Password;
    }
}
