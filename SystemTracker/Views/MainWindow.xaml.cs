using System.Windows;
using SystemTracker.Infrastructure;
using SystemTracker.ViewModels;

namespace SystemTracker.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Closing += (_, _) => (DataContext as MainViewModel)?.Shutdown();
        WindowShot.Attach(this);
    }
}
