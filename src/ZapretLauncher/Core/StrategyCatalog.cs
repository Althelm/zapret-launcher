using System.IO;
using System.Text;

namespace ZapretLauncher.Core;

/// <summary>
/// Parses upstream strategy .bat files exactly like service.bat does:
/// joins the "start ... winws2.exe" command with ^ continuations, then substitutes
/// %BIN% → .\, %LISTS% → ..\lists\, %LUA% → ..\lua\ and the GameFilter / YouTubeWS variables.
/// </summary>
public class StrategyInfo
{
    public string FileName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Category { get; set; } = "";
    public string CategoryKey { get; set; } = "str.category.alt";
    public string Description { get; set; } = "";
    public string RawArgs { get; set; } = "";
    public string BuiltArgs { get; set; } = "";
    public string Summary { get; set; } = "";
    public List<string> Features { get; set; } = new();
    public bool IsCurrent { get; set; }
}

public static class StrategyCatalog
{
    /// <summary>Natural sort of *.bat excluding service.bat (like upstream).</summary>
    public static List<string> ListStrategyFiles(string installDir)
    {
        var list = new List<string>();
        try
        {
            if (!Directory.Exists(installDir)) return list;
            list = Directory.GetFiles(installDir, "*.bat")
                .Select(Path.GetFileName)
                .Where(n => n != null && !n.StartsWith("service", StringComparison.OrdinalIgnoreCase))
                .Cast<string>()
                .OrderBy(n => n, new NaturalComparer())
                .ToList();
        }
        catch (Exception ex) { Logger.Error("strategies.list", ex); }
        return list;
    }

    /// <summary>
    /// Extract raw winws2.exe arguments from a strategy bat.
    /// Mirrors upstream service.bat exactly: its parser is `for /f "usebackq tokens=*"`
    /// which SKIPS empty and ';' lines without ending the block, and a '^' at the end of
    /// a (trimmed) line continues the command. Real upstream files contain empty lines
    /// right after the start line, so naive first-empty-line parsers truncate the args.
    /// </summary>
    public static string? ExtractRawArgs(string batPath)
    {
        try
        {
            var lines = File.ReadAllLines(batPath);
            bool capture = false;
            var args = new StringBuilder();
            foreach (var raw in lines)
            {
                var line = raw.TrimEnd('\r');
                if (!capture)
                {
                    var t0 = line.Trim();
                    // for /f skips empty and ';' lines
                    if (t0.Length == 0 || t0.StartsWith(';')) continue;
                    if (!t0.StartsWith("start", StringComparison.OrdinalIgnoreCase)) continue;
                    int idx = t0.IndexOf("winws2.exe\"", StringComparison.OrdinalIgnoreCase);
                    if (idx < 0) continue;
                    var tail = t0[(idx + "winws2.exe\"".Length)..];
                    line = tail;
                    capture = true;
                }

                var t = line.Trim();
                if (t.Length == 0 || t.StartsWith(';'))
                    continue; // for /f skips these; the ^ block continues

                if (t.EndsWith("^"))
                {
                    args.Append(t[..^1].TrimEnd());
                    args.Append(' ');
                }
                else
                {
                    args.Append(t);
                    capture = false;
                    break; // command complete
                }
            }
            if (args.Length == 0) return null;
            var s = args.ToString().Trim();
            return s.Length == 0 ? null : s;
        }
        catch { return null; }
    }

