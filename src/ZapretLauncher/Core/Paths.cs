using System.IO;

namespace ZapretLauncher.Core;

/// <summary>Central paths for the launcher and the managed zapret installation.</summary>
public static class Paths
{
    public const string DefaultInstallDir = @"C:\Program Files\ZAPRET";

    /// <summary>%LocalAppData%\ZapretLauncher</summary>
    public static string DataDir
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ZapretLauncher");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string LogFile => Path.Combine(DataDir, "launcher.log");
    public static string BackupsDir { get { var d = Path.Combine(DataDir, "backups"); Directory.CreateDirectory(d); return d; } }
    public static string TestsDir { get { var d = Path.Combine(DataDir, "tests"); Directory.CreateDirectory(d); return d; } }
    public static string TestHistoryFile => Path.Combine(TestsDir, "history.json");

    /// <summary>The zapret installation directory (C:\Program Files\ZAPRET by default).</summary>
    public static string InstallDir
    {
        get => AppSettings.Current.InstallDir;
        set => AppSettings.Current.InstallDir = value;
    }

    public static string BinDir => Path.Combine(InstallDir, "bin");
    public static string ListsDir => Path.Combine(InstallDir, "lists");
    public static string UtilsDir => Path.Combine(InstallDir, "utils");
    public static string LuaDir => Path.Combine(InstallDir, "lua");
    public static string ServiceBat => Path.Combine(InstallDir, "service.bat");
    public static string WinwsExe => Path.Combine(BinDir, "winws2.exe");
    public static string TargetsFile => Path.Combine(UtilsDir, "targets.txt");
    public static string GameFilterFile => Path.Combine(InstallDir, "game_filter.enabled");
    public static string YouTubeWsFile => Path.Combine(InstallDir, "youtube_ws.enabled");
    public static string IpsetFile => Path.Combine(ListsDir, "ipset-all.txt");

    public static bool IsInstalled => File.Exists(WinwsExe) && File.Exists(ServiceBat);

    /// <summary>Temporary scratch dir for downloads/extraction.</summary>
    public static string TempDir { get { var d = Path.Combine(Path.GetTempPath(), "ZapretLauncher"); Directory.CreateDirectory(d); return d; } }
}
