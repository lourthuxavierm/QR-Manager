using Microsoft.Extensions.Options;
using QrManager.Application.Common.Models;

namespace QrManager.Application.Services.Branding;

/// <summary>Which host names are ours. Needs no database, so a redirect on our own domain costs nothing extra.</summary>
public sealed class ShortLinkHosts
{
    private readonly HashSet<string> _own;
    private readonly HashSet<string> _ownRegistrable;

    public ShortLinkHosts(IOptions<AppOptions> app, IOptions<CustomDomainOptions> domains)
    {
        Standard = HostOf(app.Value.ShortLinkBaseUrl) ?? "localhost";
        CnameTarget = string.IsNullOrWhiteSpace(domains.Value.CnameTarget) ? Standard : Clean(domains.Value.CnameTarget);
        var names = (domains.Value.OwnHosts ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(Clean)
            .Append(Standard).Append(CnameTarget).Append(HostOf(app.Value.WebBaseUrl) ?? "localhost");
        _own = [.. names];
        _ownRegistrable = [.. _own.Where(DomainName.IsPublicName).Select(DomainName.Registrable)];
    }

    /// <summary>The host of our own short links: qr.antonysoft.com in Production.</summary>
    public string Standard { get; }
    public string CnameTarget { get; }

    /// <summary>Our hosts, plus names no customer can own: localhost, IP addresses and container names of health probes and proxies.</summary>
    public bool IsOwn(string? host) => string.IsNullOrEmpty(host) || _own.Contains(Clean(host)) || !DomainName.IsPublicName(Clean(host));

    /// <summary>One of our hosts, a parent or anything else under the same registered domain. Nobody may claim those.</summary>
    public bool IsUnderOurDomain(string name) => _own.Contains(name) || _ownRegistrable.Contains(DomainName.Registrable(name));

    public static string Clean(string host) => host.Trim().TrimEnd('.').ToLowerInvariant();

    private static string? HostOf(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Host.Length > 0 ? Clean(uri.IdnHost) : null;
}
