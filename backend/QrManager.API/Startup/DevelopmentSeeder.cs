using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.API.Startup;

/// <summary>A demo owner on the Professional plan, who is also a platform administrator. Runs only in Development and only when DevAuth:Password is set.</summary>
public static class DevelopmentSeeder
{
    public static async Task SeedAsync(WebApplication app)
    {
        var password = app.Configuration["DevAuth:Password"];
        if (string.IsNullOrWhiteSpace(password)) return;
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var platform = services.GetRequiredService<ITenantScope>().EnterPlatform();
        IRepository<T> Repo<T>() where T : class => services.GetRequiredService<IRepository<T>>();
        var save = services.GetRequiredService<IUnitOfWork>();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var email = app.Configuration["DevAuth:Email"] ?? "admin@qrmanager.local";
        var normalized = email.ToLowerInvariant();
        if (await Repo<User>().Query().AnySafeAsync(u => u.NormalizedEmail == normalized)) return;

        var user = User.CreateVerified(email, "Demo Admin", services.GetRequiredService<IPasswordHasher>().HashPassword(password));
        user.GrantPlatformAdmin();
        var organization = Organization.Create("Demo Stores", "demo");
        await Repo<User>().AddAsync(user);
        await Repo<Organization>().AddAsync(organization);
        await save.SaveChangesAsync();
        var role = Role.CreateSuperAdmin(organization.Id);
        await Repo<Role>().AddAsync(role);
        await Repo<OrganizationMembership>().AddAsync(OrganizationMembership.Join(organization.Id, user.Id, isOwner: true, now));
        var plan = await Repo<SubscriptionPlan>().Query().FirstOrDefaultSafeAsync(p => p.PlanCode == "PROFESSIONAL");
        if (plan is not null) await Repo<Subscription>().AddAsync(Subscription.Start(organization.Id, plan.Id, BillingCycle.Yearly, now));
        await save.SaveChangesAsync();
        await Repo<UserRole>().AddAsync(UserRole.Assign(organization.Id, user.Id, role.Id, null));
        await save.SaveChangesAsync();
        app.Logger.LogInformation("Development sign-in created: {Email}", email);
    }
}
