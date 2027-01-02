using System.Windows;
using System.Windows.Threading;
using ZapretLauncher.Core;
using WF = System.Windows.Forms;

namespace ZapretLauncher.Ui;

public partial class App : Application
{
    private readonly bool _startInTray;
    private TrayController? _tray;

    public App(bool startInTray)
    {
        _startInTray = startInTray;
    }

    public TrayController? Tray => _tray;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        CrashReporter.Log("startup", "OnStartup begin");

        // surface every UI-thread exception instead of dying silently
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        // 1. settings / language / theme (non-fatal)
        try
        {
            var settings = AppSettings.Current;
            Loc.Instance.Lang = settings.Language;
            ThemeManager.ApplyTheme(settings.Theme);
        }
        catch (Exception ex)
        {
            CrashReporter.Report(ex, "startup.settings");
        }

        // 1b. vector brand assets: Assets/ lives at project root while App.xaml is in Ui/,
        // so the merged-dictionary Source must be an ABSOLUTE pack URI (loaded in code and
        // guarded — a missing logo must never prevent the UI from starting)
        try
        {
            var logo = new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/ZapretLauncher;component/Assets/LogoVector.xaml", UriKind.Absolute),
            };
            Resources.MergedDictionaries.Add(logo);
            CrashReporter.Log("startup", $"logo vectors loaded ({logo.Count} entries)");
        }
        catch (Exception ex)
        {
            CrashReporter.Report(ex, "startup.logo");
        }

        // 2. main window FIRST so the user always sees UI (tray may fail below)
        MainWindow window;
        try
        {
            CrashReporter.Log("startup", "window ctor begin");
            window = new MainWindow(_startInTray);
            CrashReporter.Log("startup", "window ctor done");
            MainWindow = window;
        }
        catch (Exception ex)
        {
            CrashReporter.ShowFatal(ex, "startup.main-window");
            Shutdown(-1);
            return;
        }

        try
        {
            _tray = new TrayController();
            _tray.Initialize();
            CrashReporter.Log("startup", "tray ready");
        }
        catch (Exception ex)
        {
            CrashReporter.Report(ex, "startup.tray");
        }

        if (_startInTray)
        {
            window.HideToTray();
            RunStartupPipelineSafe(window);
            return;
        }

        // 3. splash: door opens → ZAPRET appears (~1.8 s, click to skip), then the main window
        try
        {
            var splash = new SplashWindow();
            splash.Closed += (_, _) =>
            {
                try
                {
                    window.Show();
                    window.Activate();
                    CrashReporter.Log("startup", "main window shown (after splash)");
                    RunStartupPipelineSafe(window);
                }
                catch (Exception ex)
                {
                    CrashReporter.ShowFatal(ex, "startup.show-after-splash");
                }
            };
            splash.Show();
            splash.Activate();
        }
        catch (Exception ex)
        {
            CrashReporter.Report(ex, "startup.splash");
            window.Show();
            window.Activate();
            RunStartupPipelineSafe(window);
        }
    }

    private async void RunStartupPipelineSafe(MainWindow window)
    {
        try
        {
            await window.RunStartupPipelineAsync();
            CrashReporter.Log("startup", "pipeline finished");
        }
        catch (Exception ex)
        {
            CrashReporter.Report(ex, "startup.pipeline");
        }
    }

    private void OnDispatcherUnhandledException(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        CrashReporter.Report(e.Exception, "dispatcher");
        e.Handled = true;
        try
        {
            WF.MessageBox.Show(
                "An unexpected error occurred:" + Environment.NewLine +
                e.Exception.Message + Environment.NewLine + Environment.NewLine +
                "Details: " + CrashReporter.CrashLogPath,
                "Zapret Launcher",
                WF.MessageBoxButtons.OK, WF.MessageBoxIcon.Warning);
        }
        catch { }
    }
}
