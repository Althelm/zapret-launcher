using System.Threading;
using ZapretLauncher.Ui;

namespace ZapretLauncher;

public static class Program
{
    private static Mutex? _mutex;

    [STAThread]
    public static void Main(string[] args)
    {
        const string mutexName = "ZapretLauncher_SingleInstance_9A2F";
        _mutex = new Mutex(true, mutexName, out var createdNew);
        if (!createdNew)
        {
            // already running - just exit (tray instance is active)
            return;
        }

        // needed for OEM code page (cp866) used by sc/netsh/tasklist output
        try { System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance); }
        catch { /* optional */ }

        Core.WinAdmin.ElevateIfNeeded();

        bool startInTray = args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));

        var app = new App(startInTray);
        app.InitializeComponent();
        app.Run();

        GC.KeepAlive(_mutex);
        _mutex.ReleaseMutex();
    }
}
