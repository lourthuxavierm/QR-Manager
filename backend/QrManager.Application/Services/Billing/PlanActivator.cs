using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Billing;

public interface IPlanActivator
{
    /// <summary>
    /// Starts or renews the plan of an unpaid invoice with a payment that has arrived. Call it inside a transaction that
    /// holds <see cref="PlanActivator.LockKey"/>, with entities loaded under that lock.
    /// </summary>
    Task ActivateAsync(PaymentTransaction payment, Invoice invoice, CancellationToken ct = default);
}

/// <summary>The only place that activates a plan, for payments confirmed by hand and for online payments.</summary>
public sealed class PlanActivator(IRepository<Subscription> subscriptions, IRepository<PaymentTransaction> payments, IUnitOfWork unitOfWork, IAuditLogService audit, TimeProvider clock) : IPlanActivator
{
    /// <summary>Invoices, payments and the plan of one organization change one at a time.</summary>
    public static string LockKey(long organizationId) => $"billing:{organizationId}";

    public async Task ActivateAsync(PaymentTransaction payment, Invoice invoice, CancellationToken ct = default)
    {
        if (invoice is not { PlanId: { } planId, BillingCycle: { } cycle }) throw new AppException("This payment has no plan invoice.");
        if (invoice.InvoiceStatus is not (InvoiceStatus.Issued or InvoiceStatus.Overdue)) throw new ConflictException("This invoice is already paid or cancelled.");
        var (organizationId, now) = (invoice.OrganizationId, clock.GetUtcNow().UtcDateTime);

        // Any row the database still counts as live must be closed first: one live subscription per organization.
        var live = await subscriptions.Query().Where(s => s.OrganizationId == organizationId && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trialing
            || s.Status == SubscriptionStatus.PastDue || s.Status == SubscriptionStatus.Paused)).FirstOrDefaultSafeAsync(ct);
        Subscription current;
        if (live is not null && live.PlanId == planId)
        {
            live.Renew(cycle, now);
            current = live;
        }
        else
        {
            live?.Replace(now);
            await unitOfWork.SaveChangesAsync(ct);
            current = Subscription.Start(organizationId, planId, cycle, now);
            await subscriptions.AddAsync(current, ct);
        }
        await unitOfWork.SaveChangesAsync(ct);
        invoice.MarkPaid(current.Id);

        // The other ways to pay this invoice are closed. Money that still arrives on them is flagged for a refund.
        var (paymentId, invoiceId) = (payment.Id, invoice.Id);
        foreach (var other in await payments.Query().Where(p => p.OrganizationId == organizationId && p.InvoiceId == invoiceId && p.Id != paymentId && p.Status == PaymentStatus.Pending).ToListSafeAsync(ct))
            other.Fail(now);
        await audit.RecordAsync(organizationId, "billing.payment_confirmed", "invoice", invoice.Id,
            newValues: new { invoice.InvoiceNumber, reference = payment.GatewayPaymentRef, gateway = payment.GatewayName }, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
    }
}
