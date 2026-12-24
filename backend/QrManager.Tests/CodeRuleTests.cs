using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.CodeRules;
using QrManager.Application.Services.Platform;
using QrManager.Application.Services.QrCodes;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;
using QrManager.Tests.TestSupport;

namespace QrManager.Tests;

public sealed class CodeRuleTests
{
    private const string Android = "Mozilla/5.0 (Linux; Android 15) AppleWebKit/537.36 Chrome/131.0 Mobile Safari/537.36";
    private const string Iphone = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 Version/18.1 Mobile/15E148 Safari/604.1";
    private const string Normal = "https://example.com/menu";
    private const string Secret = "open sesame 42";
    private readonly TestApp _app = new();
    private long Org => _app.Caller.OrganizationId!.Value;

    private async Task<QrCodeDetail> Start(string plan = "BUSINESS")
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", plan);
        return await _app.Call<IQrCodeService, QrCodeDetail>(q => q.CreateAsync(Org, new("Menu", QrType.Url, QrMode.Dynamic, new() { ["url"] = Normal })));
    }

    private static string Short(QrCodeDetail code) => code.ShortUrl!.Split('/')[^1];
    private static ScanRequest Request(string agent = Android, string? country = null, string? language = null) => new(agent, null, country, false, language);
    private Task<RedirectResult> Scan(QrCodeDetail code, string agent = Android, string? country = null, string? language = null) =>
        _app.Call<IRedirectService, RedirectResult>(r => r.ResolveAsync(Short(code), Request(agent, country, language)));
    private Task<RedirectResult> Unlock(QrCodeDetail code, string? password, string address = "a") =>
        _app.Call<IRedirectService, RedirectResult>(r => r.UnlockAsync(Short(code), password, address, Request()));
    private Task<CodeRulesDto> Schedule(QrCodeDetail code, SaveScheduleRequest request) => _app.Call<ICodeRuleService, CodeRulesDto>(r => r.SaveScheduleAsync(Org, code.Id, request));
    private Task<CodeRulesDto> Password(QrCodeDetail code, SaveCodePasswordRequest request) => _app.Call<ICodeRuleService, CodeRulesDto>(r => r.SavePasswordAsync(Org, code.Id, request));
    private Task<CodeRulesDto> Rules(QrCodeDetail code, params VisitorRuleDto[] rules) => _app.Call<ICodeRuleService, CodeRulesDto>(r => r.SaveRulesAsync(Org, code.Id, new(rules)));
    private static VisitorRuleDto Rule(string name, RuleConditionType type, params string[] values) => new(null, name, $"https://example.com/{name}", true, [new(type, values)]);
    private QrCode Stored(QrCodeDetail code) => _app.Database.Table<QrCode>().Single(c => c.Id == code.Id);
    private DateTime Now => _app.Clock.Now.UtcDateTime;

    [Fact]
    public async Task Outside_its_schedule_a_code_shows_a_page_or_the_fallback_and_counts_nothing()
    {
        var code = await Start();
        await Schedule(code, new(true, Now.AddHours(1), Now.AddHours(2)));
        Assert.Equal(new RedirectResult(RedirectOutcome.NotStarted), await Scan(code));
        _app.Clock.Now += TimeSpan.FromMinutes(90);
        Assert.Equal(Normal, (await Scan(code)).Url);
        _app.Clock.Now += TimeSpan.FromHours(1);
        Assert.Equal(new RedirectResult(RedirectOutcome.Ended), await Scan(code));
        await Schedule(code, new(true, Now.AddHours(1), null, "example.com/soon"));
        Assert.Equal("https://example.com/soon", (await Scan(code)).Url);
        Assert.Single(_app.Scans);

        await _app.Call<IPlatformService, BlockedDomainDto>(p => p.BlockDomainAsync("example.com", null));
        Assert.Equal(RedirectOutcome.Blocked, (await Scan(code)).Outcome);
        await Assert.ThrowsAsync<ArgumentException>(() => Schedule(code, new(true, Now, Now)));
        await Assert.ThrowsAsync<AppException>(() => Schedule(code, new(true, Now, null, "javascript:alert(1)")));
        await Assert.ThrowsAsync<AppException>(() => Schedule(code, new(true)));
    }

    [Fact]
    public async Task A_password_hides_the_link_until_it_is_right_and_counts_one_scan()
    {
        var code = await Start();
        await Password(code, new(true, Secret, "The phrase from the invitation"));
        Assert.Equal(new RedirectResult(RedirectOutcome.PasswordRequired, null, "The phrase from the invitation"), await Scan(code));
        Assert.Equal(new RedirectResult(RedirectOutcome.WrongPassword, null, "The phrase from the invitation"), await Unlock(code, "guess"));
        Assert.Equal(RedirectOutcome.PasswordRequired, (await Unlock(code, "")).Outcome);
        Assert.Equal(RedirectOutcome.WrongPassword, (await Unlock(code, new string('x', 5000))).Outcome);
        Assert.Empty(_app.Scans);
        Assert.Equal(new RedirectResult(RedirectOutcome.Redirect, Normal), await Unlock(code, Secret));
        Assert.Single(_app.Scans);

        for (var i = 0; i < 20; i++) await Unlock(code, $"guess {i}", "attacker");
        Assert.Equal(new RedirectResult(RedirectOutcome.TooManyAttempts), await Unlock(code, Secret, "attacker"));
        Assert.Equal(RedirectOutcome.Redirect, (await Unlock(code, Secret, "visitor")).Outcome);
    }

    [Fact]
    public async Task The_password_is_never_returned_audited_or_put_in_the_hint()
    {
        var code = await Start();
        var saved = await Password(code, new(true, Secret, "Ask the desk"));
        await Password(code, new(true, null, "Ask at the desk")); // keeps the password
        Assert.Equal(RedirectOutcome.Redirect, (await Unlock(code, Secret)).Outcome);
        await Assert.ThrowsAsync<AppException>(() => Password(code, new(true, Secret, $"it is {Secret}")));
        await Assert.ThrowsAsync<AppException>(() => Password(code, new(true, "12345")));
        await Password(code, new(false));
        var visible = JsonSerializer.Serialize(saved) + new SaveCodePasswordRequest(true, Secret)
            + string.Concat(_app.Database.Table<AuditLog>().Where(a => a.ActionCode == "qr.password_changed").Select(a => a.OldValues + a.NewValues));
        Assert.DoesNotContain(Secret, visible);
        Assert.DoesNotContain("hash", visible.ToLowerInvariant());
        Assert.Empty(_app.Database.Table<QrPasswordSetting>());
        Assert.Equal(3, _app.Database.Table<AuditLog>().Count(a => a.ActionCode == "qr.password_changed"));
        Assert.Equal(Normal, (await Scan(code)).Url);
        await Assert.ThrowsAsync<ArgumentException>(() => Password(code, new(true, null, "No password yet")));
    }

    [Fact]
    public async Task Visitors_go_to_the_first_matching_rule_or_the_normal_link()
    {
        var code = await Start();
        var weekend = new VisitorRuleDto(null, "weekend", "https://example.com/weekend", true, [new(RuleConditionType.Weekday, ["fri"]), new(RuleConditionType.Time, From: "00:00", To: "01:00")]);
        var saved = await Rules(code, Rule("app-store", RuleConditionType.OperatingSystem, "ios"), Rule("singapore", RuleConditionType.Country, "sg"), Rule("hindi", RuleConditionType.Language, "hi"), weekend);
        Assert.Equal("https://example.com/app-store", (await Scan(code, Iphone, "SG")).Url);
        Assert.Equal("https://example.com/singapore", (await Scan(code, country: "SG")).Url);
        Assert.Equal("https://example.com/hindi", (await Scan(code, language: "hi-IN,en;q=0.5")).Url);
        Assert.Equal(Normal, (await Scan(code)).Url);
        _app.Clock.Now = new DateTimeOffset(2026, 12, 24, 19, 0, 0, TimeSpan.Zero); // 00:30 on Friday in India
        Assert.Equal("https://example.com/weekend", (await Scan(code)).Url);
        Assert.Equal(5, _app.Scans.Count);

        // Reorder, change one, switch one off and remove one: kept rules keep their ids.
        var r = saved.Rules;
        saved = await Rules(code, r[1], r[0] with { Url = "example.com/store" }, r[3] with { Enabled = false });
        Assert.Equal([r[1].Id, r[0].Id, r[3].Id], saved.Rules.Select(x => x.Id));
        Assert.Equal("https://example.com/singapore", (await Scan(code, Iphone, "SG")).Url);
        Assert.Equal("https://example.com/store", (await Scan(code, Iphone)).Url);
        Assert.Equal(Normal, (await Scan(code, language: "hi")).Url);
        Assert.Equal(3, _app.Database.Table<QrRuleDestination>().Count);
        Assert.Equal(4, _app.Database.Table<QrRuleCondition>().Count);
        await Rules(code);
        Assert.Empty(_app.Database.Table<QrRuleCondition>());
        Assert.False(Stored(code).HasVisitorRules);
    }

    [Fact]
    public async Task Rule_limits_and_links_are_checked()
    {
        var code = await Start();
        var rule = Rule("a", RuleConditionType.Device, "mobile");
        Task Refused(params VisitorRuleDto[] rules) => Assert.ThrowsAsync<AppException>(() => Rules(code, rules));
        await Refused([.. Enumerable.Repeat(rule, CodeRuleService.MaxRules + 1)]);
        await Refused(rule with { Conditions = [] });
        await Refused(rule with { Conditions = [rule.Conditions[0], rule.Conditions[0]] });
        await Refused(rule with { Url = "http://10.0.0.1/" });
        await Refused(rule with { Url = "https://qr.example.com/r/abc" });
        await Refused(rule with { Name = " " });
        await Assert.ThrowsAsync<ConflictException>(() => Rules(code, rule with { Id = 999_999 }));
        await _app.Call<IPlatformService, BlockedDomainDto>(p => p.BlockDomainAsync("bad-site.com", null));
        await Refused(rule with { Url = "https://bad-site.com" });
        Assert.Empty(_app.Database.Table<QrRule>());
        await Rules(code, [.. Enumerable.Repeat(rule, CodeRuleService.MaxRules)]);

        await _app.Call<IPlatformService, BlockedDomainDto>(p => p.BlockDomainAsync("example.com", null));
        Assert.Equal(new RedirectResult(RedirectOutcome.Blocked), await Scan(code));
    }

    [Fact]
    public async Task After_a_plan_ends_rules_keep_working_and_can_only_be_removed()
    {
        var code = await Start();
        await Password(code, new(true, Secret));
        await Schedule(code, new(true, Now.AddDays(-1)));
        var saved = (await Rules(code, Rule("phones", RuleConditionType.Device, "mobile"), Rule("sg", RuleConditionType.Country, "sg"))).Rules;
        _app.Clock.Now += TimeSpan.FromDays(100);

        Assert.Equal("https://example.com/phones", (await Unlock(code, Secret)).Url);
        await Assert.ThrowsAsync<PlanLimitException>(() => Rules(code, saved[1], saved[0]));
        await Assert.ThrowsAsync<PlanLimitException>(() => Rules(code, saved[0] with { Url = Normal }, saved[1]));
        await Assert.ThrowsAsync<PlanLimitException>(() => Password(code, new(true, "another password")));
        await Assert.ThrowsAsync<PlanLimitException>(() => Schedule(code, new(true, Now)));

        await Rules(code, saved[0] with { Enabled = false }, saved[1]);
        await Assert.ThrowsAsync<PlanLimitException>(() => Rules(code, saved[0], saved[1]));
        await Rules(code, saved[1]);
        await Password(code, new(false));
        var left = await Schedule(code, new(false));
        Assert.Equal((false, 1), (left.PlanAllows, left.Rules.Count));
        Assert.Equal(Normal, (await Scan(code)).Url);
        await Rules(code);
    }

    [Fact]
    public async Task Bad_rule_data_falls_back_but_missing_protection_stays_closed()
    {
        var code = await Start();
        var saved = await Rules(code, Rule("broken", RuleConditionType.Device, "mobile"), Rule("android", RuleConditionType.OperatingSystem, "android"));
        var condition = _app.Database.Table<QrRuleCondition>().Single(c => c.RuleId == saved.Rules[0].Id);
        typeof(QrRuleCondition).GetProperty(nameof(QrRuleCondition.ConditionValue))!.SetValue(condition, "{\"values\":7}");
        Assert.Equal("https://example.com/android", (await Scan(code)).Url);
        // The unreadable rule is shown without conditions, so it can't be saved by accident, but it can be removed.
        saved = await _app.Call<ICodeRuleService, CodeRulesDto>(r => r.GetAsync(Org, code.Id));
        Assert.Empty(saved.Rules[0].Conditions);
        await Assert.ThrowsAsync<AppException>(() => Rules(code, saved.Rules[1], saved.Rules[0]));
        await Rules(code, saved.Rules[1]);

        await Password(code, new(true, Secret));
        _app.Database.Table<QrPasswordSetting>().Clear();
        Assert.Equal(new RedirectResult(RedirectOutcome.Unavailable), await Scan(code));
        await Password(code, new(true, Secret));
        await Schedule(code, new(true, Now.AddDays(-1)));
        _app.Database.Table<QrSchedule>().Clear();
        Assert.Equal(new RedirectResult(RedirectOutcome.Unavailable), await Unlock(code, Secret));
    }

    private sealed class BrokenTable<T> : IRepository<T> where T : class
    {
        public Task AddAsync(T entity, CancellationToken ct = default) => throw new TimeoutException();
        public void Remove(T entity) => throw new TimeoutException();
        public IQueryable<T> Query() => throw new TimeoutException();
    }

    [Fact]
    public async Task A_failing_query_never_breaks_a_plain_redirect_and_never_opens_a_protected_code()
    {
        var code = await Start();
        await Rules(code, Rule("phones", RuleConditionType.Device, "mobile"));
        Task<RedirectResult> ScanWithBrokenTables() => _app.Call<IServiceProvider, RedirectResult>(async s =>
        {
            var resolver = ActivatorUtilities.CreateInstance<CodeRuleResolver>(s, new BrokenTable<QrRule>(), new BrokenTable<QrSchedule>(), new BrokenTable<QrPasswordSetting>());
            return await ActivatorUtilities.CreateInstance<RedirectService>(s, resolver).ResolveAsync(Short(code), Request());
        });
        Assert.Equal(new RedirectResult(RedirectOutcome.Redirect, Normal), await ScanWithBrokenTables());
        await Password(code, new(true, Secret));
        Assert.Equal(new RedirectResult(RedirectOutcome.Unavailable), await ScanWithBrokenTables());
        await Password(code, new(false));
        await Schedule(code, new(true, Now));
        Assert.Equal(new RedirectResult(RedirectOutcome.Unavailable), await ScanWithBrokenTables());
    }

    [Fact]
    public async Task The_test_box_decides_like_a_scan_and_counts_nothing()
    {
        var code = await Start();
        await Rules(code, Rule("iphones", RuleConditionType.OperatingSystem, "ios"));
        await Password(code, new(true, Secret));
        await Schedule(code, new(true, Now, Now.AddDays(1)));
        Task<TestVisitorResult> Try(TestVisitorRequest request) => _app.Call<ICodeRuleService, TestVisitorResult>(r => r.TestAsync(Org, code.Id, request));
        Assert.Equal(new TestVisitorResult(RedirectOutcome.Redirect, "https://example.com/iphones", "iphones", ScheduleState.Open, true), await Try(new("mobile", "ios")));
        Assert.Equal(Normal, (await Try(new("mobile", "android"))).Url);
        Assert.Equal(new TestVisitorResult(RedirectOutcome.Ended, null, null, ScheduleState.Ended, false), await Try(new("mobile", "ios", At: Now.AddDays(2))));
        Assert.Empty(_app.Scans);
    }

    [Fact]
    public async Task Blocked_and_static_codes_cannot_be_changed_and_reviewers_see_every_link()
    {
        var code = await Start();
        await Rules(code, Rule("hidden", RuleConditionType.Country, "sg"));
        await Schedule(code, new(true, Now, null, "https://example.com/fallback"));
        await Password(code, new(true, Secret));
        await _app.Call<IPlatformService>(p => p.ReportAbuseAsync(new(code.ShortUrl!, "Phishing")));
        var report = Assert.Single(await _app.Call<IPlatformService, IReadOnlyList<AbuseReportDto>>(p => p.ListReportsAsync(true)));
        Assert.Equal(["https://example.com/hidden", "https://example.com/fallback"], report.OtherUrls);
        Assert.True(report.HasPassword);

        await _app.Call<IPlatformService>(p => p.ReviewReportAsync(report.Id, true));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Password(code, new(false)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Rules(code));
        Assert.Equal(new RedirectResult(RedirectOutcome.Blocked), await Unlock(code, Secret));

        var fixedCode = await _app.Call<IQrCodeService, QrCodeDetail>(q => q.CreateAsync(Org, new("Poster", QrType.Url, QrMode.Static, new() { ["url"] = Normal })));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Password(fixedCode, new(true, Secret)));
    }
}
