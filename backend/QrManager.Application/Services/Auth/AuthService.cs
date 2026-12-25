using Microsoft.Extensions.Options;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Auth;

public interface IAuthService
{
    Task RequestSignupAsync(string email, string name, string organizationName, CancellationToken ct = default);
    Task<AuthResult> ConfirmSignupAsync(string token, string password, string? ip, CancellationToken ct = default);
    Task<SignInResult> LoginAsync(string email, string password, string? ip, CancellationToken ct = default);
    Task<AuthResult> RefreshAsync(string refreshToken, string? ip, CancellationToken ct = default);
    Task LogoutAsync(string? refreshToken, CancellationToken ct = default);
    /// <param name="refreshToken">The live session to move. An access token alone is not enough: it outlives a sign-out by a few minutes.</param>
    Task<AuthResult> SwitchOrganizationAsync(long userId, long organizationId, string? refreshToken, string? ip, CancellationToken ct = default);
    Task<SessionUserDto> GetSessionAsync(long userId, long organizationId, CancellationToken ct = default);
    Task RequestPasswordResetAsync(string email, CancellationToken ct = default);
    Task ResetPasswordAsync(string token, string password, CancellationToken ct = default);
    Task ChangePasswordAsync(long userId, string currentPassword, string newPassword, CancellationToken ct = default);
    Task RenameAsync(long userId, string name, CancellationToken ct = default);
    Task<SignInResult> AcceptInvitationAsync(string token, string? name, string password, string? ip, CancellationToken ct = default);
    Task<InvitationPreview> PreviewInvitationAsync(string token, CancellationToken ct = default);
}

public sealed record InvitationPreview(string OrganizationName, string Email, bool HasAccount, bool HasPassword);

public static class PasswordPolicy
{
    public static void Check(string? password, string email)
    {
        if (string.IsNullOrEmpty(password) || password.Length < 10) throw new AppException("Use a password of at least 10 characters.");
        if (password.Length > 200) throw new AppException("Use a password of 200 characters or fewer.");
        if (password.Distinct().Count() < 5 || password.Contains(email.Split('@')[0], StringComparison.OrdinalIgnoreCase) && email.Split('@')[0].Length > 3)
            throw new AppException("Choose a password that is harder to guess and doesn't contain your email name.");
    }
}

