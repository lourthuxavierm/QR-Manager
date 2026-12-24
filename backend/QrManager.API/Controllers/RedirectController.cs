using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using QrManager.API.Startup;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.QrCodes;

namespace QrManager.API.Controllers;

/// <summary>
/// The short links printed in dynamic codes: <c>GET /r/{code}</c>. A temporary redirect with no-store, so a changed or
/// paused destination takes effect on the next scan.
/// </summary>
[ApiController, AllowAnonymous, EnableRateLimiting(RateLimits.Redirect)]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class RedirectController(IRedirectService redirects, IConfiguration configuration, IOptions<AppOptions> options) : ControllerBase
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
            string.IsNullOrEmpty(countryHeader) ? null : headers[countryHeader].ToString(), preview), ct);
        return result.Outcome switch
        {
            RedirectOutcome.Redirect => Redirect(result.Url!),
            RedirectOutcome.Paused => Page(200, "This QR code is paused", "Its owner has paused it for now. Try again later."),
            RedirectOutcome.Archived => Page(410, "This QR code is no longer used", "Its owner has retired it."),
            RedirectOutcome.Blocked => Page(451, "This link is blocked", "We blocked it after a safety review."),
            _ => Page(404, "QR code not found", "Check that the whole code was scanned."),
        };
    }

    private ContentResult Page(int status, string title, string text)
    {
        Response.Headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; frame-ancestors 'none'";
        var report = WebUtility.HtmlEncode($"{options.Value.WebBaseUrl.TrimEnd('/')}/report");
        return new ContentResult
        {
            StatusCode = status,
            ContentType = "text/html; charset=utf-8",
            Content = $$"""
                <!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta name="robots" content="noindex"><title>{{title}}</title>
                <style>body{font:16px/1.6 system-ui,sans-serif;margin:0;min-height:100vh;display:grid;place-items:center;background:#F3F6FB;color:#1b2430}main{max-width:420px;margin:16px;padding:32px;background:#fff;border:1px solid #E3E8F1;border-radius:12px}h1{font-size:22px;line-height:1.3;margin:0 0 8px}p{margin:0 0 16px;color:#4a5565}a{color:#0A3D91}</style></head>
                <body><main><h1>{{title}}</h1><p>{{text}}</p><a href="{{report}}">Report a problem with this link</a></main></body></html>
                """,
        };
    }
}
