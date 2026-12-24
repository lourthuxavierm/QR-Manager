using QrManager.Domain.Common;
using QrManager.Domain.Entities;

namespace QrManager.Tests.TestSupport;

/// <summary>The reference rows of the schema scripts that services need.</summary>
public static class PlanCatalogue
{
    private static readonly string[] Paid = ["analytics"];
    private static readonly string[] Business = [.. Paid, "campaigns", "branches", "code_rules"];
    private static readonly string[] Professional = [.. Business, "team_members", "bulk_generation", "api_access", "webhooks"];

    private static readonly string[] PermissionCodes =
    [
        "qr.view", "qr.create", "qr.update", "qr.archive", "analytics.view", "campaign.manage", "users.manage", "roles.manage", "billing.view", "billing.manage",
        "api.manage", "audit.view", "organization.view", "organization.manage", "branches.view", "branches.manage", "users.view", "campaign.view", "template.view",
        "template.manage", "bulk.manage", "webhooks.manage", "branding.manage",
    ];

    public static void Seed(InMemoryDatabase database)
    {
        foreach (var code in PermissionCodes) Add(database, Permission.Create(code, code));
        Plan(database, "FREE", "Free", 0, 0, 0, null, []);
        Plan(database, "STARTER", "Starter", 199, 1990, 10, 1000, Paid);
        Plan(database, "BUSINESS", "Business", 499, 4990, 100, 25_000, Business);
        Plan(database, "PROFESSIONAL", "Professional", 999, 9990, 1000, null, Professional);
        Plan(database, "ENTERPRISE", "Enterprise", 0, 0, null, null, [.. Professional, "custom_domain", "white_label", "advanced_audit"]);
    }

    private static void Plan(InMemoryDatabase database, string code, string name, decimal monthly, decimal annual, long? dynamicCodes, long? scans, string[] features)
    {
        var plan = Add(database, SubscriptionPlan.Create(code, name, name, monthly, annual));
        Add(database, PlanEntitlement.Create(plan.Id, "dynamic_qr_limit", dynamicCodes, code != "FREE"));
        if (scans is not null) Add(database, PlanEntitlement.Create(plan.Id, "monthly_scan_limit", scans, true));
        foreach (var feature in features) Add(database, PlanEntitlement.Create(plan.Id, feature, null, true));
    }

    private static T Add<T>(InMemoryDatabase database, T entity) where T : Entity
    {
        typeof(Entity).GetProperty(nameof(Entity.Id))!.SetValue(entity, database.NextId());
        database.Table<T>().Add(entity);
        return entity;
    }
}
