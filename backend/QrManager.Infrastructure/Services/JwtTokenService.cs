using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using QrManager.Application.Common.Interfaces;
using QrManager.Domain.Entities;

namespace QrManager.Infrastructure.Services;

/// <summary>Short-lived access tokens: who the user is and which organization they work in. Permissions are read from the database.</summary>
public sealed class JwtTokenService(IConfiguration configuration, TimeProvider clock) : ITokenService
{
    public (string Token, DateTime ExpiresAt) CreateAccessToken(User user, long organizationId)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var expires = now.AddMinutes(configuration.GetValue("Jwt:ExpirationInMinutes", 15));
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity([new Claim("sub", user.Id.ToString()), new Claim("org_id", organizationId.ToString())]),
            Issuer = configuration["Jwt:Issuer"] ?? "qrmanager",
            Audience = configuration["Jwt:Audience"] ?? "qrmanager-web",
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            SigningCredentials = new SigningCredentials(SigningKey(configuration), SecurityAlgorithms.HmacSha256),
        });
        return (token, expires);
    }

    public static TokenValidationParameters ValidationParameters(IConfiguration configuration) => new()
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = SigningKey(configuration),
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ValidateIssuer = true,
        ValidIssuer = configuration["Jwt:Issuer"] ?? "qrmanager",
        ValidateAudience = true,
        ValidAudience = configuration["Jwt:Audience"] ?? "qrmanager-web",
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero,
        NameClaimType = "sub",
    };

    private static SymmetricSecurityKey SigningKey(IConfiguration configuration)
    {
        var secret = configuration["Jwt:Secret"];
        if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 32) throw new InvalidOperationException("Set Jwt__Secret to a random value of at least 32 characters.");
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
    }
}
