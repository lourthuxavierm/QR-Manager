using QrManager.Application.Common.Exceptions;
using QrManager.Application.Services.Auth;

namespace QrManager.Tests.TestSupport;

/// <summary>Stands for Google: remembers what the sign-in page was asked for and answers with <see cref="Identity"/>.</summary>
public sealed class FakeIdentityProvider : IExternalIdentityProvider
{
    public ExternalIdentity? Identity { get; set; }
    public string State { get; private set; } = string.Empty;
    public string Nonce { get; private set; } = string.Empty;
    public string CodeChallenge { get; private set; } = string.Empty;
    public string? CodeVerifier { get; private set; }

    public string Name => "google";
    public bool IsConfigured { get; set; } = true;

    public Task<string> GetSignInUrlAsync(string redirectUri, string state, string nonce, string codeChallenge, CancellationToken ct = default)
    {
        (State, Nonce, CodeChallenge) = (state, nonce, codeChallenge);
        return Task.FromResult($"https://accounts.example.com/auth?redirect_uri={Uri.EscapeDataString(redirectUri)}&state={state}");
    }

    public Task<ExternalIdentity> GetIdentityAsync(string code, string redirectUri, string codeVerifier, string nonce, CancellationToken ct = default)
    {
        CodeVerifier = codeVerifier;
        return nonce == Nonce && Identity is { } identity ? Task.FromResult(identity) : throw new AppException("Google sign-in didn't work. Try again in a moment.");
    }
}
