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

public sealed record SessionUserDto(long Id, string Name, string Email, long OrganizationId, string OrganizationName, bool IsOwner,
    bool IsPlatformAdmin, IReadOnlyList<string> Permissions, IReadOnlyList<OrganizationOption> Organizations);

/// <param name="RefreshToken">Moved to an HttpOnly cookie by the API for the web app; never logged.</param>
public sealed record AuthResult(string AccessToken, DateTime ExpiresAt, string RefreshToken, DateTime RefreshTokenExpiresAt, SessionUserDto User);

public interface IAuthService
{
    Task RequestSignupAsync(string email, string name, string organizationName, CancellationToken ct = default);
    Task<AuthResult> ConfirmSignupAsync(string token, string password, string? ip, CancellationToken ct = default);
    Task<AuthResult> LoginAsync(string email, string password, string? ip, CancellationToken ct = default);
    Task<AuthResult> RefreshAsync(string refreshToken, string? ip, CancellationToken ct = default);
    Task LogoutAsync(string? refreshToken, CancellationToken ct = default);
    Task<AuthResult> SwitchOrganizationAsync(long userId, long organizationId, string? refreshToken, string? ip, CancellationToken ct = default);
    Task<SessionUserDto> GetSessionAsync(long userId, long organizationId, CancellationToken ct = default);
    Task RequestPasswordResetAsync(string email, CancellationToken ct = default);
    Task ResetPasswordAsync(string token, string password, CancellationToken ct = default);
    Task ChangePasswordAsync(long userId, string currentPassword, string newPassword, CancellationToken ct = default);
    Task RenameAsync(long userId, string name, CancellationToken ct = default);
    Task<AuthResult> AcceptInvitationAsync(string token, string? name, string password, string? ip, CancellationToken ct = default);
    Task<InvitationPreview> PreviewInvitationAsync(string token, CancellationToken ct = default);
}

