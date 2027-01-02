using System.IO;
using System.Text.RegularExpressions;

namespace ZapretLauncher.Core;

public static class VersionHelper
{
    /// <summary>Read LOCAL_VERSION=... from the upstream service.bat.</summary>
    public static string LocalVersion(string installDir)
    {
        try
        {
            var bat = Path.Combine(installDir, "service.bat");
            if (!File.Exists(bat)) return "";
            foreach (var line in File.ReadLines(bat))
            {
                var m = Regex.Match(line, @"^\s*@?set\s+""LOCAL_VERSION=([^""\s]+)""\s*$", RegexOptions.IgnoreCase);
                if (m.Success) return m.Groups[1].Value.Trim();
            }
        }
        catch { }
        return "";
    }

    /// <summary>Compare dotted versions (2.0.0 style). Returns -1, 0, 1.</summary>
    public static int Compare(string a, string b)
    {
        var pa = Parse(a);
        var pb = Parse(b);
        int n = Math.Max(pa.Length, pb.Length);
        for (int i = 0; i < n; i++)
        {
            long x = i < pa.Length ? pa[i] : 0;
            long y = i < pb.Length ? pb[i] : 0;
            if (x < y) return -1;
            if (x > y) return 1;
        }
        return 0;
    }

    private static long[] Parse(string v)
    {
        if (string.IsNullOrWhiteSpace(v)) return Array.Empty<long>();
        var m = Regex.Match(v.Trim(), @"(\d+(\.\d+)*)");
        if (!m.Success) return Array.Empty<long>();
        return m.Groups[1].Value.Split('.').Select(s => long.TryParse(s, out var n) ? n : 0).ToArray();
    }
}
