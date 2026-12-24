namespace QrManager.Application.Common.Interfaces;

/// <summary>
/// Lets trusted system code act as a tenant, or across tenants, for the query filter and for PostgreSQL row-level
/// security. Scoped per request. Never derive it from user input.
/// </summary>
public interface ITenantScope
{
    long? OverrideOrganizationId { get; }
    bool IsPlatform { get; }

    /// <summary>Acts as one organization until the handle is disposed.</summary>
    IDisposable RunAs(long organizationId);

    /// <summary>Sees every organization until the handle is disposed: sign-in, redirect lookup, jobs, platform administration.</summary>
    IDisposable EnterPlatform();
}

public sealed class TenantScope : ITenantScope
{
    public long? OverrideOrganizationId { get; private set; }
    public bool IsPlatform { get; private set; }

    public IDisposable RunAs(long organizationId)
    {
        if (organizationId <= 0) throw new ArgumentException("OrganizationId must be positive.", nameof(organizationId));
        return Enter(organizationId, false);
    }

    public IDisposable EnterPlatform() => Enter(null, true);

    private Restore Enter(long? organizationId, bool platform)
    {
        var handle = new Restore(this, OverrideOrganizationId, IsPlatform);
        OverrideOrganizationId = organizationId;
        IsPlatform = platform;
        return handle;
    }

    private sealed class Restore(TenantScope scope, long? organizationId, bool platform) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            scope.OverrideOrganizationId = organizationId;
            scope.IsPlatform = platform;
            _disposed = true;
        }
    }
}
