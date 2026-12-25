using QrManager.Domain.Common;
using QrManager.Domain.Enums;

namespace QrManager.Domain.Entities;

/// <summary>One global identity per person; organizations are joined through <see cref="OrganizationMembership"/>.</summary>
public sealed class User : MasterEntity
{
    public const int MaxFailedLogins = 5;
    public static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);

    private User() { }

    public string Email { get; private set; } = string.Empty;
    public string NormalizedEmail { get; private set; } = string.Empty;
    public string? PasswordHash { get; private set; }
    public string DisplayName { get; private set; } = string.Empty;
    public bool EmailVerified { get; private set; }
    public bool IsPlatformAdmin { get; private set; }
    public int FailedLoginCount { get; private set; }
    public DateTime? LockedUntil { get; private set; }
    public DateTime? LastLoginAt { get; private set; }
    /// <summary>Two-step verification is on: every sign-in needs a code as well.</summary>
    public bool MfaEnabled { get; private set; }

    /// <summary>Creates an account whose email address was just confirmed (sign-up link or invitation link).</summary>
    public static User CreateVerified(string email, string displayName, string passwordHash) => new()
    {
        Email = Guard.Email(email),
        NormalizedEmail = Guard.NormalizeEmail(email),
        DisplayName = Guard.Required(displayName, 200, "Name"),
        PasswordHash = Guard.Required(passwordHash, 1000, "Password"),
        EmailVerified = true,
    };

    /// <summary>An account made with an outside provider that verified the email. It has no password until the person sets one.</summary>
    public static User CreateWithoutPassword(string email, string displayName) => new()
    {
        Email = Guard.Email(email),
        NormalizedEmail = Guard.NormalizeEmail(email),
        DisplayName = Guard.Required(displayName, 200, "Name"),
        EmailVerified = true,
    };

    public bool IsLocked(DateTime utcNow) => LockedUntil is { } until && until > utcNow;

    public void RecordFailedLogin(DateTime utcNow)
    {
        FailedLoginCount++;
        if (FailedLoginCount < MaxFailedLogins) return;
        LockedUntil = utcNow.Add(LockDuration);
        FailedLoginCount = 0;
    }

    public void RecordLogin(DateTime utcNow)
    {
        FailedLoginCount = 0;
        LockedUntil = null;
        LastLoginAt = utcNow;
    }

    public void SetPassword(string passwordHash)
    {
        PasswordHash = Guard.Required(passwordHash, 1000, "Password");
        // Otherwise someone in the mailbox could reset the password again and again to get more guesses at the code.
        if (MfaEnabled) return;
        FailedLoginCount = 0;
        LockedUntil = null;
    }

    public void TurnOnTwoStep() => MfaEnabled = true;

    public void TurnOffTwoStep() => MfaEnabled = false;

    public void Rename(string displayName) => DisplayName = Guard.Required(displayName, 200, "Name");

    /// <summary>Granted only by the development seeder or directly in the database, never through the API.</summary>
    public void GrantPlatformAdmin() => IsPlatformAdmin = true;
}

public sealed class RefreshToken : Entity
{
    /// <summary>A replaced token still works this long, because the answer with the new one can get lost: a second reload, a bad connection.</summary>
    public static readonly TimeSpan RepeatWindow = TimeSpan.FromSeconds(30);

    private RefreshToken() { }

    public long UserId { get; private set; }
    public long? OrganizationId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public DateTime ExpiresAt { get; private set; }
    public DateTime? RevokedAt { get; private set; }
    /// <summary>The token that took over. Null when the session was ended instead.</summary>
    public long? ReplacedById { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public string? CreatedIp { get; private set; }

    public static RefreshToken Issue(long userId, long? organizationId, string tokenHash, DateTime utcNow, TimeSpan lifetime, string? ip) => new()
    {
        UserId = Guard.Id(userId, "User"),
        OrganizationId = organizationId,
        TokenHash = Guard.Required(tokenHash, 200, "Token"),
        CreatedAt = utcNow,
        ExpiresAt = utcNow.Add(lifetime),
        CreatedIp = Guard.Optional(ip, 64, "IP address"),
    };

    public bool IsActive(DateTime utcNow) => RevokedAt is null && ExpiresAt > utcNow;

    /// <summary>Replaced a moment ago.</summary>
    public bool CanRepeat(DateTime utcNow) => ReplacedById is not null && ExpiresAt > utcNow && utcNow < RevokedAt + RepeatWindow;

    public void Revoke(DateTime utcNow) => RevokedAt ??= utcNow;

    public void ReplaceWith(RefreshToken next, DateTime utcNow)
    {
        Revoke(utcNow);
        ReplacedById = Guard.Id(next.Id, "Replacement token");
    }
}

/// <summary>A single-use emailed token. Only its hash is stored.</summary>
public abstract class OneTimeToken : Entity
{
    public string TokenHash { get; protected set; } = string.Empty;
    public DateTime ExpiresAt { get; protected set; }
    public DateTime? UsedAt { get; private set; }
    public DateTime CreatedAt { get; protected set; }

    public bool IsUsable(DateTime utcNow) => UsedAt is null && ExpiresAt > utcNow;

    public void Use(DateTime utcNow)
    {
        if (!IsUsable(utcNow)) throw new InvalidOperationException("This link has expired or was already used.");
        UsedAt = utcNow;
    }
}

/// <summary>A sign-up waiting for email confirmation. The account and organization exist only after it is confirmed.</summary>
public sealed class SignupRequest : OneTimeToken
{
    private SignupRequest() { }

    public string NormalizedEmail { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public string OrganizationName { get; private set; } = string.Empty;

    public static SignupRequest Create(string email, string displayName, string organizationName, string tokenHash, DateTime utcNow) => new()
    {
        NormalizedEmail = Guard.NormalizeEmail(email),
        DisplayName = Guard.Required(displayName, 200, "Name"),
        OrganizationName = Guard.Required(organizationName, 200, "Organization name"),
        TokenHash = tokenHash,
        CreatedAt = utcNow,
        ExpiresAt = utcNow.AddHours(24),
    };
}

public sealed class PasswordResetToken : OneTimeToken
{
    private PasswordResetToken() { }

    public long UserId { get; private set; }

    public static PasswordResetToken Create(long userId, string tokenHash, DateTime utcNow) => new()
    {
        UserId = Guard.Id(userId, "User"),
        TokenHash = tokenHash,
        CreatedAt = utcNow,
        ExpiresAt = utcNow.AddHours(1),
    };
}
