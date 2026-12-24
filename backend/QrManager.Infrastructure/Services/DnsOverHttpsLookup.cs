using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Branding;

namespace QrManager.Infrastructure.Services;

/// <summary>
/// .NET has no TXT lookup, so this asks a public resolver over HTTPS. Cloudflare (application/dns-json) and Google
/// (https://dns.google/resolve) answer in the same JSON format. Answers are untrusted: only text is taken from them.
/// </summary>
public sealed class DnsOverHttpsLookup(HttpClient http, IOptions<CustomDomainOptions> options, ILogger<DnsOverHttpsLookup> logger) : IDnsLookup
{
    private const int NoError = 0, NoSuchName = 3;

    private sealed record Reply(int Status, bool TC, List<Record>? Answer);
    private sealed record Record(int Type, string? Data);

    public async Task<IReadOnlyList<string>?> FindAsync(string name, DnsRecordType type, CancellationToken ct = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{options.Value.DnsUrl}?name={Uri.EscapeDataString(name)}&type={(int)type}");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/dns-json"));
            using var response = await http.SendAsync(request, ct);
            response.EnsureSuccessStatusCode();
            var reply = await response.Content.ReadFromJsonAsync<Reply>(ct);
            // Anything else, such as SERVFAIL (2), is a problem of DNS and says nothing about the record.
            if (reply is null || reply.TC || reply.Status is not (NoError or NoSuchName)) return null;
            return [.. (reply.Answer ?? []).Where(r => r.Type == (int)type && r.Data is not null).Select(r => type == DnsRecordType.Txt ? Unquote(r.Data!) : r.Data!.TrimEnd('.').ToLowerInvariant())];
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "DNS lookup of {Name} failed.", name);
            return null;
        }
    }

    /// <summary>"part one" "part two" to one text. Some resolvers leave the quotes out.</summary>
    public static string Unquote(string data)
    {
        if (!data.StartsWith('"')) return data.Trim();
        var text = new StringBuilder(data.Length);
        var quoted = false;
        for (var i = 0; i < data.Length; i++)
        {
            if (data[i] == '"') quoted = !quoted;
            else if (quoted) text.Append(data[i] == '\\' && i + 1 < data.Length ? data[++i] : data[i]);
        }
        return text.ToString();
    }
}
