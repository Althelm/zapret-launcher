using System.Threading;
using ZapretLauncher.Core;
using ZapretLauncher.Ui;
using WF = System.Windows.Forms;

namespace ZapretLauncher;

public static class Program
{
    private static Mutex? _mutex;

    [STAThread]
    public static void Main(string[] args)
    {
        // last-resort crash visibility: log + message box, never a silent death
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            CrashReporter.Report(e.ExceptionObject as Exception, "AppDomain.UnhandledException");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            CrashReporter.Report(e.Exception, "UnobservedTaskException");
            e.SetObserved();
        };

        CrashReporter.Log("main",
            $"process started; os={Environment.OSVersion.VersionString} " +
            $"x64={Environment.Is64BitProcess} exe={Environment.ProcessPath}");

        try
        {
            Run(args);
        }
        catch (Exception ex)
        {
            CrashReporter.ShowFatal(ex, "Main");
        }
        finally
        {
            try { _mutex?.ReleaseMutex(); } catch { }
            try { _mutex?.Dispose(); } catch { }
        }
    }

    private static void Run(string[] args)
    {
        const string mutexName = "ZapretLauncher_SingleInstance_9A2F";
        _mutex = new Mutex(true, mutexName, out var createdNew);
        if (!createdNew)
        {
            CrashReporter.Log("main", "another instance is already running");
            try
            {
                WF.MessageBox.Show(
                    "Zapret Launcher is already running (check the system tray).",
                    "Zapret Launcher",
                    WF.MessageBoxButtons.OK, WF.MessageBoxIcon.Information);
            }
            catch { }
            return;
        }

        // needed for OEM code page (cp866) used by sc/netsh/tasklist output
        CrashReporter.Log("main", "registering code pages provider");
        try { System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance); }
        catch (Exception ex) { CrashReporter.Report(ex, "main.codepages"); }

        Core.WinAdmin.ElevateIfNeeded(); // exits the process if a relaunch was started

        bool startInTray = args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));
        CrashReporter.Log("main", $"creating application (tray={startInTray})");

        var app = new App(startInTray);

        try
        {
            app.InitializeComponent();
        }
        catch (Exception ex)
        {
            CrashReporter.ShowFatal(ex, "App.InitializeComponent");
            return;
        }

        CrashReporter.Log("main", "entering message loop");
        app.Run();
        CrashReporter.Log("main", "message loop finished");
    }
}
