using System.Windows;
using System.Windows.Input;
using SystemTracker.ViewModels;

namespace SystemTracker.Views;

public partial class LoginWindow : Window
{
    public LoginWindow()
    {
        InitializeComponent();
        Infrastructure.WindowShot.Attach(this);
        Loaded += async (_, _) =>
        {
            LoginBox.Focus();
            if (DataContext is LoginViewModel vm) await vm.CheckDbAsync();
        };
    }

    private async void SignIn_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is LoginViewModel vm) await vm.SignInAsync(PasswordBox.Password);
    }

    private void PasswordBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) SignIn_Click(sender, e);
    }
}