/// <summary>Sign-up, sign-in, sessions and password recovery. Runs across tenants: the caller has no organization yet.</summary>
public sealed class AuthService(
    IRepository<User> users, IRepository<RefreshToken> refreshTokens, IRepository<SignupRequest> signups, IRepository<PasswordResetToken> resets,
    IRepository<Organization> organizations, IRepository<OrganizationInvitation> invitations, IUnitOfWork unitOfWork, ITenantScope tenantScope,
    ISessionService sessions, IAccountProvisioner accounts, IPasswordHasher hasher, IEmailSender email, ISecurityEventService security, IOptions<AppOptions> options, TimeProvider clock) : IAuthService
{
    private const string WrongCredentials = "The email or password is wrong.";
    private readonly AppOptions _options = options.Value;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task RequestSignupAsync(string emailAddress, string name, string organizationName, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var token = SecureTokens.NewToken();
        var request = SignupRequest.Create(emailAddress, name, organizationName, SecureTokens.Hash(token), Now);

        // The answer to the browser is the same either way, so sign-up can't be used to find who has an account.
        if (await users.Query().AnySafeAsync(u => u.NormalizedEmail == request.NormalizedEmail, ct))
        {
            await email.SendAsync(request.NormalizedEmail, "You already have an Antony QR Manager account",
                $"Someone tried to sign up with this address. If it was you, sign in at {Link("/login")} or reset your password at {Link("/forgot-password")}.", ct);
            return;
        }

        await signups.AddAsync(request, ct);
        await unitOfWork.SaveChangesAsync(ct);
        await email.SendAsync(request.NormalizedEmail, "Confirm your email for Antony QR Manager",
            $"Hello {request.DisplayName},\n\nOpen this link within 24 hours to confirm your email and choose a password:\n{Link("/signup/confirm", token)}\n\nIf you didn't sign up, ignore this message.", ct);
    }

    public async Task<AuthResult> ConfirmSignupAsync(string token, string password, string? ip, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var hash = SecureTokens.Hash(token);
        var request = await signups.Query().FirstOrDefaultSafeAsync(s => s.TokenHash == hash, ct);
        if (request is null || !request.IsUsable(Now)) throw new AppException("This link has expired or was already used. Sign up again to get a new one.");
        PasswordPolicy.Check(password, request.NormalizedEmail);

        var (user, organization) = await unitOfWork.InTransactionAsync(async () =>
        {
            if (await users.Query().AnySafeAsync(u => u.NormalizedEmail == request.NormalizedEmail, ct))
                throw new ConflictException("An account with this email already exists. Sign in instead.");
            var newUser = User.CreateVerified(request.NormalizedEmail, request.DisplayName, hasher.HashPassword(password));
            request.Use(Now);
            await users.AddAsync(newUser, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return (newUser, await accounts.CreateOrganizationAsync(newUser, request.OrganizationName, ct));
        }, $"signup:{request.NormalizedEmail}", ct);
        return (await sessions.SignInAsync(user, organization.Id, ip, ct: ct)).RequireSession(); // a new account has no second step
    }

    public async Task<SignInResult> LoginAsync(string emailAddress, string password, string? ip, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var normalized = (emailAddress ?? string.Empty).Trim().ToLowerInvariant();
        var user = await users.Query().FirstOrDefaultSafeAsync(u => u.NormalizedEmail == normalized, ct);
        if (user?.PasswordHash is null)
        {
            // Same work as a real check, so timing doesn't reveal whether the account exists.
            hasher.HashPassword(password ?? string.Empty);
            throw new SignInException(WrongCredentials);
        }

        if (await sessions.CheckPasswordAsync(user, password, WrongCredentials, ct) is { } problem) throw new SignInException(problem);
        if (user.RecordStatus != RecordStatus.Active) throw new SignInException("This account is not active. Contact support.");
        var organization = (await sessions.ListOrganizationsAsync(user.Id, ct)).FirstOrDefault()
            ?? throw new SignInException("You are not a member of an active organization. Ask an administrator to invite you.");
        return await sessions.SignInAsync(user, organization.Id, ip, ct: ct);
    }

    public async Task<AuthResult> RefreshAsync(string refreshToken, string? ip, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var hash = SecureTokens.Hash(refreshToken);
        // One at a time per person, so two parallel refreshes can't both replace the same token.
        var userId = await refreshTokens.Query().Where(t => t.TokenHash == hash).Select(t => t.UserId).FirstOrDefaultSafeAsync(ct);
        if (userId == 0) throw new SignInException(SessionService.SessionEnded);
        var result = await unitOfWork.InTransactionAsync<AuthResult?>(async () =>
        {
            var stored = await refreshTokens.Query().FirstOrDefaultSafeAsync(t => t.TokenHash == hash, ct);
            if (stored is null) return null;
            // The new token always takes over from the newest one, so a session never has two that work.
            var current = await NewestAsync(stored, ct);
            if (!current.IsActive(Now))
            {
                // A replaced token used again later was copied: end every session of the user. Saved even though the refresh is refused.
                if (stored.ReplacedById is not null && !stored.CanRepeat(Now) && await sessions.RevokeAllAsync(stored.UserId, ct: ct) > 0) await security.RecordAccountAsync(SecurityEvents.SessionsRevoked, stored.UserId, ct);
                await unitOfWork.SaveChangesAsync(ct);
                return null;
            }

            var user = await users.Query().FirstOrDefaultSafeAsync(u => u.Id == stored.UserId, ct);
            var allowed = user is { RecordStatus: RecordStatus.Active } ? await sessions.ListOrganizationsAsync(user.Id, ct) : [];
            var organization = allowed.FirstOrDefault(o => o.Id == current.OrganizationId) ?? allowed.FirstOrDefault();
            if (organization is null)
            {
                current.Revoke(Now);
                await unitOfWork.SaveChangesAsync(ct);
                return null;
            }

            var (next, session) = await sessions.IssueAsync(user!, organization.Id, ip, ct);
            current.ReplaceWith(next, Now);
            await unitOfWork.SaveChangesAsync(ct);
            return session;
        }, $"refresh:{userId}", ct);
        return result ?? throw new SignInException(SessionService.SessionEnded);
    }

    /// <summary>The token itself, or the one that took over from it a moment ago.</summary>
    private async Task<RefreshToken> NewestAsync(RefreshToken token, CancellationToken ct)
    {
        if (!token.CanRepeat(Now)) return token;
        while (token.ReplacedById is { } next && await refreshTokens.Query().FirstOrDefaultSafeAsync(t => t.Id == next, ct) is { } newer) token = newer;
        return token;
    }

    public async Task LogoutAsync(string? refreshToken, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) return;
        using var _ = tenantScope.EnterPlatform();
        var hash = SecureTokens.Hash(refreshToken);
        var stored = await refreshTokens.Query().FirstOrDefaultSafeAsync(t => t.TokenHash == hash, ct);
        if (stored is not null) (await NewestAsync(stored, ct)).Revoke(Now);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<AuthResult> SwitchOrganizationAsync(long userId, long organizationId, string? refreshToken, string? ip, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var user = await RequireUserAsync(userId, ct);
        if ((await sessions.ListOrganizationsAsync(userId, ct)).All(o => o.Id != organizationId)) throw new NotFoundException("Organization not found.");
        var hash = SecureTokens.Hash(refreshToken ?? string.Empty);
        var now = Now;
        if (!await refreshTokens.Query().AnySafeAsync(t => t.TokenHash == hash && t.UserId == userId && t.RevokedAt == null && t.ExpiresAt > now, ct))
            throw new SignInException(SessionService.SessionEnded);
        var result = await sessions.OpenAsync(user, organizationId, ip, ct);
        await LogoutAsync(refreshToken, ct);
        return result;
    }

    public async Task<SessionUserDto> GetSessionAsync(long userId, long organizationId, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        return await sessions.DescribeAsync(await RequireUserAsync(userId, ct), organizationId, ct);
    }

    public async Task RequestPasswordResetAsync(string emailAddress, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var normalized = (emailAddress ?? string.Empty).Trim().ToLowerInvariant();
        var user = await users.Query().FirstOrDefaultSafeAsync(u => u.NormalizedEmail == normalized, ct);
        if (user is not { RecordStatus: RecordStatus.Active }) return;
        var token = SecureTokens.NewToken();
        await resets.AddAsync(PasswordResetToken.Create(user.Id, SecureTokens.Hash(token), Now), ct);
        await unitOfWork.SaveChangesAsync(ct);
        await email.SendAsync(user.Email, "Reset your Antony QR Manager password",
            $"Open this link within one hour to choose a new password:\n{Link("/reset-password", token)}\n\nIf you didn't ask for this, ignore this message.", ct);
    }

    public async Task ResetPasswordAsync(string token, string password, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var hash = SecureTokens.Hash(token);
        var reset = await resets.Query().FirstOrDefaultSafeAsync(r => r.TokenHash == hash, ct);
        if (reset is null || !reset.IsUsable(Now)) throw new AppException("This link has expired or was already used. Ask for a new one.");
        var user = await RequireUserAsync(reset.UserId, ct);
        PasswordPolicy.Check(password, user.NormalizedEmail);
        reset.Use(Now);
        user.SetPassword(hasher.HashPassword(password));
        await sessions.RevokeAllAsync(user.Id, ct: ct);
        await security.RecordAccountAsync(SecurityEvents.PasswordReset, user.Id, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task ChangePasswordAsync(long userId, string currentPassword, string newPassword, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var user = await RequireUserAsync(userId, ct);
        if (user.PasswordHash is null) throw new AppException("Your account has no password yet. Use “Forgot your password?” to set one.");
        if (await sessions.CheckPasswordAsync(user, currentPassword, "The current password is wrong.", ct) is { } problem) throw new AppException(problem);
        PasswordPolicy.Check(newPassword, user.NormalizedEmail);
        user.SetPassword(hasher.HashPassword(newPassword));
        await sessions.RevokeAllAsync(userId, ct: ct);
        await security.RecordAccountAsync(SecurityEvents.PasswordChanged, userId, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task RenameAsync(long userId, string name, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        (await RequireUserAsync(userId, ct)).Rename(name);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<InvitationPreview> PreviewInvitationAsync(string token, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var invitation = await RequireInvitationAsync(token, ct);
        var organization = await organizations.Query().FirstOrDefaultSafeAsync(o => o.Id == invitation.OrganizationId, ct);
        var user = await users.Query().FirstOrDefaultSafeAsync(u => u.NormalizedEmail == invitation.NormalizedEmail, ct);
        return new InvitationPreview(organization?.Name ?? string.Empty, invitation.NormalizedEmail, user is not null, user?.PasswordHash is not null);
    }

    /// <summary>New people choose a name and password; people with an account confirm with their existing password.</summary>
    public async Task<SignInResult> AcceptInvitationAsync(string token, string? name, string password, string? ip, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var invitation = await RequireInvitationAsync(token, ct);
        var user = await users.Query().FirstOrDefaultSafeAsync(u => u.NormalizedEmail == invitation.NormalizedEmail, ct);
        if (user is null)
        {
            PasswordPolicy.Check(password, invitation.NormalizedEmail);
        }
        else
        {
            if (user.PasswordHash is null) throw new SignInException("Your account has no password. Continue with Google, or set a password with “Forgot your password?” first.");
            if (await sessions.CheckPasswordAsync(user, password, "The password is wrong. Use the password of your existing account.", ct) is { } problem) throw new SignInException(problem);
            if (user.RecordStatus != RecordStatus.Active) throw new SignInException("This account is not active. Contact support.");
        }

        var member = await unitOfWork.InTransactionAsync(async () =>
        {
            var account = user;
            if (account is null)
            {
                account = User.CreateVerified(invitation.NormalizedEmail, name ?? string.Empty, hasher.HashPassword(password!));
                await users.AddAsync(account, ct);
                await unitOfWork.SaveChangesAsync(ct);
            }

            await accounts.JoinAsync(account, invitation, ct);
            return account;
        }, $"invitation:{invitation.Id}", ct);
        return await sessions.SignInAsync(member, invitation.OrganizationId, ip, ct: ct);
    }

    private async Task<OrganizationInvitation> RequireInvitationAsync(string token, CancellationToken ct)
    {
        var hash = SecureTokens.Hash(token);
        var invitation = await invitations.Query().FirstOrDefaultSafeAsync(i => i.TokenHash == hash, ct);
        return invitation?.IsOpen(Now) == true ? invitation : throw new AppException("This invitation has expired or was already used. Ask for a new one.");
    }

    private async Task<User> RequireUserAsync(long userId, CancellationToken ct) =>
        await users.Query().FirstOrDefaultSafeAsync(u => u.Id == userId, ct) ?? throw new SignInException(SessionService.SessionEnded);

    // The token is in the fragment: browsers don't send it to servers, so it stays out of access logs.
    private string Link(string path, string? token = null) => $"{_options.WebBaseUrl.TrimEnd('/')}{path}{(token is null ? "" : "#token=" + token)}";
}
