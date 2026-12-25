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

    /// <summary>The payment that started or renewed a plan was refunded in full. Same lock as above. Printed codes keep working.</summary>
    Task TakeBackAsync(PaymentTransaction payment, Invoice invoice, CancellationToken ct = default);
}

/// <summary>The only place that activates a plan or takes paid time back, for payments confirmed by hand and for online payments.</summary>
public sealed class PlanActivator(IRepository<Subscription> subscriptions, IRepository<PaymentTransaction> payments, IRepository<Invoice> invoices, IUnitOfWork unitOfWork, IAuditLogService audit, TimeProvider clock) : IPlanActivator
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
        var samePlan = live is not null && live.PlanId == planId;
        if (invoice.AccessUntil is not null) invoice.StartAccess(samePlan && live!.CurrentPeriodEnd is { } paidUntil && paidUntil > now ? paidUntil : now);
        if (live is not null && samePlan)
        {
            if (invoice.AccessUntil is { } until) live.RenewUntil(until, now);
            else live.Renew(cycle, now);
            current = live;
        }
        else
        {
            live?.Replace(now);
            await unitOfWork.SaveChangesAsync(ct);
            current = invoice.AccessUntil is { } until ? Subscription.StartUntil(organizationId, planId, until, now) : Subscription.Start(organizationId, planId, cycle, now);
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

    public async Task TakeBackAsync(PaymentTransaction payment, Invoice invoice, CancellationToken ct = default)
    {
        if (invoice is not { SubscriptionId: { } subscriptionId, BillingCycle: { } cycle }) return;
        var (organizationId, paymentId, paidAt, now) = (invoice.OrganizationId, payment.Id, payment.PaidAt, clock.GetUtcNow().UtcDateTime);
        // A plan that was replaced meanwhile is already closed, and the new one was paid separately.
        var subscription = await subscriptions.Query().FirstOrDefaultSafeAsync(s => s.Id == subscriptionId && s.OrganizationId == organizationId, ct);
        if (subscription is null) return;
        var paidInvoices = await invoices.Query().Where(i => i.OrganizationId == organizationId && i.SubscriptionId == subscriptionId && i.InvoiceStatus == InvoiceStatus.Paid)
            .Select(i => (long?)i.Id).ToListSafeAsync(ct);
        // Only a later payment can cover the time that is running now.
        var othersPaid = await payments.Query().AnySafeAsync(p => p.OrganizationId == organizationId && paidInvoices.Contains(p.InvoiceId) && p.Id != paymentId
            && p.ReviewReason == null && p.PaidAt > paidAt && (p.Status == PaymentStatus.Succeeded || p.Status == PaymentStatus.PartiallyRefunded), ct);
        // An agreed end date that was paid for later stays as agreed, whatever happens to an earlier payment.
        if (cycle != BillingCycle.Custom && subscription.BillingCycle == BillingCycle.Custom && othersPaid) return;
        var changed = invoice is { AccessFrom: { } from, AccessUntil: { } until } ? subscription.TakeBackPeriod(from, until, now) : subscription.TakeBack(cycle, othersPaid, now);
        if (!changed) return;
        await audit.RecordAsync(organizationId, "billing.plan_shortened_by_refund", "subscription", subscription.Id,
            newValues: new { invoice.InvoiceNumber, accessUntil = subscription.CurrentPeriodEnd }, ct: ct);
    }
}
