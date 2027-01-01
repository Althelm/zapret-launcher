using System.IO;

namespace ZapretLauncher.Core;

/// <summary>
/// Port of the upstream ipset cycle logic (lists\ipset-all.txt):
/// empty → any, 203.0.113.113/32 → none, else loaded; plus test-mode backup helpers.
/// </summary>
public static class IpsetSwitch
{
    public const string NoneSentinel = "203.0.113.113/32";

    public static string Mode(string installDir)
    {
        try
        {
            var f = Path.Combine(installDir, "lists", "ipset-all.txt");
            if (!File.Exists(f)) return "any";
            var lines = File.ReadAllLines(f).Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
            if (lines.Count == 0) return "any";
            if (lines.Any(l => l.Trim() == NoneSentinel)) return "none";
            return "loaded";
        }
        catch { return "any"; }
    }

    public static void SetMode(string installDir, string mode)
    {
        try
        {
            var f = Path.Combine(installDir, "lists", "ipset-all.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(f)!);
            switch (mode)
            {
                case "any":
                    File.WriteAllText(f, "");
                    break;
                case "none":
                    File.WriteAllText(f, NoneSentinel + Environment.NewLine);
                    break;
            }
        }
        catch (Exception ex) { Logger.Error("ipset.set", ex); }
    }

    public static void Cycle(string installDir)
    {
        var current = Mode(installDir);
        switch (current)
        {
            case "loaded": // loaded → none (backup first)
                BackupForNone(installDir);
                SetMode(installDir, "none");
                break;
            case "none": // none → any
                RestoreFromNoneBackup(installDir);
                SetMode(installDir, "any");
                break;
            case "any": // any → loaded (restore backup if present)
                RestoreLoadedBackup(installDir);
                break;
        }
        Logger.Ok("ipset", $"cycle: {current} → {Mode(installDir)}");
    }

    private static string LoadedBackup => Path.Combine(Paths.InstallDir, "lists", "ipset-all.backup");
    private static string NoneBackup => Path.Combine(Paths.InstallDir, "lists", "ipset-all.backup.none");

    private static void BackupForNone(string dir)
    {
        try
        {
            var f = Path.Combine(dir, "lists", "ipset-all.txt");
            if (File.Exists(f)) File.Copy(f, Path.Combine(dir, "lists", "ipset-all.backup.none"), true);
        }
        catch { }
    }

    private static void RestoreFromNoneBackup(string dir)
    {
        try
        {
            var b = Path.Combine(dir, "lists", "ipset-all.backup.none");
            var f = Path.Combine(dir, "lists", "ipset-all.txt");
            if (File.Exists(b)) { File.Copy(b, f, true); File.Delete(b); }
        }
        catch { }
    }

    private static void RestoreLoadedBackup(string dir)
    {
        try
        {
            var b = Path.Combine(dir, "lists", "ipset-all.backup");
            var f = Path.Combine(dir, "lists", "ipset-all.txt");
            if (File.Exists(b)) { File.Copy(b, f, true); File.Delete(b); }
            else File.WriteAllText(f, "");
        }
        catch { }
    }

    // ---- Test mode helpers (upstream: ipset_switched.flag + ipset-all.test-backup.txt) ----

    private static string TestBackup(string dir) => Path.Combine(dir, "lists", "ipset-all.test-backup.txt");
    private static string TestFlag(string dir) => Path.Combine(dir, "lists", "ipset_switched.flag");

    public static void BeginTestMode(string dir)
    {
        try
        {
            var f = Path.Combine(dir, "lists", "ipset-all.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(f)!);
            if (File.Exists(TestFlag(dir)))
            {
                // leftover from a crashed run - restore first
                EndTestMode(dir);
            }
            if (File.Exists(f)) File.Copy(f, TestBackup(dir), true);
            File.WriteAllText(TestFlag(dir), DateTime.Now.ToString("s"));
            File.WriteAllText(f, "");
        }
        catch { }
    }

    public static void EndTestMode(string dir)
    {
        try
        {
            var f = Path.Combine(dir, "lists", "ipset-all.txt");
            if (File.Exists(TestBackup(dir)))
            {
                File.Copy(TestBackup(dir), f, true);
                File.Delete(TestBackup(dir));
            }
            if (File.Exists(TestFlag(dir))) File.Delete(TestFlag(dir));
        }
        catch { }
    }
}
