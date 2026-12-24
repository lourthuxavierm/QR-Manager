using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Domain.Entities;

namespace QrManager.Application.Services.Billing;

public static class Features
{
    public const string DynamicQr = "dynamic_qr_limit";
    public const string MonthlyScans = "monthly_scan_limit";
    public const string Analytics = "analytics";
    public const string Campaigns = "campaigns";
    public const string Branches = "branches";
    public const string TeamMembers = "team_members";
    public const string BulkGeneration = "bulk_generation";
    public const string ApiAccess = "api_access";
    public const string CodeRules = "code_rules";
    public const string Webhooks = "webhooks";
    public const string CustomDomain = "custom_domain";
    public const string WhiteLabel = "white_label";
    public const string AdvancedAudit = "advanced_audit";
}

public sealed record EntitlementDto(string Feature, bool Enabled, long? Limit);

public sealed record PlanAccess(SubscriptionPlan Plan, Subscription? Subscription, IReadOnlyDictionary<string, EntitlementDto> Entitlements)
{
    public bool Allows(string feature) => Entitlements.TryGetValue(feature, out var e) && e.Enabled;
}

public interface IEntitlementService
{
    /// <summary>The paid plan while its period (plus grace) lasts, otherwise Free.</summary>
    Task<PlanAccess> GetAsync(long organizationId, CancellationToken ct = default);
    Task RequireAsync(long organizationId, string feature, CancellationToken ct = default);
    /// <summary>Throws when adding <paramref name="adding"/> to <paramref name="used"/> passes the plan's limit.</summary>
    Task RequireCapacityAsync(long organizationId, string feature, long used, long adding, CancellationToken ct = default);
}

public sealed class EntitlementService(IRepository<SubscriptionPlan> plans, IRepository<PlanEntitlement> entitlements,
    IRepository<Subscription> subscriptions, TimeProvider clock) : IEntitlementService
{
    private static readonly Dictionary<string, (string Name, string Verb)> Names = new()
    {
        [Features.DynamicQr] = ("Dynamic QR codes", "are"), [Features.Analytics] = ("Scan analytics", "is"), [Features.Campaigns] = ("Campaigns", "are"),
        [Features.Branches] = ("Branches", "are"), [Features.TeamMembers] = ("Team members", "are"),
        [Features.BulkGeneration] = ("Bulk generation", "is"), [Features.ApiAccess] = ("API access", "is"),
        [Features.CodeRules] = ("Schedules, passwords and visitor rules", "are"), [Features.Webhooks] = ("Webhooks", "are"),
        [Features.CustomDomain] = ("Custom domains", "are"), [Features.WhiteLabel] = ("Your own branding", "is"), [Features.AdvancedAudit] = ("The extended audit log", "is"),
    };

    public async Task<PlanAccess> GetAsync(long organizationId, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var latest = await subscriptions.Query().Where(s => s.OrganizationId == organizationId).OrderByDescending(s => s.Id).FirstOrDefaultSafeAsync(ct);
        var live = latest?.GrantsAccess(now) == true ? latest : null;
        var plan = live is null
            ? await plans.Query().FirstOrDefaultSafeAsync(p => p.PlanCode == SubscriptionPlan.FreeCode, ct)
            : await plans.Query().FirstOrDefaultSafeAsync(p => p.Id == live.PlanId, ct);
        if (plan is null) throw new InvalidOperationException("The plan catalogue is empty. Apply the database migrations.");
        var rows = await entitlements.Query().Where(e => e.PlanId == plan.Id).ToListSafeAsync(ct);
        return new PlanAccess(plan, live, rows.ToDictionary(e => e.FeatureCode, e => new EntitlementDto(e.FeatureCode, e.IsEnabled, e.LimitValue)));
    }

    public async Task RequireAsync(long organizationId, string feature, CancellationToken ct = default)
    {
        var access = await GetAsync(organizationId, ct);
        if (access.Allows(feature)) return;
        var (name, verb) = Names[feature];
        throw new PlanLimitException(feature, $"{name} {verb} not included in the {access.Plan.PlanName} plan. Upgrade to use this.");
    }

    public async Task RequireCapacityAsync(long organizationId, string feature, long used, long adding, CancellationToken ct = default)
    {
        await RequireAsync(organizationId, feature, ct);
        var access = await GetAsync(organizationId, ct);
        if (access.Entitlements[feature].Limit is { } limit && used + adding > limit)
            throw new PlanLimitException(feature, $"The {access.Plan.PlanName} plan allows {limit:N0} active {Names[feature].Name.ToLowerInvariant().Replace("qr", "QR")}; you have {used:N0}. Archive some or upgrade.");
    }
}
