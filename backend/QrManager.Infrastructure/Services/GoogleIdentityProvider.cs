using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Services.Auth;

namespace QrManager.Infrastructure.Services;

public static class GoogleIdentityProviderRegistration
{
    public static IServiceCollection AddGoogleIdentityProvider(this IServiceCollection services)
    {
        services.AddHttpClient(GoogleIdentityProvider.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(10);
            client.MaxResponseContentBufferSize = 256 * 1024;
        }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        return services.AddSingleton<IExternalIdentityProvider, GoogleIdentityProvider>();
    }
}

/// <summary>
/// Google's OpenID Connect authorization code flow with PKCE. Endpoints and signing keys come from Google's discovery
/// document. Available when <c>GoogleSignIn:ClientId</c> and <c>GoogleSignIn:ClientSecret</c> are set.
/// </summary>
public sealed class GoogleIdentityProvider(IHttpClientFactory clients, IConfiguration configuration, TimeProvider clock, ILogger<GoogleIdentityProvider> logger) : IExternalIdentityProvider
{
    public const string HttpClientName = "google-sign-in";
    public const string DiscoveryUrl = "https://accounts.google.com/.well-known/openid-configuration";
    private const string Failed = "Google sign-in didn't work. Try again in a moment.";
    private static readonly string[] Issuers = ["https://accounts.google.com", "accounts.google.com"];
    private static readonly TimeSpan KeyLifetime = TimeSpan.FromHours(6);
    private static readonly TimeSpan MinKeyAge = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(1);

    private readonly SemaphoreSlim _loading = new(1, 1);
    private Metadata? _metadata;

    private sealed record Metadata(string AuthorizationEndpoint, string TokenEndpoint, IList<SecurityKey> Keys, DateTimeOffset LoadedAt);

    public string Name => "google";
    public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);
    private string? ClientId => configuration["GoogleSignIn:ClientId"];
    private string? ClientSecret => configuration["GoogleSignIn:ClientSecret"];

    public async Task<string> GetSignInUrlAsync(string redirectUri, string state, string nonce, string codeChallenge, CancellationToken ct = default)
    {
        var metadata = await LoadAsync(KeyLifetime, ct);
        var query = new Dictionary<string, string>
        {
            ["client_id"] = ClientId!,
            ["redirect_uri"] = redirectUri,
            ["response_type"] = "code",
            ["scope"] = "openid email profile",
            ["state"] = state,
            ["nonce"] = nonce,
            ["code_challenge"] = codeChallenge,
            ["code_challenge_method"] = "S256",
            ["prompt"] = "select_account",
        };
        return $"{metadata.AuthorizationEndpoint}?{string.Join('&', query.Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value)}"))}";
    }

    public async Task<ExternalIdentity> GetIdentityAsync(string code, string redirectUri, string codeVerifier, string nonce, CancellationToken ct = default)
    {
        var metadata = await LoadAsync(KeyLifetime, ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, metadata.TokenEndpoint)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["client_id"] = ClientId!,
                ["client_secret"] = ClientSecret!,
                ["redirect_uri"] = redirectUri,
                ["code_verifier"] = codeVerifier,
            }),
        };
        using var answer = await SendAsync(request, ct);
        if (!answer.RootElement.TryGetProperty("id_token", out var value) || value.GetString() is not { Length: > 0 } idToken) throw Fail("no ID token in the answer");
        return await ReadAsync(idToken, nonce, ct);
    }

    private async Task<ExternalIdentity> ReadAsync(string idToken, string nonce, CancellationToken ct)
    {
        var result = await ValidateAsync(idToken, await LoadAsync(KeyLifetime, ct));
        // Google changes its keys regularly: an unknown key is looked up once more.
        if (result.Exception is SecurityTokenSignatureKeyNotFoundException) result = await ValidateAsync(idToken, await LoadAsync(MinKeyAge, ct));
        if (!result.IsValid || result.SecurityToken is not JsonWebToken token) throw Fail(result.Exception?.GetType().Name ?? "invalid ID token");
        string? Claim(string name) => token.TryGetPayloadValue<object>(name, out var claim) ? claim?.ToString() : null;

        if (Claim("nonce") != nonce) throw Fail("the nonce is different");
        if (Claim("azp") is { } presenter && presenter != ClientId) throw Fail("the token was issued to another application");
        if (string.IsNullOrEmpty(Claim("sub"))) throw Fail("no subject");
        // Documented as a boolean, seen as text too.
        var verified = string.Equals(Claim("email_verified"), "true", StringComparison.OrdinalIgnoreCase);
        return new ExternalIdentity(Claim("sub")!, Claim("email"), verified, Claim("name"));
    }

    private Task<TokenValidationResult> ValidateAsync(string idToken, Metadata metadata) => new JsonWebTokenHandler().ValidateTokenAsync(idToken, new TokenValidationParameters
    {
        RequireSignedTokens = true,
        ValidateIssuerSigningKey = true,
        IssuerSigningKeys = metadata.Keys,
        ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
        ValidateIssuer = true,
        ValidIssuers = Issuers,
        ValidateAudience = true,
        ValidAudience = ClientId,
        ValidateLifetime = true,
        RequireExpirationTime = true,
        LifetimeValidator = (notBefore, expires, _, _) =>
        {
            var now = clock.GetUtcNow().UtcDateTime;
            return expires > now - ClockSkew && !(notBefore > now + ClockSkew);
        },
    });

    /// <summary>Discovery document and keys, no older than <paramref name="maxAge"/>.</summary>
    private async Task<Metadata> LoadAsync(TimeSpan maxAge, CancellationToken ct)
    {
        if (Fresh() is { } cached) return cached;
        await _loading.WaitAsync(ct);
        try
        {
            if (Fresh() is { } loaded) return loaded;
            using var discovery = await SendAsync(new HttpRequestMessage(HttpMethod.Get, DiscoveryUrl), ct);
            string Endpoint(string name) => discovery.RootElement.TryGetProperty(name, out var value) && value.GetString() is { } url && url.StartsWith("https://", StringComparison.Ordinal)
                ? url : throw Fail($"{name} is missing from the discovery document");
            using var keys = await SendAsync(new HttpRequestMessage(HttpMethod.Get, Endpoint("jwks_uri")), ct);
            return _metadata = new Metadata(Endpoint("authorization_endpoint"), Endpoint("token_endpoint"), new JsonWebKeySet(keys.RootElement.GetRawText()).GetSigningKeys(), clock.GetUtcNow());
        }
        finally
        {
            _loading.Release();
        }

        Metadata? Fresh() => _metadata is { } m && clock.GetUtcNow() - m.LoadedAt < maxAge ? m : null;
    }

    private async Task<JsonDocument> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            using var response = await clients.CreateClient(HttpClientName).SendAsync(request, ct);
            // The body of a refusal may repeat what was sent, so only the status is reported.
            if (!response.IsSuccessStatusCode) throw Fail($"{request.RequestUri!.Host} answered {(int)response.StatusCode}");
            return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw Fail($"{request.RequestUri!.Host}: {ex.GetType().Name}");
        }
    }

    private AppException Fail(string reason)
    {
        logger.LogWarning("Google sign-in failed: {Reason}", reason);
        return new AppException(Failed);
    }
}
