using System.Text.Json;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.QrCodes;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.CodeRules;

public sealed record ScheduleDto(DateTime StartsAt, DateTime? EndsAt, string? FallbackUrl, ScheduleState State);
public sealed record CodePasswordDto(string? Hint, DateTime UpdatedAt);
/// <param name="Id">Null for a new rule. An unreadable stored rule has no conditions.</param>
public sealed record VisitorRuleDto(long? Id, string Name, string Url, bool Enabled, IReadOnlyList<RuleCondition> Conditions);
/// <param name="CountryAvailable">False when no CDN country header is configured: country conditions never match then.</param>
public sealed record CodeRulesDto(string Timezone, bool PlanAllows, ScheduleDto? Schedule, CodePasswordDto? Password, IReadOnlyList<VisitorRuleDto> Rules, bool CountryAvailable = false);

/// <summary><c>Enabled</c> false removes the schedule and ignores the rest.</summary>
public sealed record SaveScheduleRequest(bool Enabled, DateTime? StartsAt = null, DateTime? EndsAt = null, string? FallbackUrl = null);

/// <summary><c>Enabled</c> false removes the password. Without <c>Password</c> only the hint changes.</summary>
public sealed record SaveCodePasswordRequest(bool Enabled, string? Password = null, string? Hint = null)
{
    public override string ToString() => nameof(SaveCodePasswordRequest); // never the password, whoever logs the request
}

/// <summary>The whole list in order. A rule that is missing is removed.</summary>
public sealed record SaveVisitorRulesRequest(IReadOnlyList<VisitorRuleDto> Rules);

/// <param name="At">Null means now.</param>
public sealed record TestVisitorRequest(string? Device = null, string? OperatingSystem = null, string? Country = null, string? Language = null, DateTime? At = null);
public sealed record TestVisitorResult(RedirectOutcome Outcome, string? Url, string? RuleName, ScheduleState Schedule, bool AsksPassword);

public interface ICodeRuleService
{
    Task<CodeRulesDto> GetAsync(long organizationId, long codeId, CancellationToken ct = default);
    Task<CodeRulesDto> SaveScheduleAsync(long organizationId, long codeId, SaveScheduleRequest request, CancellationToken ct = default);
    Task<CodeRulesDto> SavePasswordAsync(long organizationId, long codeId, SaveCodePasswordRequest request, CancellationToken ct = default);
    Task<CodeRulesDto> SaveRulesAsync(long organizationId, long codeId, SaveVisitorRulesRequest request, CancellationToken ct = default);
    /// <summary>What a scan by this visitor would do, decided by the code the redirect uses.</summary>
    Task<TestVisitorResult> TestAsync(long organizationId, long codeId, TestVisitorRequest request, CancellationToken ct = default);
}

