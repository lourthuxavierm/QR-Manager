using System.Net;
using System.Net.Sockets;

namespace QrManager.Application.Services.CodeRules;

/// <summary>
/// Limits wrong passwords, never right ones, in windows of ten minutes. Counted per address and code, per address over all
/// codes, and per code over all addresses. After many wrong passwords for one code, each address still gets one try: guessing
/// slows down, but a visitor who knows the password gets in. Only a wide attack closes a code, and only until the window ends.
/// Kept in memory per API instance; addresses are never stored or logged.
/// </summary>
public sealed class CodePasswordGuard(TimeProvider clock)
{
    public const int PerAddressAndCode = 10;
    public const int PerAddress = 50;
    public const int PerCodeSlow = 100;
    public const int PerCode = 300;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    private readonly Lock _gate = new();
    private readonly Dictionary<(string Address, long Code), (int Count, DateTimeOffset EndsAt)> _counters = [];
    private DateTimeOffset _nextSweep;

    /// <summary>Counts the attempt before the password is checked, so parallel requests can't pass the limit together.</summary>
    public bool TryBegin(string address, long codeId)
    {
        lock (_gate)
        {
            Sweep();
            var (own, everywhere, code) = (Count((address, codeId)), Count((address, 0)), Count(("", codeId)));
            if (own >= PerAddressAndCode || everywhere >= PerAddress || code >= PerCode || (code >= PerCodeSlow && own > 0)) return false;
            Add(address, codeId, 1);
            return true;
        }
    }

    /// <summary>The password was right: take the attempt back.</summary>
    public void Succeeded(string address, long codeId)
    {
        lock (_gate) Add(address, codeId, -1);
    }

    /// <summary>An IPv6 customer usually has a whole /64, so it counts as one address.</summary>
    public static string AddressKey(IPAddress? address)
    {
        if (address is null) return "unknown";
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        return address.AddressFamily == AddressFamily.InterNetworkV6 ? Convert.ToHexString(address.GetAddressBytes(), 0, 8) : address.ToString();
    }

    private int Count((string, long) key) => _counters.TryGetValue(key, out var c) && c.EndsAt > clock.GetUtcNow() ? c.Count : 0;

    private void Add(string address, long codeId, int change)
    {
        foreach (var key in new[] { (address, codeId), (address, 0L), ("", codeId) })
        {
            var live = _counters.TryGetValue(key, out var c) && c.EndsAt > clock.GetUtcNow();
            if (live) _counters[key] = (Math.Max(c.Count + change, 0), c.EndsAt);
            else if (change > 0) _counters[key] = (change, clock.GetUtcNow() + Window);
        }
    }

    private void Sweep()
    {
        var now = clock.GetUtcNow();
        if (now < _nextSweep) return;
        _nextSweep = now + TimeSpan.FromMinutes(1);
        foreach (var key in _counters.Where(c => c.Value.EndsAt <= now).Select(c => c.Key).ToList()) _counters.Remove(key);
    }
}
