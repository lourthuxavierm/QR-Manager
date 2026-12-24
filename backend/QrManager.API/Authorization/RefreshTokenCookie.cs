using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using QrManager.Application.Services.Auth;

namespace QrManager.API.Authorization;

/// <summary>The body of every sign-in answer: a session, or only <c>TwoStep</c> when a code is still needed.</summary>
public sealed record SessionBody(string? AccessToken, DateTime? ExpiresAt, string? RefreshToken, SessionUserDto? User, TwoStepChallengeDto? TwoStep = null);

/// <summary>
/// Refresh-token transport for the web app: an HttpOnly, Secure cookie the browser sends to the API and page
/// scripts cannot read. A client opts in with the <see cref="TransportHeader"/> header; tokens then travel only in the
/// cookie and the response body leaves <c>refreshToken</c> empty. Other clients keep sending the token in the body.
/// The opt-in header also forces a CORS preflight, so another site cannot make the browser send the cookie with it.
/// SameSite comes from <c>Auth:RefreshCookie:SameSite</c> (Strict by default; None when the app and API are on
/// different sites, together with Cors:AllowedOrigins).
/// </summary>
public sealed class RefreshTokenCookie
{
    public const string CookieName = "qrm_refresh";
    public const string TransportHeader = "X-Session-Transport";
    public const string CookieTransport = "cookie";

    /// <summary>Every API route that needs the session: refresh, logout and organization switch.</summary>
    public const string CookiePath = "/api/v1";

    private readonly SameSiteMode _sameSite;

    public RefreshTokenCookie(IConfiguration configuration)
    {
        _sameSite = Enum.TryParse<SameSiteMode>(configuration["Auth:RefreshCookie:SameSite"], ignoreCase: true, out var mode)
                    && mode != SameSiteMode.Unspecified
            ? mode
            : SameSiteMode.Strict;
    }

    public SameSiteMode SameSite => _sameSite;

    public static bool UsesCookie(HttpRequest request) =>
        string.Equals(request.Headers[TransportHeader].FirstOrDefault(), CookieTransport, StringComparison.OrdinalIgnoreCase);

    /// <summary>The token the client sent: the explicit value when there is one, else the cookie for opted-in clients.</summary>
    public static string? Read(HttpRequest request, string? explicitToken = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitToken)) return explicitToken.Trim();
        return UsesCookie(request) && request.Cookies.TryGetValue(CookieName, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : null;
    }

    /// <summary>
    /// Stores a newly issued refresh token in the cookie for opted-in clients. Returns the value the response body
    /// should carry: empty for cookie clients, the token itself for the rest.
    /// </summary>
    public string Issue(HttpContext context, string refreshToken, DateTime? expiresAt)
    {
        if (string.IsNullOrEmpty(refreshToken) || !UsesCookie(context.Request)) return refreshToken;

        context.Response.Cookies.Append(CookieName, refreshToken, Options(expiresAt));
        return string.Empty;
    }

    public SessionBody Send(HttpContext context, AuthResult session) =>
        new(session.AccessToken, session.ExpiresAt, Issue(context, session.RefreshToken, session.RefreshTokenExpiresAt), session.User);

    public SessionBody Send(HttpContext context, SignInResult result) =>
        result.Session is { } session ? Send(context, session) : new SessionBody(null, null, null, null, result.TwoStep);

    public void Clear(HttpContext context) =>
        context.Response.Cookies.Delete(CookieName, Options(expiresAt: null));

    private CookieOptions Options(DateTime? expiresAt) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = _sameSite,
        Path = CookiePath,
        IsEssential = true,
        Expires = expiresAt is { } at ? new DateTimeOffset(DateTime.SpecifyKind(at, DateTimeKind.Utc)) : null,
    };
}
