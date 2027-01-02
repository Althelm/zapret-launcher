using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ZapretLauncher.Core;

public class AppSettings
{
    public string Language { get; set; } = "ru";
    public string Theme { get; set; } = "Dark";
    public string InstallDir { get; set; } = Paths.DefaultInstallDir;
    public bool MinimizeToTray { get; set; } = true;
    public bool AutoStart { get; set; } = false;
    public bool BackupsEnabled { get; set; } = true;
    public bool AutoCheckUpdates { get; set; } = true;
    public bool AutoIpsetHostsUpdate { get; set; } = true;
    public bool DiagnosticsOnStartup { get; set; } = true;
    public int TestCurlTimeout { get; set; } = 4;
    public int TestDpiTimeout { get; set; } = 5;
    public int TestMaxParallel { get; set; } = 16;
    public string LastTestMode { get; set; } = "Full";
    public List<string> SelectedStrategies { get; set; } = new();
    public bool SetupCompleted { get; set; } = false;

    [JsonIgnore]
    private static AppSettings? _current;

    [JsonIgnore]
    public static AppSettings Current
    {
        get
        {
            if (_current == null) _current = Load();
            return _current;
        }
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(Paths.SettingsFile))
            {
                var json = File.ReadAllText(Paths.SettingsFile);
                var s = JsonSerializer.Deserialize<AppSettings>(json);
                if (s != null) return s;
            }
        }
        catch { /* corrupted settings - fall back to defaults */ }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Paths.SettingsFile)!);
            File.WriteAllText(Paths.SettingsFile, JsonSerializer.Serialize(this, JsonOpts));
        }
        catch (Exception ex)
        {
            Logger.Error("settings.save", ex);
        }
    }
}
