using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Interfaces;

namespace QrManager.Infrastructure.Services;

/// <summary>Sends account emails through <c>PlatformEmail</c>. In Development without a host, writes them to the log instead.</summary>
public sealed class SmtpEmailSender(IConfiguration configuration, IHostEnvironment environment, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        var section = configuration.GetSection("PlatformEmail");
        if (section["Host"] is not { Length: > 0 } host)
        {
            if (!environment.IsDevelopment())
            {
                logger.LogError("PlatformEmail:Host is not set, so account emails can't be sent.");
                throw new AppException("Email isn't set up on this server yet. Contact support.");
            }
            // The body holds a working link: Development only.
            logger.LogWarning("Email not sent (no mail server). To: {To}\nSubject: {Subject}\n{Body}", to, subject, body);
            return;
        }

        using var client = new SmtpClient(host, section.GetValue("Port", 587)) { EnableSsl = section.GetValue("UseSsl", true) };
        if (section["Username"] is { Length: > 0 } user) client.Credentials = new NetworkCredential(user, section["Password"]);
        using var message = new MailMessage(new MailAddress(section["SenderEmail"] ?? "no-reply@qrmanager.local", section["SenderName"] ?? "Antony QR Manager"), new MailAddress(to))
        {
            // Names typed by people are part of some subjects: a line break would make the mail library refuse the message.
            Subject = string.Concat(subject.Select(c => char.IsControl(c) ? ' ' : c)),
            Body = body,
        };
        await client.SendMailAsync(message, ct);
    }
}
