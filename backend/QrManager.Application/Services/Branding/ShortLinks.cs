using Microsoft.Extensions.Options;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Billing;
using QrManager.Domain.Entities;

namespace QrManager.Application.Services.Branding;

/// <summary>The only place that builds the short link of a code. Never use <see cref="AppOptions.ShortLink"/> for a code directly: it may be printed with a custom domain.</summary>
public interface IShortLinks
{
    /// <summary>The link inside the printed symbol. It depends only on the code, never on today's default domain or plan.</summary>
    Task<string> ForAsync(QrCode code, CancellationToken ct = default);
    /// <summary>The same code on our own domain, which always works too.</summary>
    string Standard(QrCode code);
    /// <summary>The domain for codes created now, or null for our own.</summary>
    Task<CustomDomain?> DomainForNewCodesAsync(long organizationId, CancellationToken ct = default);
    /// <summary>Start of the links of codes created now, such as https://qr.antonysoft.com/r/.</summary>
    Task<string> StartForNewCodesAsync(long organizationId, CancellationToken ct = default);
}

public sealed class ShortLinks(IRepository<CustomDomain> domains, IEntitlementService entitlements, IOptions<AppOptions> options) : IShortLinks
{
    private readonly Dictionary<long, string> _names = [];

    public async Task<string> ForAsync(QrCode code, CancellationToken ct = default)
    {
        if (code.ShortDomainId is not { } id) return Standard(code);
        if (!_names.TryGetValue(id, out var name))
        {
            // Fail rather than draw another link than the printed one. The foreign key makes this impossible in practice.
            name = await domains.Query().Where(d => d.OrganizationId == code.OrganizationId && d.Id == id).Select(d => d.DomainName).FirstOrDefaultSafeAsync(ct)
                ?? throw new InvalidOperationException($"The short-link domain of code {code.Id} is missing.");
            _names[id] = name;
        }
        return Start(name) + code.ShortCode;
    }

    public string Standard(QrCode code) => options.Value.ShortLink(code.ShortCode!);

    public async Task<CustomDomain?> DomainForNewCodesAsync(long organizationId, CancellationToken ct = default)
    {
        var domain = await domains.Query().FirstOrDefaultSafeAsync(d => d.OrganizationId == organizationId && d.IsDefault, ct);
        return domain?.TakesNewCodes == true && (await entitlements.GetAsync(organizationId, ct)).Allows(Features.CustomDomain) ? domain : null;
    }

    public async Task<string> StartForNewCodesAsync(long organizationId, CancellationToken ct = default) =>
        await DomainForNewCodesAsync(organizationId, ct) is { } domain ? Start(domain.DomainName) : options.Value.ShortLink("");

    private static string Start(string domain) => $"https://{domain}/r/";
}
