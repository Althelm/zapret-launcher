using System.Windows;
using System.Windows.Controls;
using ZapretLauncher.Core;

namespace ZapretLauncher.Ui;

public partial class DashboardPage : UserControl
{
    public DashboardPage()
    {
        InitializeComponent();
    }

    private MainViewModel? VM => DataContext as MainViewModel;

    private void OnSetupClick(object sender, RoutedEventArgs e)
    {
        var win = Window.GetWindow(this) as MainWindow;
        var dlg = new SetupDialog { Owner = win };
        if (dlg.ShowDialog() == true)
        {
            VM?.RefreshStatus();
            if (dlg.InstallServiceRequested && VM != null && VM.Strategies.Count > 0)
            {
                _ = VM.InstallServiceAsync(VM.Strategies[0].FileName);
            }
        }
    }

    private void OnGoStrategies(object sender, RoutedEventArgs e)
    {
        if (VM != null) VM.NavigateTo?.Invoke(1);
    }
}