public sealed record InvitationPreview(string OrganizationName, string Email, bool HasAccount);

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
    IRepository<Organization> organizations, IRepository<OrganizationMembership> memberships, IRepository<OrganizationInvitation> invitations,
    IRepository<Role> roles, IRepository<UserRole> userRoles, IRepository<Permission> permissions,
    IUnitOfWork unitOfWork, ITenantScope tenantScope, IAccessService access, IPasswordHasher hasher, ITokenService tokens,
    IEmailSender email, IAuditLogService audit, ISecurityEventService security, IOptions<AppOptions> options, TimeProvider clock) : IAuthService
{
    private const string WrongCredentials = "The email or password is wrong.";
    private const string SessionEnded = "Your session has ended. Sign in again.";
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
            var newOrganization = Organization.Create(request.OrganizationName, SecureTokens.NewShortCode().ToLowerInvariant());
            request.Use(Now);
            await users.AddAsync(newUser, ct);
            await organizations.AddAsync(newOrganization, ct);
            await unitOfWork.SaveChangesAsync(ct);
            await ProvisionAsync(newUser, newOrganization, ct);
            return (newUser, newOrganization);
        }, $"signup:{request.NormalizedEmail}", ct);
        return await StartSessionAsync(user, organization.Id, ip, ct);
    }

    /// <summary>Owner membership and the one system role of a new organization.</summary>
    private async Task ProvisionAsync(User user, Organization organization, CancellationToken ct)
    {
        var role = Role.CreateSuperAdmin(organization.Id);
        await roles.AddAsync(role, ct);
        await memberships.AddAsync(OrganizationMembership.Join(organization.Id, user.Id, isOwner: true, Now), ct);
        await unitOfWork.SaveChangesAsync(ct);
        await userRoles.AddAsync(UserRole.Assign(organization.Id, user.Id, role.Id, null), ct);
        await audit.RecordAsync(organization.Id, "organization.created", "organization", organization.Id, newValues: new { organization.Name }, actorUserId: user.Id, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<AuthResult> LoginAsync(string emailAddress, string password, string? ip, CancellationToken ct = default)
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

        if (user.IsLocked(Now)) throw new SignInException("Too many wrong passwords. Try again in 15 minutes or reset your password.");
        if (!hasher.VerifyPassword(user.PasswordHash, password ?? string.Empty))
        {
            user.RecordFailedLogin(Now);
            await security.RecordAccountAsync(user.IsLocked(Now) ? SecurityEvents.AccountLocked : SecurityEvents.SignInFailed, user.Id, ct);
            await unitOfWork.SaveChangesAsync(ct);
            throw new SignInException(WrongCredentials);
        }

        if (user.RecordStatus != RecordStatus.Active) throw new SignInException("This account is not active. Contact support.");
        user.RecordLogin(Now);
        await unitOfWork.SaveChangesAsync(ct);
        var organization = (await ListOrganizationsAsync(user.Id, ct)).FirstOrDefault()
            ?? throw new SignInException("You are not a member of an active organization. Ask an administrator to invite you.");
        return await StartSessionAsync(user, organization.Id, ip, ct);
    }

    public async Task<AuthResult> RefreshAsync(string refreshToken, string? ip, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var hash = SecureTokens.Hash(refreshToken);
        // One at a time per token, so two parallel refreshes can't both rotate it.
        var result = await unitOfWork.InTransactionAsync<AuthResult?>(async () =>
        {
            var stored = await refreshTokens.Query().FirstOrDefaultSafeAsync(t => t.TokenHash == hash, ct);
            if (stored is null) return null;
            if (!stored.IsActive(Now))
            {
                // A replaced token used again was copied: end every session of the user. Saved even though the refresh is refused.
                if (stored.ReplacedById is not null && await RevokeAllAsync(stored.UserId, ct) > 0) await security.RecordAccountAsync(SecurityEvents.SessionsRevoked, stored.UserId, ct);
                await unitOfWork.SaveChangesAsync(ct);
                return null;
            }

            var user = await users.Query().FirstOrDefaultSafeAsync(u => u.Id == stored.UserId, ct);
            var allowed = user is { RecordStatus: RecordStatus.Active } ? await ListOrganizationsAsync(user.Id, ct) : [];
            var organization = allowed.FirstOrDefault(o => o.Id == stored.OrganizationId) ?? allowed.FirstOrDefault();
            if (organization is null)
            {
                stored.Revoke(Now);
                await unitOfWork.SaveChangesAsync(ct);
                return null;
            }

            var (raw, next) = await AddRefreshTokenAsync(user!.Id, organization.Id, ip, ct);
            stored.ReplaceWith(next, Now);
            await unitOfWork.SaveChangesAsync(ct);
            return await BuildResultAsync(user, organization.Id, raw, next.ExpiresAt, ct);
        }, $"refresh:{hash}", ct);
        return result ?? throw new SignInException(SessionEnded);
    }

    public async Task LogoutAsync(string? refreshToken, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) return;
        using var _ = tenantScope.EnterPlatform();
        var hash = SecureTokens.Hash(refreshToken);
        var stored = await refreshTokens.Query().FirstOrDefaultSafeAsync(t => t.TokenHash == hash, ct);
        stored?.Revoke(Now);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<AuthResult> SwitchOrganizationAsync(long userId, long organizationId, string? refreshToken, string? ip, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var user = await RequireUserAsync(userId, ct);
        if ((await ListOrganizationsAsync(userId, ct)).All(o => o.Id != organizationId)) throw new NotFoundException("Organization not found.");
        var result = await StartSessionAsync(user, organizationId, ip, ct);
        await LogoutAsync(refreshToken, ct);
        return result;
    }

    public async Task<SessionUserDto> GetSessionAsync(long userId, long organizationId, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        return await BuildUserAsync(await RequireUserAsync(userId, ct), organizationId, ct);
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
        await RevokeAllAsync(user.Id, ct);
        await security.RecordAccountAsync(SecurityEvents.PasswordReset, user.Id, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task ChangePasswordAsync(long userId, string currentPassword, string newPassword, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var user = await RequireUserAsync(userId, ct);
        if (user.PasswordHash is null || !hasher.VerifyPassword(user.PasswordHash, currentPassword ?? string.Empty)) throw new AppException("The current password is wrong.");
        PasswordPolicy.Check(newPassword, user.NormalizedEmail);
        user.SetPassword(hasher.HashPassword(newPassword));
        await RevokeAllAsync(userId, ct);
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
        return new InvitationPreview(organization?.Name ?? string.Empty, invitation.NormalizedEmail,
            await users.Query().AnySafeAsync(u => u.NormalizedEmail == invitation.NormalizedEmail, ct));
    }

    /// <summary>New people choose a name and password; people with an account confirm with their existing password.</summary>
    public async Task<AuthResult> AcceptInvitationAsync(string token, string? name, string password, string? ip, CancellationToken ct = default)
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
            if (user.IsLocked(Now)) throw new SignInException("Too many wrong passwords. Try again in 15 minutes or reset your password.");
            if (user.PasswordHash is null || !hasher.VerifyPassword(user.PasswordHash, password ?? string.Empty))
            {
                user.RecordFailedLogin(Now);
                await security.RecordAccountAsync(user.IsLocked(Now) ? SecurityEvents.AccountLocked : SecurityEvents.SignInFailed, user.Id, ct);
                await unitOfWork.SaveChangesAsync(ct);
                throw new SignInException("The password is wrong. Use the password of your existing account.");
            }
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

            var membership = await memberships.Query().FirstOrDefaultSafeAsync(m => m.OrganizationId == invitation.OrganizationId && m.UserId == account.Id, ct);
            if (membership is null) await memberships.AddAsync(OrganizationMembership.Join(invitation.OrganizationId, account.Id, isOwner: false, Now), ct);
            else membership.Reactivate();
            invitation.Accept(Now);
            await unitOfWork.SaveChangesAsync(ct);
            await userRoles.AddAsync(UserRole.Assign(invitation.OrganizationId, account.Id, invitation.RoleId, invitation.BranchId), ct);
            await audit.RecordAsync(invitation.OrganizationId, "member.joined", "user", account.Id, newValues: new { account.Email }, actorUserId: account.Id, ct: ct);
            await unitOfWork.SaveChangesAsync(ct);
            return account;
        }, $"invitation:{invitation.Id}", ct);
        return await StartSessionAsync(member, invitation.OrganizationId, ip, ct);
    }

    private async Task<OrganizationInvitation> RequireInvitationAsync(string token, CancellationToken ct)
    {
        var hash = SecureTokens.Hash(token);
        var invitation = await invitations.Query().FirstOrDefaultSafeAsync(i => i.TokenHash == hash, ct);
        return invitation?.IsOpen(Now) == true ? invitation : throw new AppException("This invitation has expired or was already used. Ask for a new one.");
    }

    private async Task<User> RequireUserAsync(long userId, CancellationToken ct) =>
        await users.Query().FirstOrDefaultSafeAsync(u => u.Id == userId, ct) ?? throw new SignInException(SessionEnded);

    /// <summary>The number of sessions that were still open.</summary>
    private async Task<int> RevokeAllAsync(long userId, CancellationToken ct)
    {
        var open = await refreshTokens.Query().Where(t => t.UserId == userId && t.RevokedAt == null).ToListSafeAsync(ct);
        foreach (var token in open) token.Revoke(Now);
        return open.Count;
    }

    private async Task<(string Raw, RefreshToken Token)> AddRefreshTokenAsync(long userId, long organizationId, string? ip, CancellationToken ct)
    {
        var raw = SecureTokens.NewToken();
        var token = RefreshToken.Issue(userId, organizationId, SecureTokens.Hash(raw), Now, TimeSpan.FromDays(_options.RefreshTokenDays), ip);
        await refreshTokens.AddAsync(token, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return (raw, token);
    }

    private async Task<AuthResult> StartSessionAsync(User user, long organizationId, string? ip, CancellationToken ct)
    {
        await security.RecordSignInAsync(user.Id, organizationId, ct);
        var (raw, token) = await AddRefreshTokenAsync(user.Id, organizationId, ip, ct);
        return await BuildResultAsync(user, organizationId, raw, token.ExpiresAt, ct);
    }

    private async Task<AuthResult> BuildResultAsync(User user, long organizationId, string refreshToken, DateTime refreshExpiresAt, CancellationToken ct)
    {
        var (accessToken, expiresAt) = tokens.CreateAccessToken(user, organizationId);
        return new AuthResult(accessToken, expiresAt, refreshToken, refreshExpiresAt, await BuildUserAsync(user, organizationId, ct));
    }

    private async Task<SessionUserDto> BuildUserAsync(User user, long organizationId, CancellationToken ct)
    {
        var allowed = await ListOrganizationsAsync(user.Id, ct);
        var current = allowed.FirstOrDefault(o => o.Id == organizationId) ?? throw new SignInException(SessionEnded);
        var rights = await access.LoadUserAsync(user.Id, organizationId, ct);
        var codes = rights.HasEverything
            ? await permissions.Query().Select(p => p.PermissionCode).ToListSafeAsync(ct)
            : rights.OrganizationWide.Concat(rights.ByBranch.Keys).Distinct().ToList();
        codes.Sort(StringComparer.Ordinal);
        return new SessionUserDto(user.Id, user.DisplayName, user.Email, organizationId, current.Name, current.IsOwner, user.IsPlatformAdmin, codes, allowed);
    }

    private async Task<List<OrganizationOption>> ListOrganizationsAsync(long userId, CancellationToken ct)
    {
        var mine = await memberships.Query().Where(m => m.UserId == userId && m.MembershipStatus == MembershipStatus.Active).ToListSafeAsync(ct);
        var ids = mine.Select(m => m.OrganizationId).ToList();
        var usable = await organizations.Query().Where(o => ids.Contains(o.Id) && o.RecordStatus == RecordStatus.Active).OrderBy(o => o.Id).ToListSafeAsync(ct);
        return [.. usable.Select(o => new OrganizationOption(o.Id, o.Name, mine.First(m => m.OrganizationId == o.Id).IsOwner))];
    }

    // The token is in the fragment: browsers don't send it to servers, so it stays out of access logs.
    private string Link(string path, string? token = null) => $"{_options.WebBaseUrl.TrimEnd('/')}{path}{(token is null ? "" : "#token=" + token)}";
}
