using System.IO;
using System.Text.RegularExpressions;

namespace ZapretLauncher.Core;

/// <summary>
/// Port of the upstream game_filter.enabled logic: mode / tcp / udp port ranges.
/// Variables follow service.bat exactly (disabled → literal "12" placeholder).
/// </summary>
public class GameFilterSettings
{
    public string Mode { get; set; } = "disabled"; // disabled | all | tcp | udp
    public string Tcp { get; set; } = "1024-65535";
    public string Udp { get; set; } = "1024-65535";

    public static GameFilterSettings Load(string installDir)
    {
        var s = new GameFilterSettings();
        try
        {
            var f = Path.Combine(installDir, "game_filter.enabled");
            if (!File.Exists(f)) return s;
            foreach (var line in File.ReadLines(f))
            {
                var t = line.Trim();
                if (t.StartsWith("mode=", StringComparison.OrdinalIgnoreCase)) s.Mode = t[5..].Trim().ToLowerInvariant();
                else if (t.StartsWith("tcp=", StringComparison.OrdinalIgnoreCase)) s.Tcp = t[4..].Trim();
                else if (t.StartsWith("udp=", StringComparison.OrdinalIgnoreCase)) s.Udp = t[4..].Trim();
            }
        }
        catch { }
        if (s.Mode != "all" && s.Mode != "tcp" && s.Mode != "udp") s.Mode = "disabled";
        return s;
    }

    public void Save(string installDir)
    {
        try
        {
            var f = Path.Combine(installDir, "game_filter.enabled");
            if (Mode == "disabled")
            {
                if (File.Exists(f)) File.Delete(f);
                return;
            }
            File.WriteAllLines(f, new[] { $"mode={Mode}", $"tcp={Tcp}", $"udp={Udp}" });
        }
        catch (Exception ex) { Logger.Error("gamefilter.save", ex); }
    }

    public static bool IsValidPortList(string list)
    {
        if (string.IsNullOrWhiteSpace(list)) return false;
        foreach (var tok in list.Split(','))
        {
            if (!Regex.IsMatch(tok.Trim(), @"^[1-9][0-9]*(-[1-9][0-9]*)?$")) return false;
            var parts = tok.Split('-');
            if (!int.TryParse(parts[0], out int a) || a < 1 || a > 65535) return false;
            if (parts.Length == 2)
            {
                if (!int.TryParse(parts[1], out int b) || b < 1 || b > 65535 || a > b) return false;
            }
        }
        return true;
    }

    /// <summary>(%GameFilter%, %GameFilterTCP%, %GameFilterUDP%) — exact upstream semantics.</summary>
    public (string gf, string tcp, string udp) Vars()
    {
        switch (Mode)
        {
            case "all": return (Tcp, Tcp, Udp);
            case "tcp": return (Tcp, Tcp, "12");
            case "udp": return (Udp, "12", Udp);
            default: return ("12", "12", "12");
        }
    }

    public string StatusText => Mode switch
    {
        "all" => "TCP + UDP",
        "tcp" => "TCP",
        "udp" => "UDP",
        _ => "disabled",
    };
}
