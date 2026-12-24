using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using QrManager.Application.Common.Exceptions;

namespace QrManager.Application.Services.CodeRules;

public enum RuleConditionType { Device, OperatingSystem, Country, Language, Weekday, Time }

/// <summary>What a rule can look at. <c>LocalTime</c> is in the organization's time zone.</summary>
/// <param name="Country">Null without a CDN country header, so country conditions never match.</param>
public sealed record Visitor(string? Device, string? OperatingSystem, string? Country, string? Language, DateTime LocalTime);

/// <summary>
/// A typed condition over the stored JSON: a list of accepted <paramref name="Values"/>, or for a time of day
/// <paramref name="From"/> (included) and <paramref name="To"/> (excluded) as HH:mm. A range may pass midnight.
/// </summary>
public sealed record RuleCondition(RuleConditionType Type, IReadOnlyList<string>? Values = null, string? From = null, string? To = null)
{
    private const int MaxValues = 50;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    private static readonly Dictionary<string, RuleConditionType> Codes = Enum.GetValues<RuleConditionType>().ToDictionary(CodeOf);
    private static readonly string[] Weekdays = ["sun", "mon", "tue", "wed", "thu", "fri", "sat"];
    private static readonly Dictionary<RuleConditionType, string[]> Choices = new()
    {
        [RuleConditionType.Device] = ["mobile", "tablet", "desktop"],
        [RuleConditionType.OperatingSystem] = ["ios", "android", "windows", "macos", "chromeos", "linux"],
        [RuleConditionType.Weekday] = Weekdays,
    };

    private sealed record Stored(List<string>? Values, string? From, string? To);

    [JsonIgnore] public string TypeCode => CodeOf(Type);
    [JsonIgnore] public string OperatorCode => Type == RuleConditionType.Time ? "BETWEEN" : "IN";

    public string ToJson() => JsonSerializer.Serialize(new Stored(Values?.ToList(), From, To), Json);

    /// <summary>Null when the stored data is not a valid condition.</summary>
    public static RuleCondition? Read(string type, string @operator, string json)
    {
        if (!Codes.TryGetValue(type, out var known)) return null;
        try
        {
            var stored = JsonSerializer.Deserialize<Stored>(json, Json);
            var condition = stored is null ? null : new RuleCondition(known, stored.Values, stored.From, stored.To).Validated();
            return condition?.OperatorCode == @operator ? condition : null;
        }
        catch (Exception ex) when (ex is JsonException or AppException)
        {
            return null;
        }
    }

    public RuleCondition Validated()
    {
        if (Type == RuleConditionType.Time)
        {
            if (Clock(From) is not { } from || Clock(To) is not { } to || from == to) throw new AppException("Enter two different times, such as 09:00 and 17:30.");
            return new RuleCondition(Type, null, Text(from), Text(to));
        }
        var values = (Values ?? []).Select(v => Normalize(v ?? "")).Distinct().ToList();
        if (values.Count is 0 or > MaxValues) throw new AppException($"Choose between 1 and {MaxValues} values for each condition.");
        return new RuleCondition(Type, values);
    }

    public bool Matches(Visitor visitor) => Type switch
    {
        RuleConditionType.Device => Has(visitor.Device),
        RuleConditionType.OperatingSystem => Has(visitor.OperatingSystem),
        RuleConditionType.Country => Has(visitor.Country),
        RuleConditionType.Language => Has(visitor.Language),
        RuleConditionType.Weekday => Has(Weekdays[(int)visitor.LocalTime.DayOfWeek]),
        RuleConditionType.Time => Clock(From) is { } from && Clock(To) is { } to && TimeOnly.FromDateTime(visitor.LocalTime) is var now
            && (from < to ? now >= from && now < to : now >= from || now < to),
        _ => false,
    };

    private bool Has(string? value) => value is not null && Values?.Contains(value, StringComparer.OrdinalIgnoreCase) == true;

    private string Normalize(string value)
    {
        var text = value.Trim();
        text = Type == RuleConditionType.Country ? text.ToUpperInvariant() : text.ToLowerInvariant();
        var valid = Type switch
        {
            RuleConditionType.Country => text.Length == 2 && text.All(char.IsAsciiLetter),
            RuleConditionType.Language => text.Length is 2 or 3 && text.All(char.IsAsciiLetter),
            _ => Choices.TryGetValue(Type, out var choices) && choices.Contains(text),
        };
        return valid ? text : throw new AppException(Type switch
        {
            RuleConditionType.Country => "Use two-letter country codes, such as IN.",
            RuleConditionType.Language => "Use language codes without a region, such as en or hi.",
            _ => $"Choose from: {string.Join(", ", Choices.GetValueOrDefault(Type) ?? [])}.",
        });
    }

    private static string CodeOf(RuleConditionType type) => JsonNamingPolicy.SnakeCaseUpper.ConvertName(type.ToString());
    private static TimeOnly? Clock(string? value) => TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;
    private static string Text(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);
}
