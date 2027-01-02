using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using ZapretLauncher.Core;

namespace ZapretLauncher.Ui;

/// <summary>One checkable strategy row for the "Selected" test scope.</summary>
public class StrategyCheckItem
{
    public string Name { get; set; } = "";
    public bool IsChecked { get; set; }
}

public class BackupItem
{
    public string Path { get; set; } = "";
    public string Name => System.IO.Path.GetFileName(Path);
    public string TimeText => Time.ToString("dd.MM.yyyy HH:mm");
    public DateTime Time { get; set; }
    public string SizeText => Size < 1024 ? $"{Size} B" : $"{Size / 1024.0:0.#} KB";
    public long Size { get; set; }
}

public class MainViewModel : ViewModelBase
{
    public Loc L => Loc.Instance;

    // ---------- status ----------
    private ServiceStatus _service = new();
    public ServiceStatus Service
    {
        get => _service;
        private set
        {
            Set(ref _service, value);
            OnPropertyChanged(nameof(ServiceStateText));
            OnPropertyChanged(nameof(ServiceRunningVisible));
            OnPropertyChanged(nameof(ServiceNotRunningVisible));
            OnPropertyChanged(nameof(IpsetModeText));
        }
    }

    public Visibility ServiceRunningVisible => Service.State == "running" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ServiceNotRunningVisible => Service.State == "running" ? Visibility.Collapsed : Visibility.Visible;
    public string IpsetModeText => IpsetSwitch.Mode(Paths.InstallDir);

    public string ServiceStateText => Service.Exists ? L[Service.StateKey] : L["dash.service.none"];
    public string StrategyText => string.IsNullOrEmpty(Service.Strategy) ? L["dash.noStrategy"] : Service.Strategy;

    private string _localVersion = "";
    public string LocalVersion { get => _localVersion; set => Set(ref _localVersion, value); }

    private string _remoteVersion = "";
    public string RemoteVersion { get => _remoteVersion; set => Set(ref _remoteVersion, value); }

    private bool _updateAvailable;
    public bool UpdateAvailable { get => _updateAvailable; set => Set(ref _updateAvailable, value); }

    private string _versionLine = "";
    public string VersionLine { get => _versionLine; set => Set(ref _versionLine, value); }

    private string _startupBanner = "";
    public string StartupBanner { get => _startupBanner; set => Set(ref _startupBanner, value); }

    private bool _startupBannerVisible;
    public bool StartupBannerVisible { get => _startupBannerVisible; set => Set(ref _startupBannerVisible, value); }

    private string _statusText = "";
    public string StatusText { get => _statusText; set => Set(ref _statusText, value); }

    private bool _setupNeeded;
    public bool SetupNeeded { get => _setupNeeded; set { Set(ref _setupNeeded, value); OnPropertyChanged(nameof(SetupNeededVisibility)); } }

    public Visibility SetupNeededVisibility => _setupNeeded ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Navigation request from pages (e.g. "go to strategies").</summary>
    public event Action<int>? NavigateTo;

    /// <summary>Trigger navigation to a page index from outside the class.</summary>
    public void GoTo(int pageIndex) => NavigateTo?.Invoke(pageIndex);

    // ---- filter mode indices ----
    private static readonly string[] GfModes = { "disabled", "all", "tcp", "udp" };
    public int GameFilterIndex
    {
        get => Math.Max(0, Array.IndexOf(GfModes, GameFilter.Mode));
        set
        {
            if (value >= 0 && value < GfModes.Length)
            {
                GameFilter.Mode = GfModes[value];
                OnPropertyChanged();
            }
        }
    }

    public int YtWsIndex
    {
        get => Math.Max(0, Array.IndexOf(YouTubeWsSettings.Modes, YtWs.Mode));
        set
        {
            if (value >= 0 && value < YouTubeWsSettings.Modes.Length)
            {
                YtWs.Mode = YouTubeWsSettings.Modes[value];
                OnPropertyChanged();
            }
        }
    }

    // ---- settings-backed properties ----
    public int LanguageIndex
    {
        get => Loc.Instance.Lang == "en" ? 1 : 0;
        set
        {
            Loc.Instance.Lang = value == 1 ? "en" : "ru";
            OnPropertyChanged();
        }
    }

    public bool IsMinimizeToTray
    {
        get => AppSettings.Current.MinimizeToTray;
        set { AppSettings.Current.MinimizeToTray = value; AppSettings.Current.Save(); OnPropertyChanged(); }
    }

    public bool IsAutoCheckUpdates
    {
        get => AppSettings.Current.AutoCheckUpdates;
        set { AppSettings.Current.AutoCheckUpdates = value; AppSettings.Current.Save(); OnPropertyChanged(); }
    }

