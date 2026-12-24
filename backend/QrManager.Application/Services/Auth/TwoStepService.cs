using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Auth;

/// <param name="RequiredBy">An organization of this person that requires two-step verification, if any.</param>
public sealed record TwoStepStatusDto(bool Enabled, int RecoveryCodesLeft, bool HasPassword, string? RequiredBy);

/// <summary>Shown once, for the QR code and for typing by hand. Never logged or audited.</summary>
public sealed record TwoStepSetupDto(string Key, string Uri, DateTime ExpiresAt);

public sealed record RecoveryCodesDto(IReadOnlyList<string> RecoveryCodes);

public interface ITwoStepService
{
    Task<TwoStepStatusDto> GetStatusAsync(long userId, CancellationToken ct = default);

    /// <summary>Also moves to another phone: the app in use keeps working until the new one is confirmed.</summary>
    /// <param name="code">Needed when two-step verification is already on.</param>
    Task<TwoStepSetupDto> BeginSetupAsync(long userId, string password, string? code, CancellationToken ct = default);

    /// <summary>Turns it on and signs out every other session.</summary>
    Task<RecoveryCodesDto> ConfirmSetupAsync(long userId, long organizationId, string code, string? currentRefreshToken, CancellationToken ct = default);
    Task<RecoveryCodesDto> RegenerateRecoveryCodesAsync(long userId, long organizationId, string password, string code, CancellationToken ct = default);
    Task TurnOffAsync(long userId, long organizationId, string password, string code, CancellationToken ct = default);

    /// <summary>The second step of a sign-in, with a code from the app or a recovery code.</summary>
    Task<AuthResult> CompleteSignInAsync(string challengeToken, string code, string? ip, CancellationToken ct = default);

    /// <summary>Owner only.</summary>
    Task SetRequirementAsync(long organizationId, bool required, CancellationToken ct = default);

    /// <summary>For a member who lost phone and recovery codes. The caller has checked the right to manage this member.</summary>
    Task ResetMemberAsync(long organizationId, long memberUserId, CancellationToken ct = default);
}

