using System.Text.Json;
using QrManager.Application.Common.Exceptions;
using QrManager.Domain.Common;

namespace QrManager.Application.Services.QrCodes;

/// <param name="ModulePattern">square, rounded or dots.</param>
/// <param name="EyePattern">square, rounded or circle.</param>
/// <param name="Logo">A PNG or JPEG data URI, at most 150 KB.</param>
public sealed record QrDesignSpec(
    string ForegroundColor = "#000000", string BackgroundColor = "#FFFFFF", string? EyeColor = null,
    string ModulePattern = "square", string EyePattern = "square", string? FrameText = null, string? Logo = null)
{
    public const int MaxLogoBytes = 150 * 1024;
    /// <summary>Minimum contrast between the code and its background. Lower values fail in poor light.</summary>
    public const double MinContrast = 4.0;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Checks the values and that the result can still be scanned.</summary>
    public QrDesignSpec Validated()
    {
        var spec = this with
        {
            ForegroundColor = Guard.Color(ForegroundColor, "Foreground colour"),
            BackgroundColor = Guard.Color(BackgroundColor, "Background colour"),
            EyeColor = string.IsNullOrWhiteSpace(EyeColor) ? null : Guard.Color(EyeColor, "Eye colour"),
            FrameText = Guard.Optional(FrameText, 30, "Frame text"),
            Logo = string.IsNullOrWhiteSpace(Logo) ? null : Logo,
        };
        if (spec.ModulePattern is not ("square" or "rounded" or "dots")) throw new AppException("Choose a square, rounded or dots pattern.");
        if (spec.EyePattern is not ("square" or "rounded" or "circle")) throw new AppException("Choose a square, rounded or circle corner style.");
        foreach (var color in new[] { spec.ForegroundColor, spec.EyeColor ?? spec.ForegroundColor })
        {
            if (Luminance(color) >= Luminance(spec.BackgroundColor)) throw new AppException("The code must be darker than its background, or many phones can't read it.");
            if (Contrast(color, spec.BackgroundColor) < MinContrast) throw new AppException("These colours are too similar to scan reliably. Use a darker code or a lighter background.");
        }
        if (spec.Logo is not null) CheckLogo(spec.Logo);
        return spec;
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static QrDesignSpec FromJson(string json) => JsonSerializer.Deserialize<QrDesignSpec>(json, Json) ?? new QrDesignSpec();

    public static double Contrast(string a, string b)
    {
        var (light, dark) = (Math.Max(Luminance(a), Luminance(b)), Math.Min(Luminance(a), Luminance(b)));
        return (light + 0.05) / (dark + 0.05);
    }

    private static double Luminance(string color)
    {
        double Channel(int start)
        {
            var c = Convert.ToInt32(color.Substring(start, 2), 16) / 255d;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(1) + 0.7152 * Channel(3) + 0.0722 * Channel(5);
    }

    private static void CheckLogo(string logo)
    {
        const string bad = "The logo must be a PNG or JPEG image of 150 KB or less.";
        var comma = logo.IndexOf(',');
        if (comma < 0 || logo.Length > MaxLogoBytes * 4 / 3 + 100) throw new AppException(bad);
        byte[] bytes;
        try { bytes = Convert.FromBase64String(logo[(comma + 1)..]); }
        catch (FormatException) { throw new AppException(bad); }
        // The bytes must be the image type they claim; SVG is refused because it can carry scripts.
        var ok = logo[..comma] switch
        {
            "data:image/png;base64" => bytes.AsSpan().StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            "data:image/jpeg;base64" => bytes.AsSpan().StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }),
            _ => false,
        };
        if (!ok || bytes.Length > MaxLogoBytes) throw new AppException(bad);
    }
}
