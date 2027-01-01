using System.Windows;
using ZapretLauncher.Core;

namespace ZapretLauncher.Ui;

public partial class App : Application
{
    private readonly bool _startInTray;

    public App(bool startInTray)
    {
        _startInTray = startInTray;
    }

    private TrayController? _tray;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var settings = AppSettings.Current;
        Loc.Instance.Lang = settings.Language;
        ThemeManager.ApplyTheme(settings.Theme);

        _tray = new TrayController();
        _tray.Initialize();

        var window = new MainWindow(_startInTray);
        MainWindow = window;
        if (!_startInTray)
        {
            window.Show();
            window.Activate();
        }
        else
        {
            window.HideToTray();
        }

        // background startup pipeline: update check → optional install → ipset/hosts → silent diagnostics
        await RunStartupPipelineAsync();
    }

    private async Task RunStartupPipelineAsync()
    {
        try
        {
            var main = MainWindow as MainWindow;
            main?.RunStartupPipelineAsync();
        }
        catch (Exception ex)
        {
            Logger.Error("startup.pipeline", ex);
        }
    }

    public TrayController? Tray => _tray;
}
