namespace QrManager.Application.Common.Models;

/// <summary>Section <c>CustomDomains</c>. Every value is optional.</summary>
public sealed class CustomDomainOptions
{
    /// <summary>DNS over HTTPS service with the JSON format of Cloudflare and Google (https://dns.google/resolve).</summary>
    public string DnsUrl { get; set; } = "https://cloudflare-dns.com/dns-query";

    /// <summary>Host customers point their CNAME at. Empty = the host of App:ShortLinkBaseUrl.</summary>
    public string? CnameTarget { get; set; }

    /// <summary>
    /// Other host names of this API, comma-separated, such as qr-manager.azurewebsites.net. Short links on a host that is neither ours nor
    /// a verified custom domain answer 404, so a proxy that rewrites the Host header needs its host here.
    /// </summary>
    public string OwnHosts { get; set; } = "";

    /// <summary>Secret of the certificate check that a proxy calls. Empty = only callers on this machine may use it.</summary>
    public string? InternalKey { get; set; }
}
