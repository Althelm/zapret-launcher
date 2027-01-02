using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ZapretLauncher.Core;

public enum TestKind { Full, Standard, Dpi, DiagnosticsOnly }
public enum TestScope { All, Selected, Current }

public class TestProgress
{
    public string Message { get; set; } = "";
    public int Percent { get; set; }
    public string? Config { get; set; }
    /// <summary>Live analytics snapshot (rows rebuilt after each finished strategy).</summary>
    public List<TestAnalyticsRow>? Analytics { get; set; }
}

public class TestDetailRow
{
    public string Config { get; set; } = "";
    public string Target { get; set; } = "";
    public string Protocol { get; set; } = "";
    public string Code { get; set; } = "";
    public string Up { get; set; } = "";
    public string Down { get; set; } = "";
    public string Time { get; set; } = "";
    public string Status { get; set; } = "";
    public string Kind { get; set; } = "ok"; // ok | warn | err | info
}

public class TestAnalyticsRow
{
    public string Config { get; set; } = "";
    public int Ok { get; set; }
    public int Err { get; set; }
    public int Unsup { get; set; }
    public int PingOk { get; set; }
    public int PingFail { get; set; }
    public int Fail { get; set; }
    public int Blocked { get; set; }
    public bool HasStandard { get; set; }
    public bool HasDpi { get; set; }
    public bool IsBest { get; set; }
    public int Score => Ok;
    public string Star => IsBest ? "★" : "";
}

public class TestHistoryEntry
{
    public DateTime Started { get; set; }
    public string Mode { get; set; } = "";
    public int ConfigCount { get; set; }
    public int TargetCount { get; set; }
    public string BestStrategy { get; set; } = "";
    public double DurationSec { get; set; }
    public string ReportPath { get; set; } = "";

    public string StartedText => Started.ToString("dd.MM.yyyy HH:mm");
    public string CountsText => $"{ConfigCount} / {TargetCount}";
    public string DurationText => TimeSpan.FromSeconds(DurationSec).ToString(@"mm\:ss");
}

public class TestReport
{
    public DateTime Started { get; set; }
    public DateTime Finished { get; set; }
    public TestKind Mode { get; set; }
    public int TargetCount { get; set; }
    public int ConfigCount { get; set; }
    public string BestStrategy { get; set; } = "";
    public List<TestAnalyticsRow> Analytics { get; set; } = new();
    public List<TestDetailRow> Details { get; set; } = new();
    public DiagnosticsResult? Diagnostics { get; set; }
    public string ReportPath { get; set; } = "";
    public string ZapretVersion { get; set; } = "";
    public bool Cancelled { get; set; }
    public string DurationText => (Finished - Started).ToString(@"mm\:ss");
}

