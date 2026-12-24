using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using QrManager.Infrastructure.Services;

namespace QrManager.Tests;

public sealed class SecretProtectorTests
{
    private static AesSecretProtector Create(string key) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Encryption:Key"] = key }).Build());

    [Fact]
    public void Secrets_open_only_with_the_same_key_and_purpose()
    {
        var protector = Create(new string('a', 32));
        var stored = protector.Protect("JBSWY3DP", "totp");

        Assert.Equal("JBSWY3DP", protector.Unprotect(stored, "totp"));
        Assert.NotEqual(stored, protector.Protect("JBSWY3DP", "totp"));
        Assert.DoesNotContain("JBSWY3DP", stored);
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(stored, "webhook"));
        Assert.ThrowsAny<CryptographicException>(() => Create(new string('b', 32)).Unprotect(stored, "totp"));
        Assert.Throws<InvalidOperationException>(() => Create("short").Protect("x", "totp"));
    }
}