/// <summary>
/// Changes the rules of a dynamic code. The plan is needed to add or change a rule. Removing or switching one off always
/// works, and existing rules keep working after a plan ends (ADR-0010).
/// </summary>
public sealed class CodeRuleService(IQrCodeService codes, ICodeRuleResolver resolver, IRepository<QrSchedule> schedules, IRepository<QrPasswordSetting> passwords,
    IRepository<QrRule> rules, IRepository<QrRuleCondition> conditions, IRepository<QrRuleDestination> ruleDestinations, IRepository<Organization> organizations,
    IDestinationPolicy policy, IPasswordHasher hasher, IEntitlementService entitlements, IAuditLogService audit, IUnitOfWork unitOfWork, TimeProvider clock) : ICodeRuleService
{
    public const int MaxRules = 20;
    public const int MaxConditions = 5;
    public const int MinPassword = 6;
    public const int MaxPassword = 100;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<CodeRulesDto> GetAsync(long organizationId, long codeId, CancellationToken ct = default) =>
        await MapAsync(await codes.FindAsync(organizationId, codeId, "qr.view", ct), ct);

    public Task<CodeRulesDto> SaveScheduleAsync(long organizationId, long codeId, SaveScheduleRequest request, CancellationToken ct = default) => ChangeAsync(organizationId, codeId, async code =>
    {
        var schedule = await ScheduleAsync(code, ct);
        var before = Describe(schedule);
        if (!request.Enabled)
        {
            if (schedule is null) return;
            schedules.Remove(schedule);
        }
        else
        {
            await entitlements.RequireAsync(organizationId, Features.CodeRules, ct);
            var startsAt = request.StartsAt.AsUtc() ?? throw new AppException("Enter a start date and time.");
            var fallback = string.IsNullOrWhiteSpace(request.FallbackUrl) ? null : await policy.CheckAsync(request.FallbackUrl, ct);
            var target = schedule ?? QrSchedule.Create(code);
            target.Set(startsAt, request.EndsAt.AsUtc(), await TimezoneAsync(organizationId, ct), fallback);
            if (schedule is null) await schedules.AddAsync(schedule = target, ct);
        }
        code.MarkRules(schedule: request.Enabled);
        await audit.RecordAsync(organizationId, "qr.schedule_changed", "qr_code", codeId, before, request.Enabled ? Describe(schedule) : new { enabled = false }, ct: ct);
    }, ct);

    public Task<CodeRulesDto> SavePasswordAsync(long organizationId, long codeId, SaveCodePasswordRequest request, CancellationToken ct = default) => ChangeAsync(organizationId, codeId, async code =>
    {
        var setting = await PasswordAsync(code, ct);
        var before = new { enabled = setting is not null, setting?.Hint };
        if (!request.Enabled)
        {
            if (setting is null) return;
            passwords.Remove(setting);
        }
        else
        {
            await entitlements.RequireAsync(organizationId, Features.CodeRules, ct);
            var password = string.IsNullOrEmpty(request.Password) ? null : request.Password;
            if (password is not null)
            {
                if (password.Length is < MinPassword or > MaxPassword || string.IsNullOrWhiteSpace(password)) throw new AppException($"Use a password of {MinPassword} to {MaxPassword} characters.");
                if (request.Hint?.Contains(password, StringComparison.OrdinalIgnoreCase) == true) throw new AppException("The hint is public. Don't put the password in it.");
            }
            var target = setting ?? QrPasswordSetting.Create(code);
            target.Set(password is null ? null : hasher.HashPassword(password), request.Hint, Now);
            if (setting is null) await passwords.AddAsync(target, ct);
        }
        code.MarkRules(password: request.Enabled);
        await audit.RecordAsync(organizationId, "qr.password_changed", "qr_code", codeId, before,
            new { enabled = request.Enabled, hint = request.Enabled ? request.Hint : null, newPassword = request.Enabled && !string.IsNullOrEmpty(request.Password) }, ct: ct);
    }, ct);

    public Task<CodeRulesDto> SaveRulesAsync(long organizationId, long codeId, SaveVisitorRulesRequest request, CancellationToken ct = default) => ChangeAsync(organizationId, codeId, async code =>
    {
        if (request.Rules is not { } wanted || wanted.Any(r => r is null)) throw new AppException("Send the list of rules.");
        var stored = await resolver.LoadRulesAsync(code, ct);
        var current = stored.Select(r => Map(r.Rule, r.Content)).ToList();
        if (wanted.Any(r => r.Id is { } id && current.All(c => c.Id != id))) throw new ConflictException("Someone else changed the rules. Reload the page and try again.");
        if (wanted.Where(r => r.Id is not null).GroupBy(r => r.Id).Any(g => g.Count() > 1)) throw new AppException("A rule is listed twice.");
        if (JsonSerializer.Serialize(wanted) == JsonSerializer.Serialize(current)) return;
        if (!OnlyRemovesOrSwitchesOff(wanted, current))
        {
            await entitlements.RequireAsync(organizationId, Features.CodeRules, ct);
            wanted = await ValidatedAsync(wanted, ct);
        }

        var byId = stored.ToDictionary(r => r.Rule.Id, r => r.Rule);
        var kept = wanted.Where(w => w.Id is { } id && Content(w) == Content(current.First(c => c.Id == id))).Select(w => w.Id!.Value).ToHashSet();
        var replaced = byId.Keys.Where(id => !kept.Contains(id)).ToList();
        foreach (var condition in await conditions.Query().Where(c => c.OrganizationId == organizationId && replaced.Contains(c.RuleId)).ToListSafeAsync(ct)) conditions.Remove(condition);
        foreach (var destination in await ruleDestinations.Query().Where(d => d.OrganizationId == organizationId && replaced.Contains(d.RuleId)).ToListSafeAsync(ct)) ruleDestinations.Remove(destination);
        await unitOfWork.SaveChangesAsync(ct); // before their rules: deleting a rule also deletes them in the database
        foreach (var id in byId.Keys.Except(wanted.Select(w => w.Id ?? 0))) rules.Remove(byId[id]);

        var saved = new List<(QrRule Rule, VisitorRuleDto Wanted)>();
        foreach (var item in wanted)
        {
            var rule = item.Id is { } id ? byId[id] : QrRule.Create(code);
            rule.Set(item.Name, saved.Count + 1, item.Enabled);
            if (item.Id is null) await rules.AddAsync(rule, ct);
            saved.Add((rule, item));
        }
        await unitOfWork.SaveChangesAsync(ct); // gives the new rules their ids
        foreach (var (rule, item) in saved.Where(s => !kept.Contains(s.Rule.Id)))
        {
            await ruleDestinations.AddAsync(QrRuleDestination.Create(rule, item.Url), ct);
            foreach (var c in item.Conditions) await conditions.AddAsync(QrRuleCondition.Create(rule, c.TypeCode, c.OperatorCode, c.ToJson()), ct);
        }
        code.MarkRules(visitorRules: wanted.Any(w => w.Enabled));
        await audit.RecordAsync(organizationId, "qr.rules_changed", "qr_code", codeId, new { rules = current.Select(Describe) }, new { rules = wanted.Select(Describe) }, ct: ct);
    }, ct);

    public async Task<TestVisitorResult> TestAsync(long organizationId, long codeId, TestVisitorRequest request, CancellationToken ct = default)
    {
        var code = await codes.FindAsync(organizationId, codeId, "qr.view", ct);
        if (code.QrMode != QrMode.Dynamic) throw new AppException("Only a dynamic code has rules.");
        var organization = await organizations.Query().FirstOrDefaultSafeAsync(o => o.Id == organizationId, ct);
        var at = request.At.AsUtc() ?? Now;
        var access = await resolver.CheckAccessAsync(code, organization, at, ct);
        var decision = access.Stop ?? await resolver.ChooseDestinationAsync(code,
            new Visitor(request.Device, request.OperatingSystem, request.Country, CodeRuleEvaluator.Language(request.Language), Organization.LocalTime(organization?.Timezone ?? "UTC", at)), ct);
        return new TestVisitorResult(decision.Outcome, decision.Url, decision.RuleName, decision.State, access.Password is not null);
    }

    /// <summary>Loads the code only after the lock, so the flags on it are compared with the latest saved ones.</summary>
    private async Task<CodeRulesDto> ChangeAsync(long organizationId, long codeId, Func<QrCode, Task> change, CancellationToken ct)
    {
        var code = await unitOfWork.InTransactionAsync(async () =>
        {
            var found = await codes.FindAsync(organizationId, codeId, "qr.update", ct);
            found.EnsureDestinationEditable();
            await change(found);
            await unitOfWork.SaveChangesAsync(ct);
            return found;
        }, $"qr-rules:{codeId}", ct);
        return await MapAsync(code, ct);
    }

    private async Task<List<VisitorRuleDto>> ValidatedAsync(IReadOnlyList<VisitorRuleDto> wanted, CancellationToken ct)
    {
        if (wanted.Count > MaxRules) throw new AppException($"A code can have at most {MaxRules} rules.");
        var valid = new List<VisitorRuleDto>();
        foreach (var rule in wanted)
        {
            var name = rule.Name?.Trim() is { Length: > 0 and <= 160 } text ? text : throw new AppException("Give every rule a name of 160 characters or fewer.");
            try
            {
                if (rule.Conditions is not { Count: > 0 and <= MaxConditions } || rule.Conditions.Any(c => c is null)) throw new AppException($"Add between 1 and {MaxConditions} conditions.");
                if (rule.Conditions.GroupBy(c => c.Type).Any(g => g.Count() > 1)) throw new AppException("Use each kind of condition once.");
                valid.Add(new VisitorRuleDto(rule.Id, name, await policy.CheckAsync(rule.Url, ct), rule.Enabled, [.. rule.Conditions.Select(c => c.Validated())]));
            }
            catch (AppException ex)
            {
                throw new AppException($"Rule “{name}”: {ex.Message}");
            }
        }
        return valid;
    }

    /// <summary>True when every wanted rule already exists, unchanged and in the same order, and none is switched on.</summary>
    private static bool OnlyRemovesOrSwitchesOff(IReadOnlyList<VisitorRuleDto> wanted, List<VisitorRuleDto> current)
    {
        var position = -1;
        foreach (var rule in wanted)
        {
            var index = current.FindIndex(c => c.Id == rule.Id);
            if (index <= position || Content(rule) != Content(current[index]) || (rule.Enabled && !current[index].Enabled)) return false;
            position = index;
        }
        return true;
    }

    private static string Content(VisitorRuleDto rule) => JsonSerializer.Serialize(new { rule.Name, rule.Url, rule.Conditions });

    private static VisitorRuleDto Map(QrRule rule, StoredRule content) => new(rule.Id, rule.RuleName, content.Url, rule.IsEnabled, content.Conditions ?? []);

    private static object Describe(QrSchedule? s) => s is null ? new { enabled = false } : new { s.StartsAt, s.EndsAt, s.FallbackUrl };

    private static string Describe(VisitorRuleDto rule) =>
        $"{rule.Name}{(rule.Enabled ? "" : " (off)")}: {string.Join(", ", rule.Conditions.Select(c => $"{c.TypeCode.ToLowerInvariant()} {(c.Values is { } v ? string.Join("|", v) : $"{c.From}-{c.To}")}"))} -> {rule.Url}";

    private async Task<CodeRulesDto> MapAsync(QrCode code, CancellationToken ct)
    {
        var schedule = await ScheduleAsync(code, ct);
        var password = await PasswordAsync(code, ct);
        var stored = await resolver.LoadRulesAsync(code, ct);
        var plan = await entitlements.GetAsync(code.OrganizationId, ct);
        return new CodeRulesDto(await TimezoneAsync(code.OrganizationId, ct), plan.Allows(Features.CodeRules),
            schedule is null ? null : new ScheduleDto(schedule.StartsAt, schedule.EndsAt, schedule.FallbackUrl, CodeRuleEvaluator.StateAt(schedule.StartsAt, schedule.EndsAt, Now)),
            password is null ? null : new CodePasswordDto(password.Hint, password.UpdatedAt), [.. stored.Select(r => Map(r.Rule, r.Content))]);
    }

    private Task<QrSchedule?> ScheduleAsync(QrCode code, CancellationToken ct) => schedules.Query().FirstOrDefaultSafeAsync(s => s.OrganizationId == code.OrganizationId && s.QrCodeId == code.Id, ct);
    private Task<QrPasswordSetting?> PasswordAsync(QrCode code, CancellationToken ct) => passwords.Query().FirstOrDefaultSafeAsync(p => p.OrganizationId == code.OrganizationId && p.QrCodeId == code.Id, ct);
    private async Task<string> TimezoneAsync(long organizationId, CancellationToken ct) => (await organizations.Query().FirstOrDefaultSafeAsync(o => o.Id == organizationId, ct))?.Timezone ?? "UTC";
}
