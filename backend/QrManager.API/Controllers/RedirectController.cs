using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using QrManager.API.Startup;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Branding;
using QrManager.Application.Services.CodeRules;
using QrManager.Application.Services.QrCodes;

namespace QrManager.API.Controllers;

/// <summary>
/// The short links printed in dynamic codes: <c>GET /r/{code}</c>. A temporary redirect with no-store, so a changed or
/// paused destination takes effect on the next scan. A code with a password shows a small form that posts back here.
/// </summary>
[ApiController, AllowAnonymous, EnableRateLimiting(RateLimits.Redirect)]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class RedirectController(IRedirectService redirects, IBrandingService branding, IConfiguration configuration, IOptions<AppOptions> options) : ControllerBase
{
    /// <summary>Set only when a trusted CDN writes this header; otherwise a visitor could send any country.</summary>
    public const string CountryHeaderSetting = "Redirect:CountryHeader";

    /// <summary>
    /// The password page has no form-action. Chrome and Safari also apply it to the redirect that answers the form, so 'self'
    /// would block the destination, and naming the destination would reveal it. The page has no script and every value is encoded.
    /// </summary>
    private const string PasswordPagePolicy = "default-src 'none'; style-src 'unsafe-inline'; img-src data:; base-uri 'none'; frame-ancestors 'none'";

    [HttpGet("/r/{code}"), HttpHead("/r/{code}")]
    public async Task<IActionResult> Follow(string code, CancellationToken ct) => await AnswerAsync(code, await redirects.ResolveAsync(code, Scan(), ct), ct);

    /// <summary>The password form. Read here instead of bound, so no framework log can hold the password.</summary>
    [HttpPost("/r/{code}"), EnableRateLimiting(RateLimits.CodePassword), RequestSizeLimit(8 * 1024)]
    public async Task<IActionResult> Unlock(string code, CancellationToken ct)
    {
        var password = Request.HasFormContentType ? (await Request.ReadFormAsync(ct))["password"].ToString() : null;
        return await AnswerAsync(code, await redirects.UnlockAsync(code, password, CodePasswordGuard.AddressKey(HttpContext.Connection.RemoteIpAddress), Scan(), ct), ct);
    }

    private ScanRequest Scan()
    {
        var headers = Request.Headers;
        var countryHeader = configuration[CountryHeaderSetting];
        var preview = HttpMethods.IsHead(Request.Method) || headers["Sec-Purpose"].ToString().Contains("prefetch", StringComparison.OrdinalIgnoreCase)
            || headers["Purpose"].ToString().Contains("prefetch", StringComparison.OrdinalIgnoreCase);
        return new ScanRequest(headers.UserAgent.ToString(), headers.Referer.ToString(),
            string.IsNullOrEmpty(countryHeader) ? null : headers[countryHeader].ToString(), preview, headers.AcceptLanguage.ToString(), DomainOwner);
    }

    /// <summary>Owner of the custom domain the visitor used; null on our own hosts.</summary>
    private long? DomainOwner => HttpContext.Features.Get<CustomHost>()?.OrganizationId;

    private async Task<IActionResult> AnswerAsync(string code, Application.Services.QrCodes.RedirectResult result, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        switch (result.Outcome)
        {
            case RedirectOutcome.Redirect when HttpMethods.IsPost(Request.Method):
                Response.Headers.Location = result.Url;
                return StatusCode(StatusCodes.Status303SeeOther); // the browser must not send the password on
            case RedirectOutcome.Redirect: return Redirect(result.Url!);
            case RedirectOutcome.PasswordRequired: return await PasswordPageAsync(code, 200, "Enter the password to open this link.", result.Hint, ct);
            case RedirectOutcome.WrongPassword: return await PasswordPageAsync(code, 403, "That password isn't right. Try again.", result.Hint, ct);
            case RedirectOutcome.TooManyAttempts:
                Response.Headers.RetryAfter = "600";
                return await PageAsync(code, 429, "Too many wrong passwords", "Wait ten minutes, then scan the code again.", ct);
            case RedirectOutcome.Unavailable:
                Response.Headers.RetryAfter = "30";
                return await PageAsync(code, 503, "This link can't open right now", "Try again in a minute.", ct);
            case RedirectOutcome.NotStarted: return await PageAsync(code, 200, "This QR code isn't available yet", "Its owner has set a later start. Try again then.", ct);
            case RedirectOutcome.Ended: return await PageAsync(code, 410, "This QR code has ended", "Its owner set an end date, and it has passed.", ct);
            case RedirectOutcome.Paused: return await PageAsync(code, 200, "This QR code is paused", "Its owner has paused it for now. Try again later.", ct);
            case RedirectOutcome.Archived: return await PageAsync(code, 410, "This QR code is no longer used", "Its owner has retired it.", ct);
            // Never branded: the owner of a blocked code gets no trust from us.
            case RedirectOutcome.Blocked: return Page(451, "This link is blocked", "We blocked it after a safety review.");
            default: return await PageAsync(code, 404, "QR code not found", "Check that the whole code was scanned.", ct);
        }
    }

    private Task<ContentResult> PasswordPageAsync(string code, int status, string text, string? hint, CancellationToken ct)
    {
        var hintLine = hint is null ? "" : $"<p id=\"hint\">Hint: {WebUtility.HtmlEncode(hint)}</p>";
        var form = $"""
            {hintLine}<form method="post"><label for="password">Password</label>
            <input id="password" name="password" type="password" required maxlength="{CodeRuleService.MaxPassword}" autocomplete="off"{(hint is null ? "" : " aria-describedby=\"hint\"")}>
            <button type="submit">Open link</button></form>
            """;
        return PageAsync(code, status, "This link has a password", text, ct, form, PasswordPagePolicy);
    }

    /// <summary>A page with the brand of the code's organization. The brand is read only here, so a redirect never waits for it.</summary>
    private async Task<ContentResult> PageAsync(string code, int status, string title, string text, CancellationToken ct, string trustedHtml = "", string policy = PublicPage.ContentSecurityPolicy) =>
        Page(status, title, text, await branding.FindForPageAsync(code, DomainOwner, ct) is { } b ? new PageBrand(b.Name, b.Logo, b.AccentColor, b.SupportUrl) : null, trustedHtml, policy);

    private ContentResult Page(int status, string title, string text, PageBrand? brand = null, string trustedHtml = "", string policy = PublicPage.ContentSecurityPolicy)
    {
        Response.Headers.ContentSecurityPolicy = policy;
        return PublicPage.Render(status, title, text, $"{options.Value.WebBaseUrl.TrimEnd('/')}/report", brand, trustedHtml);
    }
}
