using System.Net;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Services.CodeRules;
using QrManager.Tests.TestSupport;

namespace QrManager.Tests;

public sealed class CodeRuleEvaluatorTests
{
    private static readonly DateTime FridayTen = new(2026, 12, 25, 10, 0, 0);
    private static readonly Visitor Phone = new("Mobile", "iOS", "IN", "en", FridayTen);

    private static RuleCondition Is(RuleConditionType type, params string[] values) => new RuleCondition(type, values).Validated();
    private static RuleCondition Between(string from, string to) => new RuleCondition(RuleConditionType.Time, From: from, To: to).Validated();
    private static StoredRule Rule(string name, params RuleCondition[] conditions) => new(1, name, $"https://example.com/{name}", conditions);
    private static string? Match(Visitor visitor, params StoredRule[] rules) => CodeRuleEvaluator.FirstMatch(rules, visitor)?.Name;

    [Fact]
    public void The_first_rule_whose_conditions_all_match_wins()
    {
        var iphoneInSingapore = Rule("sg", Is(RuleConditionType.OperatingSystem, "ios"), Is(RuleConditionType.Country, "sg"));
        var phones = Rule("phones", Is(RuleConditionType.Device, "Mobile", "tablet"));
        var everyoneInIndia = Rule("india", Is(RuleConditionType.Country, "in"));
        Assert.Equal("phones", Match(Phone, iphoneInSingapore, phones, everyoneInIndia));
        Assert.Equal("india", Match(Phone, iphoneInSingapore, everyoneInIndia, phones));
        Assert.Equal("sg", Match(Phone with { Country = "SG" }, iphoneInSingapore, phones));
        Assert.Null(Match(Phone with { Device = "Desktop", Country = null }, iphoneInSingapore, phones, everyoneInIndia));
    }

    [Theory]
    [InlineData("09:00", "17:00", 9, 0, true)]
    [InlineData("09:00", "17:00", 17, 0, false)]
    [InlineData("22:00", "06:00", 23, 30, true)]
    [InlineData("22:00", "06:00", 5, 59, true)]
    [InlineData("22:00", "06:00", 6, 0, false)]
    [InlineData("18:00", "00:00", 23, 59, true)]
    public void A_time_range_includes_its_start_and_may_pass_midnight(string from, string to, int hour, int minute, bool matches) =>
        Assert.Equal(matches, Between(from, to).Matches(Phone with { LocalTime = FridayTen.Date.AddHours(hour).AddMinutes(minute) }));

    [Fact]
    public void Weekday_and_language_use_the_visitors_moment_and_first_choice()
    {
        Assert.True(Is(RuleConditionType.Weekday, "fri").Matches(Phone));
        Assert.False(Is(RuleConditionType.Weekday, "sat", "sun").Matches(Phone));
        Assert.Equal("hi", CodeRuleEvaluator.Language("en;q=0.5, hi-IN, ta;q=0.9"));
        Assert.Equal("en", CodeRuleEvaluator.Language("en-IN,hi;q=0.8"));
        foreach (var bad in new[] { null, "", "*", ";;;,,,", "en;q=abc", "en;q=0", new string(',', 5000) }) Assert.Null(CodeRuleEvaluator.Language(bad));
    }

    [Theory]
    [InlineData("DEVICE", "IN", "{\"values\":\"mobile\"}")]
    [InlineData("DEVICE", "IN", "{\"values\":[\"fridge\"]}")]
    [InlineData("DEVICE", "IN", "{\"values\":[null]}")]
    [InlineData("DEVICE", "IN", "{\"values\":[]}")]
    [InlineData("DEVICE", "IN", "null")]
    [InlineData("DEVICE", "IN", "[1,2]")]
    [InlineData("DEVICE", "IN", "not json")]
    [InlineData("DEVICE", "BETWEEN", "{\"values\":[\"mobile\"]}")]
    [InlineData("TIME", "BETWEEN", "{\"from\":\"9\",\"to\":\"25:00\"}")]
    [InlineData("MOON", "IN", "{\"values\":[\"full\"]}")]
    [InlineData("0", "IN", "{\"values\":[\"mobile\"]}")]
    public void Unreadable_stored_conditions_are_reported_as_missing(string type, string @operator, string json) => Assert.Null(RuleCondition.Read(type, @operator, json));

