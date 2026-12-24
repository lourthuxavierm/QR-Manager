using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Services.Auth;
using QrManager.Infrastructure.Services;
using QrManager.Tests.TestSupport;

namespace QrManager.Tests;

/// <summary>Token checks with a real RSA key and a local answer in place of Google's servers.</summary>
public sealed class GoogleIdentityProviderTests : HttpMessageHandler, IHttpClientFactory
{
    private const string Client = "client-1.apps.example.com";
    private const string Nonce = "nonce-1";
    private readonly FakeClock _clock = new();
    private RsaSecurityKey _published = Key("k1");
    private string _idToken = "";
    private string _sentForm = "";
    private int _keyLoads;
    private HttpStatusCode _tokenStatus = HttpStatusCode.OK;
    private readonly GoogleIdentityProvider _google;

    public GoogleIdentityProviderTests() => _google = new GoogleIdentityProvider(this, new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["GoogleSignIn:ClientId"] = Client, ["GoogleSignIn:ClientSecret"] = "secret-1",
    }).Build(), _clock, NullLogger<GoogleIdentityProvider>.Instance);

    private static RsaSecurityKey Key(string id) => new(RSA.Create(2048)) { KeyId = id };

    HttpClient IHttpClientFactory.CreateClient(string name) => new(this, disposeHandler: false);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        switch (request.RequestUri!.AbsoluteUri)
        {
            case GoogleIdentityProvider.DiscoveryUrl:
                return Json(new { authorization_endpoint = "https://accounts.google.com/o/oauth2/v2/auth", token_endpoint = "https://oauth2.googleapis.com/token", jwks_uri = "https://www.googleapis.com/oauth2/v3/certs" });
            case "https://www.googleapis.com/oauth2/v3/certs":
                _keyLoads++;
                var p = _published.Rsa.ExportParameters(false);
                return Json(new { keys = new[] { new { kty = "RSA", use = "sig", alg = "RS256", kid = _published.KeyId, n = Base64UrlEncoder.Encode(p.Modulus), e = Base64UrlEncoder.Encode(p.Exponent) } } });
            case "https://oauth2.googleapis.com/token":
                _sentForm = await request.Content!.ReadAsStringAsync(cancellationToken);
                return Json(new { access_token = "unused", id_token = _idToken }, _tokenStatus);
            default: return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }

    private static HttpResponseMessage Json(object body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };

    private string Token(SecurityKey? key = null, string issuer = "https://accounts.google.com", string audience = Client, string nonce = Nonce, int minutes = 60, bool verified = true,
        string algorithm = SecurityAlgorithms.RsaSha256, params Claim[] more) => new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(new SecurityTokenDescriptor
    {
        Issuer = issuer, Audience = audience, IssuedAt = _clock.Now.UtcDateTime.AddMinutes(-90), Expires = _clock.Now.UtcDateTime.AddMinutes(minutes),
        Subject = new ClaimsIdentity([new("sub", "1234567890"), new("email", "asha@example.com"), new("email_verified", verified ? "true" : "false", ClaimValueTypes.Boolean), new("name", "Asha Rao"), new("nonce", nonce), .. more]),
        SigningCredentials = new SigningCredentials(key ?? _published, algorithm),
    });

    private Task<ExternalIdentity> Read(string token)
    {
        _idToken = token;
        return _google.GetIdentityAsync("code-1", "https://app.example.com/api/v1/auth/google/callback", "verifier-1", Nonce);
    }

    private Task Refused(string token) => Assert.ThrowsAsync<AppException>(() => Read(token));

    [Fact]
    public async Task A_valid_answer_gives_the_identity()
    {
        Assert.Equal(new ExternalIdentity("1234567890", "asha@example.com", true, "Asha Rao"), await Read(Token()));
        Assert.Contains("code_verifier=verifier-1", _sentForm);
        Assert.Contains("grant_type=authorization_code", _sentForm);
        await Read(Token(issuer: "accounts.google.com"));
        Assert.Equal(1, _keyLoads);
    }

    [Fact]
    public async Task A_token_that_is_not_ours_or_not_fresh_is_refused()
    {
        await Refused(Token(issuer: "https://evil.example"));
        await Refused(Token(audience: "another-client"));
        await Refused(Token(nonce: "another"));
        await Refused(Token(minutes: -2));
        await Refused(Token(more: new Claim("azp", "another-client")));
        await Refused(Token(key: Key("k1"))); // same key ID, other key
        await Refused(Token(key: new SymmetricSecurityKey(Encoding.UTF8.GetBytes("secret-1-secret-1-secret-1-secret-1")) { KeyId = "k1" }, algorithm: SecurityAlgorithms.HmacSha256));
        var parts = Token().Split('.');
        await Refused($"{Base64UrlEncoder.Encode("{\"alg\":\"none\"}")}.{parts[1]}.");
        await Refused("not-a-token");
        await Refused("");
        await Read(Token());
    }

    [Fact]
    public async Task A_new_signing_key_is_fetched_but_not_for_every_bad_token()
    {
        await Read(Token());
        _published = Key("k2");
        await Refused(Token()); // the keys are only seconds old
        _clock.Now += TimeSpan.FromMinutes(2);
        await Read(Token());
        Assert.Equal(2, _keyLoads);
        for (var i = 0; i < 5; i++) await Refused(Token(key: Key("unknown")));
        Assert.Equal(2, _keyLoads);
    }

    [Fact]
    public async Task An_unverified_email_is_reported_and_a_refusal_by_Google_is_a_plain_error()
    {
        Assert.False((await Read(Token(verified: false))).EmailVerified);
        _tokenStatus = HttpStatusCode.BadRequest;
        Assert.DoesNotContain("secret-1", (await Assert.ThrowsAsync<AppException>(() => Read(Token()))).Message);
    }

    [Fact]
    public async Task The_sign_in_page_gets_every_protection_and_no_secret()
    {
        var url = await _google.GetSignInUrlAsync("https://app.example.com/api/v1/auth/google/callback", "state-1", Nonce, "challenge-1");
        foreach (var part in new[] { "response_type=code", "state=state-1", $"nonce={Nonce}", "code_challenge=challenge-1", "code_challenge_method=S256", "redirect_uri=https%3A%2F%2Fapp.example.com%2F" })
            Assert.Contains(part, url);
        Assert.DoesNotContain("secret-1", url);
    }
}
