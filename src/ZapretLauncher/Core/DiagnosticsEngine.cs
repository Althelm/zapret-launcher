using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace ZapretLauncher.Core;

public enum DiagSeverity { Ok, Info, Warn, Error }

public class DiagnosticItem
{
    public DiagSeverity Severity { get; set; }
    public string TextRu { get; set; } = "";
    public string TextEn { get; set; } = "";
    public string Detail { get; set; } = "";
    /// <summary>Optional fix action id: conflicts | timestamps | divert | discord.</summary>
    public string? Fix { get; set; }

    public string Text => Loc.Instance.Lang == "en" ? TextEn : TextRu;
}

public class DiagnosticsResult
{
    public List<DiagnosticItem> Items { get; set; } = new();
    public int Errors => Items.Count(i => i.Severity == DiagSeverity.Error);
    public int Warnings => Items.Count(i => i.Severity == DiagSeverity.Warn);
    public int Passed => Items.Count(i => i.Severity == DiagSeverity.Ok);
    public DateTime Started { get; set; } = DateTime.Now;
}

public delegate void AddDiagnostic(DiagSeverity sev, string ru, string en, string detail, string? fix);

/// <summary>
/// Native C# port of the service.bat diagnostics section (menu 12):
/// BFE, proxy, TCP timestamps, conflicting AV/VPN software, Cyrillic paths,
/// OneDrive, sys files, VPN services, DoH, hosts entries, WinDivert conflicts.
/// </summary>
public static class DiagnosticsEngine
{
    public static DiagnosticsResult Run(CancellationToken ct = default)
    {
        var res = new DiagnosticsResult();
        void Add(DiagSeverity sev, string ru, string en, string detail = "", string? fix = null)
            => res.Items.Add(new DiagnosticItem { Severity = sev, TextRu = ru, TextEn = en, Detail = detail, Fix = fix });

        // 1. Base Filtering Engine (required by WinDivert)
        try
        {
            var r = ProcessRunner.Run("sc", "query BFE");
            if (r.Ok && r.StdOut.Contains("RUNNING", StringComparison.OrdinalIgnoreCase))
                Add(DiagSeverity.Ok, "Base Filtering Engine (BFE) работает", "Base Filtering Engine (BFE) is running");
            else
                Add(DiagSeverity.Error, "Служба BFE не запущена — WinDivert не сможет работать",
                    "BFE service is not running — WinDivert cannot work");
        }
        catch { }

        // 2. User proxy
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings");
            var enable = key?.GetValue("ProxyEnable") as int? ?? 0;
            var server = key?.GetValue("ProxyServer") as string ?? "";
            if (enable != 0 && !string.IsNullOrEmpty(server))
                Add(DiagSeverity.Warn, $"Включён системный прокси ({server}) — может мешать тестам",
                    $"System proxy enabled ({server}) — may interfere with tests");
            else
                Add(DiagSeverity.Ok, "Системный прокси не используется", "No system proxy in use");
        }
        catch { }

        // 3. TCP timestamps
        try
        {
            var ts = WinAdmin.TcpTimestampsEnabled();
            if (ts == true)
                Add(DiagSeverity.Ok, "TCP timestamps включены", "TCP timestamps enabled");
            else if (ts == false)
                Add(DiagSeverity.Warn, "TCP timestamps отключены — часть стратегий требует их включить",
                    "TCP timestamps disabled — some strategies require them", fix: "timestamps");
        }
        catch { }

        // 4-7. Known conflicting software (processes & services)
        CheckProcessConflict(res, Add, "AdguardSvc.exe", "Adguard");
        CheckServiceConflict(res, Add, "Killer Network Service", "Killer Network Service");
        CheckServiceConflict(res, Add, "KillerNetworkService", "Killer Network Service");
        CheckServiceConflict(res, Add, "Intel Connectivity Network Service", "Intel Connectivity Network Service");
        CheckServiceConflict(res, Add, "TracSrvWrapper", "Check Point TracSrvWrapper");
        CheckServiceConflict(res, Add, "EPWD", "Check Point EPWD");
        CheckServiceLike(res, Add, "SmartByte", "SmartByte (Dell)");
        CheckServiceLike(res, Add, "Adguard", "Adguard service");

        // 8. Cyrillic path
        var install = Paths.InstallDir;
        if (install.Any(c => c > 127))
            Add(DiagSeverity.Error, "В пути установки есть не-ASCII символы (кириллица) — zapret может не запуститься",
                "Install path contains non-ASCII (Cyrillic) characters — zapret may fail to run");
        else
            Add(DiagSeverity.Ok, "Путь установки содержит только ASCII-символы", "Install path is ASCII-safe");

