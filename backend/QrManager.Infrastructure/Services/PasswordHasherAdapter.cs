using Microsoft.AspNetCore.Identity;
using QrManager.Application.Common.Interfaces;

namespace QrManager.Infrastructure.Services;

public sealed class PasswordHasherAdapter : IPasswordHasher
{
    private static readonly object User = new();
    private readonly PasswordHasher<object> _inner = new();

    public string HashPassword(string password) => _inner.HashPassword(User, password);

    public bool VerifyPassword(string hashedPassword, string providedPassword) =>
        _inner.VerifyHashedPassword(User, hashedPassword, providedPassword) != PasswordVerificationResult.Failed;
}
