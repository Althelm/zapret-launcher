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

    /// <summary>OEM code page for console tools (sc/netsh/tasklist); safe fallback if cp866 is unavailable.</summary>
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

    private static void Fill(ProcessStartInfo psi, string fileName, string args, string? workDir)
    {
        psi.FileName = fileName;
        psi.Arguments = args;
        if (!string.IsNullOrEmpty(workDir)) psi.WorkingDirectory = workDir;
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.WindowStyle = ProcessWindowStyle.Hidden;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.StandardOutputEncoding = OemEncoding;
        psi.StandardErrorEncoding = OemEncoding;
    }

    /// <summary>Run a tool (sc, netsh, taskkill, curl ...) hidden and capture output.</summary>
    public static Task<Result> RunAsync(string fileName, string args, string? workDir = null, CancellationToken ct = default)
    {
        var tcs = new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var psi = new ProcessStartInfo();
            Fill(psi, fileName, args, workDir);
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

    public static async Task<Result> RunAsync(string fileName, string args, string? workDir, int timeoutMs, CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);
        var run = RunAsync(fileName, args, workDir, cts.Token);
        // watchdog: even if the process cannot be killed, never wait forever
        var finished = await Task.WhenAny(run, Task.Delay(timeoutMs + 3000, CancellationToken.None)).ConfigureAwait(false);
        if (finished != run)
        {
            Logger.Warn("proc.timeout", $"{fileName} {args} did not exit within {timeoutMs} ms");
            return new Result { ExitCode = -2, StdErr = $"timeout after {timeoutMs} ms (process could not be terminated)" };
        }
        return await run.ConfigureAwait(false);
    }

    /// <summary>Synchronous run with a hard timeout so hung tools never freeze the UI.</summary>
    public const int DefaultTimeoutMs = 15000;

    public static Result Run(string fileName, string args, string? workDir = null)
        => RunAsync(fileName, args, workDir, DefaultTimeoutMs).GetAwaiter().GetResult();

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
