using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using QrManager.Application.Common.Interfaces;

namespace QrManager.Infrastructure.Services;

/// <summary>AES-256-GCM with a key derived from <c>Encryption:Key</c>. Changing that key makes every stored secret unreadable.</summary>
public sealed class AesSecretProtector(IConfiguration configuration) : ISecretProtector
{
    private const string Version = "v1.";
    private const int NonceSize = 12;
    private const int TagSize = 16;

    public string Protect(string plainText, string purpose)
    {
        var plain = Encoding.UTF8.GetBytes(plainText);
        var output = new byte[NonceSize + TagSize + plain.Length];
        var nonce = output.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(Key(), TagSize);
        aes.Encrypt(nonce, plain, output.AsSpan(NonceSize + TagSize), output.AsSpan(NonceSize, TagSize), Encoding.UTF8.GetBytes(purpose));
        return Version + Convert.ToBase64String(output);
    }

    public string Unprotect(string protectedText, string purpose)
    {
        if (!protectedText.StartsWith(Version, StringComparison.Ordinal)) throw new CryptographicException("Unknown secret format.");
        var input = Convert.FromBase64String(protectedText[Version.Length..]);
        if (input.Length < NonceSize + TagSize) throw new CryptographicException("The secret is damaged.");
        var plain = new byte[input.Length - NonceSize - TagSize];
        using var aes = new AesGcm(Key(), TagSize);
        aes.Decrypt(input.AsSpan(0, NonceSize), input.AsSpan(NonceSize + TagSize), input.AsSpan(NonceSize, TagSize), plain, Encoding.UTF8.GetBytes(purpose));
        return Encoding.UTF8.GetString(plain);
    }

    private byte[] Key()
    {
        var secret = configuration["Encryption:Key"];
        if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 32) throw new InvalidOperationException("Set Encryption__Key to a random value of at least 32 characters.");
        return HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(secret), 32, info: "qrmanager-secrets"u8.ToArray());
    }
}
