using System.Globalization;
using QrManager.Application.Common.Exceptions;

namespace QrManager.Application.Services.Branding;

/// <summary>Rules for a host name that a customer may connect.</summary>
public static class DomainName
{
    // "_qrmanager." must still fit in front of it.
    private const int MaxLength = 240;
    private static readonly HashSet<string> ReservedEndings = ["localhost", "local", "internal", "test", "example", "invalid", "lan", "home", "corp", "onion", "arpa", "alt"];
    // Second-level names that registries sell under, as in co.in or com.sg. Not the full public suffix list: an unknown
    // suffix only means a shorter name is accepted, and the owner must still prove control of it in DNS.
    private static readonly HashSet<string> RegistryNames =
        ["co", "com", "net", "org", "gov", "edu", "ac", "gen", "firm", "ind", "res", "nic", "mil", "or", "ne", "go", "gob", "nom", "sch", "info", "biz", "ltd", "plc", "me"];

    /// <summary>Lowercase ASCII (punycode for other scripts), or an <see cref="AppException"/> that says what is wrong.</summary>
    public static string Normalize(string? value)
    {
        const string bad = "Enter a domain such as qr.yourshop.com.";
        var text = value?.Trim() ?? "";
        // People paste a whole address.
        foreach (var scheme in new[] { "https://", "http://" })
            if (text.StartsWith(scheme, StringComparison.OrdinalIgnoreCase)) text = text[scheme.Length..];
        text = text.TrimEnd('/').TrimEnd('.');
        if (text.Length is 0 or > 253) throw new AppException(bad);
        string name;
        try
        {
            var mapping = new IdnMapping { UseStd3AsciiRules = true };
            name = mapping.GetAscii(text).ToLowerInvariant();
            _ = mapping.GetUnicode(name); // an xn-- label that does not decode is refused
        }
        catch (ArgumentException) { throw new AppException(bad); }
        if (name.Length > MaxLength || Uri.CheckHostName(name) != UriHostNameType.Dns || !IsPublicName(name)) throw new AppException(bad);
        if (name.Split('.').Length <= Registrable(name).Split('.').Length)
            throw new AppException("Use a subdomain such as qr.yourshop.com. The CNAME record we need can't be placed on the main domain, which usually holds your website.");
        return name;
    }

    /// <summary>False for IP addresses, single words and names that never exist on the public internet. No customer can own such a name.</summary>
    public static bool IsPublicName(string host)
    {
        var last = host[(host.LastIndexOf('.') + 1)..];
        return last.Length < host.Length && last.Length > 1 && !last.All(char.IsAsciiDigit) && !host.Contains(':') && !ReservedEndings.Contains(last);
    }

    /// <summary>The part someone registers: theirshop.com of qr.theirshop.com, theirshop.co.in of qr.theirshop.co.in.</summary>
    public static string Registrable(string host)
    {
        var labels = host.Split('.');
        var size = labels.Length >= 2 && labels[^1].Length == 2 && RegistryNames.Contains(labels[^2]) ? 3 : 2;
        return string.Join('.', labels[^Math.Min(size, labels.Length)..]);
    }
}
