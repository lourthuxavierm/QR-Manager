namespace QrManager.Application.Services.Analytics;

/// <summary>Broad device categories from the user agent. The full user agent is not stored.</summary>
public sealed record ClientInfo(string Device, string Browser, string OperatingSystem, bool IsBot)
{
    private static readonly string[] Bots =
    [
        "bot", "crawler", "spider", "slurp", "facebookexternalhit", "whatsapp/", "telegram", "slack", "discord", "preview", "curl/", "wget/", "python-", "python/",
        "headless", "monitor", "uptime", "go-http-client", "java/", "okhttp", "axios", "node-fetch", "postman", "lighthouse", "embedly", "skypeuripreview",
    ];

    public static ClientInfo Parse(string? userAgent)
    {
        var ua = userAgent?.ToLowerInvariant() ?? string.Empty;
        if (ua.Length == 0 || Bots.Any(ua.Contains)) return new("Bot", "Other", "Other", true);
        var os = ua.Contains("iphone") || ua.Contains("ipad") || ua.Contains("ipod") ? "iOS"
            : ua.Contains("android") ? "Android"
            : ua.Contains("windows") ? "Windows"
            : ua.Contains("mac os") ? "macOS"
            : ua.Contains("cros") ? "ChromeOS"
            : ua.Contains("linux") ? "Linux" : "Other";
        var device = ua.Contains("ipad") || ua.Contains("tablet") || (os == "Android" && !ua.Contains("mobile")) ? "Tablet"
            : os is "iOS" or "Android" || ua.Contains("mobile") ? "Mobile" : "Desktop";
        // Order matters: most browsers also name Chrome or Safari.
        var browser = ua.Contains("edg/") || ua.Contains("edga/") || ua.Contains("edgios/") ? "Edge"
            : ua.Contains("samsungbrowser") ? "Samsung Internet"
            : ua.Contains("opr/") || ua.Contains("opera") ? "Opera"
            : ua.Contains("firefox/") || ua.Contains("fxios/") ? "Firefox"
            : ua.Contains("chrome/") || ua.Contains("crios/") ? "Chrome"
            : ua.Contains("safari/") ? "Safari" : "Other";
        return new(device, browser, os, false);
    }
}
