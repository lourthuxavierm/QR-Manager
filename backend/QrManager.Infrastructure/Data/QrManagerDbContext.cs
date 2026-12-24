using Microsoft.EntityFrameworkCore;
using QrManager.Application.Common.Interfaces;
using QrManager.Domain.Entities;
using QrManager.Infrastructure.Data.Configurations;

namespace QrManager.Infrastructure.Data;

public sealed class QrManagerDbContext(DbContextOptions<QrManagerDbContext> options, ICurrentUserService currentUser, ITenantScope tenantScope, TimeProvider clock)
    : DbContext(options)
{
    public const string Schema = "antony_qr";

    /// <summary>Tenant of the query filter and of row-level security. Null hides every tenant record.</summary>
    public long? CurrentOrganizationId => tenantScope.IsPlatform ? null : tenantScope.OverrideOrganizationId ?? currentUser.OrganizationId;

    public bool IsPlatformScope => tenantScope.IsPlatform;

    public DbSet<User> Users => Set<User>();
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<QrCode> QrCodes => Set<QrCode>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        TableMappings.Apply(modelBuilder);
        ModelConventions.Apply(modelBuilder, this);
        base.OnModelCreating(modelBuilder);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        AuditStamper.Stamp(ChangeTracker, currentUser.UserId, clock.GetUtcNow().UtcDateTime);
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        AuditStamper.Stamp(ChangeTracker, currentUser.UserId, clock.GetUtcNow().UtcDateTime);
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }
}
