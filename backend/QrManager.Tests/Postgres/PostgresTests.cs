using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using QrManager.Application;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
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
}
