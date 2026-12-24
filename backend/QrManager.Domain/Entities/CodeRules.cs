using QrManager.Domain.Common;

namespace QrManager.Domain.Entities;

/// <summary>When a dynamic code opens its link. One row per code; switching the schedule off deletes it.</summary>
public sealed class QrSchedule : CreatedEntity, ITenantOwned
{
    private QrSchedule() { }

    public long OrganizationId { get; private set; }
    public long QrCodeId { get; private set; }
    public string ScheduleName { get; private set; } = "Availability";
    public DateTime StartsAt { get; private set; }
    public DateTime? EndsAt { get; private set; }
    /// <summary>The organization's time zone when the times were entered. The times themselves are UTC.</summary>
    public string Timezone { get; private set; } = string.Empty;
    /// <summary>Opened outside the window; null shows a page instead.</summary>
    public string? FallbackUrl { get; private set; }

    public static QrSchedule Create(QrCode code) => new() { OrganizationId = code.OrganizationId, QrCodeId = Guard.Id(code.Id, "QR code") };

    public void Set(DateTime startsAt, DateTime? endsAt, string timezone, string? fallbackUrl)
    {
        if (endsAt <= startsAt) throw new ArgumentException("The end must be after the start.");
        (StartsAt, EndsAt) = (startsAt, endsAt);
        Timezone = Guard.Required(timezone, 100, "Time zone");
        FallbackUrl = Guard.Optional(fallbackUrl, 2048, "Fallback link");
    }
}

/// <summary>The password a visitor must enter. One row per code; switching it off deletes the row and its hash.</summary>
public sealed class QrPasswordSetting : Entity, ITenantOwned
{
    private QrPasswordSetting() { }

    public long OrganizationId { get; private set; }
    public long QrCodeId { get; private set; }
    public string PasswordHash { get; private set; } = string.Empty;
    /// <summary>Shown to every visitor.</summary>
    public string? Hint { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public static QrPasswordSetting Create(QrCode code) => new() { OrganizationId = code.OrganizationId, QrCodeId = Guard.Id(code.Id, "QR code") };

    /// <param name="passwordHash">Null keeps the current password.</param>
    public void Set(string? passwordHash, string? hint, DateTime utcNow)
    {
        PasswordHash = passwordHash ?? (PasswordHash.Length > 0 ? PasswordHash : throw new ArgumentException("Enter a password."));
        Hint = Guard.Optional(hint, 160, "Hint");
        UpdatedAt = utcNow;
    }
}

/// <summary>Sends some visitors to another link. Rules are tried by priority and the first match wins.</summary>
public sealed class QrRule : AuditableEntity, ITenantOwned
{
    private QrRule() { }

    public long OrganizationId { get; private set; }
    public long QrCodeId { get; private set; }
    public string RuleName { get; private set; } = string.Empty;
    public int Priority { get; private set; }
    public bool IsEnabled { get; private set; }

    public static QrRule Create(QrCode code) => new() { OrganizationId = code.OrganizationId, QrCodeId = Guard.Id(code.Id, "QR code") };

    public void Set(string name, int priority, bool enabled) => (RuleName, Priority, IsEnabled) = (Guard.Required(name, 160, "Rule name"), priority, enabled);
}

/// <summary>One condition of a rule. All conditions must match. Type, operator and value are read through <c>RuleCondition</c>, which tolerates bad data.</summary>
public sealed class QrRuleCondition : Entity, ITenantOwned
{
    private QrRuleCondition() { }

    public long OrganizationId { get; private set; }
    public long RuleId { get; private set; }
    public string ConditionType { get; private set; } = string.Empty;
    public string Operator { get; private set; } = string.Empty;
    public string ConditionValue { get; private set; } = "{}";

    public static QrRuleCondition Create(QrRule rule, string type, string @operator, string valueJson) =>
        new() { OrganizationId = rule.OrganizationId, RuleId = Guard.Id(rule.Id, "Rule"), ConditionType = type, Operator = @operator, ConditionValue = valueJson };
}

public sealed class QrRuleDestination : Entity, ITenantOwned
{
    private QrRuleDestination() { }

    public long OrganizationId { get; private set; }
    public long RuleId { get; private set; }
    public string DestinationUrl { get; private set; } = string.Empty;

    public static QrRuleDestination Create(QrRule rule, string url) =>
        new() { OrganizationId = rule.OrganizationId, RuleId = Guard.Id(rule.Id, "Rule"), DestinationUrl = Guard.Required(url, 2048, "Destination") };
}
