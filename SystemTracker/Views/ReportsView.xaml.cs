using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace SystemTracker.Views;

public partial class ReportsView : UserControl
{
    public ReportsView() => InitializeComponent();

    private void OnAutoGeneratingColumn(object sender, DataGridAutoGeneratingColumnEventArgs e)
    {
        if (e.Column is DataGridBoundColumn column && e.PropertyDescriptor is PropertyDescriptor property)
        {
            column.Binding = new Binding { Path = new PropertyPath(property), Mode = BindingMode.OneWay };
        }
    }
}
