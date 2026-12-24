using System.Globalization;
using System.Text;
using QrManager.Application.Common.Exceptions;

namespace QrManager.Application.Services.Branding;

/// <summary>A brand is shown to strangers who scan a code, so it must not look like this service.</summary>
public static class BrandName
{
    /// <summary>Our name on public pages.</summary>
    public const string Platform = "QR Manager";

    // Compared without case, spaces, accents and look-alike characters.
    private static readonly string[] Ours = ["qrmanager", "antonyqr", "antonysoft"];
    // Common look-alikes: digits, then Cyrillic and Greek letters that are drawn like Latin ones.
    private const string LookAlikes = "013457@$\u0430\u0435\u043E\u0440\u0441\u0443\u0445\u0456\u043C\u0442\u043D\u03BF\u03B1\u03BD\u03C4\u0131";
    private const string Plain = "oieastasaeopcyximtnoavti";

    public static string Checked(string? value)
    {
        var name = value?.Trim() ?? "";
        if (name.Length is 0 or > 80) throw new AppException("Enter a brand name of 80 characters or fewer.");
        // Direction marks can make a name read differently from what was typed. Joiners stay: Indian scripts need them.
        if (name.Any(c => char.IsControl(c) || c is '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069')))
            throw new AppException("The brand name contains characters that can't be shown.");
        var skeleton = Skeleton(name);
        if (Ours.Any(skeleton.Contains)) throw new AppException("This name belongs to our service. Use the name of your own business.");
        return name;
    }

    private static string Skeleton(string name)
    {
        var result = new StringBuilder(name.Length);
        foreach (var c in name.Normalize(NormalizationForm.FormKD).ToLowerInvariant())
        {
            var at = LookAlikes.IndexOf(c);
            if (at >= 0) result.Append(Plain[at]);
            else if (char.IsLetterOrDigit(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) result.Append(c);
        }
        return result.ToString();
    }
}
