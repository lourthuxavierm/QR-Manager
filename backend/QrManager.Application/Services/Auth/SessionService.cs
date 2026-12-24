using Microsoft.Extensions.Options;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Auth;

public sealed record OrganizationOption(long Id, string Name, bool IsOwner);

/// <param name="TwoStepRequired">The organization requires two-step verification and this person has not turned it on: no permissions until they do.</param>
public sealed record SessionUserDto(long Id, string Name, string Email, long OrganizationId, string OrganizationName, bool IsOwner,
    bool IsPlatformAdmin, IReadOnlyList<string> Permissions, IReadOnlyList<OrganizationOption> Organizations, bool TwoStepRequired = false);

/// <param name="RefreshToken">Moved to an HttpOnly cookie by the API for the web app; never logged.</param>
public sealed record AuthResult(string AccessToken, DateTime ExpiresAt, string RefreshToken, DateTime RefreshTokenExpiresAt, SessionUserDto User);

/// <summary>Sent back with the code of the authenticator app. It is not a session.</summary>
public sealed record TwoStepChallengeDto(string Token, DateTime ExpiresAt);

/// <summary>Exactly one is set: a session, or the challenge of the second step.</summary>
public sealed record SignInResult(AuthResult? Session, TwoStepChallengeDto? TwoStep)
{
    public AuthResult RequireSession() => Session ?? throw new InvalidOperationException("The sign-in still needs its second step.");
}

/// <summary>
/// The only place that starts sessions. <see cref="SignInAsync"/> decides whether a second step is needed, so a new way to
/// sign in can't skip it. Call inside the platform scope.
/// </summary>
public interface ISessionService
{
    /// <summary>After the first step (password, provider or confirmed email).</summary>
    /// <param name="externalSignInId">A provider account to link when the second step succeeds.</param>
    Task<SignInResult> SignInAsync(User user, long organizationId, string? ip, long? externalSignInId = null, CancellationToken ct = default);

    /// <summary>After every step, or for a person who is already signed in.</summary>
    Task<AuthResult> OpenAsync(User user, long organizationId, string? ip, CancellationToken ct = default);

    Task<(RefreshToken Token, AuthResult Result)> IssueAsync(User user, long organizationId, string? ip, CancellationToken ct = default);
    Task<SessionUserDto> DescribeAsync(User user, long organizationId, CancellationToken ct = default);
    Task<List<OrganizationOption>> ListOrganizationsAsync(long userId, CancellationToken ct = default);

    /// <summary>Ends sessions and half-finished sign-ins. The caller saves. Returns the number of sessions that were still open.</summary>
    Task<int> RevokeAllAsync(long userId, string? exceptRefreshToken = null, CancellationToken ct = default);

    /// <summary>Null when the password is right. Otherwise the message; a wrong password is counted and saved.</summary>
    Task<string?> CheckPasswordAsync(User user, string? password, string wrongMessage, CancellationToken ct = default);
}

