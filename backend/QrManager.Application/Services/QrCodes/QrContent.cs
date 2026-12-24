using System.Globalization;
using System.Net.Mail;
using System.Text;
using QrManager.Application.Common.Exceptions;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.QrCodes;

/// <summary>Turns the entered fields into the exact text a scanner app understands. The web app sends fields, never this text.</summary>
public static class QrContent
{
    /// <summary>Longer text makes a symbol too dense to scan from normal print sizes.</summary>
    public const int MaxLength = 1200;

    public static string Build(QrType type, IReadOnlyDictionary<string, string?> fields)
    {
        string? Get(string key) => fields.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
        string Need(string key, string label) => Get(key) ?? throw new AppException($"{label} is required.");

        var text = type switch
        {
            QrType.Url or QrType.Social => DestinationUrl.Normalize(Need("url", "Link")),
            QrType.Text => Need("text", "Text"),
            QrType.Email => Email(Need("email", "Email"), Get("subject"), Get("body")),
            QrType.Phone => "tel:" + Phone(Need("phone", "Phone number")),
            QrType.Sms => $"SMSTO:{Phone(Need("phone", "Phone number"))}:{Get("message")}",
            QrType.Wifi => Wifi(Need("ssid", "Network name"), Get("security") ?? "WPA", Get("password"), Get("hidden") == "true"),
            QrType.Vcard => VCard(Need("name", "Name"), Get("organization"), Get("title"), Get("phone"), Get("email"), Get("website"), Get("address")),
            QrType.Payment => Upi(Need("upiId", "UPI ID"), Need("payeeName", "Payee name"), Get("amount"), Get("note")),
            _ => throw new AppException("Choose a QR type."),
        };
        if (Encoding.UTF8.GetByteCount(text) > MaxLength) throw new AppException($"The content is too long to scan reliably. Keep it under {MaxLength:N0} characters.");
        return text;
    }

    private static string Email(string to, string? subject, string? body)
    {
        if (!MailAddress.TryCreate(to, out var address) || address.Address != to) throw new AppException("Enter a valid email address.");
        var query = new List<string>();
        if (subject is not null) query.Add("subject=" + Uri.EscapeDataString(subject));
        if (body is not null) query.Add("body=" + Uri.EscapeDataString(body));
        return $"mailto:{to}{(query.Count > 0 ? "?" + string.Join('&', query) : "")}";
    }

    private static string Phone(string value)
    {
        var digits = new string(value.Where(c => char.IsAsciiDigit(c) || c == '+').ToArray());
        if (digits.LastIndexOf('+') > 0 || digits.TrimStart('+').Length is < 3 or > 15 || value.Any(char.IsLetter)) throw new AppException("Enter a valid phone number, with the country code for international use.");
        return digits;
    }

    private static string Wifi(string ssid, string security, string? password, bool hidden)
    {
        var kind = security.ToUpperInvariant() switch { "WPA" => "WPA", "WEP" => "WEP", "NONE" or "NOPASS" => "nopass", _ => throw new AppException("Choose WPA, WEP or no password.") };
        if (kind != "nopass" && password is null) throw new AppException("Password is required for a protected network.");
        return $"WIFI:T:{kind};S:{Escape(ssid)};{(kind == "nopass" ? "" : $"P:{Escape(password!)};")}{(hidden ? "H:true;" : "")};";

        static string Escape(string value) => string.Concat(value.Select(c => c is '\\' or ';' or ',' or ':' or '"' ? "\\" + c : c.ToString()));
    }

    private static string VCard(string name, string? organization, string? title, string? phone, string? email, string? website, string? address)
    {
        var lines = new List<string> { "BEGIN:VCARD", "VERSION:3.0", $"N:{Escape(name)};;;;", $"FN:{Escape(name)}" };
        if (organization is not null) lines.Add("ORG:" + Escape(organization));
        if (title is not null) lines.Add("TITLE:" + Escape(title));
        if (phone is not null) lines.Add("TEL;TYPE=CELL:" + Phone(phone));
        if (email is not null) lines.Add("EMAIL:" + Escape(email));
        if (website is not null) lines.Add("URL:" + DestinationUrl.Normalize(website));
        if (address is not null) lines.Add($"ADR;TYPE=WORK:;;{Escape(address)};;;;");
        lines.Add("END:VCARD");
        return string.Join("\r\n", lines);

        static string Escape(string value) => value.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r", "").Replace("\n", "\\n");
    }

    private static string Upi(string id, string payee, string? amount, string? note)
    {
        var parts = id.Split('@');
        if (parts.Length != 2 || parts[0].Length < 2 || parts[1].Length < 2 || !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or '@'))
            throw new AppException("Enter a valid UPI ID such as shop@bank.");
        var text = $"upi://pay?pa={id}&pn={Uri.EscapeDataString(payee)}";
        if (amount is not null)
        {
            if (!decimal.TryParse(amount, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) || value <= 0 || decimal.Round(value, 2) != value)
                throw new AppException("Enter an amount such as 250 or 99.50.");
            text += "&am=" + value.ToString("0.00", CultureInfo.InvariantCulture);
        }
        text += "&cu=INR";
        return note is null ? text : text + "&tn=" + Uri.EscapeDataString(note);
    }
}
