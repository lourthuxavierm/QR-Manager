using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using QrManager.Domain.Common;

namespace QrManager.Infrastructure.Data;

/// <summary>Fills the audit columns before a save. Creation stamps never change afterwards.</summary>
public static class AuditStamper
{
    public static void Stamp(ChangeTracker changeTracker, long? currentUserId, DateTime utcNow)
    {
        foreach (var entry in changeTracker.Entries<CreatedEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = utcNow;
                entry.Entity.CreatedBy ??= currentUserId;
            }
            if (entry.Entity is AuditableEntity auditable && entry.State is EntityState.Added or EntityState.Modified)
            {
                auditable.UpdatedAt = utcNow;
                auditable.UpdatedBy = currentUserId ?? auditable.UpdatedBy;
            }
            if (entry.State == EntityState.Modified)
            {
                entry.Property(nameof(CreatedEntity.CreatedAt)).IsModified = false;
                entry.Property(nameof(CreatedEntity.CreatedBy)).IsModified = false;
            }
        }
    }
}
