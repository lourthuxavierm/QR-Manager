using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.QrCodes;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Branding;

/// <param name="Found">Null until the first check that got an answer.</param>
public sealed record DnsRecordDto(string Type, string Name, string Value, bool? Found);
public sealed record DomainDto(long Id, string Name, DomainStatus Status, bool IsDefault, bool IsRetired, DateTime? VerifiedAt, DateTime? LastCheckedAt, DateTime? FailingSince,
    int CodeCount, IReadOnlyList<DnsRecordDto> Records);
/// <param name="Included">False when the plan has no custom domains (any more). Connected domains keep working.</param>
public sealed record DomainListDto(bool Included, int Limit, string StandardHost, IReadOnlyList<DomainDto> Domains);
/// <param name="Problem">What to fix, or null when both records are right.</param>
public sealed record DomainCheckDto(DomainDto Domain, string? Problem);
public sealed record AddDomainRequest(string Domain);
/// <param name="DomainId">Null for the platform's own domain.</param>
public sealed record DefaultDomainRequest(long? DomainId);
public sealed record RetireDomainRequest(bool Retired);

public interface IDomainService
{
    Task<DomainListDto> ListAsync(long organizationId, CancellationToken ct = default);
    Task<DomainDto> AddAsync(long organizationId, string domain, CancellationToken ct = default);
    /// <summary>Looks at the DNS records now, and verifies the domain when both are right.</summary>
    Task<DomainCheckDto> CheckAsync(long organizationId, long id, CancellationToken ct = default);
    Task SetDefaultAsync(long organizationId, long? id, CancellationToken ct = default);
    Task SetRetiredAsync(long organizationId, long id, bool retired, CancellationToken ct = default);
    /// <summary>Only while no code uses the domain.</summary>
    Task RemoveAsync(long organizationId, long id, CancellationToken ct = default);
    /// <summary>The daily check of one verified domain. Warns the owner by email; never disables anything.</summary>
    Task RecheckAsync(long organizationId, long id, CancellationToken ct = default);
}

