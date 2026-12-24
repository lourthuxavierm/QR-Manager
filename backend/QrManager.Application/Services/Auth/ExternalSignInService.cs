using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Security;
using QrManager.Domain.Common;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Auth;

/// <summary>What the provider's signed answer says.</summary>
public sealed record ExternalIdentity(string Subject, string? Email, bool EmailVerified, string? Name);

/// <summary>An OpenID Connect provider. Google today; another one needs its own implementation and a way to choose it.</summary>
public interface IExternalIdentityProvider
{
    /// <summary>Stored with each linked account.</summary>
    string Name { get; }
    bool IsConfigured { get; }
    Task<string> GetSignInUrlAsync(string redirectUri, string state, string nonce, string codeChallenge, CancellationToken ct = default);

    /// <summary>Trades the code for an ID token and checks its signature, issuer, audience, lifetime and nonce. Throws <see cref="AppException"/> when anything is wrong.</summary>
    Task<ExternalIdentity> GetIdentityAsync(string code, string redirectUri, string codeVerifier, string nonce, CancellationToken ct = default);
}

public enum ExternalSignInStatus { SignedIn, TwoStep, PasswordRequired, OrganizationRequired }

/// <summary><paramref name="CookieToken"/> goes to the browser in an HttpOnly cookie, never in a URL or body.</summary>
public sealed record StartedExternalSignIn(string Url, string CookieToken, DateTime ExpiresAt);

/// <param name="Password">Proves that an existing account with the same email belongs to this person.</param>
/// <param name="OrganizationName">For a new person.</param>
public sealed record CompleteExternalSignInRequest(string? Password = null, string? OrganizationName = null, string? Name = null);

/// <param name="HasPassword">False: the account with this email has no password to confirm with.</param>
public sealed record ExternalSignInResult(ExternalSignInStatus Status, string Next, string? Email = null, string? Name = null, bool HasPassword = true, SignInResult? SignIn = null);

public sealed record ExternalLoginDto(string Provider, string? Email, DateTime LinkedAt);

public interface IExternalSignInService
{
    bool IsAvailable { get; }
    Task<StartedExternalSignIn> StartAsync(string? next, string? invitationToken, CancellationToken ct = default);
    Task<StartedExternalSignIn> StartLinkAsync(long userId, string? password, CancellationToken ct = default);

    /// <summary>The provider sent the browser back. Returns the page of the web app to continue on; it never contains a token.</summary>
    Task<string> HandleCallbackAsync(string? cookieToken, string? state, string? code, string? error, CancellationToken ct = default);

    /// <summary>Signs in, or says what is still missing. Call again with it.</summary>
    Task<ExternalSignInResult> CompleteAsync(string? cookieToken, CompleteExternalSignInRequest request, string? ip, CancellationToken ct = default);
    Task CompleteLinkAsync(string? cookieToken, long userId, long organizationId, CancellationToken ct = default);

    /// <summary>For <see cref="ITwoStepService"/>, inside its transaction. True when an account was linked.</summary>
    Task<bool> LinkAfterSecondStepAsync(User user, long externalSignInId, long organizationId, CancellationToken ct = default);
    Task<IReadOnlyList<ExternalLoginDto>> ListAsync(long userId, CancellationToken ct = default);
    Task UnlinkAsync(long userId, long organizationId, string password, CancellationToken ct = default);
}