/// <summary>
/// Two-step verification with an authenticator app (ADR-0008). Every change and check of one person runs under one lock and
/// loads the rows after taking it, so a code can't be used twice by two requests at the same moment.
/// </summary>
public sealed class TwoStepService(
    IRepository<User> users, IRepository<UserAuthenticator> authenticators, IRepository<UserRecoveryCode> recoveryCodes, IRepository<SignInChallenge> challenges,
    IRepository<Organization> organizations, IRepository<OrganizationMembership> memberships, IUnitOfWork unitOfWork, ITenantScope tenantScope,
    IAccessService access, ISessionService sessions, IExternalSignInService externalSignIns, ISecretProtector protector, IAuditLogService audit,
    ISecurityNotices notices, ISecurityEventService security, IOptions<AppOptions> options, TimeProvider clock) : ITwoStepService
{
    public const int RecoveryCodeCount = 10;
    private const int RecoveryCodeLength = 16; // about 79 bits, so a fast hash is enough
    private const string RecoveryAlphabet = "23456789abcdefghjkmnpqrstuvwxyz";
    private const string Issuer = "Antony QR Manager";
    private const string WrongCode = "The code is wrong or was already used. Wait for the next code and try again.";
    private const string SignInEnded = "This sign-in has expired. Sign in again.";

    private enum CodeKind { Wrong, App, Recovery }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<TwoStepStatusDto> GetStatusAsync(long userId, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var user = await RequireUserAsync(userId, ct);
        var left = await recoveryCodes.Query().Where(c => c.UserId == userId && c.UsedAt == null).CountSafeAsync(ct);
        return new TwoStepStatusDto(user.MfaEnabled, left, user.PasswordHash is not null, await RequiredByAsync(user, ct));
    }

    public Task<TwoStepSetupDto> BeginSetupAsync(long userId, string password, string? code, CancellationToken ct = default) => RunAsync<TwoStepSetupDto>(userId, async user =>
    {
        if (await CheckIdentityAsync(user, password, code, ct) is { } problem) return (null, problem);
        var secret = Totp.NewSecret();
        var authenticator = await authenticators.Query().FirstOrDefaultSafeAsync(a => a.UserId == userId, ct);
        if (authenticator is null) await authenticators.AddAsync(authenticator = UserAuthenticator.Create(userId, Now), ct);
        authenticator.Propose(protector.Protect(secret, Purpose(userId)), Now);
        await unitOfWork.SaveChangesAsync(ct);
        var uri = $"otpauth://totp/{Uri.EscapeDataString(Issuer)}:{Uri.EscapeDataString(user.Email)}?secret={secret}&issuer={Uri.EscapeDataString(Issuer)}";
        return (new TwoStepSetupDto(secret, uri, authenticator.PendingExpiresAt!.Value), null);
    }, ct);

    public async Task<RecoveryCodesDto> ConfirmSetupAsync(long userId, long organizationId, string code, string? currentRefreshToken, CancellationToken ct = default)
    {
        User? person = null;
        var replaced = false;
        var result = await RunAsync<RecoveryCodesDto>(userId, async user =>
        {
            var authenticator = await authenticators.Query().FirstOrDefaultSafeAsync(a => a.UserId == userId, ct);
            if (authenticator is null || !authenticator.HasPending(Now)) return (null, "This setup has expired. Start again.");
            if (Totp.Match(protector.Unprotect(authenticator.PendingSecretProtected!, Purpose(userId)), Clean(code), clock.GetUtcNow()) is not { } step)
                return (null, "The code is wrong. Check that you scanned the newest QR code and that the time on your phone is set automatically.");
            (person, replaced) = (user, user.MfaEnabled);
            authenticator.Confirm(step, Now);
            user.TurnOnTwoStep();
            // Sessions that never passed a second step end here. The one that set it up has just shown a code.
            await sessions.RevokeAllAsync(userId, currentRefreshToken, ct);
            var codes = await ReplaceRecoveryCodesAsync(userId, ct);
            await audit.RecordAsync(organizationId, replaced ? "account.two_step_moved" : "account.two_step_on", "user", userId, actorUserId: userId, ct: ct);
            await unitOfWork.SaveChangesAsync(ct);
            return (codes, null);
        }, ct);
        await notices.SendAsync(person!, replaced ? "Your authenticator app was changed" : "Two-step verification is on",
            replaced ? "Two-step verification of your Antony QR Manager account now uses a new authenticator app. Codes from the old one no longer work."
                : "Two-step verification was turned on for your Antony QR Manager account. You need a code from your authenticator app every time you sign in.", ct);
        return result;
    }

    public async Task<RecoveryCodesDto> RegenerateRecoveryCodesAsync(long userId, long organizationId, string password, string code, CancellationToken ct = default)
    {
        User? person = null;
        var result = await RunAsync<RecoveryCodesDto>(userId, async user =>
        {
            if (!user.MfaEnabled) return (null, "Two-step verification is off.");
            if (await CheckIdentityAsync(user, password, code, ct) is { } problem) return (null, problem);
            person = user;
            var codes = await ReplaceRecoveryCodesAsync(userId, ct);
            await audit.RecordAsync(organizationId, "account.recovery_codes_replaced", "user", userId, actorUserId: userId, ct: ct);
            await unitOfWork.SaveChangesAsync(ct);
            return (codes, null);
        }, ct);
        await notices.SendAsync(person!, "New recovery codes", "New recovery codes were made for your Antony QR Manager account. The old ones no longer work.", ct);
        return result;
    }

    public async Task TurnOffAsync(long userId, long organizationId, string password, string code, CancellationToken ct = default)
    {
        var person = await RunAsync<User>(userId, async user =>
        {
            if (!user.MfaEnabled) return (null, "Two-step verification is already off.");
            if (await RequiredByAsync(user, ct) is { } name)
                return (null, $"{name} requires two-step verification, so you can't turn it off. You can move it to another phone.");
            if (await CheckIdentityAsync(user, password, code, ct) is { } problem) return (null, problem);
            await RemoveAsync(user, ct);
            await audit.RecordAsync(organizationId, "account.two_step_off", "user", userId, actorUserId: userId, ct: ct);
            await unitOfWork.SaveChangesAsync(ct);
            return (user, null);
        }, ct);
        await notices.SendAsync(person, "Two-step verification is off", "Two-step verification was turned off for your Antony QR Manager account. Only your password or linked account protects it now.", ct);
    }

    public async Task<AuthResult> CompleteSignInAsync(string challengeToken, string code, string? ip, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var hash = SecureTokens.Hash(challengeToken ?? string.Empty);
        var userId = await challenges.Query().Where(c => c.TokenHash == hash).Select(c => (long?)c.UserId).FirstOrDefaultSafeAsync(ct)
            ?? throw new SignInException(SignInEnded);
        User? recovered = null, linked = null;
        var left = 0;
        // Failures are returned, not thrown, so that the count of wrong codes is committed.
        var (session, problem) = await unitOfWork.InTransactionAsync<(AuthResult?, string?)>(async () =>
        {
            var user = await RequireUserAsync(userId, ct);
            var challenge = await challenges.Query().FirstOrDefaultSafeAsync(c => c.TokenHash == hash, ct);
            if (challenge is null || !challenge.IsUsable(Now) || !user.MfaEnabled || user.RecordStatus != RecordStatus.Active) return (null, SignInEnded);
            if (user.IsLocked(Now)) return (null, SessionService.Locked);
            var kind = await CheckCodeAsync(user, code, ct);
            if (kind == CodeKind.Wrong)
            {
                challenge.RecordFailure(Now);
                user.RecordFailedLogin(Now);
                await security.RecordFailureAsync(user, ct);
                await unitOfWork.SaveChangesAsync(ct);
                return (null, WrongCode);
            }

            challenge.Use(Now);
            user.RecordLogin(Now);
            var allowed = await sessions.ListOrganizationsAsync(userId, ct);
            if ((allowed.FirstOrDefault(o => o.Id == challenge.TargetOrganizationId) ?? allowed.FirstOrDefault()) is not { } organization) return (null, SignInEnded);
            if (challenge.ExternalSignInId is { } external && await externalSignIns.LinkAfterSecondStepAsync(user, external, organization.Id, ct)) linked = user;
            if (kind == CodeKind.Recovery)
            {
                recovered = user;
                left = await recoveryCodes.Query().Where(c => c.UserId == userId && c.UsedAt == null).CountSafeAsync(ct);
                await audit.RecordAsync(organization.Id, "account.recovery_code_used", "user", userId, actorUserId: userId, ct: ct);
            }
            return (await sessions.OpenAsync(user, organization.Id, ip, ct), null);
        }, LockKey(userId), ct);
        if (session is null) throw new SignInException(problem!);
        if (linked is not null) await notices.GoogleLinkedAsync(linked, ct);
        if (recovered is not null)
            await notices.SendAsync(recovered, "A recovery code was used", $"Someone signed in to your Antony QR Manager account with a recovery code instead of the authenticator app. You have {left} codes left. If you lost your phone, move two-step verification to your new one under My account.", ct);
        return session;
    }

    public async Task SetRequirementAsync(long organizationId, bool required, CancellationToken ct = default)
    {
        var caller = await access.GetAsync(ct);
        if (!caller.IsOwner || caller.OrganizationId != organizationId || caller.UserId is not { } ownerId) throw new ForbiddenException("Only the owner can change this.");
        // The owner's lock: they can't turn their own two-step verification off at the same moment.
        await RunAsync<object>(ownerId, async owner =>
        {
            if (required && !owner.MfaEnabled) return (null, "Turn on two-step verification for your own account first.");
            var organization = await organizations.Query().FirstOrDefaultSafeAsync(o => o.Id == organizationId, ct) ?? throw new NotFoundException("Organization not found.");
            if (organization.RequireTwoStep != required)
            {
                organization.SetTwoStepRequirement(required);
                await audit.RecordAsync(organizationId, "organization.two_step_requirement_changed", "organization", organizationId, new { required = !required }, new { required }, ct: ct);
                await unitOfWork.SaveChangesAsync(ct);
            }
            return (organization, null);
        }, ct);
    }

    public async Task ResetMemberAsync(long organizationId, long memberUserId, CancellationToken ct = default)
    {
        var person = await RunAsync<User>(memberUserId, async user =>
        {
            var everywhere = await memberships.Query().Where(m => m.UserId == memberUserId && m.MembershipStatus != MembershipStatus.Left).ToListSafeAsync(ct);
            if (everywhere.FirstOrDefault(m => m.OrganizationId == organizationId) is not { } here) throw new NotFoundException("Member not found.");
            // The account belongs to the person. One organization may not lower its protection for another, or for its own owner.
            if (here.IsOwner || everywhere.Count > 1 || user.IsPlatformAdmin)
                return (null, "You can't reset two-step verification of this account. Ask the person to use a recovery code or to contact support.");
            if (!user.MfaEnabled) return (null, "This person doesn't use two-step verification.");
            await RemoveAsync(user, ct);
            await sessions.RevokeAllAsync(memberUserId, ct: ct);
            await audit.RecordAsync(organizationId, "member.two_step_reset", "user", memberUserId, ct: ct);
            await unitOfWork.SaveChangesAsync(ct);
            return (user, null);
        }, ct);
        await notices.SendAsync(person, "Two-step verification was reset", "An administrator of your organization turned off two-step verification for your Antony QR Manager account, and you were signed out everywhere. Turn it on again after you sign in.", ct);
    }

    /// <summary>Under the person's lock. A problem is thrown after the commit, so that counted failures are saved.</summary>
    private async Task<T> RunAsync<T>(long userId, Func<User, Task<(T? Value, string? Problem)>> work, CancellationToken ct) where T : class
    {
        using var _ = tenantScope.EnterPlatform();
        var (value, problem) = await unitOfWork.InTransactionAsync(async () => await work(await RequireUserAsync(userId, ct)), LockKey(userId), ct);
        return problem is null ? value! : throw new AppException(problem);
    }

    /// <summary>The password, and a code when two-step verification is on. Wrong ones count toward the lockout.</summary>
    private async Task<string?> CheckIdentityAsync(User user, string? password, string? code, CancellationToken ct)
    {
        if (user.PasswordHash is null) return "Your account has no password yet. Use “Forgot your password?” to set one, then try again.";
        if (await sessions.CheckPasswordAsync(user, password, "The password is wrong.", ct) is { } problem) return problem;
        if (!user.MfaEnabled || await CheckCodeAsync(user, code, ct) != CodeKind.Wrong) return null;
        user.RecordFailedLogin(Now);
        await security.RecordFailureAsync(user, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return WrongCode;
    }

    /// <summary>Uses the code up when it is right. The caller saves.</summary>
    private async Task<CodeKind> CheckCodeAsync(User user, string? code, CancellationToken ct)
    {
        var given = Clean(code);
        if (given.Length == RecoveryCodeLength)
        {
            var hash = HashRecoveryCode(user.Id, given);
            var recovery = await recoveryCodes.Query().FirstOrDefaultSafeAsync(c => c.UserId == user.Id && c.CodeHash == hash && c.UsedAt == null, ct);
            recovery?.Use(Now);
            return recovery is null ? CodeKind.Wrong : CodeKind.Recovery;
        }

        var authenticator = await authenticators.Query().FirstOrDefaultSafeAsync(a => a.UserId == user.Id, ct);
        if (authenticator?.SecretProtected is not { } secret) return CodeKind.Wrong;
        return Totp.Match(protector.Unprotect(secret, Purpose(user.Id)), given, clock.GetUtcNow()) is { } step && authenticator.TryUse(step) ? CodeKind.App : CodeKind.Wrong;
    }

    private async Task<RecoveryCodesDto> ReplaceRecoveryCodesAsync(long userId, CancellationToken ct)
    {
        foreach (var old in await recoveryCodes.Query().Where(c => c.UserId == userId).ToListSafeAsync(ct)) recoveryCodes.Remove(old);
        var codes = Enumerable.Range(0, RecoveryCodeCount).Select(_ => RandomNumberGenerator.GetString(RecoveryAlphabet, RecoveryCodeLength)).ToList();
        foreach (var code in codes) await recoveryCodes.AddAsync(UserRecoveryCode.Create(userId, HashRecoveryCode(userId, code), Now), ct);
        return new RecoveryCodesDto([.. codes.Select(c => string.Join('-', c.Chunk(4).Select(part => new string(part))))]);
    }

    private async Task RemoveAsync(User user, CancellationToken ct)
    {
        user.TurnOffTwoStep();
        foreach (var authenticator in await authenticators.Query().Where(a => a.UserId == user.Id).ToListSafeAsync(ct)) authenticators.Remove(authenticator);
        foreach (var code in await recoveryCodes.Query().Where(c => c.UserId == user.Id).ToListSafeAsync(ct)) recoveryCodes.Remove(code);
    }

    private async Task<string?> RequiredByAsync(User user, CancellationToken ct)
    {
        if (user.IsPlatformAdmin && options.Value.RequireAdminTwoStep) return "Your administrator role";
        var userId = user.Id;
        var ids = await memberships.Query().Where(m => m.UserId == userId && m.MembershipStatus == MembershipStatus.Active).Select(m => m.OrganizationId).ToListSafeAsync(ct);
        return await organizations.Query().Where(o => ids.Contains(o.Id) && o.RequireTwoStep && o.RecordStatus == RecordStatus.Active).OrderBy(o => o.Id).Select(o => o.Name).FirstOrDefaultSafeAsync(ct);
    }

    private async Task<User> RequireUserAsync(long userId, CancellationToken ct) =>
        await users.Query().FirstOrDefaultSafeAsync(u => u.Id == userId, ct) ?? throw new SignInException(SessionService.SessionEnded);

    /// <summary>People type spaces and dashes, and phones capitalize.</summary>
    private static string Clean(string? code) => new([.. (code ?? string.Empty).Where(char.IsAsciiLetterOrDigit).Select(char.ToLowerInvariant)]);

    private static string HashRecoveryCode(long userId, string code) => SecureTokens.Hash($"recovery:{userId}:{code}");
    private static string Purpose(long userId) => $"authenticator:{userId}";
    private static string LockKey(long userId) => $"two-step:{userId}";
}