public sealed class SessionService(
    IRepository<RefreshToken> refreshTokens, IRepository<SignInChallenge> challenges, IRepository<Organization> organizations,
    IRepository<OrganizationMembership> memberships, IRepository<Permission> permissions, IUnitOfWork unitOfWork, IAccessService access,
    IPasswordHasher hasher, ITokenService tokens, ISecurityEventService security, IOptions<AppOptions> options, TimeProvider clock) : ISessionService
{
    public const string SessionEnded = "Your session has ended. Sign in again.";
    public const string Locked = "Too many wrong attempts. Try again in 15 minutes.";

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<SignInResult> SignInAsync(User user, long organizationId, string? ip, long? externalSignInId = null, CancellationToken ct = default)
    {
        if (!user.MfaEnabled)
        {
            user.RecordLogin(Now);
            return new SignInResult(await OpenAsync(user, organizationId, ip, ct), null);
        }

        // The failure count stays: a known password must not give unlimited guesses at the code.
        var token = SecureTokens.NewToken();
        var challenge = SignInChallenge.Create(user.Id, organizationId, externalSignInId, SecureTokens.Hash(token), Now);
        await challenges.AddAsync(challenge, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return new SignInResult(null, new TwoStepChallengeDto(token, challenge.ExpiresAt));
    }

    public async Task<AuthResult> OpenAsync(User user, long organizationId, string? ip, CancellationToken ct = default)
    {
        await security.RecordSignInAsync(user.Id, organizationId, ct);
        return (await IssueAsync(user, organizationId, ip, ct)).Result;
    }

    public async Task<(RefreshToken Token, AuthResult Result)> IssueAsync(User user, long organizationId, string? ip, CancellationToken ct = default)
    {
        var raw = SecureTokens.NewToken();
        var refresh = RefreshToken.Issue(user.Id, organizationId, SecureTokens.Hash(raw), Now, TimeSpan.FromDays(options.Value.RefreshTokenDays), ip);
        await refreshTokens.AddAsync(refresh, ct);
        await unitOfWork.SaveChangesAsync(ct);
        var (accessToken, expiresAt) = tokens.CreateAccessToken(user, organizationId);
        return (refresh, new AuthResult(accessToken, expiresAt, raw, refresh.ExpiresAt, await DescribeAsync(user, organizationId, ct)));
    }

    public async Task<SessionUserDto> DescribeAsync(User user, long organizationId, CancellationToken ct = default)
    {
        var allowed = await ListOrganizationsAsync(user.Id, ct);
        var current = allowed.FirstOrDefault(o => o.Id == organizationId) ?? throw new SignInException(SessionEnded);
        var rights = await access.LoadUserAsync(user.Id, organizationId, ct);
        var codes = rights.HasEverything
            ? await permissions.Query().Select(p => p.PermissionCode).ToListSafeAsync(ct)
            : rights.OrganizationWide.Concat(rights.ByBranch.Keys).Distinct().ToList();
        codes.Sort(StringComparer.Ordinal);
        return new SessionUserDto(user.Id, user.DisplayName, user.Email, organizationId, current.Name, current.IsOwner, user.IsPlatformAdmin, codes, allowed, rights.NeedsTwoStep);
    }

    public async Task<List<OrganizationOption>> ListOrganizationsAsync(long userId, CancellationToken ct = default)
    {
        var mine = await memberships.Query().Where(m => m.UserId == userId && m.MembershipStatus == MembershipStatus.Active).ToListSafeAsync(ct);
        var ids = mine.Select(m => m.OrganizationId).ToList();
        var usable = await organizations.Query().Where(o => ids.Contains(o.Id) && o.RecordStatus == RecordStatus.Active).OrderBy(o => o.Id).ToListSafeAsync(ct);
        return [.. usable.Select(o => new OrganizationOption(o.Id, o.Name, mine.First(m => m.OrganizationId == o.Id).IsOwner))];
    }

    public async Task<int> RevokeAllAsync(long userId, string? exceptRefreshToken = null, CancellationToken ct = default)
    {
        var keep = string.IsNullOrWhiteSpace(exceptRefreshToken) ? null : SecureTokens.Hash(exceptRefreshToken);
        var open = (await refreshTokens.Query().Where(t => t.UserId == userId && t.RevokedAt == null).ToListSafeAsync(ct)).Where(t => t.TokenHash != keep).ToList();
        foreach (var token in open) token.Revoke(Now);
        var now = Now;
        foreach (var challenge in await challenges.Query().Where(c => c.UserId == userId && c.UsedAt == null && c.ExpiresAt > now).ToListSafeAsync(ct))
            if (challenge.IsUsable(now)) challenge.Use(now);
        return open.Count;
    }

    public async Task<string?> CheckPasswordAsync(User user, string? password, string wrongMessage, CancellationToken ct = default)
    {
        if (user.IsLocked(Now)) return Locked;
        if (user.PasswordHash is not null && hasher.VerifyPassword(user.PasswordHash, password ?? string.Empty)) return null;
        user.RecordFailedLogin(Now);
        await security.RecordFailureAsync(user, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return wrongMessage;
    }
}
