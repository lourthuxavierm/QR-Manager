using System.Text.Json;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.Branding;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.QrCodes;

/// <summary>Content of <c>qr_codes.encoded_payload</c>. <c>Text</c> is null for a dynamic code: its symbol holds the short link.</summary>
public sealed record StoredPayload(Dictionary<string, string?> Fields, string? Text)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public string ToJson() => JsonSerializer.Serialize(this, Json);
    public static StoredPayload FromJson(string? json) => json is null ? new([], null) : JsonSerializer.Deserialize<StoredPayload>(json, Json) ?? new([], null);
}

/// <summary>A checked request, ready to save.</summary>
public sealed record PreparedQrCode(string Name, QrType Type, QrMode Mode, StoredPayload Payload, string? DestinationUrl, long? BranchId, QrDesignSpec Design, IReadOnlyList<string> Tags);

public interface IQrCodeWriter
{
    Task<PreparedQrCode> PrepareAsync(CreateQrCodeRequest request, CancellationToken ct = default);
    /// <summary>Saves the codes with their first destination, design and tags. Call inside a transaction.</summary>
    Task<IReadOnlyList<QrCode>> InsertAsync(long organizationId, IReadOnlyList<PreparedQrCode> items, CancellationToken ct = default);
    Task SetTagsAsync(long organizationId, long qrCodeId, IReadOnlyList<string> tags, CancellationToken ct = default);
}

public sealed class QrCodeWriter(IRepository<QrCode> codes, IRepository<QrDestination> destinations, IRepository<QrDesign> designs,
    IRepository<QrTag> tags, IRepository<QrCodeTag> codeTags, IDestinationPolicy policy, IShortLinks shortLinks, IUnitOfWork unitOfWork, TimeProvider clock) : IQrCodeWriter
{
    public async Task<PreparedQrCode> PrepareAsync(CreateQrCodeRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 200) throw new AppException("Enter a name of 200 characters or fewer.");
        var known = (request.Fields ?? []).Where(f => !string.IsNullOrWhiteSpace(f.Value)).ToDictionary(f => f.Key, f => (string?)f.Value!.Trim());
        var text = QrContent.Build(request.Type, known);
        string? destination = null;
        if (request.Type is QrType.Url or QrType.Social)
        {
            text = await policy.CheckAsync(known["url"], ct);
            known["url"] = text;
        }
        if (request.Mode == QrMode.Dynamic)
        {
            if (request.Type is not (QrType.Url or QrType.Social)) throw new AppException("Only website and social link codes can be dynamic.");
            destination = text;
            known.Remove("url");
        }
        return new PreparedQrCode(request.Name.Trim(), request.Type, request.Mode, new StoredPayload(known, destination is null ? text : null), destination,
            request.BranchId, (request.Design ?? new QrDesignSpec()).Validated(), CleanTags(request.Tags));
    }

    public async Task<IReadOnlyList<QrCode>> InsertAsync(long organizationId, IReadOnlyList<PreparedQrCode> items, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var dynamicCount = items.Count(i => i.Mode == QrMode.Dynamic);
        var domain = dynamicCount > 0 ? await shortLinks.DomainForNewCodesAsync(organizationId, ct) : null;
        var shortCodes = new Queue<string>(await NewShortCodesAsync(dynamicCount, ct));
        var created = new List<QrCode>(items.Count);
        foreach (var item in items)
        {
            var code = item.Mode == QrMode.Dynamic
                ? QrCode.CreateDynamic(organizationId, item.BranchId, item.Name, item.Type, shortCodes.Dequeue(), domain?.Id)
                : QrCode.CreateStatic(organizationId, item.BranchId, item.Name, item.Type, item.Payload.ToJson());
            await codes.AddAsync(code, ct);
            created.Add(code);
        }
        await unitOfWork.SaveChangesAsync(ct);

        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].DestinationUrl is { } url) await destinations.AddAsync(QrDestination.Create(created[i], url, 1, null, now), ct);
            var design = QrDesign.Create(created[i]);
            Apply(design, items[i].Design);
            await designs.AddAsync(design, ct);
        }
        await unitOfWork.SaveChangesAsync(ct);
        for (var i = 0; i < items.Count; i++)
            if (items[i].Tags.Count > 0) await SetTagsAsync(organizationId, created[i].Id, items[i].Tags, ct);
        return created;
    }

    public async Task SetTagsAsync(long organizationId, long qrCodeId, IReadOnlyList<string> names, CancellationToken ct = default)
    {
        var wanted = CleanTags(names);
        var existing = await tags.Query().Where(t => t.OrganizationId == organizationId && wanted.Contains(t.TagName)).ToListSafeAsync(ct);
        foreach (var name in wanted.Where(w => existing.All(t => t.TagName != w)))
        {
            var tag = QrTag.Create(organizationId, name);
            await tags.AddAsync(tag, ct);
            existing.Add(tag);
        }
        await unitOfWork.SaveChangesAsync(ct);

        var current = await codeTags.Query().Where(t => t.OrganizationId == organizationId && t.QrCodeId == qrCodeId).ToListSafeAsync(ct);
        foreach (var old in current.Where(c => existing.All(t => t.Id != c.TagId))) codeTags.Remove(old);
        foreach (var add in existing.Where(t => current.All(c => c.TagId != t.Id))) await codeTags.AddAsync(QrCodeTag.Create(organizationId, qrCodeId, add.Id), ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    internal static void Apply(QrDesign design, QrDesignSpec spec) =>
        design.Apply(spec.ForegroundColor, spec.BackgroundColor, spec.EyeColor, spec.ModulePattern, spec.EyePattern, spec.ToJson());

    private static List<string> CleanTags(IReadOnlyList<string>? values)
    {
        var result = (values ?? []).Select(t => t?.Trim().ToLowerInvariant() ?? "").Where(t => t.Length > 0).Distinct().ToList();
        if (result.Count > 20 || result.Any(t => t.Length > 80)) throw new AppException("Use at most 20 tags of 80 characters or fewer.");
        return result;
    }

    private async Task<List<string>> NewShortCodesAsync(int count, CancellationToken ct)
    {
        var result = new HashSet<string>();
        while (result.Count < count)
        {
            var batch = Enumerable.Range(0, count - result.Count).Select(_ => SecureTokens.NewShortCode()).Distinct().ToList();
            // The tenant filter hides other organizations' codes; the unique constraint is the final guard.
            var taken = await codes.Query().Where(c => c.ShortCode != null && batch.Contains(c.ShortCode)).Select(c => c.ShortCode!).ToListSafeAsync(ct);
            result.UnionWith(batch.Except(taken));
        }
        return [.. result];
    }
}
