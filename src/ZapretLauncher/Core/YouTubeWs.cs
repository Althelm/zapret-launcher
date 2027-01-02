using System.IO;

namespace ZapretLauncher.Core;

/// <summary>
/// Port of the upstream youtube_ws.enabled logic (ws-fake / ws-disorder / ws-disorder2).
/// Produces the exact %YoutubeWSOptions% / %YoutubeWSProfile% variables of service.bat.
/// </summary>
public class YouTubeWsSettings
{
    public string Mode { get; set; } = "ws-disorder"; // disabled | ws-fake | ws-disorder | ws-disorder2

    public static string[] Modes { get; } = { "disabled", "ws-fake", "ws-disorder", "ws-disorder2" };

    public static YouTubeWsSettings Load(string installDir)
    {
        var s = new YouTubeWsSettings();
        try
        {
            var f = Path.Combine(installDir, "youtube_ws.enabled");
            if (!File.Exists(f)) return s;
            foreach (var line in File.ReadLines(f))
            {
                var t = line.Trim();
                if (t.StartsWith("mode=", StringComparison.OrdinalIgnoreCase))
                    s.Mode = t[5..].Trim().ToLowerInvariant();
            }
        }
        catch { }
        if (!Modes.Contains(s.Mode)) s.Mode = "ws-disorder";
        return s;
    }

    public void Save(string installDir)
    {
        try
        {
            var f = Path.Combine(installDir, "youtube_ws.enabled");
            if (Mode == "disabled")
            {
                if (File.Exists(f)) File.Delete(f);
                return;
            }
            File.WriteAllText(f, $"mode={Mode}{Environment.NewLine}");
        }
        catch (Exception ex) { Logger.Error("ytws.save", ex); }
    }

    /// <summary>%YoutubeWSOptions% — exact upstream value (paths relative to bin\).</summary>
    public string OptionsVar()
    {
        if (Mode == "disabled") return "";
        var blob = Mode == "ws-fake" ? " --blob=gz:0x00000000" : "";
        return "--wf-tcp-empty=1 --ipcache-hostname=1 --lua-init=@\"..\\lua\\wssize-retry.lua\"" + blob;
    }

    /// <summary>%YoutubeWSProfile% — exact upstream value.</summary>
    public string ProfileVar()
    {
        if (Mode == "disabled") return "";
        var actions = Mode switch
        {
            "ws-fake" => "--lua-desync=fake:blob=gz:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=5 --lua-desync=multidisorder:pos=1,midsld:ip_id=zero",
            "ws-disorder" => "--lua-desync=multidisorder:pos=1,midsld-1:ip_id=zero",
            "ws-disorder2" => "--lua-desync=multidisorder:pos=1,sld+2,midsld+2,endhost-3:ip_id=zero",
            _ => "",
        };
        return "--name=GooglevideoWS --filter-tcp=443 --hostlist-domains=googlevideo.com --payload=all " +
               "--lua-desync=wssize_first_retry --lua-desync=wssize_fixer:wsize=1:scale=1 --payload=tls_client_hello " +
               actions + " --new";
    }

    public bool Enabled => Mode != "disabled";
}
