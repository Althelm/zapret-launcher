using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ZapretLauncher.Core;

public class ReleaseInfo
{
    public string Tag { get; set; } = "";
    public string ZipUrl { get; set; } = "";
    public string HtmlUrl { get; set; } = "";
}

public class UpdateProgress
{
    public string Phase { get; set; } = "";
    public int Percent { get; set; }
    public string? Error { get; set; }
    public bool Done { get; set; }
}

/// <summary>
/// Update engine: GitHub Releases API + .service/version.txt fallback; backup, replace, restore.
/// </summary>
public static class ZapretUpdater
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(30),
    };

    static ZapretUpdater()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("ZapretLauncher/1.0");
        Http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public static string RepoOwner = "Flowseal";
    public static string RepoName = "zapret-discord-youtube";

    public static async Task<ReleaseInfo?> GetLatestReleaseAsync(CancellationToken ct = default)
    {
        // 1) GitHub Releases API
        try
        {
            using var resp = await Http.GetAsync(
                $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest", ct);
            if (resp.IsSuccessStatusCode)
            {
                var json = await resp.Content.ReadAsStringAsync(ct);
                using var doc = JsonDocument.Parse(json);
                var tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
                if (!string.IsNullOrEmpty(tag))
                {
                    var zipUrl = $"https://github.com/{RepoOwner}/{RepoName}/releases/download/{tag}/zapret-discord-youtube-{tag}.zip";
                    var html = $"https://github.com/{RepoOwner}/{RepoName}/releases/tag/{tag}";
                    // Prefer the exact asset URL listed in the release when present
                    try
                    {
                        foreach (var asset in doc.RootElement.GetProperty("assets").EnumerateArray())
                        {
                            var name = asset.GetProperty("name").GetString() ?? "";
                            if (name.Equals($"zapret-discord-youtube-{tag}.zip", StringComparison.OrdinalIgnoreCase))
                            {
                                zipUrl = asset.GetProperty("browser_download_url").GetString() ?? zipUrl;
                                break;
                            }
                        }
                    }
                    catch { }
                    return new ReleaseInfo { Tag = tag, ZipUrl = zipUrl, HtmlUrl = html };
                }
            }
        }
        catch (Exception ex) { Logger.Warn("update.check", $"releases API failed: {ex.Message}"); }

        // 2) Fallback: .service/version.txt
        try
        {
            var txt = await Http.GetStringAsync(
                "https://raw.githubusercontent.com/Flowseal/zapret-discord-youtube/main/.service/version.txt", ct);
            var tag = txt.Trim();
            if (!string.IsNullOrEmpty(tag))
            {
                return new ReleaseInfo
                {
                    Tag = tag,
                    ZipUrl = $"https://github.com/{RepoOwner}/{RepoName}/releases/download/{tag}/zapret-discord-youtube-{tag}.zip",
                    HtmlUrl = $"https://github.com/{RepoOwner}/{RepoName}/releases/tag/{tag}",
                };
            }
        }
        catch (Exception ex) { Logger.Warn("update.check", $"version.txt fallback failed: {ex.Message}"); }

        return null;
    }

    /// <summary>Returns (updateAvailable, remoteTag, localVersion).</summary>
    public static async Task<(bool Available, string RemoteTag, string LocalVersion)> CheckForUpdateAsync(CancellationToken ct = default)
    {
        var localVersion = VersionHelper.LocalVersion(Paths.InstallDir);
        var rel = await GetLatestReleaseAsync(ct);
        if (rel == null) return (false, "", localVersion);
        var remote = rel.Tag;
        bool available = string.IsNullOrEmpty(localVersion) || VersionHelper.Compare(remote, localVersion) > 0;
        return (available, remote, localVersion);
    }

    public static async Task DownloadFileAsync(string url, string destPath, IProgress<double>? progress, CancellationToken ct = default)
    {
        using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        var total = resp.Content.Headers.ContentLength ?? -1;
        await using var fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);
        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        var buffer = new byte[81920];
        long read = 0;
        int n;
        while ((n = await stream.ReadAsync(buffer, ct)) > 0)
        {
            await fs.WriteAsync(buffer.AsMemory(0, n), ct);
            read += n;
            if (progress != null && total > 0) progress.Report(read * 100.0 / total);
        }
        progress?.Report(100);
    }

    /// <summary>Files preserved across update: user lists, feature flags, active fakes, targets.</summary>
    public static readonly string[] PreservedGlobs =
    {
        "lists/*-user.txt",
        "game_filter.enabled",
        "youtube_ws.enabled",
        "utils/*.enabled",
        "utils/targets.txt",
        "bin/ACTIVE_*.bin",
    };

    private static bool IsPreserved(string relativePath)
    {
        var norm = relativePath.Replace('/', '\\');
        foreach (var glob in PreservedGlobs)
        {
            var parts = glob.Split('/');
            if (parts.Length == 2 && norm.StartsWith(parts[0] + "\\", StringComparison.OrdinalIgnoreCase))
            {
                var name = Path.GetFileName(norm);
                var pattern = parts[1];
                if (pattern.Contains('*'))
                {
                    var rx = "^" + Regex.Escape(pattern).Replace("\\*", ".*") + "$";
                    if (Regex.IsMatch(name, rx, RegexOptions.IgnoreCase)) return true;
                }
                else if (name.Equals(pattern, StringComparison.OrdinalIgnoreCase)) return true;
            }
            else if (norm.Equals(glob.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>Create a backup zip of user-relevant files from the current install.</summary>
    public static string? CreateBackup(string localVersion)
    {
        try
        {
            var dir = Paths.InstallDir;
            if (!Directory.Exists(dir)) return null;
            var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var zipPath = Path.Combine(Paths.BackupsDir, $"zapret-{localVersion}-{stamp}.zip");
            var files = new List<(string rel, string abs)>();
            foreach (var file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(dir, file);
                if (IsPreserved(rel))
                    files.Add((rel, file));
            }
            if (files.Count == 0) return null;
            ZipHelper.Create(zipPath, dir, files);
            PruneOldBackups(10);
            Logger.Ok("update.backup", $"backup created: {zipPath} ({files.Count} files)");
            return zipPath;
        }
        catch (Exception ex)
        {
            Logger.Error("update.backup", ex);
            return null;
        }
    }

    public static void PruneOldBackups(int keep)
    {
        try
        {
            var files = Directory.GetFiles(Paths.BackupsDir, "zapret-*.zip")
                .OrderByDescending(File.GetLastWriteTime).ToList();
            for (int i = keep; i < files.Count; i++) File.Delete(files[i]);
        }
        catch { }
    }

    public static List<(string path, DateTime time, long size)> ListBackups()
    {
        var list = new List<(string, DateTime, long)>();
        try
        {
            foreach (var f in Directory.GetFiles(Paths.BackupsDir, "zapret-*.zip"))
                list.Add((f, File.GetLastWriteTime(f), new FileInfo(f).Length));
            list.Sort((a, b) => b.Item2.CompareTo(a.Item2));
        }
        catch { }
        return list;
    }

    /// <summary>Restore a backup zip (user files only) over the current install.</summary>
    public static bool RestoreBackup(string zipPath)
    {
        try
        {
            ZipHelper.Extract(zipPath, Paths.InstallDir);
            Logger.Ok("update.restore", $"backup restored: {zipPath}");
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error("update.restore", ex);
            return false;
        }
    }

    /// <summary>Full update flow: backup → stop → download → replace → restore → start.</summary>
    public static async Task PerformUpdateAsync(string targetTag, IProgress<UpdateProgress>? progress, CancellationToken ct = default)
    {
        var p = progress ?? new Progress<UpdateProgress>(_ => { });
        var localVersion = VersionHelper.LocalVersion(Paths.InstallDir);
        var strategy = ZapretService.ReadRegistryStrategy();
        try
        {
            p.Report(new UpdateProgress { Phase = "backup", Percent = 5 });
            if (AppSettings.Current.BackupsEnabled)
                CreateBackup(localVersion);

            p.Report(new UpdateProgress { Phase = "stop", Percent = 10 });
            var hadService = ZapretService.Query().Exists;
            if (hadService) ZapretService.RemoveAll();

            p.Report(new UpdateProgress { Phase = "download", Percent = 15 });
            var zipPath = Path.Combine(Paths.TempDir, $"zapret-{targetTag}.zip");
            await DownloadFileAsync(
                $"https://github.com/{RepoOwner}/{RepoName}/releases/download/{targetTag}/zapret-discord-youtube-{targetTag}.zip",
                zipPath,
                new Progress<double>(v => p.Report(new UpdateProgress { Phase = "download", Percent = 15 + (int)(v * 0.5) })), ct);

            p.Report(new UpdateProgress { Phase = "replace", Percent = 70 });
            var extractDir = Path.Combine(Paths.TempDir, "update-" + Guid.NewGuid().ToString("N")[..8]);
            ZipHelper.Extract(zipPath, extractDir);

            // Preserve user files
            var preserveDir = Path.Combine(Paths.TempDir, "preserve-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(preserveDir);
            var dir = Paths.InstallDir;
            var preserved = new List<string>();
            if (Directory.Exists(dir))
            {
                foreach (var file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    var rel = Path.GetRelativePath(dir, file);
                    if (IsPreserved(rel))
                    {
                        var dst = Path.Combine(preserveDir, rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                        File.Copy(file, dst, true);
                        preserved.Add(rel);
                    }
                }
            }

            // Wipe install dir (service already stopped & deleted)
            if (Directory.Exists(dir))
            {
                foreach (var d in Directory.GetDirectories(dir, "*", SearchOption.TopDirectoryOnly))
                    try { Directory.Delete(d, true); } catch { }
                foreach (var f in Directory.GetFiles(dir, "*", SearchOption.TopDirectoryOnly))
                    try { File.Delete(f); } catch { }
            }
            Directory.CreateDirectory(dir);
            ZapretInstaller.CopyTree(extractDir, dir);

            // Restore preserved files
            if (preserved.Count > 0)
                ZapretInstaller.CopyTree(preserveDir, dir);
            p.Report(new UpdateProgress { Phase = "restore", Percent = 85 });

            // Reinstall service with the same strategy
            if (hadService && !string.IsNullOrEmpty(strategy))
            {
                var bat = strategy + ".bat";
                if (File.Exists(Path.Combine(dir, bat)))
                {
                    ZapretService.Install(bat);
                }
                else
                {
                    // fallback: first available strategy
                    var all = StrategyCatalog.ListStrategyFiles(dir);
                    if (all.Count > 0) ZapretService.Install(all[0]);
                }
            }

            // Refresh ipset + hosts lists (user decision: auto-update after install/update)
            if (AppSettings.Current.AutoIpsetHostsUpdate)
            {
                await UpdateIpsetAsync(ct);
                await CheckHostsAsync(ct);
            }

            try { Directory.Delete(extractDir, true); } catch { }
            try { Directory.Delete(preserveDir, true); } catch { }
            try { File.Delete(zipPath); } catch { }

            Logger.Ok("update", $"updated to {targetTag}");
            p.Report(new UpdateProgress { Phase = "done", Percent = 100, Done = true });
        }
        catch (Exception ex)
        {
            Logger.Error("update", ex);
            p.Report(new UpdateProgress { Phase = "error", Percent = 100, Error = ex.Message });
            throw;
        }
    }

    /// <summary>Port of update_ipset_list: download ipset-service.txt → lists\ipset-all.txt.</summary>
    public static async Task<bool> UpdateIpsetAsync(CancellationToken ct = default)
    {
        try
        {
            var url = "https://raw.githubusercontent.com/Flowseal/zapret-discord-youtube/refs/heads/main/.service/ipset-service.txt";
            var tmp = Path.Combine(Paths.TempDir, "ipset-all.txt");
            await DownloadFileAsync(url, tmp, null, ct);
            Directory.CreateDirectory(Paths.ListsDir);
            File.Copy(tmp, Paths.IpsetFile, overwrite: true);
            File.Delete(tmp);
            Logger.Ok("ipset.update", $"ipset refreshed ({new FileInfo(Paths.IpsetFile).Length} bytes)");
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error("ipset.update", ex);
            return false;
        }
    }

    public enum HostsStatus { Fresh, Stale, Unknown }

    /// <summary>Port of update_hosts_file check: compare first/last line with system hosts.</summary>
    public static async Task<HostsStatus> CheckHostsAsync(CancellationToken ct = default)
    {
        try
        {
            var url = $"https://raw.githubusercontent.com/Flowseal/zapret-discord-youtube/refs/heads/main/.service/hosts?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
            var tmp = Path.Combine(Path.GetTempPath(), "zapret_hosts.txt");
            await DownloadFileAsync(url, tmp, null, ct);
            var freshLines = File.ReadAllLines(tmp).Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
            var sys = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");
            var sysLines = File.Exists(sys) ? File.ReadAllLines(sys).Where(l => !string.IsNullOrWhiteSpace(l)).ToList() : new List<string>();
            File.Delete(tmp);
            if (freshLines.Count == 0) return HostsStatus.Unknown;
            if (sysLines.Count == 0) return HostsStatus.Stale;
            bool first = freshLines[0].Trim() == sysLines[0].Trim();
            bool last = freshLines[^1].Trim() == sysLines[^1].Trim();
            return first && last ? HostsStatus.Fresh : HostsStatus.Stale;
        }
        catch (Exception ex)
        {
            Logger.Warn("hosts.check", ex.Message);
            return HostsStatus.Unknown;
        }
    }
}
