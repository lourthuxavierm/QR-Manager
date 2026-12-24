using System.Security.Cryptography;
using System.Text;

namespace QrManager.Application.Services.Security;

public static class SecureTokens
{
    // No 0/O, 1/l/I: short codes may be typed from a printed page.
    private const string ShortCodeAlphabet = "23456789abcdefghjkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ";

    /// <summary>A 256-bit random token that is safe in a URL.</summary>
    public static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>SHA-256 is enough for random 256-bit tokens (they can't be guessed); passwords use the password hasher.</summary>
    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public static bool Matches(string storedHash, string token) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(storedHash), Encoding.ASCII.GetBytes(Hash(token)));

    /// <summary>8 characters, about 46 bits: other customers' links can't practically be guessed.</summary>
    public static string NewShortCode() => RandomNumberGenerator.GetString(ShortCodeAlphabet, 8);
}
