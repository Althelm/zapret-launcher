using System.IO;
using Microsoft.Win32;

namespace ZapretLauncher.Core;

/// <summary>
/// Native port of the service.bat install/remove/status logic (sc, reg, netsh, taskkill).
/// </summary>
public class ServiceStatus
{
    public string State { get; set; } = "none"; // none | stopped | start_pending | stop_pending | running | unknown
    public bool WinwsRunning { get; set; }
    public string Strategy { get; set; } = "";
    public string BinPath { get; set; } = "";
    public string StateKey
    {
        get => State switch
        {
            "running" => "dash.service.running",
            "stopped" => "dash.service.stopped",
            "none" => "dash.service.none",
            "start_pending" => "status.busy",
            "stop_pending" => "status.busy",
            _ => "dash.service.none",
        };
    }
    public bool Exists => State != "none";
}

public static class ZapretService
{
    public const string ServiceName = "zapret";
    private static readonly string[] ConflictingServices = { "GoodbyeDPI", "discordfix_zapret", "winws1", "winws2" };

    public static ServiceStatus Query()
    {
        var st = new ServiceStatus();
        // cp437: STATE / RUNNING / STOPPED tokens are ASCII on any Windows locale
        // (on ru-RW machines labels are localized, e.g. "СОСТОЯНИЕ", but values stay English)
        var r = ProcessRunner.RunOem("sc", $"query {ServiceName}");
        if (!r.Ok)
        {
            st.State = "none"; // 1060 = service does not exist
        }
        else
        {
            foreach (var line in r.StdOut.Split('\n'))
            {
                if (!line.Contains("STATE", StringComparison.OrdinalIgnoreCase)) continue;
                if (line.Contains("RUNNING", StringComparison.OrdinalIgnoreCase)) st.State = "running";
                else if (line.Contains("STOPPED", StringComparison.OrdinalIgnoreCase)) st.State = "stopped";
                else if (line.Contains("START_PENDING", StringComparison.OrdinalIgnoreCase)) st.State = "start_pending";
                else if (line.Contains("STOP_PENDING", StringComparison.OrdinalIgnoreCase)) st.State = "stop_pending";
                else if (line.Contains("PAUSED", StringComparison.OrdinalIgnoreCase)) st.State = "stopped";
                else st.State = "unknown";
            }
        }

        st.BinPath = QueryConfig();
        st.Strategy = ReadRegistryStrategy();
        st.WinwsRunning = ProcessExists("winws2.exe") || ProcessExists("winws.exe");
        return st;
    }

    public static string QueryConfig()
    {
        var r = ProcessRunner.RunOem("sc", $"qc {ServiceName}");
        if (!r.Ok) return "";
        foreach (var line in r.StdOut.Split('\n'))
        {
            if (line.Contains("BINARY_PATH_NAME", StringComparison.OrdinalIgnoreCase))
            {
                int i = line.IndexOf(':');
                return i >= 0 ? line[(i + 1)..].Trim() : "";
            }
        }
        return "";
    }

