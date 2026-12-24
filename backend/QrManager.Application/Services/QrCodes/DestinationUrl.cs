using System.Net;
using System.Net.Sockets;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Domain.Entities;
using QrManager.Application.Services.Branding;

namespace QrManager.Application.Services.QrCodes;

/// <summary>Format rules for a web destination.</summary>
public static class DestinationUrl
{
    public static string Normalize(string? value)
    {
        var text = value?.Trim() ?? string.Empty;
        if (text.Length is 0 or > 2048) throw new AppException("Enter a link of 2,048 characters or fewer.");
        if (!text.Contains("://", StringComparison.Ordinal) && !LooksLikeScheme(text)) text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            throw new AppException("Only http and https links are allowed.");
        if (uri.UserInfo.Length > 0) throw new AppException("Remove the user name or password from the link.");
        if (uri.HostNameType == UriHostNameType.Dns && !uri.Host.Contains('.')) throw new AppException("Enter a full public link such as https://example.com.");
        if (uri.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6 && IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip) && !IsPublic(ip))
            throw new AppException("Links to private network addresses are not allowed.");
        return uri.AbsoluteUri;
    }

    private static bool LooksLikeScheme(string text)
    {
        var colon = text.IndexOf(':');
        // "shop.example:8080/x" is a host with a port; "javascript:x" and "data:x" are schemes.
        return colon > 0 && !text[..colon].Contains('.') && !text[..colon].Contains('/');
    }

    private static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return false;
        if (address.AddressFamily == AddressFamily.InterNetworkV6) return !(address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal || address.IsIPv6SiteLocal || address.Equals(IPAddress.IPv6Any));
        var b = address.GetAddressBytes();
        return !(b[0] is 0 or 10 or 127 or >= 224 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254) || (b[0] == 100 && b[1] is >= 64 and <= 127));
    }
}

public interface IDestinationPolicy
{
    /// <summary>The normalized link, or an <see cref="AppException"/> explaining why it is refused.</summary>
    Task<string> CheckAsync(string? url, CancellationToken ct = default);
    Task<bool> IsBlockedAsync(string url, CancellationToken ct = default);
}

/// <summary>Adds the platform's blocked-domain list and refuses links back to our own short links (redirect loops).</summary>
public sealed class DestinationPolicy(IRepository<BlockedDomain> blocked, ShortLinkHosts hosts, IDomainDirectory directory) : IDestinationPolicy
{
    public async Task<string> CheckAsync(string? url, CancellationToken ct = default)
    {
        var normalized = DestinationUrl.Normalize(url);
        // By host, whatever the scheme or path, and for every organization's domain: two customers could build a loop together.
        var host = new Uri(normalized).IdnHost;
        if (ShortLinkHosts.Clean(host) == hosts.Standard || await directory.FindOwnerAsync(host, ct) is not null)
            throw new AppException("A QR code can't point to another short link of this service.");
        if (await IsBlockedAsync(normalized, ct)) throw new AppException("This website is blocked for safety reasons.");
        return normalized;
    }

    public async Task<bool> IsBlockedAsync(string url, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return true;
        // The domain and every parent: blocking example.com also blocks shop.example.com.
        var labels = uri.IdnHost.ToLowerInvariant().TrimEnd('.').Split('.');
        var names = Enumerable.Range(0, Math.Max(labels.Length - 1, 1)).Select(i => string.Join('.', labels[i..])).ToList();
        return await blocked.Query().AnySafeAsync(d => d.IsActive && names.Contains(d.DomainName), ct);
    }
}