        // 9. bin completeness
        try
        {
            var bin = Paths.BinDir;
            if (!Directory.Exists(bin))
            {
                Add(DiagSeverity.Error, "Папка bin не найдена — установка неполная", "bin folder missing — installation incomplete");
            }
            else
            {
                var sysFiles = Directory.GetFiles(bin, "*.sys");
                if (sysFiles.Length == 0)
                    Add(DiagSeverity.Warn, "В bin нет .sys файлов (WinDivert) — установка повреждена?",
                        "No .sys files in bin (WinDivert) — installation may be broken");
                else
                    Add(DiagSeverity.Ok, $"Драйверы WinDivert на месте ({sysFiles.Length} .sys)", $"WinDivert drivers present ({sysFiles.Length} .sys)");

                if (!File.Exists(Path.Combine(bin, "winws2.exe")))
                    Add(DiagSeverity.Error, "bin\\winws2.exe отсутствует", "bin\\winws2.exe is missing");
            }
        }
        catch { }

        // 10. VPN services
        try
        {
            using var services = Registry.LocalMachine.OpenSubKey(@"System\CurrentControlSet\Services");
            if (services != null)
            {
                var vpnLike = services.GetSubKeyNames()
                    .Where(n => n.Contains("VPN", StringComparison.OrdinalIgnoreCase) ||
                                n.Equals("HappService", StringComparison.OrdinalIgnoreCase))
                    .Where(n => ServiceKeyHasBinary(services, n))
                    .ToList();
                if (vpnLike.Count > 0)
                    Add(DiagSeverity.Warn, $"Найдены VPN-службы: {string.Join(", ", vpnLike.Take(5))} — возможен конфликт",
                        $"VPN services found: {string.Join(", ", vpnLike.Take(5))} — possible conflict");
                else
                    Add(DiagSeverity.Ok, "VPN-службы не обнаружены", "No VPN services detected");
            }
        }
        catch { }

        // 11. OneDrive
        try
        {
            if (Process.GetProcessesByName("OneDrive").Length > 0 || ServiceExists("OneSyncSvc"))
                Add(DiagSeverity.Info, "OneDrive работает (влияет на hosts в облаке)", "OneDrive is running (may affect hosts sync)");
            else
                Add(DiagSeverity.Ok, "OneDrive не запущен", "OneDrive is not running");
        }
        catch { }

        // 12. DoH (DNS over HTTPS)
        try
        {
            var baseKey = Registry.LocalMachine.OpenSubKey(@"System\CurrentControlSet\Services\Dnscache\InterfaceSpecificParameters");
            bool doh = false;
            if (baseKey != null)
            {
                foreach (var iface in baseKey.GetSubKeyNames())
                {
                    foreach (var sub in baseKey.OpenSubKey(iface)?.GetSubKeyNames() ?? Array.Empty<string>())
                    {
                        using var k = baseKey.OpenSubKey(iface)?.OpenSubKey(sub);
                        if (k?.GetValue("DohFlags") is long flags && flags > 0) doh = true;
                    }
                }
            }
            if (doh)
                Add(DiagSeverity.Warn, "Включён DNS-over-HTTPS — zapret не увидит DNS-запросы (Secure DNS отключите)",
                    "DNS-over-HTTPS enabled — zapret cannot see DNS queries (disable Secure DNS)");
            else
                Add(DiagSeverity.Ok, "DNS-over-HTTPS не включён", "DNS-over-HTTPS is not enabled");
        }
        catch { }

        // 13. hosts entries for YouTube
        try
        {
            var hosts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");
            if (File.Exists(hosts))
            {
                var content = File.ReadAllText(hosts);
                var hits = new List<string>();
                if (content.Contains("youtube.com", StringComparison.OrdinalIgnoreCase)) hits.Add("youtube.com");
                if (content.Contains("youtu.be", StringComparison.OrdinalIgnoreCase)) hits.Add("youtu.be");
                if (hits.Count > 0)
                    Add(DiagSeverity.Warn, $"В hosts есть записи: {string.Join(", ", hits)} — могут конфликтовать с zapret",
                        $"hosts contains entries: {string.Join(", ", hits)} — may conflict with zapret");
                else
                    Add(DiagSeverity.Ok, "hosts не содержит записей YouTube", "hosts has no YouTube entries");
            }
        }
        catch { }

