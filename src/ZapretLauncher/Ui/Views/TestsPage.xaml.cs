using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ZapretLauncher.Ui;

public partial class TestsPage : UserControl
{
    public TestsPage()
    {
        InitializeComponent();
    }

    private void OnHistoryDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is MainViewModel vm && vm.SelectedHistory != null && vm.OpenHistoryReportCmd.CanExecute(null))
            vm.OpenHistoryReportCmd.Execute(null);
    }
}
