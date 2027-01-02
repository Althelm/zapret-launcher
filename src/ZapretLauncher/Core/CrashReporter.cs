using System.IO;
using WF = System.Windows.Forms;

namespace ZapretLauncher.Core;

/// <summary>
/// Startup-phase + crash logging so "silent" startup failures are diagnosable.
/// Everything is written to %LOCALAPPDATA%\ZapretLauncher\crash.log and never throws.
/// </summary>
public static class CrashReporter
{
    public static string CrashLogPath
    {
        get
        {
            try { return Path.Combine(Paths.DataDir, "crash.log"); }
            catch { return "crash.log"; }
        }
    }

    public static void Log(string phase, string message)
    {
        try
        {
            File.AppendAllText(CrashLogPath,
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [STARTUP] [{phase}] {message}{Environment.NewLine}");
        }
        catch { /* crash logging must never throw */ }
    }

    public static void Report(Exception? ex, string phase)
    {
        try
        {
            var text = ex == null ? "<null exception>" : ex.ToString();
            File.AppendAllText(CrashLogPath,
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [CRASH] [{phase}] {text}{Environment.NewLine}");
        }
        catch { }
        try
        {
            Logger.Error("crash", $"[{phase}] {ex?.Message ?? "<null>"}");
        }
        catch { }
    }

    /// <summary>Report + always-visible message box (used when the app cannot start at all).</summary>
    public static void ShowFatal(Exception ex, string phase)
    {
        Report(ex, phase);
        try
        {
            WF.MessageBox.Show(
                "Zapret Launcher failed to start." + Environment.NewLine + Environment.NewLine +
                "Phase: " + phase + Environment.NewLine +
                "Error: " + ex.Message + Environment.NewLine + Environment.NewLine +
                "Details were written to:" + Environment.NewLine + CrashLogPath,
                "Zapret Launcher — error",
                WF.MessageBoxButtons.OK, WF.MessageBoxIcon.Error);
        }
        catch { }
    }
}