    public bool IsAutoIpsetHostsUpdate
    {
        get => AppSettings.Current.AutoIpsetHostsUpdate;
        set { AppSettings.Current.AutoIpsetHostsUpdate = value; AppSettings.Current.Save(); OnPropertyChanged(); }
    }

    public bool IsAutoDiagnostics
    {
        get => AppSettings.Current.DiagnosticsOnStartup;
        set { AppSettings.Current.DiagnosticsOnStartup = value; AppSettings.Current.Save(); OnPropertyChanged(); }
    }

    public bool IsBackupsEnabled
    {
        get => AppSettings.Current.BackupsEnabled;
        set { AppSettings.Current.BackupsEnabled = value; AppSettings.Current.Save(); OnPropertyChanged(); }
    }

    private bool _isAutoStart;
    public bool IsAutoStart
    {
        get => AppSettings.Current.AutoStart;
        set
        {
            Set(ref _isAutoStart, value);
            ApplyAutostartSetting(value);
        }
    }

    /// <summary>Refreshes the autostart toggle from the real system state (async, no UI freeze).</summary>
    public async Task SyncAutostartStateAsync()
    {
        try
        {
            var actual = await Task.Run(() => WinAdmin.IsAutostartEnabled());
            if (AppSettings.Current.AutoStart != actual)
            {
                AppSettings.Current.AutoStart = actual;
                AppSettings.Current.Save();
            }
            Set(ref _isAutoStart, actual);
            OnPropertyChanged(nameof(IsAutoStart));
        }
        catch (Exception ex) { Logger.Warn("autostart.sync", ex.Message); }
    }

    public int CurlTimeout
    {
        get => AppSettings.Current.TestCurlTimeout;
        set { AppSettings.Current.TestCurlTimeout = Math.Clamp(value, 1, 30); AppSettings.Current.Save(); OnPropertyChanged(); }
    }

    public int DpiTimeout
    {
        get => AppSettings.Current.TestDpiTimeout;
        set { AppSettings.Current.TestDpiTimeout = Math.Clamp(value, 1, 30); AppSettings.Current.Save(); OnPropertyChanged(); }
    }

    public int MaxParallel
    {
        get => AppSettings.Current.TestMaxParallel;
        set { AppSettings.Current.TestMaxParallel = Math.Clamp(value, 1, 64); AppSettings.Current.Save(); OnPropertyChanged(); }
    }

