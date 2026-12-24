using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using QrManager.API.Configuration;
using QrManager.Application.Services.Billing;

namespace QrManager.API.Authorization;

/// <summary>Signs a request in with the <c>X-Api-Key</c> header. The key's scopes are its only permissions.</summary>
public sealed class ApiKeyAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, IApiKeyService keys)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "ApiKey";
    public const string Header = "X-Api-Key";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (Request.Headers[Header].FirstOrDefault() is not { Length: > 0 } secret) return AuthenticateResult.NoResult();
        var key = await keys.IdentifyAsync(secret, Context.RequestAborted);
        if (key is not null) ApiUsageLogging.Attach(Context, key);
        if (key is not { Accepted: true }) return AuthenticateResult.Fail("The API key is not valid.");
        var identity = new ClaimsIdentity([new Claim(CurrentUserService.ApiKeyClaim, key.KeyId.ToString()), new Claim("org_id", key.OrganizationId.ToString())], SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }
}
