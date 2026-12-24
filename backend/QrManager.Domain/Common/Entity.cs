namespace QrManager.Domain.Common;

/// <summary>Base class of every table: a <c>bigint</c> key named <c>record_id</c> (ADR-0002).</summary>
public abstract class Entity
{
    public long Id { get; protected set; }
}

/// <summary>Creation stamp, filled by <c>AuditStamper</c> on insert.</summary>
public abstract class CreatedEntity : Entity
{
    public DateTime CreatedAt { get; set; }
    public long? CreatedBy { get; set; }
}

/// <summary>Creation and update stamps, filled by <c>AuditStamper</c>.</summary>
public abstract class AuditableEntity : CreatedEntity
{
    public DateTime UpdatedAt { get; set; }
    public long? UpdatedBy { get; set; }
}

/// <summary>A record that belongs to exactly one organization. Queries are filtered to the current tenant and fail closed.</summary>
public interface ITenantOwned
{
    long OrganizationId { get; }
}

/// <summary>A platform record (<c>OrganizationId</c> null, visible to every tenant) or a tenant's own record.</summary>
public interface ITenantOptional
{
    long? OrganizationId { get; }
}

/// <summary>A tenant record that may belong to one branch; null means the whole organization.</summary>
public interface IBranchScoped
{
    long? BranchId { get; }
}
