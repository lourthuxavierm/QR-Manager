using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using QrManager.API.Startup;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Branding;
using QrManager.Application.Services.QrCodes;

namespace QrManager.API.Controllers;

/// <summary>
/// The short links printed in dynamic codes: <c>GET /r/{code}</c>. A temporary redirect with no-store, so a changed or
/// paused destination takes effect on the next scan.
/// </summary>
[ApiController, AllowAnonymous, EnableRateLimiting(RateLimits.Redirect)]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class RedirectController(IRedirectService redirects, IBrandingService branding, IConfiguration configuration, IOptions<AppOptions> options) : ControllerBase
{
    [HttpGet("/r/{code}"), HttpHead("/r/{code}")]
    public async Task<IActionResult> Follow(string code, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        // Set only when a trusted CDN writes this header; otherwise a visitor could send any country.
        var countryHeader = configuration["Redirect:CountryHeader"];
        var headers = Request.Headers;
        var preview = HttpMethods.IsHead(Request.Method) || headers["Sec-Purpose"].ToString().Contains("prefetch", StringComparison.OrdinalIgnoreCase)
            || headers["Purpose"].ToString().Contains("prefetch", StringComparison.OrdinalIgnoreCase);
        var result = await redirects.ResolveAsync(code, new ScanRequest(headers.UserAgent.ToString(), headers.Referer.ToString(),
            string.IsNullOrEmpty(countryHeader) ? null : headers[countryHeader].ToString(), preview, DomainOwner), ct);
        return result.Outcome switch
        {
            RedirectOutcome.Redirect => Redirect(result.Url!),
            RedirectOutcome.Paused => await PageAsync(code, 200, "This QR code is paused", "Its owner has paused it for now. Try again later.", ct),
            RedirectOutcome.Archived => await PageAsync(code, 410, "This QR code is no longer used", "Its owner has retired it.", ct),
            // Never branded: the owner of a blocked code gets no trust from us.
            RedirectOutcome.Blocked => Page(451, "This link is blocked", "We blocked it after a safety review."),
            _ => await PageAsync(code, 404, "QR code not found", "Check that the whole code was scanned.", ct),
        };
    }

    /// <summary>Owner of the custom domain the visitor used; null on our own hosts.</summary>
    private long? DomainOwner => HttpContext.Features.Get<CustomHost>()?.OrganizationId;

    /// <summary>A page with the brand of the code's organization. The brand is read only here, so a redirect never waits for it.</summary>
    private async Task<ContentResult> PageAsync(string code, int status, string title, string text, CancellationToken ct, string trustedHtml = "") =>
        Page(status, title, text, await branding.FindForPageAsync(code, DomainOwner, ct) is { } b ? new PageBrand(b.Name, b.Logo, b.AccentColor, b.SupportUrl) : null, trustedHtml);

    private ContentResult Page(int status, string title, string text, PageBrand? brand = null, string trustedHtml = "")
    {
        Response.Headers.ContentSecurityPolicy = PublicPage.ContentSecurityPolicy;
        return PublicPage.Render(status, title, text, $"{options.Value.WebBaseUrl.TrimEnd('/')}/report", brand, trustedHtml);
    }
}
