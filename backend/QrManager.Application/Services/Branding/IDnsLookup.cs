namespace QrManager.Application.Services.Branding;

public enum DnsRecordType { Cname = 5, Txt = 16 }

public interface IDnsLookup
{
    /// <summary>
    /// The values of the records, empty when DNS says there are none, or null when it gave no usable answer (time-out, server
    /// failure). Callers must not treat null as "missing": a temporary DNS problem must never count against a domain.
    /// </summary>
    Task<IReadOnlyList<string>?> FindAsync(string name, DnsRecordType type, CancellationToken ct = default);
}