    [Fact]
    public void Conditions_survive_storage_and_unusable_rules_are_skipped()
    {
        foreach (var condition in new[] { Is(RuleConditionType.OperatingSystem, "ios", "android"), Between("09:00", "17:30") })
            Assert.Equal(condition.ToJson(), RuleCondition.Read(condition.TypeCode, condition.OperatorCode, condition.ToJson())!.ToJson());
        var good = Rule("good", Is(RuleConditionType.Device, "mobile"));
        Assert.Equal("good", Match(Phone, new StoredRule(2, "unreadable", "https://example.com", null), new StoredRule(3, "empty", "https://example.com", []), good with { Name = "no link", Url = "" }, good));
        Assert.Throws<AppException>(() => { Is(RuleConditionType.Country, "India"); });
        Assert.Throws<AppException>(() => { Between("09:00", "09:00"); });
    }

    [Fact]
    public void A_schedule_includes_its_start_and_excludes_its_end()
    {
        var (start, end) = (FridayTen, FridayTen.AddHours(2));
        Assert.Equal(ScheduleState.NotStarted, CodeRuleEvaluator.StateAt(start, end, start.AddTicks(-1)));
        Assert.Equal(ScheduleState.Open, CodeRuleEvaluator.StateAt(start, end, start));
        Assert.Equal(ScheduleState.Ended, CodeRuleEvaluator.StateAt(start, end, end));
        Assert.Equal(ScheduleState.Open, CodeRuleEvaluator.StateAt(start, null, start.AddYears(20)));
    }

    [Fact]
    public void One_address_can_neither_guess_nor_close_a_code_for_others()
    {
        var clock = new FakeClock();
        var guard = new CodePasswordGuard(clock);
        int Wrong(string address, long code, int tries) => Enumerable.Range(0, tries).Count(_ => guard.TryBegin(address, code));

        Assert.Equal(CodePasswordGuard.PerAddressAndCode, Wrong("a", 1, 500));
        Assert.True(guard.TryBegin("b", 1));
        Assert.Equal(CodePasswordGuard.PerAddress - CodePasswordGuard.PerAddressAndCode, Enumerable.Range(2, 50).Sum(code => Wrong("a", code, 5)));
        clock.Now += CodePasswordGuard.Window;
        Assert.Equal(CodePasswordGuard.PerAddressAndCode, Wrong("a", 1, 500));
    }

    [Fact]
    public void Many_addresses_get_one_try_each_and_right_passwords_are_free()
    {
        var clock = new FakeClock();
        var guard = new CodePasswordGuard(clock);
        for (var i = 0; i < CodePasswordGuard.PerCodeSlow; i++) Assert.True(guard.TryBegin($"bot{i / 10}", 1));
        for (var i = 0; i < 1000; i++)
        {
            Assert.True(guard.TryBegin("visitor", 1));
            guard.Succeeded("visitor", 1);
        }
        Assert.True(guard.TryBegin("late bot", 1));
        Assert.False(guard.TryBegin("late bot", 1));
        for (var i = 0; i < 1000; i++) guard.TryBegin($"net{i}", 1);
        Assert.False(guard.TryBegin("visitor", 1));
        clock.Now += CodePasswordGuard.Window;
        Assert.True(guard.TryBegin("visitor", 1));
    }

    [Fact]
    public void Ipv6_neighbours_share_one_limit()
    {
        static string Key(string ip) => CodePasswordGuard.AddressKey(IPAddress.Parse(ip));
        Assert.Equal(Key("2001:db8:1:2::1"), Key("2001:db8:1:2:ffff::9"));
        Assert.NotEqual(Key("2001:db8:1:2::1"), Key("2001:db8:1:3::1"));
        Assert.Equal("203.0.113.7", Key("::ffff:203.0.113.7"));
    }
}