        // 14. WinDivert leftover services + conflicting services
        var conflicts = ZapretService.FindConflictingServices();
        if (conflicts.Count > 0)
            Add(DiagSeverity.Warn, $"Конфликтующие службы: {string.Join(", ", conflicts)}",
                $"Conflicting services: {string.Join(", ", conflicts)}", fix: "conflicts");
        else
            Add(DiagSeverity.Ok, "Конфликтующие службы не найдены", "No conflicting services");

        using var svcRoot = Registry.LocalMachine.OpenSubKey(@"System\CurrentControlSet\Services");
        bool divertLeftover = svcRoot != null &&
            (svcRoot.GetSubKeyNames().Contains("WinDivert") || svcRoot.GetSubKeyNames().Contains("WinDivert14"));
        if (divertLeftover)
            Add(DiagSeverity.Info, "Остаточные службы WinDivert — их можно удалить (автофикс)",
                "Leftover WinDivert services — can be removed (autofix)", fix: "divert");

        ct.ThrowIfCancellationRequested();
        return res;
    }

    private static void CheckProcessConflict(DiagnosticsResult res, AddDiagnostic add,
        string processName, string label)
    {
        try
        {
            if (Process.GetProcessesByName(processName.Replace(".exe", "")).Length > 0)
                add(DiagSeverity.Warn, $"Запущен процесс {processName} — возможен конфликт с zapret",
                    $"Process {processName} is running — may conflict with zapret", "", null);
            else
                add(DiagSeverity.Ok, $"{label}: конфликтов не найдено", $"{label}: no conflicts", "", null);
        }
        catch { }
    }

    private static void CheckServiceConflict(DiagnosticsResult res, AddDiagnostic add,
        string serviceName, string label)
    {
        try
        {
            if (ServiceExists(serviceName))
                add(DiagSeverity.Warn, $"Найдена служба «{serviceName}» — известный источник конфликтов",
                    $"Service \"{serviceName}\" found — known conflict source", "", null);
            else
                add(DiagSeverity.Ok, $"{label}: не установлен", $"{label}: not installed", "", null);
        }
        catch { }
    }

    private static void CheckServiceLike(DiagnosticsResult res, AddDiagnostic add,
        string substring, string label)
    {
        try
        {
            using var services = Registry.LocalMachine.OpenSubKey(@"System\CurrentControlSet\Services");
            var hits = services?.GetSubKeyNames()
                .Where(n => n.Contains(substring, StringComparison.OrdinalIgnoreCase))
                .Where(n => ServiceKeyHasBinary(services, n))
                .ToList() ?? new List<string>();
            if (hits.Count > 0)
                add(DiagSeverity.Warn, $"Найдены службы «{string.Join(", ", hits.Take(3))}» — возможен конфликт",
                    $"Services found: {string.Join(", ", hits.Take(3))} — possible conflict", "", null);
            else
                add(DiagSeverity.Ok, $"{label}: не обнаружен", $"{label}: not detected", "", null);
        }
        catch { }
    }

    private static bool ServiceKeyHasBinary(RegistryKey root, string name)
    {
        try
        {
            using var k = root.OpenSubKey(name);
            var image = k?.GetValue("ImagePath") as string;
            return !string.IsNullOrEmpty(image);
        }
        catch { return false; }
    }

    public static bool ServiceExists(string name)
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey($@"System\CurrentControlSet\Services\{name}");
            return k != null;
        }
        catch { return false; }
    }

    /// <summary>Discord cache cleanup (Stable/PTB/Canary/Development).</summary>
    public static int ClearDiscordCache()
    {
        int cleared = 0;
        try
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            foreach (var variant in new[] { "Discord", "DiscordPTB", "DiscordCanary", "DiscordDevelopment" })
            {
                var baseDir = Path.Combine(localAppData, variant);
                if (!Directory.Exists(baseDir)) continue;

                foreach (var proc in Process.GetProcessesByName(variant.ToLowerInvariant()))
                {
                    try { proc.Kill(true); } catch { }
                }

                foreach (var cacheDir in new[] { "Cache", "Code Cache", "GPUCache" })
                {
                    var dir = Path.Combine(baseDir, cacheDir);
                    if (Directory.Exists(dir))
                    {
                        try { Directory.Delete(dir, true); cleared++; } catch { }
                    }
                }
            }
            Logger.Ok("diag.discord", $"cleared {cleared} Discord cache folders");
        }
        catch (Exception ex)
        {
            Logger.Error("diag.discord", ex);
        }
        return cleared;
    }
}