/// <summary>
/// Sign-in with an outside provider (ADR-0008). A linked account is found by the provider's subject. An equal email address
/// alone never opens or links an existing account: the person must also sign in to it.
/// </summary>
public sealed class ExternalSignInService(
    IRepository<ExternalSignIn> visits, IRepository<UserExternalLogin> logins, IRepository<User> users, IRepository<OrganizationInvitation> invitations,
    IUnitOfWork unitOfWork, ITenantScope tenantScope, ISessionService sessions, IAccountProvisioner accounts, IExternalIdentityProvider provider,
    IAuditLogService audit, ISecurityNotices notices, IOptions<AppOptions> options, ILogger<ExternalSignInService> logger, TimeProvider clock) : IExternalSignInService
{
    public const string CallbackPath = "/api/v1/auth/google/callback";
    private const string SignInPage = "/login/google";
    private const string AccountPage = "/account";
    private const string Expired = "This sign-in has expired. Start again.";

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private string RedirectUri => options.Value.WebBaseUrl.TrimEnd('/') + CallbackPath;

    public bool IsAvailable => provider.IsConfigured;

    public async Task<StartedExternalSignIn> StartAsync(string? next, string? invitationToken, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        long? invitationId = null;
        if (!string.IsNullOrWhiteSpace(invitationToken))
        {
            var hash = SecureTokens.Hash(invitationToken);
            var invitation = await invitations.Query().FirstOrDefaultSafeAsync(i => i.TokenHash == hash, ct);
            if (invitation?.IsOpen(Now) != true) throw new AppException("This invitation has expired or was already used. Ask for a new one.");
            invitationId = invitation.Id;
        }
        return await StartAsync(ExternalSignInPurpose.SignIn, null, invitationId, SafePath(next), ct);
    }

    public async Task<StartedExternalSignIn> StartLinkAsync(long userId, string? password, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var user = await RequireUserAsync(userId, ct);
        if (user.PasswordHash is null) throw new AppException("Set a password first. Use “Forgot your password?” to get a link.");
        if (await sessions.CheckPasswordAsync(user, password, "The password is wrong.", ct) is { } problem) throw new AppException(problem);
        return await StartAsync(ExternalSignInPurpose.Link, userId, null, AccountPage, ct);
    }

    private async Task<StartedExternalSignIn> StartAsync(ExternalSignInPurpose purpose, long? userId, long? invitationId, string next, CancellationToken ct)
    {
        if (!provider.IsConfigured) throw new NotFoundException("Sign-in with Google is not available.");
        var token = SecureTokens.NewToken();
        var url = await provider.GetSignInUrlAsync(RedirectUri, Derive("state", token), Derive("nonce", token), CodeChallenge(token), ct);
        var visit = ExternalSignIn.Start(provider.Name, purpose, userId, invitationId, next, SecureTokens.Hash(token), Now);
        await visits.AddAsync(visit, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return new StartedExternalSignIn(url, token, visit.ExpiresAt);
    }

    public async Task<string> HandleCallbackAsync(string? cookieToken, string? state, string? code, string? error, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        // The state must come from this browser: otherwise a stranger's link could sign the visitor in to the stranger's account.
        if (!provider.IsConfigured || string.IsNullOrEmpty(cookieToken) || string.IsNullOrEmpty(state) || !SameText(state, Derive("state", cookieToken)))
            return $"{SignInPage}?problem=expired";
        var visit = await FindVisitAsync(cookieToken, ct);
        if (visit is null || !visit.IsUsable(Now) || visit.IsAnswered) return $"{SignInPage}?problem=expired";
        var link = visit.Purpose == ExternalSignInPurpose.Link;
        string Problem(string name) => link ? $"{AccountPage}?google={name}" : $"{SignInPage}?problem={name}";
        if (error is not null || string.IsNullOrEmpty(code))
        {
            visit.Use(Now);
            await unitOfWork.SaveChangesAsync(ct);
            return Problem(error == "access_denied" ? "cancelled" : "failed");
        }

        try
        {
            var identity = await provider.GetIdentityAsync(code, RedirectUri, Derive("verifier", cookieToken), Derive("nonce", cookieToken), ct);
            visit.Answer(identity.Subject, identity.Email, identity.EmailVerified, identity.Name);
        }
        catch (Exception ex) when (ex is AppException or ArgumentException)
        {
            logger.LogWarning("Sign-in with {Provider} failed: {Reason}", provider.Name, ex.Message);
            visit.Use(Now);
            await unitOfWork.SaveChangesAsync(ct);
            return Problem("failed");
        }
        await unitOfWork.SaveChangesAsync(ct);
        return link ? $"{AccountPage}?google=answered" : SignInPage;
    }

    public async Task<ExternalSignInResult> CompleteAsync(string? cookieToken, CompleteExternalSignInRequest request, string? ip, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        if (string.IsNullOrEmpty(cookieToken)) throw new SignInException(Expired);
        User? linked = null;
        // Failures are returned, not thrown, so that the count of wrong passwords is committed.
        var (result, problem) = await unitOfWork.InTransactionAsync<(ExternalSignInResult?, string?)>(async () =>
        {
            var visit = await FindVisitAsync(cookieToken, ct);
            if (visit is null || !visit.IsUsable(Now) || !visit.IsAnswered || visit.Purpose != ExternalSignInPurpose.SignIn) return (null, Expired);
            var (providerName, subject) = (visit.Provider, visit.Subject!);
            var login = await logins.Query().FirstOrDefaultSafeAsync(l => l.Provider == providerName && l.Subject == subject, ct);
            if (login is null && !visit.EmailVerified) return (null, "Google has not confirmed the email address of this account. Confirm it with Google, or sign in with your password.");
            var address = visit.Email;
            var user = login is not null
                ? await users.Query().FirstOrDefaultSafeAsync(u => u.Id == login.UserId, ct)
                : await users.Query().FirstOrDefaultSafeAsync(u => u.NormalizedEmail == address, ct);
            if (user is not null && user.RecordStatus != RecordStatus.Active) return (null, "This account is not active. Contact support.");

            OrganizationInvitation? invitation = null;
            if (visit.InvitationId is { } invitationId)
            {
                invitation = await invitations.Query().FirstOrDefaultSafeAsync(i => i.Id == invitationId, ct);
                if (invitation?.IsOpen(Now) != true) return (null, "This invitation has expired or was already used. Ask for a new one.");
                if (invitation.NormalizedEmail != user?.NormalizedEmail && !(visit.EmailVerified && invitation.NormalizedEmail == visit.Email))
                    return (null, "This invitation is for another email address. Open it again and choose the Google account with that address.");
            }

            var linkAfterCode = false;
            var isNew = user is null;
            if (user is null)
            {
                if (invitation is null && string.IsNullOrWhiteSpace(request.OrganizationName))
                    return (new ExternalSignInResult(ExternalSignInStatus.OrganizationRequired, visit.NextPath, visit.Email, visit.DisplayName), null);
                if (invitation is null) Guard.Required(request.OrganizationName, 200, "Organization name");
                var name = !string.IsNullOrWhiteSpace(request.Name) ? request.Name : visit.DisplayName ?? visit.Email!.Split('@')[0];
                user = User.CreateWithoutPassword(visit.Email!, name);
                await users.AddAsync(user, ct);
                await unitOfWork.SaveChangesAsync(ct);
                await LinkAsync(user, visit, ct);
            }
            else if (login is null)
            {
                if (user.PasswordHash is null || request.Password is null)
                    return (new ExternalSignInResult(ExternalSignInStatus.PasswordRequired, visit.NextPath, visit.Email, HasPassword: user.PasswordHash is not null), null);
                if (await sessions.CheckPasswordAsync(user, request.Password, "The password is wrong. Use the password of your existing account.", ct) is { } wrong) return (null, wrong);
                if (await HasLoginAsync(user.Id, ct)) return (null, "Another Google account is already linked. Sign in with your password and unlink it first.");
                // With two-step verification the password is only half of the proof, so the link waits for the code.
                linkAfterCode = user.MfaEnabled;
                if (!linkAfterCode)
                {
                    await LinkAsync(user, visit, ct);
                    linked = user;
                }
            }

            long organizationId;
            if (invitation is not null)
            {
                await accounts.JoinAsync(user, invitation, ct);
                organizationId = invitation.OrganizationId;
            }
            else if ((await sessions.ListOrganizationsAsync(user.Id, ct)).FirstOrDefault() is { } existing) organizationId = existing.Id;
            else if (isNew) organizationId = (await accounts.CreateOrganizationAsync(user, request.OrganizationName!, ct)).Id;
            else return (null, "You are not a member of an active organization. Ask an administrator to invite you.");

            if (linked is not null) await RecordLinkAsync(linked, organizationId, ct);
            visit.Use(Now);
            await unitOfWork.SaveChangesAsync(ct);
            var signIn = await sessions.SignInAsync(user, organizationId, ip, linkAfterCode ? visit.Id : null, ct);
            return (new ExternalSignInResult(signIn.Session is null ? ExternalSignInStatus.TwoStep : ExternalSignInStatus.SignedIn, visit.NextPath, SignIn: signIn), null);
        }, $"external-sign-in:{SecureTokens.Hash(cookieToken)}", ct);
        if (result is null) throw new SignInException(problem!);
        if (linked is not null) await notices.GoogleLinkedAsync(linked, ct);
        return result;
    }

    public async Task CompleteLinkAsync(string? cookieToken, long userId, long organizationId, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var visit = string.IsNullOrEmpty(cookieToken) ? null : await FindVisitAsync(cookieToken, ct);
        if (visit is null || !visit.IsUsable(Now) || !visit.IsAnswered || visit.Purpose != ExternalSignInPurpose.Link || visit.UserId != userId) throw new AppException(Expired);
        var user = await RequireUserAsync(userId, ct);
        visit.Use(Now);
        await unitOfWork.SaveChangesAsync(ct);
        if (await HasLoginAsync(userId, ct)) throw new ConflictException("A Google account is already linked. Unlink it first.");
        var (providerName, subject) = (visit.Provider, visit.Subject!);
        if (await logins.Query().AnySafeAsync(l => l.Provider == providerName && l.Subject == subject, ct))
            throw new ConflictException("This Google account is already linked to another account.");
        await LinkAsync(user, visit, ct);
        await RecordLinkAsync(user, organizationId, ct);
        await notices.GoogleLinkedAsync(user, ct);
    }

    public async Task<bool> LinkAfterSecondStepAsync(User user, long externalSignInId, long organizationId, CancellationToken ct = default)
    {
        var visit = await visits.Query().FirstOrDefaultSafeAsync(v => v.Id == externalSignInId, ct);
        if (visit?.Subject is not { } subject || await HasLoginAsync(user.Id, ct)) return false;
        var providerName = visit.Provider;
        if (await logins.Query().AnySafeAsync(l => l.Provider == providerName && l.Subject == subject, ct)) return false;
        await LinkAsync(user, visit, ct);
        await RecordLinkAsync(user, organizationId, ct);
        return true;
    }

    public async Task<IReadOnlyList<ExternalLoginDto>> ListAsync(long userId, CancellationToken ct = default) =>
        [.. (await logins.Query().Where(l => l.UserId == userId).OrderBy(l => l.Id).ToListSafeAsync(ct)).Select(l => new ExternalLoginDto(l.Provider, l.Email, l.CreatedAt))];

    public async Task UnlinkAsync(long userId, long organizationId, string password, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var user = await RequireUserAsync(userId, ct);
        var providerName = provider.Name;
        var login = await logins.Query().FirstOrDefaultSafeAsync(l => l.UserId == userId && l.Provider == providerName, ct) ?? throw new NotFoundException("No Google account is linked.");
        if (user.PasswordHash is null) throw new AppException("Google is your only way to sign in. Set a password with “Forgot your password?” before you unlink it.");
        if (await sessions.CheckPasswordAsync(user, password, "The password is wrong.", ct) is { } problem) throw new AppException(problem);
        logins.Remove(login);
        await audit.RecordAsync(organizationId, "account.google_unlinked", "user", userId, actorUserId: userId, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
        await notices.SendAsync(user, "Google sign-in was removed", "Your Google account was unlinked from your Antony QR Manager account. Sign in with your password from now on.", ct);
    }

    private async Task LinkAsync(User user, ExternalSignIn visit, CancellationToken ct)
    {
        await logins.AddAsync(UserExternalLogin.Create(user.Id, visit.Provider, visit.Subject!, visit.Email, Now), ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task RecordLinkAsync(User user, long organizationId, CancellationToken ct)
    {
        await audit.RecordAsync(organizationId, "account.google_linked", "user", user.Id, actorUserId: user.Id, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private Task<bool> HasLoginAsync(long userId, CancellationToken ct)
    {
        var providerName = provider.Name;
        return logins.Query().AnySafeAsync(l => l.UserId == userId && l.Provider == providerName, ct);
    }

    private async Task<ExternalSignIn?> FindVisitAsync(string cookieToken, CancellationToken ct)
    {
        var hash = SecureTokens.Hash(cookieToken);
        return await visits.Query().FirstOrDefaultSafeAsync(v => v.TokenHash == hash, ct);
    }

    private async Task<User> RequireUserAsync(long userId, CancellationToken ct) =>
        await users.Query().FirstOrDefaultSafeAsync(u => u.Id == userId, ct) ?? throw new SignInException(SessionService.SessionEnded);

    /// <summary>
    /// State, nonce and PKCE verifier are one-way values of the cookie token: nothing secret is stored, and none of them can be
    /// turned back into the token or into each other. 64 hex characters, inside the 43 to 128 a verifier may have.
    /// </summary>
    private static string Derive(string use, string token) => SecureTokens.Hash($"{use}:{token}").ToLowerInvariant();

    private static string CodeChallenge(string token) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(Derive("verifier", token)))).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static bool SameText(string a, string b) => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

    /// <summary>Only a page of the web app: "/x" but not "//evil.example", "/\evil.example" or one hidden behind a tab or line break.</summary>
    public static string SafePath(string? path) =>
        path is ['/', ..] and not ['/', '/' or '\\', ..] && path.Length <= 500 && !path.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)) ? path : "/";
}
