using QrManager.Application.Services.Auth;

namespace QrManager.API.Authorization;

/// <summary>
/// Ties a visit to an outside provider to this browser. SameSite=Lax, because the provider sends the browser back with a
/// link from its own site; Strict would hide the cookie then. The refresh token stays in its own Strict cookie.
/// </summary>
public sealed class ExternalSignInCookie
{
    public const string CookieName = "qrm_external";
    public const string CookiePath = "/api/v1/auth/google";

    public string? Read(HttpRequest request) => request.Cookies.TryGetValue(CookieName, out var value) && value.Length > 0 ? value : null;

    public void Issue(HttpContext context, StartedExternalSignIn started) => context.Response.Cookies.Append(CookieName, started.CookieToken, Options(started.ExpiresAt));

    public void Clear(HttpContext context) => context.Response.Cookies.Delete(CookieName, Options(null));

    private static CookieOptions Options(DateTime? expiresAt) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Lax,
        Path = CookiePath,
        IsEssential = true,
        Expires = expiresAt is { } at ? new DateTimeOffset(DateTime.SpecifyKind(at, DateTimeKind.Utc)) : null,
    };
}
