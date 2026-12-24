using QrManager.Application.Common.Exceptions;

namespace QrManager.Application.Common.Models;

/// <summary>Uploaded logos: a base64 data URI whose bytes must be the image type it claims. SVG is refused because it can carry scripts.</summary>
public static class ImageDataUrl
{
    public const int MaxBytes = 150 * 1024;

    public static void Check(string value, bool allowWebP = false)
    {
        var bad = $"The logo must be a {(allowWebP ? "PNG, JPEG or WebP" : "PNG or JPEG")} image of 150 KB or less.";
        var comma = value.IndexOf(',');
        if (comma < 0 || value.Length > MaxBytes * 4 / 3 + 100) throw new AppException(bad);
        byte[] bytes;
        try { bytes = Convert.FromBase64String(value[(comma + 1)..]); }
        catch (FormatException) { throw new AppException(bad); }
        var ok = value[..comma] switch
        {
            "data:image/png;base64" => bytes.AsSpan().StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            "data:image/jpeg;base64" => bytes.AsSpan().StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }),
            "data:image/webp;base64" => allowWebP && bytes.Length > 12 && bytes.AsSpan().StartsWith("RIFF"u8) && bytes.AsSpan(8).StartsWith("WEBP"u8),
            _ => false,
        };
        if (!ok || bytes.Length > MaxBytes) throw new AppException(bad);
    }
}
