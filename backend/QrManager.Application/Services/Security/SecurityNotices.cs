using Microsoft.Extensions.Logging;
using QrManager.Application.Common.Interfaces;
using QrManager.Domain.Entities;

namespace QrManager.Application.Services.Security;

public interface ISecurityNotices
{
    /// <summary>
    /// Tells a person by email that the protection of their account changed. The change is already saved, and the answer may
    /// hold codes that are shown only once, so a mail failure is logged and doesn't fail the request.
    /// </summary>
    Task SendAsync(User user, string subject, string whatHappened, CancellationToken ct = default);

    Task GoogleLinkedAsync(User user, CancellationToken ct = default) =>
        SendAsync(user, "Google sign-in was added", "A Google account was linked to your Antony QR Manager account. It can be used to sign in from now on.", ct);
}

public sealed class SecurityNotices(IEmailSender email, ILogger<SecurityNotices> logger) : ISecurityNotices
{
    public async Task SendAsync(User user, string subject, string whatHappened, CancellationToken ct = default)
    {
        try
        {
            await email.SendAsync(user.Email, subject,
                $"Hello {user.DisplayName},\n\n{whatHappened}\n\nIf this wasn't you, change your password at once and check who can read your email.", ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "A security notice could not be sent to user {UserId}", user.Id);
        }
    }
}
