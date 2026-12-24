using System.Globalization;

namespace QrManager.Application.Services.CodeRules;

public enum ScheduleState { Open, NotStarted, Ended }

/// <param name="Conditions">Null when any stored condition can't be read: the rule is then skipped, because fewer conditions would match more people.</param>
public sealed record StoredRule(long Id, string Name, string Url, IReadOnlyList<RuleCondition>? Conditions);

/// <summary>The decisions of a scan, without a database or a clock. The redirect and the test box in the app both use it.</summary>
public static class CodeRuleEvaluator
{
    public static ScheduleState StateAt(DateTime startsAt, DateTime? endsAt, DateTime now) =>
        now < startsAt ? ScheduleState.NotStarted : endsAt <= now ? ScheduleState.Ended : ScheduleState.Open;

    /// <summary>The first rule whose conditions all match. Unreadable and incomplete rules are skipped.</summary>
    public static StoredRule? FirstMatch(IEnumerable<StoredRule> inOrder, Visitor visitor) =>
        inOrder.FirstOrDefault(r => r.Conditions is { Count: > 0 } conditions && IsWebLink(r.Url) && conditions.All(c => c.Matches(visitor)));

    /// <summary>The visitor's first choice in an Accept-Language header, without its region: "en-IN,hi;q=0.8" is "en".</summary>
    public static string? Language(string? header)
    {
        string? best = null;
        var weight = 0m;
        foreach (var part in (header ?? "").Split(',', 20, StringSplitOptions.TrimEntries).Take(19))
        {
            var pieces = part.Split(';', StringSplitOptions.TrimEntries);
            var tag = pieces[0].Split('-')[0].ToLowerInvariant();
            var quality = 1m;
            if (pieces.Skip(1).FirstOrDefault(p => p.StartsWith("q=", StringComparison.OrdinalIgnoreCase)) is { } q
                && !decimal.TryParse(q[2..], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out quality)) continue;
            if (tag.Length is 2 or 3 && tag.All(char.IsAsciiLetter) && quality > weight) (best, weight) = (tag, quality);
        }
        return best;
    }

    private static bool IsWebLink(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is ("http" or "https");
}
