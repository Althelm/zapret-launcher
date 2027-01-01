using System.IO;
using System.Windows;
using System.Windows.Forms;
using ZapretLauncher.Core;

namespace ZapretLauncher.Ui;

public partial class SettingsPage : System.Windows.Controls.UserControl
{
    public SettingsPage()
    {
        InitializeComponent();
    }

    private MainViewModel? VM => DataContext as MainViewModel;

    private void OnBrowseInstallDir(object sender, RoutedEventArgs e)
    {
        try
        {
            using var dlg = new FolderBrowserDialog();
            if (Directory.Exists(VM?.InstallDir)) dlg.SelectedPath = VM!.InstallDir;
            if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && VM != null)
                VM.InstallDir = dlg.SelectedPath;
        }
        catch { }
    }

    private void OnSaveInstallDir(object sender, RoutedEventArgs e)
    {
        VM?.SaveInstallDir();
        if (VM != null)
        {
            VM.StartupBanner = Loc.Instance["set.saved"];
            VM.StartupBannerVisible = true;
        }
    }
}
