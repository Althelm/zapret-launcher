using System.Diagnostics;
using System.Security.Principal;
using Microsoft.Win32;

namespace ZapretLauncher.Core;

/// <summary>Admin rights, elevation fallback, autostart via scheduled task.</summary>
public static class WinAdmin
{
    public static bool IsAdmin
    {
        get
        {
            try
            {
                using var id = WindowsIdentity.GetCurrent();
                return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }
    }

    /// <summary>Relaunch the process elevated if UAC manifest was bypassed.</summary>
    public static void ElevateIfNeeded()
    {
        if (IsAdmin) return;
        try
        {
            using var p = Process.GetCurrentProcess();
            var psi = new ProcessStartInfo
            {
                FileName = p.MainModule?.FileName ?? Environment.ProcessPath,
                UseShellExecute = true,
                Verb = "runas",
            };
            Process.Start(psi);
            Environment.Exit(0);
        }
        catch (Exception ex)
        {
            Logger.Error("elevate", ex);
        }
    }

    public const string TaskName = "ZapretLauncherAutostart";

    /// <summary>Autostart via a scheduled task with highest privileges (the app requires admin).</summary>
    public static bool SetAutostart(bool enabled)
    {
        try
        {
            if (!enabled)
            {
                Run($"schtasks /Delete /TN \"{TaskName}\" /F");
                return true;
            }
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return false;
            var output = Run($"schtasks /Create /TN \"{TaskName}\" /TR \"\\\"{exe}\\\" --tray\" /SC ONLOGON /RL HIGHEST /F");
            return output.Ok;
        }
        catch (Exception ex)
        {
            Logger.Error("autostart", ex);
            return false;
        }
    }

    public static bool IsAutostartEnabled()
    {
        try
        {
            // cp437: "INFO: The scheduled task ... does not exist" / localized equivalents on ru
            var r = ProcessRunner.RunOem("schtasks", $"/Query /TN \"{TaskName}\"");
            return r.Ok;
        }
        catch { return false; }
    }

    /// <summary>Async variant so callers never block the UI thread on schtasks.</summary>
    public static Task<bool> IsAutostartEnabledAsync()
        => Task.Run(IsAutostartEnabled);

    private static ProcessRunner.Result Run(string cmd)
    {
        var parts = SplitCommand(cmd);
        return ProcessRunner.Run(parts.cmd, parts.args);
    }

    private static (string cmd, string args) SplitCommand(string cmd)
    {
        cmd = cmd.Trim();
        var idx = cmd.IndexOf(' ');
        if (idx < 0) return (cmd, "");
        return (cmd[..idx], cmd[(idx + 1)..]);
    }

    /// <summary>TCP timestamps status (needed by some upstream strategies).</summary>
    public static bool? TcpTimestampsEnabled()
    {
        try
        {
            var r = ProcessRunner.Run("netsh", "interface tcp show global");
            if (!r.Ok) return null;
            foreach (var line in r.StdOut.Split('\n'))
            {
                if (line.Contains("timestamps", StringComparison.OrdinalIgnoreCase) &&
                    line.Contains("enabled", StringComparison.OrdinalIgnoreCase))
                {
                    // "Receive Window Auto-Tuning Level" style lines contain the word too;
                    // netsh output for timestamps: "TCP Timestamps Supported" / state column
                    return line.TrimEnd().ToLowerInvariant().EndsWith("enabled") ||
                           line.Contains(": enabled", StringComparison.OrdinalIgnoreCase) ||
                           line.Contains("enabled", StringComparison.OrdinalIgnoreCase);
                }
            }
            return null;
        }
        catch { return null; }
    }

    public static bool EnableTcpTimestamps()
    {
        var r = ProcessRunner.Run("netsh", "interface tcp set global timestamps=enabled");
        return r.Ok;
    }
}
