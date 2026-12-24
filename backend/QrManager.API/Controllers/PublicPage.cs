using System.Net;
using Microsoft.AspNetCore.Mvc;
using QrManager.Application.Services.Branding;

namespace QrManager.API.Controllers;

/// <summary>The branding of a public page. Every value is encoded when it is rendered.</summary>
public sealed record PageBrand(string Name, string? LogoDataUrl = null, string? AccentColor = null, string? SupportUrl = null);

/// <summary>The small page people see when a short link does not redirect. No script, no external files.</summary>
public static class PublicPage
{
    public const string ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; img-src data:; form-action 'self'; frame-ancestors 'none'";

    /// <param name="reportUrl">Always shown, whatever the branding: anyone can report a harmful code.</param>
    /// <param name="trustedHtml">Markup placed under the text, such as a form. The caller encodes any value in it. On a branded page it adds a line that names us.</param>
    public static ContentResult Render(int status, string title, string text, string reportUrl, PageBrand? brand = null, string trustedHtml = "")
    {
        static string E(string value) => WebUtility.HtmlEncode(value);
        var accent = brand?.AccentColor is { Length: 7 } color && color[0] == '#' && color[1..].All(char.IsAsciiHexDigit) ? color : "#1F5FD0";
        var logo = brand?.LogoDataUrl is { } data && data.StartsWith("data:image/", StringComparison.Ordinal) ? $"<img src=\"{E(data)}\" alt=\"\">" : "";
        var header = brand is null ? "" : $"<header>{logo}<b>{E(brand.Name)}</b></header>";
        var support = brand?.SupportUrl is { } link && link.StartsWith("https://", StringComparison.Ordinal) ? $"<p><a href=\"{E(link)}\" rel=\"noopener noreferrer nofollow\">Contact {E(brand.Name)}</a></p>" : "";
        // Where a visitor types something into a branded page, they must see who really runs it.
        var platform = brand is not null && trustedHtml.Length > 0 ? $"<p><small>This page is provided by {BrandName.Platform} for its customer. Never enter a bank, email or other account password here.</small></p>" : "";
        return new ContentResult
        {
            StatusCode = status,
            ContentType = "text/html; charset=utf-8",
            Content = $$"""
                <!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta name="robots" content="noindex"><title>{{E(title)}}</title>
                <style>body{font:16px/1.6 system-ui,sans-serif;margin:0;min-height:100vh;display:grid;place-items:center;background:#F3F6FB;color:#1b2430}main{max-width:420px;margin:16px;padding:32px;background:#fff;border:1px solid #E3E8F1;border-radius:12px}h1{font-size:22px;margin:0 0 8px}a{color:{{accent}}}header{display:flex;gap:10px;align-items:center;margin-bottom:20px}header img{height:36px;max-width:140px;object-fit:contain}input{font:inherit;width:100%;box-sizing:border-box;padding:10px;border:1px solid #B9C3D3;border-radius:8px}button{font:inherit;margin:12px 0;padding:10px 18px;border:0;border-radius:8px;background:{{accent}};color:#fff}</style></head>
                <body><main>{{header}}<h1>{{E(title)}}</h1><p>{{E(text)}}</p>{{trustedHtml}}{{support}}<p><a href="{{E(reportUrl)}}">Report a problem with this link</a></p>{{platform}}</main></body></html>
                """,
        };
    }
}
