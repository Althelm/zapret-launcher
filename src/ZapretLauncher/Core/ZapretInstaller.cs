using System.IO;
using System.Text.Json.Serialization;

namespace ZapretLauncher.Core;

public class InstallProgress
{
    public string Phase { get; set; } = "";
    public int Percent { get; set; }
    public string? Error { get; set; }
    public bool Done { get; set; }
}

/// <summary>First-run setup: download + extract latest zapret release into the install dir.</summary>
public static class ZapretInstaller
{
    public static async Task InstallAsync(string installDir, IProgress<InstallProgress>? progress, CancellationToken ct = default)
    {
        var p = progress ?? new Progress<InstallProgress>(_ => { });
        try
        {
            Directory.CreateDirectory(installDir);
            Paths.InstallDir = installDir;

            p.Report(new InstallProgress { Phase = "resolve", Percent = 0 });
            var rel = await ZapretUpdater.GetLatestReleaseAsync(ct)
                      ?? throw new Exception("could not resolve latest release (network?)");

            p.Report(new InstallProgress { Phase = "download", Percent = 1 });
            var zipPath = Path.Combine(Paths.TempDir, $"zapret-{rel.Tag}.zip");
            await ZapretUpdater.DownloadFileAsync(rel.ZipUrl, zipPath,
                new Progress<double>(v => p.Report(new InstallProgress { Phase = "download", Percent = (int)v })), ct);

            p.Report(new InstallProgress { Phase = "extract", Percent = 0 });
            var tmpExtract = Path.Combine(Paths.TempDir, "extract-" + Guid.NewGuid().ToString("N")[..8]);
            ZipHelper.Extract(zipPath, tmpExtract, v => p.Report(new InstallProgress { Phase = "extract", Percent = v }));

            p.Report(new InstallProgress { Phase = "copy", Percent = 50 });
            CopyTree(tmpExtract, installDir);

            CreateUserLists(installDir);
            WriteCheckUpdatesFlag(installDir);

            try { Directory.Delete(tmpExtract, true); } catch { }
            try { File.Delete(zipPath); } catch { }

            AppSettings.Current.SetupCompleted = true;
            AppSettings.Current.Save();
            Logger.Ok("install", $"zapret {rel.Tag} installed to {installDir}");
            p.Report(new InstallProgress { Phase = "done", Percent = 100, Done = true });
        }
        catch (Exception ex)
        {
            Logger.Error("install", ex);
            p.Report(new InstallProgress { Phase = "error", Percent = 100, Error = ex.Message });
            throw;
        }
    }

    /// <summary>Port of load_user_lists: creates user list stubs if missing.</summary>
    public static void CreateUserLists(string installDir)
    {
        try
        {
            var lists = Path.Combine(installDir, "lists");
            Directory.CreateDirectory(lists);
            var ipsetUser = Path.Combine(lists, "ipset-exclude-user.txt");
            if (!File.Exists(ipsetUser)) File.WriteAllText(ipsetUser, "203.0.113.113/32\r\n");
            var generalUser = Path.Combine(lists, "list-general-user.txt");
            if (!File.Exists(generalUser))
                File.WriteAllLines(generalUser, new[] { "# Never leave this file empty", "domain.example.abc" });
            var excludeUser = Path.Combine(lists, "list-exclude-user.txt");
            if (!File.Exists(excludeUser)) File.WriteAllText(excludeUser, "domain.example.abc\r\n");
        }
        catch (Exception ex) { Logger.Error("install.userlists", ex); }
    }

    public static void WriteCheckUpdatesFlag(string installDir)
    {
        try
        {
            var utils = Path.Combine(installDir, "utils");
            Directory.CreateDirectory(utils);
            var flag = Path.Combine(utils, "check_updates.enabled");
            if (!File.Exists(flag)) File.WriteAllText(flag, "ENABLED ");
        }
        catch { }
    }

    public static void CopyTree(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var dir in Directory.GetDirectories(src, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(src, dir);
            Directory.CreateDirectory(Path.Combine(dst, rel));
        }
        foreach (var file in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(src, file);
            var target = Path.Combine(dst, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }
}