/// <summary>
/// Native C# port of utils/test zapret.ps1: Standard (HTTP/TLS1.2/TLS1.3 + ping per target)
/// and DPI TCP 16-20 suites, run per strategy with a hidden winws2.exe instance.
/// The service and ipset state are managed automatically and always restored (finally).
/// </summary>
public static class TestEngine
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    static TestEngine() { Http.DefaultRequestHeaders.UserAgent.ParseAdd("ZapretLauncher/1.0"); }

    private sealed class TestTarget
    {
        public string Name = "";
        public string? Url;
        public string? PingTarget;
    }

    private sealed class DpiTarget
    {
        public string Id = "";
        public string Provider = "";
        public string Country = "";
        public string Host = "";
    }

    private static List<TestTarget> LoadTargets(string installDir)
    {
        var list = new List<TestTarget>();
        try
        {
            var f = Path.Combine(installDir, "utils", "targets.txt");
            if (!File.Exists(f))
            {
                // built-in fallback identical to upstream
                list.Add(new TestTarget { Name = "DiscordMain", Url = "https://discord.com" });
                list.Add(new TestTarget { Name = "DiscordGateway", Url = "https://gateway.discord.gg" });
                list.Add(new TestTarget { Name = "DiscordCDN", Url = "https://cdn.discordapp.com" });
                list.Add(new TestTarget { Name = "YouTubeWeb", Url = "https://www.youtube.com" });
                list.Add(new TestTarget { Name = "YouTubeShort", Url = "https://youtu.be" });
                list.Add(new TestTarget { Name = "GoogleMain", Url = "https://www.google.com" });
                list.Add(new TestTarget { Name = "CloudflareDNS1111", PingTarget = "1.1.1.1" });
                return list;
            }
            foreach (var line in File.ReadLines(f))
            {
                var m = Regex.Match(line.Trim(), @"^([A-Za-z0-9_]+)\s*=\s*""(.+)""\s*$");
                if (!m.Success) continue;
                var name = m.Groups[1].Value;
                var value = m.Groups[2].Value.Trim();
                if (value.StartsWith("PING:", StringComparison.OrdinalIgnoreCase))
                {
                    list.Add(new TestTarget { Name = name, PingTarget = value[5..].Trim() });
                }
                else
                {
                    var pingTarget = Regex.Replace(value, @"^https?://", "");
                    pingTarget = Regex.Replace(pingTarget, @"/.*$", "");
                    list.Add(new TestTarget { Name = name, Url = value, PingTarget = pingTarget });
                }
            }
        }
        catch (Exception ex) { Logger.Error("tests.targets", ex); }
        return list;
    }

    private static List<DpiTarget>? _dpiSuiteCache;

    private static async Task<List<DpiTarget>> GetDpiSuiteAsync(int timeoutSec, CancellationToken ct)
    {
        if (_dpiSuiteCache != null && _dpiSuiteCache.Count > 0) return _dpiSuiteCache;
        var list = new List<DpiTarget>();
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(timeoutSec + 2));
            var json = await Http.GetStringAsync("https://hyperion-cs.github.io/dpi-checkers/ru/tcp-16-20/suite.v2.json", cts.Token);
            using var doc = JsonDocument.Parse(json);
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                list.Add(new DpiTarget
                {
                    Id = el.TryGetProperty("id", out var id) ? id.GetString() ?? "" : "",
                    Provider = el.TryGetProperty("provider", out var pr) ? pr.GetString() ?? "" : "",
                    Country = el.TryGetProperty("country", out var co) ? co.GetString() ?? "" : "",
                    Host = el.TryGetProperty("host", out var ho) ? ho.GetString() ?? "" : "",
                });
            }
        }
        catch (Exception ex)
        {
            Logger.Warn("tests.dpi", $"suite fetch failed: {ex.Message}");
        }
        if (list.Count == 0)
        {
            list.Add(new DpiTarget { Id = "CF-HTTP", Provider = "Cloudflare", Country = "🌐", Host = "www.cloudflare.com" });
        }
        _dpiSuiteCache = list;
        return list;
    }

    private static string? _curlVersionCache;
    public static string CurlVersion
    {
        get
        {
            if (_curlVersionCache != null) return _curlVersionCache;
            try
            {
                var r = ProcessRunner.Run("curl.exe", "--version");
                var line = r.StdOut.Split('\n').FirstOrDefault() ?? "";
                var m = Regex.Match(line, @"^curl\s+(.+)$");
                _curlVersionCache = m.Success ? m.Groups[1].Value.Trim() : (r.Ok ? line.Trim() : "");
            }
            catch { _curlVersionCache = ""; }
            return _curlVersionCache;
        }
    }

    public static bool CurlAvailable => !string.IsNullOrEmpty(CurlVersion);

    private static string WindowsVersionText()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"Software\Microsoft\Windows NT\CurrentVersion");
            var name = key?.GetValue("ProductName") as string ?? "Windows";
            var disp = key?.GetValue("DisplayVersion") as string ?? "";
            var build = key?.GetValue("CurrentBuildNumber") as string ?? "";
            return $"{name} {disp} (build {build})".Trim();
        }
        catch { return Environment.OSVersion.VersionString; }
    }

    // ---- individual checks ----

    private enum StdStatus { Ok, Ssl, Unsup, Error }

    private static async Task<(StdStatus status, string code)> RunStandardCurl(string url, string[] extraArgs, int timeoutSec, CancellationToken ct)
    {
        int connectTimeout = Math.Min(2, timeoutSec);
        var args = $"-q --noproxy * -I -s -m {timeoutSec} --connect-timeout {connectTimeout} " +
                   "-o NUL -w \"%{http_code}\" --show-error " +
                   string.Join(" ", extraArgs) + $" \"{url}\"";
        int timeoutMs = (timeoutSec * 3 + 5) * 1000;
        var r = await ProcessRunner.RunAsync("curl.exe", args, null, timeoutMs, ct);
        var stderr = r.StdErr;
        var code = r.StdOut.Trim();

        if (Regex.IsMatch(stderr, @"Could not resolve host|certificate|SSL certificate problem|self[- ]?signed|certificate verify failed|unable to get local issuer certificate", RegexOptions.IgnoreCase))
            return (StdStatus.Ssl, code);
        if (r.ExitCode == 35 || Regex.IsMatch(stderr, @"does not support|not supported|unsupported protocol|TLS.*not supported|Unrecognized option|Unknown option|unsupported option|unsupported feature|schannel", RegexOptions.IgnoreCase))
            return (StdStatus.Unsup, code);
        if (r.ExitCode == 0) return (StdStatus.Ok, code);
        return (StdStatus.Error, code);
    }

    private enum DpiStatus { Ok, Fail, Unsup, Blocked }

    private static async Task<(DpiStatus status, string code, string up, string down, string time)> RunDpiCurl(
        string host, string[] extraArgs, string payloadFile, int rangeBytes, int timeoutSec, CancellationToken ct)
    {
        var rangeSpec = $"0-{rangeBytes - 1}";
        var args = $"-q --noproxy * --range {rangeSpec} -m {timeoutSec} " +
                   $"--connect-timeout {Math.Min(3, timeoutSec)} " +
                   "-w \"%{http_code} %{size_upload} %{size_download} %{time_total}\" " +
                   "-o NUL -X POST --data-binary @\"" + payloadFile + "\" -s " +
                   string.Join(" ", extraArgs) + $" https://{host}";
        int timeoutMs = (timeoutSec * 3 + 5) * 1000;
        var r = await ProcessRunner.RunAsync("curl.exe", args, null, timeoutMs, ct);
        var text = r.StdOut.Trim();

        string code = "NA", up = "0", down = "0", time = "-1";
        var m = Regex.Match(text, @"^(?<code>\d{3})\s+(?<up>\d+)\s+(?<down>\d+)\s+(?<time>[\d\.]+)$");
        if (m.Success)
        {
            code = m.Groups["code"].Value;
            up = m.Groups["up"].Value;
            down = m.Groups["down"].Value;
            time = m.Groups["time"].Value;
        }
        else if (r.ExitCode == 35 || Regex.IsMatch(text + " " + r.StdErr, @"not supported|does not support|unsupported protocol|TLS.not supported|Unrecognized option|Unknown option|unsupported option|unsupported feature|schannel|SSL", RegexOptions.IgnoreCase))
        {
            code = "UNSUP";
        }
        else if (text.Length > 0)
        {
            code = "ERR";
        }

        var status = DpiStatus.Ok;
        if (code == "UNSUP") status = DpiStatus.Unsup;
        else if (r.ExitCode != 0 || code == "ERR" || code == "NA") status = DpiStatus.Fail;

        long upBytes = long.TryParse(up, out var ub) ? ub : 0;
        long downBytes = long.TryParse(down, out var db) ? db : 0;
        double timeSec = double.TryParse(time, System.Globalization.CultureInfo.InvariantCulture, out var tt) ? tt : -1;
        if (upBytes > 0 && downBytes == 0 && timeSec >= timeoutSec && r.ExitCode != 0)
            status = DpiStatus.Blocked;

        return (status, code, up, down, time);
    }

    private static async Task<string> PingAsync(string host, CancellationToken ct)
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(host, 1000);
            if (reply.Status == IPStatus.Success) return $"{reply.RoundtripTime} ms";
            return "Timeout";
        }
        catch { return "Timeout"; }
    }

    // ---- main runner ----

    public static async Task<TestReport> RunAsync(
        TestKind kind, TestScope scope, List<string> selectedStrategies,
        CancellationToken ct, IProgress<TestProgress>? progress)
    {
        var rep = new TestReport { Started = DateTime.Now, Mode = kind };
        var p = progress ?? new Progress<TestProgress>(_ => { });
        var installDir = Paths.InstallDir;
        rep.ZapretVersion = VersionHelper.LocalVersion(installDir);

        if (kind == TestKind.DiagnosticsOnly)
        {
            p.Report(new TestProgress { Message = "diag", Percent = 10 });
            rep.Diagnostics = await Task.Run(() => DiagnosticsEngine.Run(ct), ct);
            rep.Finished = DateTime.Now;
            WriteReport(rep, installDir, 0, 0);
            SaveHistory(rep);
            return rep;
        }

        if (!CurlAvailable)
            throw new InvalidOperationException(Loc.Instance["tests.needCurl"]);

        var targets = LoadTargets(installDir);
        rep.TargetCount = targets.Count;

        // config list by scope
        var allFiles = StrategyCatalog.ListStrategyFiles(installDir);
        List<string> configs;
        switch (scope)
        {
            case TestScope.Selected:
                configs = allFiles.Where(f => selectedStrategies.Contains(
                    Path.GetFileNameWithoutExtension(f), StringComparer.OrdinalIgnoreCase)).ToList();
                break;
            case TestScope.Current:
                var cur = ZapretService.ReadRegistryStrategy();
                configs = allFiles.Where(f => Path.GetFileNameWithoutExtension(f)
                    .Equals(cur, StringComparison.OrdinalIgnoreCase)).ToList();
                break;
            default:
                configs = allFiles;
                break;
        }
        rep.ConfigCount = configs.Count;
        if (configs.Count == 0)
            throw new InvalidOperationException("no strategies matched the selected scope");

        // DPI suite + payload
        List<DpiTarget> dpiTargets = new();
        string payloadFile = "";
        if (kind == TestKind.Full || kind == TestKind.Dpi)
        {
            dpiTargets = await GetDpiSuiteAsync(AppSettings.Current.TestDpiTimeout, ct);
            payloadFile = Path.Combine(Paths.TempDir, "zapret-payload.bin");
            var payload = new byte[65536];
            System.Security.Cryptography.RandomNumberGenerator.Fill(payload);
            await File.WriteAllBytesAsync(payloadFile, payload, ct);
        }

        // upstream test script parity: it NEVER deletes the service (that would leave the
        // WinDivert driver "marked for deletion" and every later winws2 start would fail).
        // It only stops running instances and restores them afterwards.
        var serviceWasRunning = ZapretService.Query().State == "running";
        var strategy = ZapretService.ReadRegistryStrategy();

        IpsetSwitch.BeginTestMode(installDir);
        try
        {
            if (serviceWasRunning) { try { ZapretService.Stop(); } catch { } }
            ProcessRunner.KillWinws();

            int done = 0;
            foreach (var cfg in configs)
            {
                ct.ThrowIfCancellationRequested();
                var cfgName = Path.GetFileNameWithoutExtension(cfg);
                p.Report(new TestProgress
                {
                    Message = Loc.Instance.T("tests.running", cfgName, done + 1, configs.Count),
                    Percent = done * 100 / Math.Max(1, configs.Count),
                    Config = cfgName,
                });

                Process? proc = null;
                try
                {
                    // upstream parity: the config bat itself is launched via cmd /c with the
                    // install dir as CWD — it sets %BIN%/%LISTS%/%LUA% and cd's into bin/,
                    // exactly like test zapret.ps1 does. Launching winws2.exe directly with
                    // substituted args misses those steps and breaks some strategies.
                    var psi = new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = $"/c \"{Path.Combine(installDir, cfg)}\"",
                        WorkingDirectory = installDir,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        WindowStyle = ProcessWindowStyle.Hidden,
                    };
                    proc = Process.Start(psi);
                    if (!WaitReady(5000))
                    {
                        Logger.Warn("tests", $"strategy {cfgName}: winws2 did not start");
                        continue;
                    }

                    if (kind == TestKind.Full || kind == TestKind.Standard)
                        await RunStandardSuite(rep, cfgName, targets, ct);

                    if (kind == TestKind.Full || kind == TestKind.Dpi)
                        await RunDpiSuite(rep, cfgName, dpiTargets, payloadFile, ct);

                    // live analytics: rows rebuilt after every finished strategy
                    ct.ThrowIfCancellationRequested();
                    BuildAnalytics(rep);
                    p.Report(new TestProgress
                    {
                        Message = Loc.Instance.T("tests.running", cfgName, done + 1, configs.Count),
                        Percent = (done + 1) * 100 / Math.Max(1, configs.Count),
                        Config = cfgName,
                        Analytics = rep.Analytics.ToList(),
                    });
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    Logger.Error("tests.cfg", $"{cfgName}: {ex.Message}");
                }
                finally
                {
                    try { if (proc != null && !proc.HasExited) proc.Kill(true); } catch { }
                    ProcessRunner.KillWinws();
                }
                done++;
            }

            // Analytics
            BuildAnalytics(rep);
            rep.Finished = DateTime.Now;
            WriteReport(rep, installDir, configs.Count, targets.Count);
            SaveHistory(rep);
            return rep;
        }
        finally
        {
            ProcessRunner.KillWinws();
            IpsetSwitch.EndTestMode(installDir);
            if (serviceWasRunning)
            {
                try
                {
                    var bat = strategy + ".bat";
                    if (!string.IsNullOrEmpty(strategy) && File.Exists(Path.Combine(installDir, bat)))
                        ZapretService.Install(bat);
                    else
                    {
                        var first = StrategyCatalog.ListStrategyFiles(installDir).FirstOrDefault();
                        if (first != null) ZapretService.Install(first);
                    }
                }
                catch (Exception ex) { Logger.Error("tests.restore", ex); }
            }
            try { if (File.Exists(payloadFile)) File.Delete(payloadFile); } catch { }
        }
    }

    /// <summary>Waits for the winws2 process to appear (mirrors Wait-WinwsReady: full 5 s poll).</summary>
    private static bool WaitReady(int ms)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms)
        {
            var running = false;
            foreach (var name in new[] { "winws2", "winws" })
            {
                try { if (Process.GetProcessesByName(name).Length > 0) { running = true; break; } }
                catch { }
            }
            if (running)
            {
                // small settle delay like upstream (Start-Sleep 300ms after detection)
                Thread.Sleep(300);
                return true;
            }
            Thread.Sleep(200);
        }
        return false;
    }

    private static async Task RunStandardSuite(TestReport rep, string cfgName, List<TestTarget> targets, CancellationToken ct)
    {
        int timeout = AppSettings.Current.TestCurlTimeout;
        int maxParallel = Math.Max(1, AppSettings.Current.TestMaxParallel);
        using var gate = new SemaphoreSlim(maxParallel);

        var tasks = targets.Select(async t =>
        {
            await gate.WaitAsync(ct);
            try
            {
                if (t.Url != null)
                {
                    var tests = new (string label, string[] args)[]
                    {
                        ("HTTP", new[] { "--http1.1" }),
                        ("TLS1.2", new[] { "--tlsv1.2", "--tls-max", "1.2" }),
                        ("TLS1.3", new[] { "--tlsv1.3", "--tls-max", "1.3" }),
                    };
                    foreach (var (label, extra) in tests)
                    {
                        var (status, code) = await RunStandardCurl(t.Url, extra, timeout, ct);
                        var kind = status switch
                        {
                            StdStatus.Ok => "ok",
                            StdStatus.Unsup => "warn",
                            _ => "err",
                        };
                        var st = status switch
                        {
                            StdStatus.Ok => "OK",
                            StdStatus.Ssl => "SSL",
                            StdStatus.Unsup => "UNSUP",
                            _ => "ERROR",
                        };
                        lock (rep.Details) rep.Details.Add(new TestDetailRow
                        {
                            Config = cfgName, Target = t.Name, Protocol = label,
                            Code = code, Status = st, Kind = kind,
                        });
                    }
                }
                if (t.PingTarget != null)
                {
                    var ping = await PingAsync(t.PingTarget, ct);
                    lock (rep.Details) rep.Details.Add(new TestDetailRow
                    {
                        Config = cfgName, Target = t.Name, Protocol = "PING",
                        Status = ping, Kind = ping == "Timeout" ? "err" : "ok",
                    });
                }
            }
            finally { gate.Release(); }
        }).ToList();
        await Task.WhenAll(tasks);
    }

    private static async Task RunDpiSuite(TestReport rep, string cfgName, List<DpiTarget> dpiTargets,
        string payloadFile, CancellationToken ct)
    {
        int timeout = AppSettings.Current.TestDpiTimeout;
        int range = 65536;
        int maxParallel = Math.Max(1, AppSettings.Current.TestMaxParallel);
        using var gate = new SemaphoreSlim(maxParallel);

        var tests = new (string label, string[] args)[]
        {
            ("HTTP", new[] { "--http1.1" }),
            ("TLS1.2", new[] { "--tlsv1.2", "--tls-max", "1.2" }),
            ("TLS1.3", new[] { "--tlsv1.3", "--tls-max", "1.3" }),
        };

        var tasks = dpiTargets.Select(async t =>
        {
            await gate.WaitAsync(ct);
            try
            {
                foreach (var (label, extra) in tests)
                {
                    var (status, code, up, down, time) = await RunDpiCurl(t.Host, extra, payloadFile, range, timeout, ct);
                    var st = status switch
                    {
                        DpiStatus.Ok => "OK",
                        DpiStatus.Unsup => "UNSUPPORTED",
                        DpiStatus.Fail => "FAIL",
                        DpiStatus.Blocked => "LIKELY_BLOCKED",
                        _ => "FAIL",
                    };
                    var kind = status switch
                    {
                        DpiStatus.Ok => "ok",
                        DpiStatus.Unsup => "warn",
                        DpiStatus.Blocked => "warn",
                        _ => "err",
                    };
                    lock (rep.Details) rep.Details.Add(new TestDetailRow
                    {
                        Config = cfgName, Target = $"{t.Country} {t.Provider}", Protocol = label,
                        Code = code, Up = FormatKB(up), Down = FormatKB(down),
                        Time = time, Status = st, Kind = kind,
                    });
                }
            }
            finally { gate.Release(); }
        }).ToList();
        await Task.WhenAll(tasks);
    }

    private static string FormatKB(string bytes)
    {
        if (!long.TryParse(bytes, out var b)) return bytes;
        return (b / 1024.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " KB";
    }

    private static void BuildAnalytics(TestReport rep)
    {
        var map = new Dictionary<string, TestAnalyticsRow>();
        foreach (var d in rep.Details)
        {
            if (!map.TryGetValue(d.Config, out var row))
                row = map[d.Config] = new TestAnalyticsRow { Config = d.Config };

            if (d.Protocol == "PING")
            {
                if (d.Status != "Timeout") row.PingOk++;
                else row.PingFail++;
                continue;
            }
            bool standard = d.Protocol is "HTTP" or "TLS1.2" or "TLS1.3";
            if (standard)
            {
                row.HasStandard = true;
                switch (d.Status)
                {
                    case "OK": row.Ok++; break;
                    case "UNSUP": row.Unsup++; break;
                    default: row.Err++; break;
                }
            }
            else
            {
                row.HasDpi = true;
                switch (d.Status)
                {
                    case "OK": row.Ok++; break;
                    case "UNSUPPORTED": row.Unsup++; break;
                    case "LIKELY_BLOCKED": row.Blocked++; break;
                    default: row.Fail++; break;
                }
            }
        }

        // keep test order: by config list order in details
        var order = rep.Details.Select(d => d.Config).Distinct().ToList();
        rep.Analytics = order.Select(c => map[c]).ToList();

        // best strategy: max OK, tie-break by PingOK (upstream logic)
        TestAnalyticsRow? best = null;
        foreach (var row in rep.Analytics)
        {
            if (best == null || row.Ok > best.Ok || (row.Ok == best.Ok && row.PingOk > best.PingOk))
                best = row;
        }
        if (best != null)
        {
            best.IsBest = true;
            rep.BestStrategy = best.Config;
        }
    }

    private static void WriteReport(TestReport rep, string installDir, int configCount, int targetCount)
    {
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Zapret Launcher test report ({Loc.Instance.T("app.name")})");
            sb.AppendLine($"Zapret     : {(string.IsNullOrEmpty(rep.ZapretVersion) ? "unknown" : rep.ZapretVersion)}");
            sb.AppendLine($"Started    : {rep.Started:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Finished   : {rep.Finished:HH:mm:ss}");
            sb.AppendLine($"Test type  : {rep.Mode}");
            sb.AppendLine($"Configs    : {configCount}");
            sb.AppendLine($"Targets    : {targetCount}");
            sb.AppendLine($"Windows    : {WindowsVersionText()}");
            sb.AppendLine($"curl       : {CurlVersion}");
            sb.AppendLine();

            if (rep.Diagnostics != null)
            {
                sb.AppendLine("=== DIAGNOSTICS ===");
                foreach (var item in rep.Diagnostics.Items)
                    sb.AppendLine($"[{item.Severity}] {(Loc.Instance.Lang == "ru" ? item.TextRu : item.TextEn)}");
                sb.AppendLine();
            }

            foreach (var g in rep.Details.GroupBy(d => d.Config))
            {
                sb.AppendLine($"=== {g.Key} ===");
                foreach (var d in g)
                    sb.AppendLine($"  {d.Target,-24} {d.Protocol,-8} code={d.Code,-4} up={d.Up,-10} down={d.Down,-10} time={d.Time,-6} {d.Status}");
                sb.AppendLine();
            }

            sb.AppendLine("=== ANALYTICS ===");
            foreach (var a in rep.Analytics)
            {
                var parts = new List<string>();
                if (a.HasStandard)
                    parts.Add($"HTTP OK: {a.Ok,3}, ERR: {a.Err,3}, UNSUP: {a.Unsup,3}, Ping OK: {a.PingOk,3}, PingFail: {a.PingFail,3}");
                if (a.HasDpi)
                    parts.Add($"DPI OK: {a.Ok,3}, FAIL: {a.Fail,3}, UNSUP: {a.Unsup,3}, BLOCKED: {a.Blocked,3}");
                sb.AppendLine($"{a.Config} : {string.Join(" | ", parts)}{(a.IsBest ? "  <-- BEST" : "")}");
            }
            sb.AppendLine();
            sb.AppendLine($"Best strategy: {(string.IsNullOrEmpty(rep.BestStrategy) ? "-" : rep.BestStrategy)}");

            Directory.CreateDirectory(Paths.TestsDir);
            var path = Path.Combine(Paths.TestsDir, $"test_results_{rep.Started:yyyyMMdd_HHmmss}.txt");
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            rep.ReportPath = path;
        }
        catch (Exception ex)
        {
            Logger.Error("tests.report", ex);
        }
    }

    private static void SaveHistory(TestReport rep)
    {
        try
        {
            var list = LoadHistory();
            list.Add(new TestHistoryEntry
            {
                Started = rep.Started,
                Mode = rep.Mode.ToString(),
                ConfigCount = rep.ConfigCount,
                TargetCount = rep.TargetCount,
                BestStrategy = rep.BestStrategy,
                DurationSec = (rep.Finished - rep.Started).TotalSeconds,
                ReportPath = rep.ReportPath,
            });
            if (list.Count > 50) list.RemoveRange(0, list.Count - 50);
            var json = JsonSerializer.Serialize(list,
                new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            File.WriteAllText(Paths.TestHistoryFile, json);
        }
        catch (Exception ex) { Logger.Error("tests.history", ex); }
    }

    public static List<TestHistoryEntry> LoadHistory()
    {
        try
        {
            if (File.Exists(Paths.TestHistoryFile))
            {
                var json = File.ReadAllText(Paths.TestHistoryFile);
                var list = JsonSerializer.Deserialize<List<TestHistoryEntry>>(json);
                if (list != null) return list;
            }
        }
        catch { }
        return new List<TestHistoryEntry>();
    }
}
