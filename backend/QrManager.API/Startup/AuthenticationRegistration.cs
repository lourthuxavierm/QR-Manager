using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using QrManager.API.Authorization;
using QrManager.Infrastructure.Services;

namespace QrManager.API.Startup;

public static class AuthenticationRegistration
{
    private const string Selector = "BearerOrApiKey";

    /// <summary>A request with an X-Api-Key header is checked as an API key, every other one as an access token.</summary>
    public static void AddQrManagerAuthentication(this WebApplicationBuilder builder)
    {
        var validation = JwtTokenService.ValidationParameters(builder.Configuration); // fails at start when the secret is missing
        builder.Services.AddAuthentication(Selector)
            .AddPolicyScheme(Selector, null, options => options.ForwardDefaultSelector = context =>
                context.Request.Headers.ContainsKey(ApiKeyAuthentication.Header) ? ApiKeyAuthentication.SchemeName : JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = validation;
            })
            .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthentication>(ApiKeyAuthentication.SchemeName, null);
    }
}
