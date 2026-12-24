using QrManager.Domain.Common;
using QrManager.Domain.Enums;

namespace QrManager.Domain.Entities;

/// <summary>
/// A person's authenticator app. A new secret waits as pending until a code from it is confirmed, so moving to another
/// phone never breaks the current one. Load it only under the person's two-step lock: that keeps a code single-use.
/// </summary>
public sealed class UserAuthenticator : Entity
{
    public static readonly TimeSpan SetupTime = TimeSpan.FromMinutes(15);

    private UserAuthenticator() { }

    public long UserId { get; private set; }
    public string? SecretProtected { get; private set; }
    public long? LastUsedStep { get; private set; }
    public DateTime? ConfirmedAt { get; private set; }
    public string? PendingSecretProtected { get; private set; }
    public DateTime? PendingExpiresAt { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public static UserAuthenticator Create(long userId, DateTime utcNow) => new() { UserId = Guard.Id(userId, "User"), CreatedAt = utcNow };

    public void Propose(string protectedSecret, DateTime utcNow)
    {
        PendingSecretProtected = Guard.Required(protectedSecret, 2000, "Secret");
        PendingExpiresAt = utcNow.Add(SetupTime);
    }

    public bool HasPending(DateTime utcNow) => PendingSecretProtected is not null && PendingExpiresAt > utcNow;

    /// <param name="step">Time step of the code that confirmed it; that code can't be used again.</param>
    public void Confirm(long step, DateTime utcNow)
    {
        if (!HasPending(utcNow)) throw new InvalidOperationException("This setup has expired. Start again.");
        (SecretProtected, ConfirmedAt, LastUsedStep) = (PendingSecretProtected, utcNow, step);
        (PendingSecretProtected, PendingExpiresAt) = (null, null);
    }

    /// <summary>False when a code of this time step or a later one was already used.</summary>
    public bool TryUse(long step)
    {
        if (LastUsedStep is { } last && step <= last) return false;
        LastUsedStep = step;
        return true;
    }
}

/// <summary>A single-use code for when the phone is lost. Only its hash is stored.</summary>
public sealed class UserRecoveryCode : Entity
{
    private UserRecoveryCode() { }

    public long UserId { get; private set; }
    public string CodeHash { get; private set; } = string.Empty;
    public DateTime? UsedAt { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public static UserRecoveryCode Create(long userId, string codeHash, DateTime utcNow) => new()
    {
        UserId = Guard.Id(userId, "User"),
        CodeHash = Guard.Required(codeHash, 200, "Code"),
        CreatedAt = utcNow,
    };

    public void Use(DateTime utcNow)
    {
        if (UsedAt is not null) throw new InvalidOperationException("This recovery code was already used.");
        UsedAt = utcNow;
    }
}

/// <summary>The first step of a sign-in succeeded and the second is still open. It gives no access by itself.</summary>
public sealed class SignInChallenge : OneTimeToken
{
    public const int MaxAttempts = 5;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    private SignInChallenge() { }

    public long UserId { get; private set; }
    public long TargetOrganizationId { get; private set; }
    /// <summary>A provider account to link once the second step succeeds.</summary>
    public long? ExternalSignInId { get; private set; }
    public int FailedAttempts { get; private set; }

    public static SignInChallenge Create(long userId, long organizationId, long? externalSignInId, string tokenHash, DateTime utcNow) => new()
    {
        UserId = Guard.Id(userId, "User"),
        TargetOrganizationId = Guard.Id(organizationId, "Organization"),
        ExternalSignInId = externalSignInId,
        TokenHash = tokenHash,
        CreatedAt = utcNow,
        ExpiresAt = utcNow.Add(Lifetime),
    };

    /// <summary>The last allowed failure closes the challenge.</summary>
    public void RecordFailure(DateTime utcNow)
    {
        if (++FailedAttempts >= MaxAttempts) Use(utcNow);
    }
}

/// <summary>An account at an outside provider that may sign this person in. Matched by subject, never by email.</summary>
public sealed class UserExternalLogin : Entity
{
    private UserExternalLogin() { }

    public long UserId { get; private set; }
    public string Provider { get; private set; } = string.Empty;
    public string Subject { get; private set; } = string.Empty;
    /// <summary>Shown on the account page so the person knows which account is linked. Not used to sign in.</summary>
    public string? Email { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public static UserExternalLogin Create(long userId, string provider, string subject, string? email, DateTime utcNow) => new()
    {
        UserId = Guard.Id(userId, "User"),
        Provider = Guard.Required(provider, 40, "Provider"),
        Subject = Guard.Required(subject, 255, "Subject"),
        Email = Guard.Optional(email, 254, "Email"),
        CreatedAt = utcNow,
    };
}

/// <summary>One visit to an outside provider, from the button to the finished sign-in. Bound to the browser by a cookie.</summary>
public sealed class ExternalSignIn : OneTimeToken
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private ExternalSignIn() { }

    public string Provider { get; private set; } = string.Empty;
    public ExternalSignInPurpose Purpose { get; private set; }
    /// <summary>Who is linking an account; null for a sign-in.</summary>
    public long? UserId { get; private set; }
    public long? InvitationId { get; private set; }
    public string NextPath { get; private set; } = "/";
    public string? Subject { get; private set; }
    public string? Email { get; private set; }
    public bool EmailVerified { get; private set; }
    public string? DisplayName { get; private set; }

    /// <summary>The provider said who this is.</summary>
    public bool IsAnswered => Subject is not null;

    public static ExternalSignIn Start(string provider, ExternalSignInPurpose purpose, long? userId, long? invitationId, string nextPath, string tokenHash, DateTime utcNow)
    {
        if (purpose == ExternalSignInPurpose.Link && userId is null) throw new ArgumentException("User is required.");
        return new ExternalSignIn
        {
            Provider = Guard.Required(provider, 40, "Provider"),
            Purpose = purpose,
            UserId = userId,
            InvitationId = invitationId,
            NextPath = Guard.Required(nextPath, 500, "Next page"),
            TokenHash = tokenHash,
            CreatedAt = utcNow,
            ExpiresAt = utcNow.Add(Lifetime),
        };
    }

    public void Answer(string subject, string? email, bool emailVerified, string? displayName)
    {
        if (IsAnswered) throw new InvalidOperationException("This sign-in was already answered.");
        Subject = Guard.Required(subject, 255, "Subject");
        Email = string.IsNullOrWhiteSpace(email) ? null : Guard.NormalizeEmail(email);
        EmailVerified = emailVerified && Email is not null;
        var name = displayName?.Trim();
        DisplayName = string.IsNullOrEmpty(name) ? null : name[..Math.Min(name.Length, 200)];
    }
}
