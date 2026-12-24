using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;

namespace QrManager.Application.Services.Billing;

public sealed record ApiKeyDto(long Id, string Name, string Prefix, IReadOnlyList<string> Scopes, DateTime CreatedAt, DateTime? ExpiresAt, DateTime? LastUsedAt, DateTime? RevokedAt);
public sealed record CreateApiKeyRequest(string Name, List<string> Scopes, int ExpiresInDays = 90);
/// <param name="Secret">Shown once. It can't be read again.</param>
public sealed record CreatedApiKeyDto(ApiKeyDto Key, string Secret);

/// <param name="Accepted">False when the key is expired, revoked or outside the plan: the request must not be signed in.</param>
public sealed record ApiKeyIdentity(long KeyId, long OrganizationId, bool Accepted);

public interface IApiKeyService
{
    Task<IReadOnlyList<ApiKeyDto>> ListAsync(long organizationId, CancellationToken ct = default);
    Task<CreatedApiKeyDto> CreateAsync(long organizationId, CreateApiKeyRequest request, CancellationToken ct = default);
    Task RevokeAsync(long organizationId, long id, CancellationToken ct = default);
    /// <summary>The key for a presented secret, or null when it is unknown, expired, revoked or outside the plan.</summary>
    Task<(long KeyId, long OrganizationId)?> AuthenticateAsync(string secret, CancellationToken ct = default);
    /// <summary>Like <see cref="AuthenticateAsync"/>, but also names a genuine key that is refused, for the usage log. Null when the secret is unknown.</summary>
    Task<ApiKeyIdentity?> IdentifyAsync(string secret, CancellationToken ct = default);
}

public sealed class ApiKeyService(IRepository<ApiKey> keys, IRepository<ApiKeyScope> scopes, IEntitlementService entitlements, IAccessService access,
    IUnitOfWork unitOfWork, ITenantScope tenantScope, IAuditLogService audit, ISecurityEventService security, TimeProvider clock) : IApiKeyService
{
    /// <summary>What a key may be allowed to do. Account, member and billing actions always need a person.</summary>
    public static readonly IReadOnlyList<string> AllowedScopes = ["qr.view", "qr.create", "qr.update", "qr.archive", "analytics.view", "campaign.view"];
    private const string Marker = "qrm_";
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<ApiKeyDto>> ListAsync(long organizationId, CancellationToken ct = default)
    {
        var all = await keys.Query().Where(k => k.OrganizationId == organizationId).OrderByDescending(k => k.Id).ToListSafeAsync(ct);
        var ids = all.Select(k => k.Id).ToList();
        var byKey = (await scopes.Query().Where(s => ids.Contains(s.ApiKeyId)).ToListSafeAsync(ct)).ToLookup(s => s.ApiKeyId, s => s.ScopeCode);
        return [.. all.Select(k => Map(k, byKey[k.Id]))];
    }

    public async Task<CreatedApiKeyDto> CreateAsync(long organizationId, CreateApiKeyRequest request, CancellationToken ct = default)
    {
        await entitlements.RequireAsync(organizationId, Features.ApiAccess, ct);
        var wanted = (request.Scopes ?? []).Distinct().Order().ToList();
        if (wanted.Count == 0 || wanted.Any(s => !AllowedScopes.Contains(s))) throw new AppException("Choose at least one of the listed permissions.");
        if (request.ExpiresInDays is < 1 or > 365) throw new AppException("A key can last from 1 to 365 days.");
        var caller = await access.GetAsync(ct);
        if (wanted.Any(s => !caller.Covers(s, null))) throw new ForbiddenException("A key can't have more access than you.");

        var prefix = SecureTokens.NewShortCode() + SecureTokens.NewShortCode()[..4];
        var secret = $"{Marker}{prefix}_{SecureTokens.NewToken()}";
        var key = ApiKey.Create(organizationId, request.Name, prefix, SecureTokens.Hash(secret), Now.AddDays(request.ExpiresInDays));
        await keys.AddAsync(key, ct);
        await unitOfWork.SaveChangesAsync(ct);
        foreach (var scope in wanted) await scopes.AddAsync(ApiKeyScope.Create(key.Id, scope), ct);
        await audit.RecordAsync(organizationId, "api_key.created", "api_key", key.Id, newValues: new { key.KeyName, key.KeyPrefix, scopes = wanted, key.ExpiresAt }, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
        return new CreatedApiKeyDto(Map(key, wanted), secret);
    }

    public async Task RevokeAsync(long organizationId, long id, CancellationToken ct = default)
    {
        var key = await keys.Query().FirstOrDefaultSafeAsync(k => k.OrganizationId == organizationId && k.Id == id, ct) ?? throw new NotFoundException("API key not found.");
        key.Revoke(Now);
        await audit.RecordAsync(organizationId, "api_key.revoked", "api_key", id, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<(long KeyId, long OrganizationId)?> AuthenticateAsync(string secret, CancellationToken ct = default) =>
        await IdentifyAsync(secret, ct) is { Accepted: true } key ? (key.KeyId, key.OrganizationId) : null;

    public async Task<ApiKeyIdentity?> IdentifyAsync(string secret, CancellationToken ct = default)
    {
        if (!secret.StartsWith(Marker, StringComparison.Ordinal) || secret.Length is < 40 or > 100) return null;
        var end = secret.IndexOf('_', Marker.Length);
        if (end < 0) return null;
        var prefix = secret[Marker.Length..end];
        using var _ = tenantScope.EnterPlatform();
        var key = await keys.Query().FirstOrDefaultSafeAsync(k => k.KeyPrefix == prefix, ct);
        if (key is null) return null;
        var refused = !SecureTokens.Matches(key.SecretHash, secret) ? "wrong_secret" : key.RevokedAt is not null ? "revoked" : !key.IsActive(Now) ? "expired"
            : !(await entitlements.GetAsync(key.OrganizationId, ct)).Allows(Features.ApiAccess) ? "plan" : null;
        if (refused is not null)
        {
            await security.RecordRefusedKeyAsync(key, refused, ct);
            await unitOfWork.SaveChangesAsync(ct);
            // The usage log names only a key whose secret was right.
            return refused == "wrong_secret" ? null : new(key.Id, key.OrganizationId, false);
        }
        // Once a minute is precise enough and avoids a write on every call.
        if (key.LastUsedAt is null || Now - key.LastUsedAt > TimeSpan.FromMinutes(1))
        {
            key.MarkUsed(Now);
            await unitOfWork.SaveChangesAsync(ct);
        }
        return new(key.Id, key.OrganizationId, true);
    }

    private static ApiKeyDto Map(ApiKey k, IEnumerable<string> scopes) => new(k.Id, k.KeyName, k.KeyPrefix, [.. scopes.Order()], k.CreatedAt, k.ExpiresAt, k.LastUsedAt, k.RevokedAt);
}
