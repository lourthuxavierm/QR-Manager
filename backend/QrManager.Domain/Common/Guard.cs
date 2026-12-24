using System.Net.Mail;
using System.Text.RegularExpressions;

namespace QrManager.Domain.Common;

/// <summary>Shared argument checks for entity factories and methods.</summary>
public static partial class Guard
{
    public static string Required(string? value, int maxLength, string field)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) throw new ArgumentException($"{field} is required.");
        if (text.Length > maxLength) throw new ArgumentException($"{field} must be {maxLength} characters or fewer.");
        return text;
    }

    public static string? Optional(string? value, int maxLength, string field) =>
        string.IsNullOrWhiteSpace(value) ? null : Required(value, maxLength, field);

    public static long Id(long value, string field) =>
        value > 0 ? value : throw new ArgumentException($"{field} is required.");

    public static string Color(string? value, string field) =>
        value is not null && HexColor().IsMatch(value) ? value.ToUpperInvariant() : throw new ArgumentException($"{field} must be a colour like #1A2B3C.");

    public static string Email(string? value)
    {
        var text = Required(value, 254, "Email");
        if (!MailAddress.TryCreate(text, out var address) || address.Address != text || !address.Host.Contains('.'))
            throw new ArgumentException("Enter a valid email address.");
        return text;
    }

    public static string NormalizeEmail(string? value) => Email(value).ToLowerInvariant();

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex HexColor();
}
