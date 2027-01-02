using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Forms;
using ZapretLauncher.Core;

namespace ZapretLauncher.Ui;

public partial class SetupDialog : Window
{
    public bool InstallServiceRequested { get; private set; }
    private bool _busy;
    private bool _done;

    public SetupDialog()
    {
        InitializeComponent();
        PathBox.Text = AppSettings.Current.InstallDir;
        ThemeManager.ApplyBackdrop(this);
        MouseLeftButtonDown += (_, _) => { try { DragMove(); } catch { } };
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        try
        {
            using var dlg = new FolderBrowserDialog();
            if (Directory.Exists(PathBox.Text)) dlg.SelectedPath = PathBox.Text;
            if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                PathBox.Text = dlg.SelectedPath;
        }
        catch { }
    }

    private async void OnInstall(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var dir = PathBox.Text.Trim();
        if (string.IsNullOrEmpty(dir) || dir.Length < 3)
        {
            StatusText.Text = "Invalid path";
            StatusText.Visibility = Visibility.Visible;
            return;
        }
        if (dir.Any(c => c > 127))
        {
            StatusText.Text = Loc.Instance["diag.title"] + ": ASCII";
            StatusText.Text = Loc.Instance.Lang == "en"
                ? "Path must contain only ASCII characters (no Cyrillic)."
                : "Путь должен содержать только ASCII-символы (без кириллицы).";
            StatusText.Visibility = Visibility.Visible;
            return;
        }

        _busy = true;
        BtnInstall.IsEnabled = false;
        BtnCancel.Content = Loc.Instance["common.close"];
        Bar.Visibility = Visibility.Visible;
        StatusText.Visibility = Visibility.Visible;

        var progress = new Progress<InstallProgress>(p =>
        {
            if (p.Percent > 0)
            {
                Bar.IsIndeterminate = false;
                Bar.Value = p.Percent;
            }
            else Bar.IsIndeterminate = true;
            StatusText.Text = p.Phase switch
            {
                "resolve" => Loc.Instance["dash.action.checkUpdates"],
                "download" => Loc.Instance["install.downloading"].Split('(')[0].TrimEnd() + "…",
                "extract" => Loc.Instance["install.extracting"],
                "copy" => Loc.Instance["install.preserving"],
                "done" => Loc.Instance["install.done"],
                _ => p.Phase,
            };
        });

        try
        {
            await ZapretInstaller.InstallAsync(dir, progress);
            _done = true;
            InstallServiceRequested = true;
            StatusText.Text = Loc.Instance["install.done"];
            Bar.Value = 100;
            BtnInstall.Content = Loc.Instance["dlg.ok"];
            BtnInstall.IsEnabled = true;
            BtnInstall.Click -= OnInstall;
            BtnInstall.Click += (_, _) => { DialogResult = true; };
        }
        catch (Exception ex)
        {
            StatusText.Text = Loc.Instance.T("install.failed", ex.Message);
            BtnInstall.IsEnabled = true;
        }
        finally
        {
            _busy = false;
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        if (_done || !_busy)
        {
            DialogResult = _done;
            Close();
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_busy && !_done) e.Cancel = true;
    }
}
