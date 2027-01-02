using System.Diagnostics;
using System.Text;

namespace ZapretLauncher.Core;

/// <summary>Hidden process execution helpers (no console windows ever).</summary>
public static class ProcessRunner
{
    public class Result
    {
        public int ExitCode { get; set; }
        public string StdOut { get; set; } = "";
        public string StdErr { get; set; } = "";
        public bool Ok => ExitCode == 0;
    }

    public const int DefaultTimeoutMs = 15000;

    /// <summary>OEM code page for console tools; safe fallback if cp866 is unavailable.</summary>
    private static readonly Encoding OemEncoding = CreateOemEncoding();

    private static Encoding CreateOemEncoding()
    {
        try
        {
            Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(866);
        }
        catch
        {
            return Encoding.UTF8;
        }
    }

    /// <summary>US-ASCII/OEM-variant codepage 437 — labels of sc/tasklist output
    /// (STATE, RUNNING, BINARY_PATH_NAME...) are ASCII on any Windows locale.</summary>
    private static readonly Encoding OemUs = CreateOemUs();

    private static Encoding CreateOemUs()
    {
        try
        {
            Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(437);
        }
        catch
        {
            return Encoding.ASCII;
        }
    }

    private static void Fill(ProcessStartInfo psi, string fileName, string args, string? workDir, Encoding enc)
    {
        psi.FileName = fileName;
        psi.Arguments = args;
        if (!string.IsNullOrEmpty(workDir)) psi.WorkingDirectory = workDir;
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.WindowStyle = ProcessWindowStyle.Hidden;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.StandardOutputEncoding = enc;
        psi.StandardErrorEncoding = enc;
    }

    private static Task<Result> StartCore(ProcessStartInfo psi, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            var sbOut = new StringBuilder();
            var sbErr = new StringBuilder();
            p.OutputDataReceived += (_, e) => { if (e.Data != null) sbOut.AppendLine(e.Data); };
            p.ErrorDataReceived += (_, e) => { if (e.Data != null) sbErr.AppendLine(e.Data); };
            p.Exited += (_, _) =>
            {
                try { p.WaitForExit(); } catch { }
                tcs.TrySetResult(new Result { ExitCode = p.ExitCode, StdOut = sbOut.ToString(), StdErr = sbErr.ToString() });
                try { p.Dispose(); } catch { }
            };
            if (ct.CanBeCanceled)
            {
                ct.Register(() => { try { if (!p.HasExited) p.Kill(true); } catch { } });
            }
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            if (p.HasExited)
            {
                tcs.TrySetResult(new Result { ExitCode = p.ExitCode, StdOut = sbOut.ToString(), StdErr = sbErr.ToString() });
            }
        }
        catch (Exception ex)
        {
            tcs.TrySetResult(new Result { ExitCode = -1, StdErr = ex.Message });
        }
        return tcs.Task;
    }

    /// <summary>Run a tool hidden and capture output (system OEM codepage, e.g. cp866 for ru).</summary>
    public static Task<Result> RunAsync(string fileName, string args, string? workDir = null, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo();
        Fill(psi, fileName, args, workDir, OemEncoding);
        return StartCore(psi, ct);
    }

    /// <summary>Like RunAsync but decodes as cp437 — for tools whose labels we parse (sc, tasklist).</summary>
    public static Task<Result> RunOemAsync(string fileName, string args, string? workDir = null, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo();
        Fill(psi, fileName, args, workDir, OemUs);
        return StartCore(psi, ct);
    }

    public static async Task<Result> RunAsync(string fileName, string args, string? workDir, int timeoutMs, CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);
        var run = RunAsync(fileName, args, workDir, cts.Token);
        var finished = await Task.WhenAny(run, Task.Delay(timeoutMs + 3000, CancellationToken.None)).ConfigureAwait(false);
        if (finished != run)
        {
            Logger.Warn("proc.timeout", $"{fileName} {args} did not exit within {timeoutMs} ms");
            return new Result { ExitCode = -2, StdErr = $"timeout after {timeoutMs} ms (process could not be terminated)" };
        }
        return await run.ConfigureAwait(false);
    }

    public static async Task<Result> RunOemAsync(string fileName, string args, string? workDir, int timeoutMs, CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);
        var run = RunOemAsync(fileName, args, workDir, cts.Token);
        var finished = await Task.WhenAny(run, Task.Delay(timeoutMs + 3000, CancellationToken.None)).ConfigureAwait(false);
        if (finished != run)
        {
            Logger.Warn("proc.timeout", $"{fileName} {args} did not exit within {timeoutMs} ms");
            return new Result { ExitCode = -2, StdErr = $"timeout after {timeoutMs} ms (process could not be terminated)" };
        }
        return await run.ConfigureAwait(false);
    }

    public static Result Run(string fileName, string args, string? workDir = null)
        => RunAsync(fileName, args, workDir, DefaultTimeoutMs).GetAwaiter().GetResult();

    public static Result RunOem(string fileName, string args, string? workDir = null)
        => RunOemAsync(fileName, args, workDir, DefaultTimeoutMs).GetAwaiter().GetResult();

    // ---- structured helpers (locale-independent) ----

    /// <summary>True if a process with the given image name exists (tasklist, cp437, timeout-guarded).</summary>
    public static bool TasklistHas(string imageName)
    {
        try
        {
            var r = RunOem("tasklist", $"/FI \"IMAGENAME eq {imageName}\" /NH", null);
            return r.Ok && r.StdOut.Contains(imageName, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    /// <summary>PID of the process with the given image name, or 0.</summary>
    public static int TasklistPid(string imageName)
    {
        try
        {
            var r = RunOem("tasklist", $"/FI \"IMAGENAME eq {imageName}\" /NH /FO CSV", null);
            if (!r.Ok) return 0;
            foreach (var line in r.StdOut.Split('\n'))
            {
                if (!line.Contains(imageName, StringComparison.OrdinalIgnoreCase)) continue;
                var parts = line.Split(',');
                if (parts.Length > 1 && int.TryParse(parts[1].Trim('"'), out var pid)) return pid;
            }
        }
        catch { }
        return 0;
    }

    /// <summary>Full command line of a process by PID, or empty (wmic; deprecated but present on Win10/11).</summary>
    public static string WmicCommandLine(int pid)
    {
        try
        {
            var r = RunOem("wmic", $"process where processid={pid} get commandline /format:list", null);
            foreach (var line in r.StdOut.Split('\n'))
            {
                var t = line.Trim();
                if (t.StartsWith("CommandLine=", StringComparison.OrdinalIgnoreCase))
                    return t["CommandLine=".Length..];
            }
        }
        catch { }
        return "";
    }

    public static void OpenFolder(string path)
    {
        try { Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"\"{path}\"", UseShellExecute = true }); }
        catch (Exception ex) { Logger.Error("shell.open", ex); }
    }

    public static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); }
        catch (Exception ex) { Logger.Error("shell.url", ex); }
    }

    public static void KillWinws()
    {
        Run("taskkill", "/F /IM winws.exe /T");
        Run("taskkill", "/F /IM winws2.exe /T");
    }
}