    public static string ReadRegistryStrategy()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"System\CurrentControlSet\Services\zapret");
            return key?.GetValue("zapret-discord-youtube") as string ?? "";
        }
        catch { return ""; }
    }

    private static void WriteRegistryStrategy(string strategyName)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"System\CurrentControlSet\Services\zapret", writable: true);
            key?.SetValue("zapret-discord-youtube", strategyName, RegistryValueKind.String);
        }
        catch (Exception ex) { Logger.Error("svc.registry", ex); }
    }

    public static bool ProcessExists(string name) => ProcessRunner.TasklistHas(name);

    /// <summary>Port of service.bat install: parse bat, build args, sc create, registry strategy.</summary>
    public static bool Install(string strategyBatName)
    {
        try
        {
            var dir = Paths.InstallDir;
            var batPath = Path.Combine(dir, strategyBatName);
            if (!File.Exists(batPath))
            {
                Logger.Error("svc.install", $"strategy not found: {strategyBatName}");
                return false;
            }
            var raw = StrategyCatalog.ExtractRawArgs(batPath);
            if (raw == null)
            {
                Logger.Error("svc.install", $"could not read winws2 command from {strategyBatName}");
                return false;
            }

            var gf = GameFilterSettings.Load(dir);
            var yws = YouTubeWsSettings.Load(dir);
            // upstream parity: service.bat calls :tcp_enable before creating the service
            try { WinAdmin.EnableTcpTimestamps(); } catch { }
            var args = StrategyCatalog.BuildServiceArgs(raw, gf, yws);
            var winws = Paths.WinwsExe;
            var binPathValue = $"\"{winws}\" {args}";
            // The whole value is one quoted token; inner quotes escaped with backslash (upstream style).
            var scArgs = $"create {ServiceName} binPath= \"\\\"{winws}\\\" {args}\" DisplayName= \"{ServiceName}\" start= auto";

            Run("net", $"stop {ServiceName}");
            Run("sc", $"delete {ServiceName}");
            var create = Run("sc", scArgs);
            if (!create.Ok)
            {
                Logger.Error("svc.install", $"sc create failed: {create.StdErr} {create.StdOut}");
                return false;
            }
            Run("sc", $"description {ServiceName} \"Zapret DPI bypass software\"");
            var start = Run("sc", $"start {ServiceName}");
            WriteRegistryStrategy(Path.GetFileNameWithoutExtension(strategyBatName));
            Logger.Ok("svc.install", $"installed from {strategyBatName}; start={(start.Ok ? "ok" : start.StdErr)}");
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error("svc.install", ex);
            return false;
        }
    }

    /// <summary>Port of remove_services: stop, kill winws, delete zapret + WinDivert services.</summary>
    public static bool RemoveAll()
    {
        try
        {
            Run("net", $"stop {ServiceName}");
            ProcessRunner.KillWinws();
            Run("sc", $"delete {ServiceName}");
            Run("sc", "delete WinDivert");
            Run("sc", "delete WinDivert14");
            Logger.Ok("svc.remove", "services removed");
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error("svc.remove", ex);
            return false;
        }
    }

    /// <summary>Starts the service only if it is not already running (avoids 1056 spam and WinDivert cleanup churn).</summary>
    public static bool Start()
    {
        var state = Query().State;
        if (state == "running") return true;

        var r = Run("sc", $"start {ServiceName}");
        if (!r.Ok)
        {
            // 1056 = already running (race); other failures: try leftover-driver cleanup once
            if (r.ExitCode != 1056)
            {
                Run("sc", "delete WinDivert");
                Run("sc", "delete WinDivert14");
                r = Run("sc", $"start {ServiceName}");
            }
        }
        return r.Ok || Query().State == "running";
    }

    /// <summary>Stops the service (net stop), verifies via QUERY, kills winws only if still alive.</summary>
    public static bool Stop()
    {
        Run("net", $"stop {ServiceName}");
        var state = Query().State;
        if (state != "none" && state != "stopped")
        {
            Run("sc", $"stop {ServiceName}");
            state = Query().State;
        }
        if (state != "none" && state != "stopped") ProcessRunner.KillWinws();
        return Query().State is "stopped" or "none";
    }

    /// <summary>True when the zapret service exists (fast QUERY check).</summary>
    public static bool ExistsQuick()
    {
        var r = ProcessRunner.RunOem("sc", $"query {ServiceName}");
        return r.Ok;
    }

    /// <summary>Delete leftover WinDivert services that block winws2 start (upstream auto-fix).</summary>
    public static int FixWinDivertConflicts()
    {
        int n = 0;
        foreach (var svc in new[] { "WinDivert", "WinDivert14" })
        {
            var q = Run("sc", $"query {svc}");
            var del = Run("sc", $"delete {svc}");
            if (q.Ok || del.Ok) n++;
        }
        if (n > 0) Logger.Ok("svc.divert", $"removed {n} leftover WinDivert service(s)");
        return n;
    }

    /// <summary>Conflicting services (GoodbyeDPI, discordfix_zapret, winws1, winws2).</summary>
    public static List<string> FindConflictingServices()
    {
        var found = new List<string>();
        foreach (var svc in ConflictingServices)
        {
            var r = Run("sc", $"query {svc}");
            if (r.Ok) found.Add(svc);
        }
        return found;
    }

    public static void RemoveServices(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            Run("net", $"stop {name}");
            Run("sc", $"delete {name}");
            Logger.Ok("svc.conflict", $"removed conflicting service {name}");
        }
    }

    private static ProcessRunner.Result Run(string fileName, string args)
    {
        var r = ProcessRunner.Run(fileName, args);
        Logger.Info("proc", $"{fileName} {args} → exit {r.ExitCode}");
        return r;
    }
}