    public string BackupsHint => Loc.Instance.T("set.backups.hint", Paths.BackupsDir);

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; set { Set(ref _isBusy, value); OnPropertyChanged(nameof(BusyVisibility)); } }

    public Visibility BusyVisibility => _isBusy ? Visibility.Visible : Visibility.Collapsed;

    // ---------- strategies ----------
    private ObservableCollection<StrategyInfo> _strategies = new();
    public ObservableCollection<StrategyInfo> Strategies { get => _strategies; set => Set(ref _strategies, value); }

    private StrategyInfo? _selectedStrategy;
    public StrategyInfo? SelectedStrategy { get => _selectedStrategy; set { Set(ref _selectedStrategy, value); OnPropertyChanged(nameof(SelectedArgsPreview)); } }

    public string SelectedArgsPreview => SelectedStrategy?.BuiltArgs ?? "";

    private GameFilterSettings _gameFilter = new();
    public GameFilterSettings GameFilter { get => _gameFilter; set => Set(ref _gameFilter, value); }

    private string _gfTcp = "1024-65535";
    public string GfTcp { get => _gfTcp; set => Set(ref _gfTcp, value); }

    private string _gfUdp = "1024-65535";
    public string GfUdp { get => _gfUdp; set => Set(ref _gfUdp, value); }

    private YouTubeWsSettings _ytWs = new();
    public YouTubeWsSettings YtWs { get => _ytWs; set => Set(ref _ytWs, value); }

    // ---------- tests ----------
    private TestKind _testKind = TestKind.Full;
    public TestKind TestKind { get => _testKind; set => Set(ref _testKind, value); }

    public string[] TestKindNames { get; } = { "tests.mode.full", "tests.mode.standard", "tests.mode.dpi", "tests.mode.diag" };
    public string[] ScopeNames { get; } = { "tests.scope.all", "tests.scope.selected", "tests.scope.current" };

    private int _testKindIndex;
    public int TestKindIndex { get => _testKindIndex; set { Set(ref _testKindIndex, value); TestKind = value switch { 1 => TestKind.Standard, 2 => TestKind.Dpi, 3 => TestKind.DiagnosticsOnly, _ => TestKind.Full }; } }

    private TestScope _testScope = TestScope.All;
    public TestScope TestScope { get => _testScope; set => Set(ref _testScope, value); }

    private int _scopeIndex;
    public int ScopeIndex
    {
        get => _scopeIndex;
        set
        {
            Set(ref _scopeIndex, value);
            TestScope = value switch { 1 => TestScope.Selected, 2 => TestScope.Current, _ => TestScope.All };
            OnPropertyChanged(nameof(StrategyChecksVisible));
        }
    }

    public Visibility StrategyChecksVisible => _scopeIndex == 1 ? Visibility.Visible : Visibility.Collapsed;

    private ObservableCollection<StrategyCheckItem> _strategyChecks = new();
    public ObservableCollection<StrategyCheckItem> StrategyChecks { get => _strategyChecks; set => Set(ref _strategyChecks, value); }

    private bool _isTesting;
    public bool IsTesting { get => _isTesting; set { Set(ref _isTesting, value); OnPropertyChanged(nameof(TestsControlsEnabled)); } }

    public bool TestsControlsEnabled => !_isTesting;

    private double _testProgress;
    public double TestProgress { get => _testProgress; set => Set(ref _testProgress, value); }

    private string _testStatusText = "";
    public string TestStatusText { get => _testStatusText; set => Set(ref _testStatusText, value); }

    private TestReport? _lastReport;
    public TestReport? LastReport { get => _lastReport; set { Set(ref _lastReport, value); OnPropertyChanged(nameof(HasReport)); OnPropertyChanged(nameof(BestText)); } }

    public Visibility HasReport => _lastReport != null ? Visibility.Visible : Visibility.Collapsed;

    public string BestText => _lastReport == null || string.IsNullOrEmpty(_lastReport.BestStrategy)
        ? "—"
        : _lastReport.BestStrategy;

    private ObservableCollection<TestAnalyticsRow> _analytics = new();
    public ObservableCollection<TestAnalyticsRow> Analytics { get => _analytics; set => Set(ref _analytics, value); }

    private TestAnalyticsRow? _selectedAnalytics;
    public TestAnalyticsRow? SelectedAnalytics
    {
        get => _selectedAnalytics;
        set
        {
            Set(ref _selectedAnalytics, value);
            Details.Clear();
            if (value != null && _lastReport != null)
            {
                foreach (var d in _lastReport.Details.Where(d => d.Config == value.Config))
                    Details.Add(d);
            }
        }
    }

    private ObservableCollection<TestDetailRow> _details = new();
    public ObservableCollection<TestDetailRow> Details { get => _details; set => Set(ref _details, value); }

    private ObservableCollection<TestHistoryEntry> _history = new();
    public ObservableCollection<TestHistoryEntry> History { get => _history; set => Set(ref _history, value); }

    private TestHistoryEntry? _selectedHistory;
    public TestHistoryEntry? SelectedHistory { get => _selectedHistory; set => Set(ref _selectedHistory, value); }

    private CancellationTokenSource? _testCts;

    /// <summary>Cancel a running test pass (used by the window close flow).</summary>
    public void RequestCancelTests() => _testCts?.Cancel();

    // ---------- diagnostics ----------
    private DiagnosticsResult? _diagResult;
    public DiagnosticsResult? DiagResult
    {
        get => _diagResult;
        set
        {
            Set(ref _diagResult, value);
            DiagItems.Clear();
            if (value != null)
                foreach (var i in value.Items) DiagItems.Add(i);
            OnPropertyChanged(nameof(DiagSummaryText));
            OnPropertyChanged(nameof(DiagHasItems));
        }
    }

    public ObservableCollection<DiagnosticItem> DiagItems { get; } = new();

    public string DiagSummaryText => _diagResult == null ? "" :
        L.T("diag.summary", _diagResult.Passed, _diagResult.Warnings, _diagResult.Errors);

    public Visibility DiagHasItems => _diagResult != null ? Visibility.Visible : Visibility.Collapsed;

    private bool _isDiagRunning;
    public bool IsDiagRunning { get => _isDiagRunning; set { Set(ref _isDiagRunning, value); OnPropertyChanged(nameof(DiagRunEnabled)); } }

    public bool DiagRunEnabled => !_isDiagRunning;

    // ---------- settings ----------
    private string _installDir = Paths.DefaultInstallDir;
    public string InstallDir { get => _installDir; set => Set(ref _installDir, value); }

    private ObservableCollection<BackupItem> _backups = new();
    public ObservableCollection<BackupItem> Backups { get => _backups; set => Set(ref _backups, value); }

    private BackupItem? _selectedBackup;
    public BackupItem? SelectedBackup { get => _selectedBackup; set => Set(ref _selectedBackup, value); }

    // ---------- logs ----------
    public ObservableCollection<Logger.Entry> Logs => Logger.Entries;

    private Logger.Entry? _selectedLog;
    public Logger.Entry? SelectedLog { get => _selectedLog; set => Set(ref _selectedLog, value); }

    private int _logFilterIndex;
    public int LogFilterIndex
    {
        get => _logFilterIndex;
        set
        {
            Set(ref _logFilterIndex, value);
            OnPropertyChanged(nameof(FilteredLogs));
        }
    }

    private bool _followLogs = true;
    /// <summary>Auto-scroll the log list to the newest entry.</summary>
    public bool FollowLogs { get => _followLogs; set => Set(ref _followLogs, value); }

    public IEnumerable<Logger.Entry> FilteredLogs
    {
        get
        {
            return _logFilterIndex switch
            {
                1 => Logs.Where(e => e.Severity == LogSeverity.Ok || e.Severity == LogSeverity.Info),
                2 => Logs.Where(e => e.Severity == LogSeverity.Warn),
                3 => Logs.Where(e => e.Severity == LogSeverity.Error),
                _ => Logs,
            };
        }
    }

    // ---------- commands ----------

    public RelayCommand RefreshStatusCmd { get; }
    public AsyncRelayCommand UpdateScanCmd { get; }

    private bool _isScanRunning;
    public bool IsScanRunning { get => _isScanRunning; set { Set(ref _isScanRunning, value); OnPropertyChanged(nameof(ScanButtonEnabled)); } }
    public bool ScanButtonEnabled => !_isScanRunning;

    private string _scanResult = "";
    public string ScanResult { get => _scanResult; set => Set(ref _scanResult, value); }

    /// <summary>Quick online check: tries TLS connect to YouTube/Discord/Google edge targets.</summary>
    public async Task UpdateScanAsync()
    {
        if (IsScanRunning) return;
        IsScanRunning = true;
        try
        {
            ScanResult = Loc.Instance["scan.checking"];
            var ok = await Task.Run(async () =>
            {
                int good = 0, total = 0;
                foreach (var host in new[] { "www.youtube.com", "discord.com", "www.google.com" })
                {
                    total++;
                    try
                    {
                        using var client = new System.Net.Sockets.TcpClient();
                        var connectTask = client.ConnectAsync(host, 443);
                        var finished = await Task.WhenAny(connectTask, Task.Delay(2500)).ConfigureAwait(false);
                        if (finished == connectTask && client.Connected) good++;
                    }
                    catch { }
                }
                return good;
            });
            var all = Loc.Instance["scan.online"];
            var none = Loc.Instance["scan.offline"];
            ScanResult = ok >= 2 ? string.Format(all, ok, 3) : string.Format(none, ok, 3);
            Logger.Info("scan", $"online check: {ok}/3 endpoints reachable");
        }
        catch (Exception ex)
        {
            ScanResult = ex.Message;
        }
        finally { IsScanRunning = false; }
    }
    public AsyncRelayCommand InstallServiceCmd { get; }
    public AsyncRelayCommand RemoveServiceCmd { get; }
    public AsyncRelayCommand StartServiceCmd { get; }
    public AsyncRelayCommand StopServiceCmd { get; }
    public AsyncRelayCommand CheckUpdatesCmd { get; }
    public AsyncRelayCommand ApplyUpdateCmd { get; }
    public AsyncRelayCommand UpdateIpsetCmd { get; }
    public AsyncRelayCommand CheckHostsCmd { get; }
    public RelayCommand OpenInstallFolderCmd { get; }
    public RelayCommand OpenDataFolderCmd { get; }
    public AsyncRelayCommand RunDiagnosticsCmd { get; }
    public AsyncRelayCommand RunTestsCmd { get; }
    public RelayCommand CancelTestsCmd { get; }
    public RelayCommand ApplyGameFilterCmd { get; }
    public RelayCommand ApplyYtWsCmd { get; }
    public AsyncRelayCommand InstallStrategyCmd { get; }
    public RelayCommand CopyArgsCmd { get; }
    public RelayCommand RestoreBackupCmd { get; }
    public RelayCommand OpenBackupFolderCmd { get; }
    public RelayCommand ClearLogsCmd { get; }
    public RelayCommand OpenLogFileCmd { get; }
    public AsyncRelayCommand FixConflictsCmd { get; }
    public AsyncRelayCommand FixTimestampsCmd { get; }
    public AsyncRelayCommand FixDivertCmd { get; }
    public AsyncRelayCommand ClearDiscordCmd { get; }
    public RelayCommand ToggleThemeCmd { get; }
    public RelayCommand OpenReportCmd { get; }
    public RelayCommand OpenReportFolderCmd { get; }
    public RelayCommand OpenHistoryReportCmd { get; }

    /// <summary>UI-provided confirmation function (custom dialog).</summary>
    public Func<string, string, string, string, Task<bool>>? ConfirmAsync { get; set; }

    public MainViewModel()
    {
        RefreshStatusCmd = new RelayCommand(_ => { RefreshStatus(); });
        UpdateScanCmd = new AsyncRelayCommand(_ => UpdateScanAsync());
        InstallServiceCmd = new AsyncRelayCommand(_ => InstallServiceAsync(null));
        RemoveServiceCmd = new AsyncRelayCommand(_ => RemoveServiceAsync());
        StartServiceCmd = new AsyncRelayCommand(async _ =>
        {
            var ok = await Task.Run(() => ZapretService.Start());
            RefreshStatus();
            if (ok) ToastService.Success(Loc.Instance["toast.started"]);
            else ToastService.Error(Loc.Instance.T("toast.startFailed", ZapretService.Query().State));
        });
        StopServiceCmd = new AsyncRelayCommand(async _ =>
        {
            await Task.Run(() => ZapretService.Stop());
            RefreshStatus();
            ToastService.Success(Loc.Instance["toast.stopped"]);
        });
        CheckUpdatesCmd = new AsyncRelayCommand(_ => CheckUpdatesAsync(manual: true));
        ApplyUpdateCmd = new AsyncRelayCommand(_ => PerformUpdateAsync());
        UpdateIpsetCmd = new AsyncRelayCommand(async _ =>
        {
            StatusText = "IPSet...";
            bool ok = await ZapretUpdater.UpdateIpsetAsync();
            RefreshStatus();
            StatusText = "";
            if (ok)
            {
                long kb = 0;
                try { kb = new FileInfo(Path.Combine(Paths.TempDir, "ipset-all.txt")).Length / 1024; } catch { }
                ToastService.Success(Loc.Instance.T("toast.ipset", kb));
            }
            else ToastService.Error(Loc.Instance.T("toast.ipsetFail", "network"));
        });
        CheckHostsCmd = new AsyncRelayCommand(_ => CheckHostsAsync());
        OpenInstallFolderCmd = new RelayCommand(_ => ProcessRunner.OpenFolder(Paths.InstallDir));
        OpenDataFolderCmd = new RelayCommand(_ => ProcessRunner.OpenFolder(Paths.DataDir));
        RunDiagnosticsCmd = new AsyncRelayCommand(_ => RunDiagnosticsAsync(verbose: true));
        RunTestsCmd = new AsyncRelayCommand(_ => RunTestsAsync());
        CancelTestsCmd = new RelayCommand(_ => _testCts?.Cancel());
        ApplyGameFilterCmd = new RelayCommand(_ => ApplyGameFilter());
        ApplyYtWsCmd = new RelayCommand(_ => ApplyYtWs());
        InstallStrategyCmd = new AsyncRelayCommand(_ => InstallSelectedStrategyAsync());
        CopyArgsCmd = new RelayCommand(_ => CopyArgs());
        RestoreBackupCmd = new RelayCommand(_ => RestoreSelectedBackup());
        OpenBackupFolderCmd = new RelayCommand(_ => ProcessRunner.OpenFolder(Paths.BackupsDir));
        ClearLogsCmd = new RelayCommand(_ => Logger.Clear());
        OpenLogFileCmd = new RelayCommand(_ =>
        {
            if (File.Exists(Paths.LogFile)) ProcessRunner.OpenFolder(Paths.DataDir);
        });
        FixConflictsCmd = new AsyncRelayCommand(_ => FixConflictsAsync());
        FixTimestampsCmd = new AsyncRelayCommand(async _ =>
        {
            bool ok = await Task.Run(() => WinAdmin.EnableTcpTimestamps());
            Logger.Ok("diag.fix", $"tcp timestamps: {(ok ? "enabled" : "failed")}");
            ToastService.Show(ok ? Loc.Instance["toast.tcpFixed"] : Loc.Instance["toast.tcpFail"],
                ok ? ToastKind.Success : ToastKind.Error);
            await RunDiagnosticsAsync(verbose: false);
        });
        FixDivertCmd = new AsyncRelayCommand(async _ =>
        {
            int n = await Task.Run(() => ZapretService.FixWinDivertConflicts());
            if (n > 0) ToastService.Success(Loc.Instance.T("toast.divert", n));
            await RunDiagnosticsAsync(verbose: false);
        });
        ClearDiscordCmd = new AsyncRelayCommand(async _ =>
        {
            int n = await Task.Run(() => DiagnosticsEngine.ClearDiscordCache());
            ToastService.Success(Loc.Instance.T("toast.discord", n));
        });
        ToggleThemeCmd = new RelayCommand(_ => { ThemeManager.ToggleTheme(); });
        OpenReportCmd = new RelayCommand(_ =>
        {
            if (LastReport != null && File.Exists(LastReport.ReportPath))
                ProcessRunner.OpenUrl(LastReport.ReportPath);
        });
        OpenReportFolderCmd = new RelayCommand(_ => ProcessRunner.OpenFolder(Paths.TestsDir));
        OpenHistoryReportCmd = new RelayCommand(_ =>
        {
            if (SelectedHistory != null && File.Exists(SelectedHistory.ReportPath))
                ProcessRunner.OpenUrl(SelectedHistory.ReportPath);
        });
    }

    // ---------- status ----------

    /// <summary>Fire-and-forget refresh (safe from any thread; results land on the UI thread).</summary>
    public void RefreshStatus() => _ = RefreshStatusSafeAsync();

    private int _statusRefreshInFlight;

    /// <summary>Async status refresh: all sc/tasklist calls run off the UI thread.</summary>
    public async Task RefreshStatusSafeAsync()
    {
        if (System.Threading.Interlocked.CompareExchange(ref _statusRefreshInFlight, 1, 0) != 0) return;
        try
        {
            var st = await Task.Run(() => ZapretService.Query());
            var ver = await Task.Run(() => VersionHelper.LocalVersion(Paths.InstallDir));
            Service = st;
            LocalVersion = ver;
            SetupNeeded = !Paths.IsInstalled;
            OnPropertyChanged(nameof(StrategyText));
            OnPropertyChanged(nameof(ServiceStateText));
            LoadStrategies();
            RefreshVersionLine();
            LoadBackups();
            OnPropertyChanged(nameof(IpsetModeText));
        }
        catch (Exception ex)
        {
            Logger.Error("status", ex);
        }
        finally
        {
            System.Threading.Interlocked.Exchange(ref _statusRefreshInFlight, 0);
        }
    }

    private void RefreshVersionLine()
    {
        VersionLine = string.IsNullOrEmpty(LocalVersion) ? L["dash.notInstalled"] : LocalVersion;
    }

    public void LoadStrategies()
    {
        var list = StrategyCatalog.LoadAll(Paths.InstallDir, Service.Strategy);
        var currentSel = SelectedStrategy?.FileName;
        Strategies = new ObservableCollection<StrategyInfo>(list);
        SelectedStrategy = list.FirstOrDefault(s => s.FileName == currentSel) ?? list.FirstOrDefault();

        // load filter settings for the editors
        var gf = GameFilterSettings.Load(Paths.InstallDir);
        GameFilter = gf;
        GfTcp = gf.Tcp;
        GfUdp = gf.Udp;
        OnPropertyChanged(nameof(GameFilterIndex));
        var yws = YouTubeWsSettings.Load(Paths.InstallDir);
        YtWs = yws;
        OnPropertyChanged(nameof(YtWsIndex));

        var checks = new ObservableCollection<StrategyCheckItem>();
        foreach (var name in StrategyCatalog.ListStrategyFiles(Paths.InstallDir))
            checks.Add(new StrategyCheckItem
            {
                Name = Path.GetFileNameWithoutExtension(name),
                IsChecked = AppSettings.Current.SelectedStrategies.Contains(Path.GetFileNameWithoutExtension(name)),
            });
        StrategyChecks = checks;
    }

    // ---------- service ops ----------

    public async Task InstallServiceAsync(string? strategyBat)
    {
        try
        {
            var bat = strategyBat
                ?? SelectedStrategy?.FileName
                ?? StrategyCatalog.ListStrategyFiles(Paths.InstallDir).FirstOrDefault();
            if (bat == null) return;
            IsBusy = true;
            StatusText = Loc.Instance.T("status.busy");
            await Task.Run(() => ZapretService.Install(bat));
            RefreshStatus();
            Logger.Ok("ui", Loc.Instance.T("str.installed", Path.GetFileNameWithoutExtension(bat)));
            StartupBanner = Loc.Instance.T("str.installed", Path.GetFileNameWithoutExtension(bat));
            StartupBannerVisible = true;
            ToastService.Success(Loc.Instance.T("toast.installed", Path.GetFileNameWithoutExtension(bat)));
        }
        finally
        {
            IsBusy = false;
            StatusText = Loc.Instance.T("status.ready");
        }
    }

    public async Task RemoveServiceAsync()
    {
        var confirmed = ConfirmAsync == null || await ConfirmAsync(
            Loc.Instance.T("dlg.confirm"),
            Loc.Instance.T("dash.action.remove"),
            Loc.Instance.T("dlg.yes"), Loc.Instance.T("dlg.no"));
        if (!confirmed) return;
        IsBusy = true;
        try
        {
            await Task.Run(() => ZapretService.RemoveAll());
            ToastService.Success(Loc.Instance["toast.removed"]);
        }
        finally { IsBusy = false; }
        RefreshStatus();
    }

    // ---------- updates ----------

    public async Task CheckUpdatesAsync(bool manual)
    {
        try
        {
            if (!Paths.IsInstalled && !manual) return;
            var (found, remote, local) = await ZapretUpdater.CheckForUpdateAsync();
            RemoteVersion = remote;
            UpdateAvailable = found;
            OnPropertyChanged(nameof(UpdateBannerText));
            if (manual)
            {
                StartupBanner = found
                    ? Loc.Instance.T("dash.updateBanner", remote, local)
                    : Loc.Instance.T("dash.noUpdates", local);
                StartupBannerVisible = true;
            }
            if (found && !manual)
                await PromptUpdateAsync(remote, local);
        }
        catch (Exception ex) { Logger.Error("update.check", ex); }
    }

    public string UpdateBannerText => Loc.Instance.T("dash.updateBanner", RemoteVersion, LocalVersion);

    public async Task PromptUpdateAsync(string remote, string local)
    {
        if (ConfirmAsync == null) return;
        var yes = await ConfirmAsync(
            Loc.Instance.T("upd.title"),
            Loc.Instance.T("upd.text", remote, local),
            Loc.Instance.T("upd.yes"), Loc.Instance.T("upd.later"));
        if (yes)
            await PerformUpdateAsync();
    }

    public async Task PerformUpdateAsync()
    {
        IsBusy = true;
        TestStatusText = "";
        try
        {
            var dlg = new TaskProgressDialog(Loc.Instance.T("upd.progress", RemoteVersion));
            dlg.Show(); // non-blocking progress window
            var progress = new Progress<UpdateProgress>(p =>
            {
                dlg.Update(p.Phase, p.Percent);
                StatusText = p.Phase;
            });
            try
            {
                await Task.Run(async () => await ZapretUpdater.PerformUpdateAsync(RemoteVersion, progress));
                dlg.Finish(Loc.Instance.T("upd.done", RemoteVersion));
                StartupBanner = Loc.Instance.T("upd.done", RemoteVersion);
                StartupBannerVisible = true;
            }
            catch (Exception ex)
            {
                dlg.Finish(Loc.Instance.T("upd.failed", ex.Message));
            }
            finally { dlg.AllowClose(); }
            UpdateAvailable = false;
            RefreshStatus();
            if (AppSettings.Current.DiagnosticsOnStartup)
                await RunDiagnosticsAsync(verbose: false);
        }
        finally { IsBusy = false; StatusText = Loc.Instance.T("status.ready"); }
    }

    public async Task CheckHostsAsync()
    {
        IsBusy = true;
        try
        {
            var st = await ZapretUpdater.CheckHostsAsync();
            StartupBanner = st switch
            {
                ZapretUpdater.HostsStatus.Fresh => "hosts: OK (up to date)",
                ZapretUpdater.HostsStatus.Stale => "hosts: stale entries detected (YouTube)",
                _ => "hosts: could not verify",
            };
            StartupBannerVisible = true;
            Logger.Info("hosts.check", StartupBanner);
        }
        finally { IsBusy = false; }
    }

    // ---------- diagnostics ----------

    public async Task RunDiagnosticsAsync(bool verbose)
    {
        IsDiagRunning = true;
        try
        {
            var result = await Task.Run(() => DiagnosticsEngine.Run());
            DiagResult = result;
            if (verbose)
            {
                StartupBanner = DiagSummaryText;
                StartupBannerVisible = true;
            }
        }
        finally { IsDiagRunning = false; }
    }

    public async Task FixConflictsAsync()
    {
        var conflicts = await Task.Run(() => ZapretService.FindConflictingServices());
        if (conflicts.Count == 0) return;
        var ok = ConfirmAsync != null && await ConfirmAsync(
            Loc.Instance.T("dlg.confirm"),
            string.Join(", ", conflicts),
            Loc.Instance.T("dlg.yes"), Loc.Instance.T("dlg.no"));
        if (!ok) return;
        await Task.Run(() => ZapretService.RemoveServices(conflicts));
        await RunDiagnosticsAsync(verbose: false);
    }

    // ---------- strategies ----------

    private void ApplyGameFilter()
    {
        if (!GameFilterSettings.IsValidPortList(GfTcp) || !GameFilterSettings.IsValidPortList(GfUdp))
        {
            StartupBanner = "Invalid port range (use e.g. 1024-65535)";
            StartupBannerVisible = true;
            return;
        }
        GameFilter.Tcp = GfTcp;
        GameFilter.Udp = GfUdp;
        GameFilter.Save(Paths.InstallDir);
        LoadStrategies();
        StartupBanner = Loc.Instance.T("str.gameFilter.applied");
        StartupBannerVisible = true;
        Logger.Ok("gamefilter", $"mode={GameFilter.Mode} tcp={GfTcp} udp={GfUdp}");
    }

    private void ApplyYtWs()
    {
        YtWs.Save(Paths.InstallDir);
        LoadStrategies();
        StartupBanner = Loc.Instance.T("str.ytws.applied");
        StartupBannerVisible = true;
        Logger.Ok("ytws", $"mode={YtWs.Mode}");
    }

    public async Task InstallSelectedStrategyAsync()
    {
        if (SelectedStrategy == null) return;
        await InstallServiceAsync(SelectedStrategy.FileName);
    }

    private void CopyArgs()
    {
        if (SelectedStrategy == null) return;
        try { Clipboard.SetText(SelectedStrategy.BuiltArgs); } catch { }
    }

    // ---------- tests ----------

    public async Task RunTestsAsync()
    {
        if (IsTesting) return;

        if (TestKind != TestKind.DiagnosticsOnly)
        {
            var confirmed = ConfirmAsync == null || await ConfirmAsync(
                Loc.Instance.T("dlg.confirm"),
                Loc.Instance.T("tests.confirmService"),
                Loc.Instance.T("dlg.yes"), Loc.Instance.T("dlg.no"));
            if (!confirmed) return;
        }

        // persist selection
        AppSettings.Current.SelectedStrategies = StrategyChecks.Where(c => c.IsChecked).Select(c => c.Name).ToList();
        AppSettings.Current.LastTestMode = TestKind.ToString();
        AppSettings.Current.Save();

        IsTesting = true;
        _testCts = new CancellationTokenSource();
        Analytics.Clear();
        Details.Clear();
        TestProgress = 0;
        try
        {
            var selected = StrategyChecks.Where(c => c.IsChecked).Select(c => c.Name).ToList();
            var progress = new Progress<TestProgress>(p =>
            {
                TestProgress = p.Percent;
                TestStatusText = p.Message;
                if (p.Analytics != null)
                {
                    Analytics.Clear();
                    foreach (var a in p.Analytics) Analytics.Add(a);
                }
            });
            var started = DateTime.Now;
            TestStatusText = Loc.Instance.T("status.busy");
            var report = await Task.Run(async () =>
                await TestEngine.RunAsync(TestKind, TestScope, selected, _testCts.Token, progress));
            LastReport = report;
            foreach (var a in report.Analytics) Analytics.Add(a);
            TestProgress = 100;
            TestStatusText = report.Cancelled
                ? Loc.Instance.T("tests.cancelled")
                : Loc.Instance.T("tests.finished", report.DurationText);
            LoadHistoryList();
            Logger.Ok("tests", $"{TestStatusText}; best={report.BestStrategy}");
        }
        catch (OperationCanceledException)
        {
            TestStatusText = Loc.Instance.T("tests.cancelled");
            ToastService.Success(Loc.Instance["tests.cancelled"] + " — " + Loc.Instance["tests.restoreDone"]);
            await RefreshStatusSafeAsync();
            LoadHistoryList();
        }
        catch (Exception ex)
        {
            TestStatusText = ex.Message;
            Logger.Error("tests.run", ex);
        }
        finally
        {
            IsTesting = false;
            _testCts?.Dispose();
            _testCts = null;
        }
    }

    public void LoadHistoryList()
    {
        History = new ObservableCollection<TestHistoryEntry>(TestEngine.LoadHistory().OrderByDescending(h => h.Started));
    }

    // ---------- backups / settings ----------

    public void LoadBackups()
    {
        Backups = new ObservableCollection<BackupItem>(
            ZapretUpdater.ListBackups().Select(b => new BackupItem { Path = b.path, Time = b.time, Size = b.size }));
    }

    private void RestoreSelectedBackup()
    {
        if (SelectedBackup == null) return;
        var ok = ZapretUpdater.RestoreBackup(SelectedBackup.Path);
        StartupBanner = ok ? "Backup restored" : "Restore failed (see logs)";
        StartupBannerVisible = true;
        RefreshStatus();
        ToastService.Show(ok ? Loc.Instance.T("toast.backupRestored", SelectedBackup.Name) : "Restore failed (see logs)",
            ok ? ToastKind.Success : ToastKind.Error);
    }

    public void SaveInstallDir()
    {
        var s = AppSettings.Current;
        if (!string.Equals(s.InstallDir, InstallDir, StringComparison.OrdinalIgnoreCase))
        {
            s.InstallDir = InstallDir;
            s.Save();
            Logger.Info("settings", $"install dir → {InstallDir}");
            RefreshStatus();
        }
    }

    public void ApplyAutostartSetting(bool enabled)
    {
        AppSettings.Current.AutoStart = enabled;
        AppSettings.Current.Save();
        bool ok = WinAdmin.SetAutostart(enabled);
        Logger.Ok("settings", $"autostart {(enabled ? "enabled" : "disabled")}: {(ok ? "ok" : "failed")}");
        ToastService.Show(ok ? Loc.Instance[enabled ? "toast.autostartOn" : "toast.autostartOff"]
                             : Loc.Instance.T("toast.startFailed", "schtasks"),
            ok ? ToastKind.Success : ToastKind.Error);
    }
}
