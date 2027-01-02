using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shell;
using System.Windows.Threading;
using ZapretLauncher.Core;

namespace ZapretLauncher.Ui;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new();
    private readonly object[] _pages = new object[6];
    private static readonly string[] PageKeys =
    {
        "nav.dashboard", "nav.strategies", "nav.tests", "nav.diagnostics", "nav.settings", "nav.logs",
    };
    private DispatcherTimer? _statusTimer;
    private bool _startupPipelineStarted;
    private readonly ToastOverlay _toasts = new();

    public MainWindow(bool startInTray)
    {
        CrashReporter.Log("ui.ctor", "begin");
        InitializeComponent();
        CrashReporter.Log("ui.ctor", "xaml parsed");
        try
        {
            Icon = System.Windows.Media.Imaging.BitmapFrame.Create(
                System.Windows.Application.GetResourceStream(
                    new Uri("pack://application:,,,/ZapretLauncher;component/Assets/icon.ico")).Stream);
        }
        catch (Exception ex) { CrashReporter.Report(ex, "ui.icon"); }

        // toast bubbles: subscribe the overlay and bind the host list
        _toasts.Attach();
        ToastHost.ItemsSource = _toasts.Items;

        DataContext = _vm;
        _vm.ConfirmAsync = ShowConfirmAsync;

        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 0,
            ResizeBorderThickness = new Thickness(6),
            GlassFrameThickness = new Thickness(-1),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false,
        });
        CrashReporter.Log("ui.ctor", "chrome ok");

        ThemeManager.ApplyBackdrop(this);
        CrashReporter.Log("ui.ctor", "backdrop ok");

        _pages[0] = new DashboardPage();
        _pages[1] = new StrategiesPage();
        _pages[2] = new TestsPage();
        _pages[3] = new DiagnosticsPage();
        _pages[4] = new SettingsPage();
        _pages[5] = new LogsPage();
        PageHost.Content = _pages[0];

        _vm.NavigateTo += idx =>
        {
            var rb = idx switch
            {
                1 => Nav1, 2 => Nav2, 3 => Nav3, 4 => Nav4, 5 => Nav5, _ => Nav0,
            };
            rb.IsChecked = true;
        };
        CrashReporter.Log("ui.ctor", "done");
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        CrashReporter.Log("ui", "main window OnLoaded");
        AllowScreenshots();
        UpdateHeaderChip();
        _vm.LoadHistoryList();
        _ = _vm.SyncAutostartStateAsync();

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _statusTimer.Tick += async (_, _) =>
        {
            if (!_vm.IsBusy && !_vm.IsTesting)
            {
                await _vm.RefreshStatusSafeAsync();
                UpdateHeaderChip();
            }
        };
        _statusTimer.Start();

        Loc.LanguageChanged += UpdateThemeButton;
        UpdateThemeButton();

        // async status refresh: sc/tasklist never block the UI thread
        try
        {
            await _vm.RefreshStatusSafeAsync();
            UpdateHeaderChip();
        }
        catch (Exception ex)
        {
            CrashReporter.Report(ex, "ui.refresh-status");
        }

        if (!_startupPipelineStarted)
        {
            _startupPipelineStarted = true;
            await RunStartupPipelineAsync();
        }
        CrashReporter.Log("ui", "OnLoaded finished");
    }

    /// <summary>Explicitly allows screenshots / screen capture of the window (WDA_NONE).</summary>
    private void AllowScreenshots()
    {
        try
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle();
            SetWindowDisplayAffinity(hwnd, WdaNone);
        }
        catch (Exception ex) { CrashReporter.Report(ex, "ui.display-affinity"); }
    }

    private const uint WdaNone = 0x00000000;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);

    private void UpdateThemeButton()
    {
        try
        {
            ThemeText.Text = Loc.Instance["set.theme"];
            ThemeGlyph.Text = ThemeManager.CurrentTheme == "Dark" ? "\uE793" : "\uE706";
        }
        catch { }
    }

    private void UpdateHeaderChip()
    {
        try
        {
            SvcChipText.Text = $"{Loc.Instance["dash.service"]}: {_vm.ServiceStateText}";
            SvcDot.Fill = (System.Windows.Media.Brush)FindResource(
                _vm.Service.State == "running" ? "Ok" :
                _vm.Service.State == "none" ? "Fg2" : "Warn");
            PageTitle.Text = Loc.Instance[PageKeys[SelectedNav]];
        }
        catch { }
    }

    private int SelectedNav => int.TryParse((Nav0.IsChecked == true ? Nav0 : FindCheckedNav())?.Tag?.ToString(), out var i) ? i : 0;

    private RadioButton? FindCheckedNav()
    {
        return Nav0.IsChecked == true ? Nav0 :
               Nav1.IsChecked == true ? Nav1 :
               Nav2.IsChecked == true ? Nav2 :
               Nav3.IsChecked == true ? Nav3 :
               Nav4.IsChecked == true ? Nav4 :
               Nav5.IsChecked == true ? Nav5 : Nav0;
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton rb && int.TryParse(rb.Tag?.ToString(), out var idx) && PageHost != null)
        {
            PageHost.Content = _pages[idx];
            PageTitle.Text = Loc.Instance[PageKeys[idx]];
        }
    }

    // ---- startup pipeline: setup → update → diagnostics ----

    public async Task RunStartupPipelineAsync()
    {
        if (_startupPipelineStarted) return;
        _startupPipelineStarted = true;
        try
        {
            // 1. first-run setup
            if (!Paths.IsInstalled && !AppSettings.Current.SetupCompleted)
            {
                var dlg = new SetupDialog { Owner = this };
                var ok = dlg.ShowDialog() == true;
                _vm.RefreshStatus();
                UpdateHeaderChip();
                if (ok && dlg.InstallServiceRequested && _vm.Strategies.Count > 0)
                {
                    await _vm.InstallServiceAsync(_vm.Strategies[0].FileName);
                    UpdateHeaderChip();
                }
            }
            else if (!Paths.IsInstalled)
            {
                _vm.StartupBanner = Loc.Instance["dash.notInstalled"];
                _vm.StartupBannerVisible = true;
                _vm.SetupNeeded = true;
            }

            // 2. update check (auto, with confirmation)
            if (Paths.IsInstalled && AppSettings.Current.AutoCheckUpdates)
            {
                await _vm.CheckUpdatesAsync(manual: false);
                UpdateHeaderChip();
            }

            // 3. silent diagnostics → only summary/warnings
            if (AppSettings.Current.DiagnosticsOnStartup && Paths.IsInstalled)
            {
                var result = await Task.Run(() => DiagnosticsEngine.Run());
                _vm.DiagResult = result;
                var summary = Loc.Instance.T("diag.summary", result.Passed, result.Warnings, result.Errors);
                Logger.Ok("diag.auto", Loc.Instance["diag.autorun"] + " · " + summary);
                _vm.StartupBanner = Loc.Instance["diag.autorun"] + " · " + summary;
                _vm.StartupBannerVisible = true;
            }
        }
        catch (Exception ex)
        {
            Logger.Error("startup", ex);
        }
    }

    // ---- confirm dialog bridge ----

    private Task<bool> ShowConfirmAsync(string title, string message, string yesText, string noText)
    {
        var tcs = new TaskCompletionSource<bool>();
        var dlg = new MessageDialog(title, message, yesText, noText) { Owner = this };
        dlg.Closed += (_, _) => tcs.TrySetResult(dlg.Result);
        dlg.ShowDialog();
        return tcs.Task;
    }

    // ---- chrome ----

    private void OnDragWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource is DependencyObject d)
        {
            // only background areas start a drag
            if (d is System.Windows.Shapes.Shape || d is Border or TextBlock or Grid or StackPanel)
            {
                try { DragMove(); } catch { }
            }
        }
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnToggleTheme(object sender, RoutedEventArgs e)
    {
        ThemeManager.ToggleTheme();
        UpdateThemeButton();
        try
        {
            ThemeManager.ApplyBackdrop(this);
            ThemeGlyph.Text = ThemeManager.CurrentTheme == "Dark" ? "\uE793" : "\uE706";
        }
        catch { }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_vm.IsTesting)
        {
            var dlg = new MessageDialog(
                Loc.Instance["dlg.confirm"],
                Loc.Instance["tests.cancelled"] + "?",
                Loc.Instance["dlg.yes"], Loc.Instance["dlg.no"])
            { Owner = this };
            if (dlg.ShowDialog() != true)
            {
                e.Cancel = true;
                return;
            }
            _vm.RequestCancelTests();
        }

        if (AppSettings.Current.MinimizeToTray)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        // full exit
        _statusTimer?.Stop();
        Application.Current.Shutdown();
    }

    public void HideToTray()
    {
        Hide();
        ShowInTaskbar = false;
        var app = App.Current as App;
        app?.Tray?.OpenRequested += OnTrayOpen;
    }

    private void OnTrayOpen()
    {
        Show();
        ShowInTaskbar = true;
        WindowState = WindowState.Normal;
        Activate();
        var app = App.Current as App;
        if (app?.Tray != null)
            app.Tray.OpenRequested -= OnTrayOpen;
        _vm.RefreshStatus();
    }
}
