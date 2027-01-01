using System.IO;
using System.IO.Compression;

namespace ZapretLauncher.Core;

public static class ZipHelper
{
    /// <summary>Extract a zip archive; optionally strip a single top-level folder (GitHub zips have one).</summary>
    public static void Extract(string zipPath, string destDir, Action<int>? progress = null)
    {
        Directory.CreateDirectory(destDir);
        using var archive = ZipFile.OpenRead(zipPath);
        var entries = archive.Entries.Where(e => e.FullName != string.Empty).ToList();
        // Detect single root folder
        string? root = null;
        foreach (var e in entries)
        {
            var parts = e.FullName.Split('/', '\\');
            if (parts.Length > 1) { root ??= parts[0]; }
        }
        int done = 0;
        foreach (var entry in entries)
        {
            var rel = entry.FullName;
            if (!string.IsNullOrEmpty(root) && rel.StartsWith(root + "/"))
                rel = rel[(root.Length + 1)..];
            else if (!string.IsNullOrEmpty(root) && rel.StartsWith(root + "\\"))
                rel = rel[(root.Length + 1)..];
            if (string.IsNullOrEmpty(rel)) { done++; continue; }

            var target = Path.GetFullPath(Path.Combine(destDir, rel));
            if (!target.StartsWith(Path.GetFullPath(destDir), StringComparison.OrdinalIgnoreCase))
                continue; // zip slip guard

            if (entry.FullName.EndsWith("/") || entry.FullName.EndsWith("\\"))
            {
                Directory.CreateDirectory(target);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                try
                {
                    entry.ExtractToFile(target, overwrite: true);
                }
                catch (IOException)
                {
                    // file locked (e.g. exe in use) - retry once after delay
                    Thread.Sleep(300);
                    entry.ExtractToFile(target, overwrite: true);
                }
            }
            done++;
            if (progress != null && done % 25 == 0) progress(done * 100 / Math.Max(1, entries.Count));
        }
        progress?.Invoke(100);
    }

    /// <summary>Create a zip with the given relative files.</summary>
    public static void Create(string zipPath, string baseDir, IEnumerable<(string relPath, string absPath)> files)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(zipPath)!);
        using var fs = new FileStream(zipPath, FileMode.Create);
        using var archive = new ZipArchive(fs, ZipArchiveMode.Create);
        foreach (var (relPath, absPath) in files)
        {
            if (!File.Exists(absPath)) continue;
            archive.CreateEntryFromFile(absPath, relPath.Replace('\\', '/'), CompressionLevel.Optimal);
        }
    }

    public static void ExtractToDir(string zipPath, string destDir) => Extract(zipPath, destDir, null);
}