public sealed class DomainService(IRepository<CustomDomain> domains, IRepository<QrCode> codes, IRepository<OrganizationMembership> memberships, IRepository<User> users, IRepository<AuditLog> auditLogs,
    IDnsLookup dns, ShortLinkHosts hosts, IDomainDirectory directory, IDestinationPolicy policy, IEntitlementService entitlements, IAccessService access, IAuditLogService audit,
    IEmailSender email, IUnitOfWork unitOfWork, ITenantScope tenantScope, TimeProvider clock) : IDomainService
{
    public const int MaxDomains = 5;
    public const string TxtPrefix = "_qrmanager.";
    public const string TokenPrefix = "qrmanager-verification=";
    private static readonly TimeSpan CheckPause = TimeSpan.FromSeconds(10);

    /// <summary>Null lists: DNS gave no answer.</summary>
    private sealed record DnsState(IReadOnlyList<string>? Txt, IReadOnlyList<string>? Cname);

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    // Shared with creating codes, so a domain can't be removed while a code is being made with it.
    private static string LockKey(long organizationId) => $"qr-create:{organizationId}";

    public async Task<DomainListDto> ListAsync(long organizationId, CancellationToken ct = default)
    {
        await RequireAccessAsync(ct);
        var rows = await domains.Query().Where(d => d.OrganizationId == organizationId).OrderBy(d => d.Id).ToListSafeAsync(ct);
        var used = (await codes.Query().Where(c => c.OrganizationId == organizationId && c.ShortDomainId != null).GroupBy(c => c.ShortDomainId)
            .Select(g => new { g.Key, Count = g.Count() }).ToListSafeAsync(ct)).ToDictionary(g => g.Key!.Value, g => g.Count);
        var plan = await entitlements.GetAsync(organizationId, ct);
        return new DomainListDto(plan.Allows(Features.CustomDomain), MaxDomains, hosts.Standard, [.. rows.Select(d => Map(d, used.GetValueOrDefault(d.Id)))]);
    }

    public async Task<DomainDto> AddAsync(long organizationId, string domain, CancellationToken ct = default)
    {
        await RequireAccessAsync(ct);
        await entitlements.RequireAsync(organizationId, Features.CustomDomain, ct);
        var name = DomainName.Normalize(domain);
        if (hosts.IsUnderOurDomain(name)) throw new AppException("This domain belongs to our service. Use a subdomain of your own website.");
        if (await policy.IsBlockedAsync($"https://{name}", ct)) throw new AppException("This domain is blocked for safety reasons.");
        var added = await unitOfWork.InTransactionAsync(async () =>
        {
            var existing = await domains.Query().Where(d => d.OrganizationId == organizationId).Select(d => d.DomainName).ToListSafeAsync(ct);
            if (existing.Contains(name)) throw new ConflictException("You already added this domain.");
            if (existing.Count >= MaxDomains) throw new AppException($"You can connect up to {MaxDomains} domains. Remove one first.");
            var claim = CustomDomain.Claim(organizationId, name, SecureTokens.NewToken());
            await domains.AddAsync(claim, ct);
            await unitOfWork.SaveChangesAsync(ct);
            await audit.RecordAsync(organizationId, "domain.added", "custom_domain", claim.Id, newValues: new { domain = name }, ct: ct);
            await unitOfWork.SaveChangesAsync(ct);
            return claim;
        }, LockKey(organizationId), ct);
        return Map(added, 0);
    }

    public async Task<DomainCheckDto> CheckAsync(long organizationId, long id, CancellationToken ct = default)
    {
        await RequireAccessAsync(ct);
        var claim = await ReadAsync(organizationId, id, ct);
        if (claim.LastCheckedAt is { } last && Now - last < CheckPause) throw new AppException("We just checked this domain. Wait a few seconds and try again.");
        if (claim.Status != DomainStatus.Verified) await entitlements.RequireAsync(organizationId, Features.CustomDomain, ct);
        var blocked = await policy.IsBlockedAsync($"https://{claim.Name}", ct);
        var state = await LookUpAsync(claim.Name, ct);
        string? problem;
        using (tenantScope.EnterPlatform())
            problem = (await ApplyAsync(organizationId, id, claim.Name, state, blocked, false, ct)).Problem;
        return new DomainCheckDto((await ListAsync(organizationId, ct)).Domains.Single(d => d.Id == id), problem);
    }

    public async Task RecheckAsync(long organizationId, long id, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var claim = await ReadAsync(organizationId, id, ct);
        var (problem, warn) = await ApplyAsync(organizationId, id, claim.Name, await LookUpAsync(claim.Name, ct), false, true, ct);
        if (!warn) return;
        var ownerId = await memberships.Query().Where(m => m.OrganizationId == organizationId && m.IsOwner).Select(m => m.UserId).FirstOrDefaultSafeAsync(ct);
        if (await users.Query().Where(u => u.Id == ownerId).Select(u => u.Email).FirstOrDefaultSafeAsync(ct) is not { } to) return;
        await email.SendAsync(to, $"Check the DNS records of {claim.Name}", $"""
            Our daily check of {claim.Name} failed: {problem}

            QR codes printed with this domain need these records. If the CNAME record is gone, people who scan them can't reach your page.
            Put the records back as shown under Domains and branding, then choose "Check now".

            We have not switched anything off. New codes use {hosts.Standard} until the domain passes a check again.
            """, ct);
    }

    public async Task SetDefaultAsync(long organizationId, long? id, CancellationToken ct = default)
    {
        await RequireAccessAsync(ct);
        if (id is not null) await entitlements.RequireAsync(organizationId, Features.CustomDomain, ct);
        await unitOfWork.InTransactionAsync(async () =>
        {
            var next = id is { } wanted ? await FindAsync(organizationId, wanted, ct) : null;
            var current = await domains.Query().FirstOrDefaultSafeAsync(d => d.OrganizationId == organizationId && d.IsDefault, ct);
            if (current?.Id == id) return 0;
            current?.SetDefault(false);
            await unitOfWork.SaveChangesAsync(ct); // before the next one: only one domain may be the default
            next?.SetDefault(true);
            await audit.RecordAsync(organizationId, "domain.default_changed", "custom_domain", id ?? current?.Id,
                new { domain = current?.DomainName ?? hosts.Standard }, new { domain = next?.DomainName ?? hosts.Standard }, ct: ct);
            return await unitOfWork.SaveChangesAsync(ct);
        }, LockKey(organizationId), ct);
    }

    public async Task SetRetiredAsync(long organizationId, long id, bool retired, CancellationToken ct = default)
    {
        await RequireAccessAsync(ct);
        await unitOfWork.InTransactionAsync(async () =>
        {
            var domain = await FindAsync(organizationId, id, ct);
            if (domain.RetiredAt is not null == retired) return 0;
            if (retired) domain.Retire(Now);
            else domain.BringBack();
            await audit.RecordAsync(organizationId, retired ? "domain.retired" : "domain.brought_back", "custom_domain", id, newValues: new { domain = domain.DomainName }, ct: ct);
            return await unitOfWork.SaveChangesAsync(ct);
        }, LockKey(organizationId), ct);
    }

    public async Task RemoveAsync(long organizationId, long id, CancellationToken ct = default)
    {
        await RequireAccessAsync(ct);
        await unitOfWork.InTransactionAsync(async () =>
        {
            var domain = await FindAsync(organizationId, id, ct);
            // Archived codes count too: they can be activated again, and their printed copies still exist.
            if (await codes.Query().AnySafeAsync(c => c.OrganizationId == organizationId && c.ShortDomainId == id, ct))
                throw new AppException("QR codes were made with this domain, so it can't be removed. Retire it to stop using it for new codes.");
            domains.Remove(domain);
            await audit.RecordAsync(organizationId, "domain.removed", "custom_domain", id, oldValues: new { domain = domain.DomainName }, ct: ct);
            return await unitOfWork.SaveChangesAsync(ct);
        }, LockKey(organizationId), ct);
        directory.Refresh();
    }

    private async Task<DnsState> LookUpAsync(string name, CancellationToken ct) =>
        new(await dns.FindAsync(TxtPrefix + name, DnsRecordType.Txt, ct), await dns.FindAsync(name, DnsRecordType.Cname, ct));

    /// <summary>Saves the result of a check. Runs in the platform scope, because another organization may hold the domain.</summary>
    private async Task<(string? Problem, bool Warn)> ApplyAsync(long organizationId, long id, string name, DnsState state, bool blocked, bool daily, CancellationToken ct)
    {
        var result = await unitOfWork.InTransactionAsync(async () =>
        {
            var domain = await FindAsync(organizationId, id, ct);
            var wasFailing = domain.FailingSince is not null;
            var txt = state.Txt?.Contains(TokenPrefix + domain.VerificationToken);
            var cname = state.Cname?.Any(c => ShortLinkHosts.Clean(c) == hosts.CnameTarget);
            domain.RecordCheck(txt, cname, Now);
            var problem = Problem(txt, cname);
            if (problem is null && !domain.IsVerified)
            {
                problem = blocked ? "This domain is blocked for safety reasons. Contact support." : await ReleaseAsync(name, state.Txt!, ct);
                if (problem is null)
                {
                    domain.Verify(Now);
                    await audit.RecordAsync(organizationId, "domain.verified", "custom_domain", id, newValues: new { domain = name }, ct: ct);
                }
            }
            else if (wasFailing != domain.FailingSince is not null)
            {
                await audit.RecordAsync(organizationId, wasFailing ? "domain.recovered" : "domain.check_failed", "custom_domain", id, newValues: new { domain = name, problem }, ct: ct);
            }
            var warn = daily && domain.TakeWarning(Now);
            await unitOfWork.SaveChangesAsync(ct);
            return (problem, warn);
        }, $"domain:{name}", ct);
        directory.Refresh();
        return result;
    }

    /// <summary>Null when no other organization holds the domain (any more), otherwise why it can't change hands yet.</summary>
    private async Task<string?> ReleaseAsync(string name, IReadOnlyList<string> txt, CancellationToken ct)
    {
        var holder = await domains.Query().FirstOrDefaultSafeAsync(d => d.DomainName == name && d.VerificationStatus == DomainStatus.Verified, ct);
        if (holder is null) return null;
        if (txt.Contains(TokenPrefix + holder.VerificationToken) || !holder.CanBeReleased(Now))
            return $"Another organization has connected this domain. If it is yours now, delete the other {TokenPrefix}… value from your DNS. We release the domain {CustomDomain.ReleaseAfter.Days} days after our daily check misses it.";
        holder.Revoke();
        // Written without a person: the other organization must not learn who took over.
        await auditLogs.AddAsync(AuditLog.Create(holder.OrganizationId, new AuditSource(AuditActorType.System, null), "domain.released", "custom_domain", holder.Id, null, $$"""{"domain":"{{name}}"}""", Now), ct);
        await unitOfWork.SaveChangesAsync(ct); // before the new owner: only one may be verified
        return null;
    }

    private string? Problem(bool? txt, bool? cname) => (txt, cname) switch
    {
        (true, true) => null,
        (false, false) => "We found neither the TXT nor the CNAME record. New records can take up to an hour to appear.",
        (false, _) => "We did not find the TXT record with the right value.",
        (_, false) => $"The CNAME record is missing or does not point to {hosts.CnameTarget}. If your DNS provider has a proxy option, turn it off for this record.",
        _ => "DNS did not answer. Nothing was changed; try again in a few minutes.",
    };

    private async Task RequireAccessAsync(CancellationToken ct) => (await access.GetAsync(ct)).Require("branding.manage", null);

    private async Task<CustomDomain> FindAsync(long organizationId, long id, CancellationToken ct) =>
        await domains.Query().FirstOrDefaultSafeAsync(d => d.OrganizationId == organizationId && d.Id == id, ct) ?? throw new NotFoundException("Domain not found.");

    /// <summary>Values only: the record itself is loaded under the lock, after the slow DNS lookups.</summary>
    private async Task<(string Name, DomainStatus Status, DateTime? LastCheckedAt)> ReadAsync(long organizationId, long id, CancellationToken ct)
    {
        var row = await domains.Query().Where(d => d.OrganizationId == organizationId && d.Id == id)
            .Select(d => new { d.DomainName, d.VerificationStatus, d.LastCheckedAt }).FirstOrDefaultSafeAsync(ct) ?? throw new NotFoundException("Domain not found.");
        return (row.DomainName, row.VerificationStatus, row.LastCheckedAt);
    }

    private DomainDto Map(CustomDomain d, int codeCount) => new(d.Id, d.DomainName, d.VerificationStatus, d.IsDefault, d.RetiredAt is not null, d.VerifiedAt, d.LastCheckedAt,
        d.FailingSince, codeCount, [
            new DnsRecordDto("TXT", TxtPrefix + d.DomainName, TokenPrefix + d.VerificationToken, d.TxtFound),
            new DnsRecordDto("CNAME", d.DomainName, hosts.CnameTarget, d.CnameFound)]);
}

/// <summary>Checks every verified domain once a day, each in its own scope so one failure does not affect the others.</summary>
public sealed class DomainCheckTask(IRepository<CustomDomain> domains, IServiceScopeFactory scopes, ILogger<DomainCheckTask> logger) : IDailyTask
{
    public string Name => "custom domains";

    public async Task RunAsync(CancellationToken ct = default)
    {
        var verified = await domains.Query().Where(d => d.VerificationStatus == DomainStatus.Verified).OrderBy(d => d.Id).Select(d => new { d.OrganizationId, d.Id }).ToListSafeAsync(ct);
        foreach (var domain in verified)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IDomainService>().RecheckAsync(domain.OrganizationId, domain.Id, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                logger.LogError(ex, "The check of custom domain {DomainId} failed.", domain.Id);
            }
        }
    }
}