    /// <summary>Substitutions identical to service.bat.</summary>
    public static string Substitute(string rawArgs, string binPath, GameFilterSettings gf, YouTubeWsSettings yws)
    {
        var (gfv, gftcp, gfudp) = gf.Vars();
        return rawArgs
            .Replace("%BIN%", ".\\", StringComparison.OrdinalIgnoreCase)
            .Replace("%LISTS%", "..\\lists\\", StringComparison.OrdinalIgnoreCase)
            .Replace("%LUA%", "..\\lua\\", StringComparison.OrdinalIgnoreCase)
            .Replace("%GameFilter%", gfv, StringComparison.OrdinalIgnoreCase)
            .Replace("%GameFilterTCP%", gftcp, StringComparison.OrdinalIgnoreCase)
            .Replace("%GameFilterUDP%", gfudp, StringComparison.OrdinalIgnoreCase)
            .Replace("%YoutubeWSOptions%", yws.OptionsVar(), StringComparison.OrdinalIgnoreCase)
            .Replace("%YoutubeWSProfile%", yws.ProfileVar(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Full service args: "--chdir " + substituted args (quotes escaped like upstream).</summary>
    public static string BuildServiceArgs(string rawArgs, GameFilterSettings gf, YouTubeWsSettings yws)
    {
        var sub = Substitute(rawArgs, "", gf, yws);
        var args = "--chdir " + sub;
        return args.Replace("\"", "\\\"");
    }

    public static List<StrategyInfo> LoadAll(string installDir, string? currentStrategy = null)
    {
        var gf = GameFilterSettings.Load(installDir);
        var yws = YouTubeWsSettings.Load(installDir);
        var result = new List<StrategyInfo>();
        foreach (var name in ListStrategyFiles(installDir))
        {
            var path = Path.Combine(installDir, name);
            var raw = ExtractRawArgs(path);
            if (raw == null) continue;
            var info = new StrategyInfo
            {
                FileName = name,
                DisplayName = Path.GetFileNameWithoutExtension(name),
                RawArgs = raw,
                BuiltArgs = BuildServiceArgs(raw, gf, yws),
                IsCurrent = currentStrategy != null &&
                            Path.GetFileNameWithoutExtension(name).Equals(currentStrategy, StringComparison.OrdinalIgnoreCase),
            };
            Analyze(info);
            result.Add(info);
        }
        return result;
    }

    /// <summary>Derives category, features and human description from the arguments.</summary>
    private static void Analyze(StrategyInfo s)
    {
        var name = s.DisplayName;
        if (name.Contains("FAKE TLS AUTO", StringComparison.OrdinalIgnoreCase)) { s.CategoryKey = "str.category.fake"; }
        else if (name.Contains("SIMPLE FAKE", StringComparison.OrdinalIgnoreCase)) { s.CategoryKey = "str.category.fake"; }
        else if (name.Contains("EXP", StringComparison.OrdinalIgnoreCase)) { s.CategoryKey = "str.category.exp"; }
        else if (name.Equals("general", StringComparison.OrdinalIgnoreCase)) { s.CategoryKey = "str.category.general"; }
        s.Category = Loc.Instance[s.CategoryKey];

        var feats = new List<string>();
        void Add(string key, string label)
        {
            var count = CountOccurrences(s.RawArgs, key);
            if (count > 0) feats.Add($"{label} ×{count}");
        }
        Add("--desync=fake", "fake");
        Add("--lua-desync=fake", "lua fake");
        Add("autohost", "autohost");
        Add("--desync=split", "split");
        Add("--desync=disorder", "disorder");
        Add("--desync=syndata", "syndata");
        Add("--desync=ipfrag", "ipfrag");
        Add("wssize", "wssize");
        Add("multidisorder", "multidisorder");
        Add("--timeout", "timeout");
        Add("--tamper", "tamper");

        bool quic = s.RawArgs.Contains("--filter-udp=443", StringComparison.OrdinalIgnoreCase) ||
                    s.RawArgs.Contains("--filter-udp=50000", StringComparison.OrdinalIgnoreCase);
        bool tls = s.RawArgs.Contains("--filter-tcp=443", StringComparison.OrdinalIgnoreCase);
        var ports = new List<string>();
        var m = System.Text.RegularExpressions.Regex.Match(s.RawArgs, @"--wf-tcp-out=([0-9,\-]+)");
        if (m.Success) ports.Add("TCP " + m.Groups[1].Value);
        m = System.Text.RegularExpressions.Regex.Match(s.RawArgs, @"--wf-udp-out=([0-9,\-]+)");
        if (m.Success) ports.Add("UDP " + Truncate(m.Groups[1].Value, 40));

        var summaryParts = new List<string>();
        if (feats.Count > 0) summaryParts.Add(string.Join(", ", feats));
        if (ports.Count > 0) summaryParts.Add(string.Join(" · ", ports));
        summaryParts.Add(quic ? "QUIC ✓" : "QUIC ✗");
        summaryParts.Add(tls ? "TLS ✓" : "TLS ✗");
        s.Summary = string.Join("  ·  ", summaryParts);

        s.Features = feats;
        var baseDesc = Loc.Instance[s.CategoryKey];
        s.Description = $"{baseDesc}. {s.Summary}";
    }

    private static int CountOccurrences(string haystack, string needle)
    {
        int count = 0, i = 0;
        while ((i = haystack.IndexOf(needle, i, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            count++;
            i += needle.Length;
        }
        return count;
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";
}

/// <summary>Windows-explorer style natural sort (2 < 10).</summary>
public class NaturalComparer : IComparer<string>
{
    public int Compare(string? x, string? y)
    {
        if (x == y) return 0;
        if (x == null) return -1;
        if (y == null) return 1;
        int ix = 0, iy = 0;
        while (ix < x.Length && iy < y.Length)
        {
            char cx = x[ix], cy = y[iy];
            if (char.IsDigit(cx) && char.IsDigit(cy))
            {
                int sx = ix, sy = iy;
                while (ix < x.Length && char.IsDigit(x[ix])) ix++;
                while (iy < y.Length && char.IsDigit(y[iy])) iy++;
                var nx = x[sx..ix].TrimStart('0');
                var ny = y[sy..iy].TrimStart('0');
                int cmp = nx.Length != ny.Length ? nx.Length.CompareTo(ny.Length) : string.CompareOrdinal(nx, ny);
                if (cmp != 0) return cmp;
            }
            else
            {
                int cmp = char.ToUpperInvariant(cx).CompareTo(char.ToUpperInvariant(cy));
                if (cmp != 0) return cmp;
                ix++; iy++;
            }
        }
        return (x.Length - ix).CompareTo(y.Length - iy);
    }
}
