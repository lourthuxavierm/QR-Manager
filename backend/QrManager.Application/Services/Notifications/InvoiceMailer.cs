using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Notifications;

/// <summary>
/// Emails about invoices that the platform team makes. The invoice is already saved, so a mail failure is logged and counted, never
/// thrown. Call it in the platform scope and outside a transaction.
/// </summary>
public interface IInvoiceMailer
{
    /// <summary>Returns how many people got the email.</summary>
    Task<int> InvoiceIssuedAsync(Organization organization, InvoiceDto invoice, CancellationToken ct = default);
    Task<int> InvoiceCancelledAsync(Organization organization, string invoiceNumber, CancellationToken ct = default);
}

public sealed class InvoiceMailer(IRepository<OrganizationMembership> memberships, IRepository<User> users, IAccessService access, IEmailSender email, IOptions<AppOptions> options,
    ILogger<InvoiceMailer> logger) : IInvoiceMailer
{
    public Task<int> InvoiceIssuedAsync(Organization organization, InvoiceDto invoice, CancellationToken ct = default) =>
        SendAsync(organization, $"invoice {invoice.Number} for {Reminders.Money(invoice.Total, invoice.Currency)}",
            $"Here is your invoice for {Reminders.OneLine(invoice.Description)}.\n\nInvoice: {invoice.Number}\nAmount: {Reminders.Money(invoice.Total, invoice.Currency)}"
            + (invoice.DueDate is { } due ? $"\nDue: {Reminders.Date(due)}" : "")
            + "\n\nThe plan starts when the invoice is paid. The Billing page shows how to pay. If you don't want the plan, cancel the invoice there.", ct);

    public Task<int> InvoiceCancelledAsync(Organization organization, string invoiceNumber, CancellationToken ct = default) =>
        SendAsync(organization, $"invoice {invoiceNumber} was cancelled", $"We cancelled invoice {invoiceNumber}. Don't pay it. If you have paid already, contact us.", ct);

    /// <summary>The owner and the members who manage billing for the whole organization, as for reminders.</summary>
    private async Task<int> SendAsync(Organization organization, string subject, string text, CancellationToken ct)
    {
        var organizationId = organization.Id;
        var members = await memberships.Query().Where(m => m.OrganizationId == organizationId && m.MembershipStatus == MembershipStatus.Active).Select(m => m.UserId).ToListSafeAsync(ct);
        var people = await users.Query().Where(u => members.Contains(u.Id)).OrderBy(u => u.Id).ToListSafeAsync(ct);
        var sent = 0;
        // Someone waits for the answer, so a slow mail server doesn't get long.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        foreach (var user in people)
        {
            if (!(await access.LoadUserAsync(user.Id, organizationId, ct)).Covers("billing.manage", null)) continue;
            try
            {
                await email.SendAsync(user.Email, $"{Reminders.OneLine(organization.Name, 80)}: {subject}",
                    $"Hello {Reminders.OneLine(user.DisplayName)},\n\nOrganization: {Reminders.OneLine(organization.Name)}\n\n{text}\n\n{options.Value.WebBaseUrl.TrimEnd('/')}/billing\n\n"
                    + "You get this email because you manage billing for this organization.", timeout.Token);
                sent++;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "An invoice email for organization {OrganizationId} could not be sent to user {UserId}.", organizationId, user.Id);
            }
        }
        return sent;
    }
}
