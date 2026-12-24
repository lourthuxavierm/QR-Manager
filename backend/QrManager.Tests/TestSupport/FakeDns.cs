using QrManager.Application.Services.Branding;

namespace QrManager.Tests.TestSupport;

/// <summary>DNS records in memory.</summary>
public sealed class FakeDns : IDnsLookup
{
    private readonly Dictionary<(string, DnsRecordType), List<string>> _records = [];
    /// <summary>True: every lookup ends without an answer, like a time-out.</summary>
    public bool IsDown { get; set; }

    public void Publish(DomainDto domain)
    {
        foreach (var record in domain.Records) Add(record.Name, record.Type == "TXT" ? DnsRecordType.Txt : DnsRecordType.Cname, record.Value);
    }

    public void Add(string name, DnsRecordType type, string value)
    {
        if (_records.TryGetValue((name, type), out var values)) values.Add(value);
        else _records[(name, type)] = [value];
    }

    public void Remove(string name, DnsRecordType type) => _records.Remove((name, type));

    public Task<IReadOnlyList<string>?> FindAsync(string name, DnsRecordType type, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<string>?>(IsDown ? null : _records.GetValueOrDefault((name, type)) ?? []);
}
