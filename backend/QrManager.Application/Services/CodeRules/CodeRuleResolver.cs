using Microsoft.Extensions.Logging;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.QrCodes;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.CodeRules;

/// <summary>Where a scan goes. <c>RuleName</c> is set when a visitor rule chose the link, <c>State</c> when the schedule stopped the scan.</summary>
public sealed record ScanDecision(RedirectOutcome Outcome, string? Url = null, string? RuleName = null, ScheduleState State = ScheduleState.Open);

/// <param name="Stop">Set when the scan ends here: a paused code, or a time outside the schedule.</param>
/// <param name="Password">Set when the visitor has to enter a password first.</param>
public sealed record CodeAccess(ScanDecision? Stop, QrPasswordSetting? Password = null);

public interface ICodeRuleResolver
{
    /// <summary>Status, schedule and password. Fails closed: when a setting can't be read the scan stops.</summary>
    Task<CodeAccess> CheckAccessAsync(QrCode code, Organization? organization, DateTime utcNow, CancellationToken ct = default);
    /// <summary>The link for this visitor. When the rules can't be read, the normal destination.</summary>
    Task<ScanDecision> ChooseDestinationAsync(QrCode code, Visitor visitor, CancellationToken ct = default);
    /// <summary>The rules in order, with their stored content.</summary>
    Task<List<(QrRule Rule, StoredRule Content)>> LoadRulesAsync(QrCode code, CancellationToken ct = default);
    /// <summary>Every link of these codes besides the normal destination, for a safety review.</summary>
    Task<ILookup<long, string>> OtherLinksAsync(IReadOnlyList<long> codeIds, CancellationToken ct = default);
}

public sealed class CodeRuleResolver(IRepository<QrDestination> destinations, IRepository<QrSchedule> schedules, IRepository<QrPasswordSetting> passwords,
    IRepository<QrRule> rules, IRepository<QrRuleCondition> conditions, IRepository<QrRuleDestination> ruleDestinations,
    IDestinationPolicy policy, ILogger<CodeRuleResolver> logger) : ICodeRuleResolver
{
    public async Task<CodeAccess> CheckAccessAsync(QrCode code, Organization? organization, DateTime utcNow, CancellationToken ct = default)
    {
        if (code.LifecycleStatus == QrLifecycleStatus.Blocked || organization?.RecordStatus == RecordStatus.Blocked) return new(new ScanDecision(RedirectOutcome.Blocked));
        if (code.LifecycleStatus == QrLifecycleStatus.Archived) return new(new ScanDecision(RedirectOutcome.Archived));
        if (code.LifecycleStatus == QrLifecycleStatus.Paused) return new(new ScanDecision(RedirectOutcome.Paused));
        var unavailable = new CodeAccess(new ScanDecision(RedirectOutcome.Unavailable));
        try
        {
            if (code.HasSchedule)
            {
                var schedule = await schedules.Query().FirstOrDefaultSafeAsync(s => s.OrganizationId == code.OrganizationId && s.QrCodeId == code.Id, ct);
                if (schedule is null) return unavailable;
                var state = CodeRuleEvaluator.StateAt(schedule.StartsAt, schedule.EndsAt, utcNow);
                if (state != ScheduleState.Open)
                    return new(schedule.FallbackUrl is not { } fallback ? new ScanDecision(state == ScheduleState.Ended ? RedirectOutcome.Ended : RedirectOutcome.NotStarted, State: state)
                        : await policy.IsBlockedAsync(fallback, ct) ? new ScanDecision(RedirectOutcome.Blocked, State: state)
                        : new ScanDecision(RedirectOutcome.Redirect, fallback, State: state));
            }
            if (!code.HasPassword) return new(null);
            var password = await passwords.Query().FirstOrDefaultSafeAsync(p => p.OrganizationId == code.OrganizationId && p.QrCodeId == code.Id, ct);
            return password is null ? unavailable : new(null, password);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "The schedule or password of QR code {QrCodeId} could not be read; the scan was stopped", code.Id);
            return unavailable;
        }
    }

    public async Task<ScanDecision> ChooseDestinationAsync(QrCode code, Visitor visitor, CancellationToken ct = default)
    {
        var destination = await destinations.Query().FirstOrDefaultSafeAsync(d => d.OrganizationId == code.OrganizationId && d.QrCodeId == code.Id && d.IsCurrent, ct);
        if (destination is null) return new(RedirectOutcome.NotFound);
        var rule = code.HasVisitorRules ? await MatchAsync(code, visitor, ct) : null;
        var url = rule?.Url ?? destination.DestinationUrl;
        // Checked again on every scan: a domain may be blocked after the code was printed.
        return await policy.IsBlockedAsync(url, ct) ? new(RedirectOutcome.Blocked, RuleName: rule?.Name) : new(RedirectOutcome.Redirect, url, rule?.Name);
    }

    private async Task<StoredRule?> MatchAsync(QrCode code, Visitor visitor, CancellationToken ct)
    {
        try
        {
            return CodeRuleEvaluator.FirstMatch((await LoadRulesAsync(code, ct)).Where(r => r.Rule.IsEnabled).Select(r => r.Content), visitor);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "The visitor rules of QR code {QrCodeId} could not be read; the normal destination was used", code.Id);
            return null;
        }
    }

    public async Task<List<(QrRule Rule, StoredRule Content)>> LoadRulesAsync(QrCode code, CancellationToken ct = default)
    {
        var found = await rules.Query().Where(r => r.OrganizationId == code.OrganizationId && r.QrCodeId == code.Id).OrderBy(r => r.Priority).ThenBy(r => r.Id).ToListSafeAsync(ct);
        if (found.Count == 0) return [];
        var ids = found.Select(r => r.Id).ToList();
        var links = (await ruleDestinations.Query().Where(d => d.OrganizationId == code.OrganizationId && ids.Contains(d.RuleId)).ToListSafeAsync(ct)).ToLookup(d => d.RuleId, d => d.DestinationUrl);
        var stored = (await conditions.Query().Where(c => c.OrganizationId == code.OrganizationId && ids.Contains(c.RuleId)).OrderBy(c => c.Id).ToListSafeAsync(ct)).ToLookup(c => c.RuleId);
        return [.. found.Select(r =>
        {
            var read = stored[r.Id].Select(c => RuleCondition.Read(c.ConditionType, c.Operator, c.ConditionValue)).ToList();
            return (r, new StoredRule(r.Id, r.RuleName, links[r.Id].FirstOrDefault() ?? "", read.Contains(null) ? null : [.. read.OfType<RuleCondition>()]));
        })];
    }

    public async Task<ILookup<long, string>> OtherLinksAsync(IReadOnlyList<long> codeIds, CancellationToken ct = default)
    {
        var ids = codeIds.ToList();
        var links = (await rules.Query().Where(r => ids.Contains(r.QrCodeId)).Join(ruleDestinations.Query(), r => r.Id, d => d.RuleId, (r, d) => new { r.QrCodeId, Url = d.DestinationUrl }).ToListSafeAsync(ct))
            .Select(l => (l.QrCodeId, l.Url)).ToList();
        var fallbacks = await schedules.Query().Where(s => ids.Contains(s.QrCodeId) && s.FallbackUrl != null).ToListSafeAsync(ct);
        return links.Concat(fallbacks.Select(s => (s.QrCodeId, Url: s.FallbackUrl!))).Distinct().ToLookup(l => l.QrCodeId, l => l.Url);
    }
}
