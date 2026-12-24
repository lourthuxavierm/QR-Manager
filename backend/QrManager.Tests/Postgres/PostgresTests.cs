using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using QrManager.Application;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Notifications;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;
using QrManager.Infrastructure;
using QrManager.Infrastructure.Data;
using QrManager.Tests.TestSupport;

namespace QrManager.Tests.Postgres;

/// <summary>Runs only when QRMANAGER_TEST_POSTGRES points to a migrated database (CI sets it). Use a role that is not a superuser, or row-level security is skipped.</summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public static string? Connection => Environment.GetEnvironmentVariable("QRMANAGER_TEST_POSTGRES");
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Connection)) Skip = "QRMANAGER_TEST_POSTGRES is not set.";
    }
}

public sealed class PostgresTests
{
    private readonly FakeCurrentUser _caller = new();

    private ServiceProvider Build()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = PostgresFactAttribute.Connection, ["BackgroundJobs:Enabled"] = "false",
        }).Build();
        return new ServiceCollection().AddLogging().AddQrManagerApplication().AddQrManagerInfrastructure(configuration).AddSingleton<ICurrentUserService>(_caller).BuildServiceProvider();
    }

    /// <summary>Replaces the snapshot check: every mapped table and column must exist with a type EF can read.</summary>
    [PostgresFact]
    public async Task Every_mapped_table_can_be_read()
    {
        await using var provider = Build();
        await using var scope = provider.CreateAsyncScope();
        using var platform = scope.ServiceProvider.GetRequiredService<ITenantScope>().EnterPlatform();
        var db = scope.ServiceProvider.GetRequiredService<QrManagerDbContext>();
        var read = typeof(PostgresTests).GetMethod(nameof(ReadAsync), BindingFlags.NonPublic | BindingFlags.Static)!;
        foreach (var entity in db.Model.GetEntityTypes()) await (Task)read.MakeGenericMethod(entity.ClrType).Invoke(null, [db])!;
    }

    private static Task ReadAsync<T>(QrManagerDbContext db) where T : class => db.Set<T>().AsQueryable().Take(1).ToListSafeAsync();

    [PostgresFact]
    public async Task Row_level_security_hides_other_tenants_even_without_the_query_filter()
    {
        await using var provider = Build();
        var organizations = new List<long>();
        await using (var scope = provider.CreateAsyncScope())
        {
            using var platform = scope.ServiceProvider.GetRequiredService<ITenantScope>().EnterPlatform();
            var db = scope.ServiceProvider.GetRequiredService<QrManagerDbContext>();
            foreach (var name in new[] { "A", "B" })
            {
                var organization = Organization.Create(name, Guid.NewGuid().ToString("N"));
                await db.AddAsync(organization);
                await db.SaveChangesAsync();
                await db.AddAsync(QrCode.CreateStatic(organization.Id, null, name, QrType.Text, "{}"));
                await db.SaveChangesAsync();
                organizations.Add(organization.Id);
            }
        }

        _caller.OrganizationId = organizations[0];
        await using var request = provider.CreateAsyncScope();
        var context = request.ServiceProvider.GetRequiredService<QrManagerDbContext>();
        var visible = await context.Set<QrCode>().IgnoreQueryFilters().Where(c => organizations.Contains(c.OrganizationId)).Select(c => c.OrganizationId).ToListSafeAsync();
        Assert.Equal([organizations[0]], visible);
        await context.AddAsync(QrCode.CreateStatic(organizations[1], null, "Forged", QrType.Text, "{}"));
        await Assert.ThrowsAnyAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }

    [PostgresFact]
    public async Task A_reminder_is_claimed_by_one_instance_and_retried_only_after_a_failure()
    {
        await using var provider = Build();
        var (organizationId, userId, now) = (0L, 0L, DateTime.UtcNow);
        async Task<T> Run<T>(Func<IServiceProvider, Task<T>> work)
        {
            await using var scope = provider.CreateAsyncScope();
            using var platform = scope.ServiceProvider.GetRequiredService<ITenantScope>().EnterPlatform();
            return await work(scope.ServiceProvider);
        }
        await Run(async s =>
        {
            var db = s.GetRequiredService<QrManagerDbContext>();
            var organization = Organization.Create("Reminders", Guid.NewGuid().ToString("N"));
            var user = User.CreateVerified($"{Guid.NewGuid():N}@example.com", "Asha", "hash");
            await db.AddAsync(organization);
            await db.AddAsync(user);
            await db.SaveChangesAsync();
            await db.AddAsync(OrganizationMembership.Join(organization.Id, user.Id, true, now));
            (organizationId, userId) = (organization.Id, user.Id);
            return await db.SaveChangesAsync();
        });
        Task<bool> Claim(DateTime at) => Run(s => s.GetRequiredService<IReminderLedger>().TryClaimAsync(organizationId, userId, "plan-ended:1", at));
        Task Complete(bool sent) => Run(async s => { await s.GetRequiredService<IReminderLedger>().CompleteAsync(organizationId, userId, "plan-ended:1", sent, now); return true; });

        Assert.Single((await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Claim(now)))).Where(won => won));
        Assert.False(await Claim(now.AddDays(1))); // interrupted: may have been sent
        await Complete(false);
        Assert.False(await Claim(now.AddMinutes(5)));
        Assert.True(await Claim(now.AddDays(1)));
        await Complete(true);
        Assert.False(await Claim(now.AddDays(2)));
    }

    private sealed class Outbox : IEmailSender
    {
        public List<string> Recipients { get; } = [];
        public Task SendAsync(string to, string subject, string body, CancellationToken ct = default) { Recipients.Add(to); return Task.CompletedTask; }
    }

    /// <summary>The in-memory tests can't tell whether PostgreSQL accepts the queries of the reminder job and the usage report.</summary>
    [PostgresFact]
    public async Task Reminders_and_api_usage_work_on_postgres()
    {
        await using var provider = Build();
        var (email, now) = ($"{Guid.NewGuid():N}@example.com", new DateTime(2026, 12, 24, 6, 0, 0, DateTimeKind.Utc));
        long organizationId;
        await using (var scope = provider.CreateAsyncScope())
        {
            using var platform = scope.ServiceProvider.GetRequiredService<ITenantScope>().EnterPlatform();
            var db = scope.ServiceProvider.GetRequiredService<QrManagerDbContext>();
            var organization = Organization.Create("Usage", Guid.NewGuid().ToString("N"));
            var user = User.CreateVerified(email, "Asha", "hash");
            await db.AddAsync(organization);
            await db.AddAsync(user);
            await db.SaveChangesAsync();
            organizationId = organization.Id;
            await db.AddAsync(OrganizationMembership.Join(organizationId, user.Id, true, now));
            var plan = await db.Set<SubscriptionPlan>().FirstOrDefaultSafeAsync(p => p.PlanCode == "PROFESSIONAL");
            await db.AddAsync(Subscription.Start(organizationId, plan!.Id, BillingCycle.Monthly, now.AddDays(-29)));
            var key = ApiKey.Create(organizationId, "Website", Guid.NewGuid().ToString("N")[..12], "hash", now.AddDays(5));
            await db.AddAsync(key);
            await db.SaveChangesAsync();
            await scope.ServiceProvider.GetRequiredService<IApiUsageService>().SaveAsync([new(organizationId, key.Id, "GET", "/api/v1/qr-codes", 200, 10, "r1", now), new(organizationId, key.Id, "GET", "/api/v1/qr-codes", 429, 0, "r2", now)]);

            var outbox = new Outbox();
            var task = ActivatorUtilities.CreateInstance<ReminderTask>(scope.ServiceProvider, outbox, new FakeClock());
            await task.RunAsync();
            await task.RunAsync();
            Assert.Single(outbox.Recipients, r => r == email); // the plan ends in one or two days
        }

        _caller.OrganizationId = organizationId;
        await using var request = provider.CreateAsyncScope();
        var usage = request.ServiceProvider.GetRequiredService<IApiUsageService>();
        var day = new DateOnly(2026, 12, 24);
        var summary = await usage.GetSummaryAsync(organizationId, new(From: day, To: day));
        Assert.Equal((2L, 1L, 5L), (summary.Requests, summary.Errors, summary.AverageMs));
        Assert.Equal(429, Assert.Single((await usage.ListAsync(organizationId, new(Result: ApiCallResult.Rejected, From: day, To: day))).Items).Status);
    }
}
