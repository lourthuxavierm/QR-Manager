using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Billing;

public enum OnlinePaymentState
{
    /// <summary>The customer can pay the order now.</summary>
    Open,
    /// <summary>The customer has paid, and the gateway has not confirmed it yet.</summary>
    Processing,
    /// <summary>The invoice is paid and the plan is active.</summary>
    Paid,
    /// <summary>Money arrived but could not be used for the invoice. The platform team decides about a refund.</summary>
    Review,
}

/// <param name="AmountMinor">In paise, for the payment window. The gateway charges the amount of the order, not this one.</param>
public sealed record PaymentSessionDto(OnlinePaymentState State, string? PublicKey = null, string? OrderId = null, long? AmountMinor = null, string? Currency = null, string? InvoiceNumber = null);
public sealed record ConfirmOnlinePaymentRequest(string OrderId, string PaymentId, string Signature);
public sealed record OnlinePaymentResultDto(OnlinePaymentState State);
public sealed record ReceivedPaymentDto(long PaymentId, string OrganizationName, string? InvoiceNumber, string Gateway, string? Reference, string? OrderReference, decimal Amount, string Currency,
    PaymentStatus Status, decimal RefundedAmount, DateTime? PaidAt, PaymentReviewReason? ReviewReason, bool NeedsReview);

public interface IOnlinePaymentService
{
    /// <summary>Opens a gateway order for the amount of an unpaid invoice, or reuses the open one.</summary>
    Task<PaymentSessionDto> StartAsync(long organizationId, long invoiceId, CancellationToken ct = default);
    /// <summary>The browser's answer after a payment. The plan starts only when the gateway confirms that it collected the money.</summary>
    Task<OnlinePaymentResultDto> ConfirmAsync(long organizationId, long invoiceId, ConfirmOnlinePaymentRequest request, CancellationToken ct = default);
    /// <summary>A webhook call. Safe to repeat and in any order. Throws only when the gateway should send it again or the signature is wrong.</summary>
    Task HandleWebhookAsync(string gatewayName, byte[] body, Func<string, string?> header, CancellationToken ct = default);
    /// <summary>Asks the gateway about one unpaid order, in case its webhook was lost.</summary>
    Task RefreshAsync(long paymentId, CancellationToken ct = default);
    /// <summary>Platform team: payments that need a review, then the latest received ones.</summary>
    Task<IReadOnlyList<ReceivedPaymentDto>> ListReceivedAsync(CancellationToken ct = default);
    Task CloseReviewAsync(long paymentId, string note, CancellationToken ct = default);
}

/// <summary>
/// Pays invoices through the gateway (ADR-0007). The browser, webhooks, "Pay now" and the daily check all end in
/// <see cref="ApplyAsync"/>, which brings the stored payment to the state the gateway reports, under the billing lock.
/// Reads before that lock are projections: a tracked entity would still show its old values afterwards.
/// </summary>
public sealed class OnlinePaymentService(IPaymentGateway gateway, IPlanActivator activator, IRepository<Invoice> invoices, IRepository<PaymentTransaction> payments, IRepository<PaymentGatewayEvent> events,
    IRepository<Organization> organizations, IUnitOfWork unitOfWork, ITenantScope tenantScope, IAuditLogService audit, TimeProvider clock, ILogger<OnlinePaymentService> logger) : IOnlinePaymentService
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<PaymentSessionDto> StartAsync(long organizationId, long invoiceId, CancellationToken ct = default)
    {
        var invoice = await invoices.Query().Where(i => i.OrganizationId == organizationId && i.Id == invoiceId)
            .Select(i => new { i.InvoiceNumber, i.InvoiceStatus, i.TotalAmount, i.CurrencyCode, i.AccessUntil }).FirstOrDefaultSafeAsync(ct) ?? throw new NotFoundException("Invoice not found.");
        if (!gateway.IsConfigured || !gateway.Supports(invoice.CurrencyCode)) throw new AppException("Online payment isn't set up. Follow the payment instructions on the invoice.");
        if (!IsUnpaid(invoice.InvoiceStatus)) throw new ConflictException("This invoice is already paid or cancelled.");
        if (invoice.AccessUntil <= Now) throw new ConflictException("The agreed end date of this invoice has passed. Contact us for a new one.");
        if (await payments.Query().AnySafeAsync(p => p.OrganizationId == organizationId && p.InvoiceId == invoiceId && p.ReviewReason != null && p.ReviewedAt == null, ct))
            throw new ConflictException("We received a payment for this invoice and are checking it. Don't pay again.");
        PaymentSessionDto Session(string orderRef) => new(OnlinePaymentState.Open, gateway.PublicKey, orderRef, decimal.ToInt64(invoice.TotalAmount * 100), invoice.CurrencyCode, invoice.InvoiceNumber);

        var name = gateway.Name;
        var open = await OpenOrders(organizationId, invoiceId, name).Select(p => new { p.Id, p.GatewayOrderRef }).FirstOrDefaultSafeAsync(ct);
        // The gateway may already have the money when the browser was closed and the webhook is late. Never ask for it twice.
        if (open is not null && await gateway.ListPaymentsAsync(open.GatewayOrderRef!, ct) is { } made)
        {
            if (made.FirstOrDefault(p => p.IsCaptured && p.RefundedAmount < p.Amount) is { } paid) return new(await SettleAsync(organizationId, open.Id, paid, ct));
            if (made.Any(p => p.IsAuthorized)) return new(OnlinePaymentState.Processing);
            await unitOfWork.InTransactionAsync(async () =>
            {
                (await payments.Query().FirstOrDefaultSafeAsync(p => p.Id == open.Id, ct))?.Touch(Now);
                return await unitOfWork.SaveChangesAsync(ct);
            }, PlanActivator.LockKey(organizationId), ct);
            return Session(open.GatewayOrderRef!);
        }

        // Created before the lock, so a slow gateway holds no transaction. An order nobody was given can't be paid.
        var created = await gateway.CreateOrderAsync(invoice.TotalAmount, invoice.CurrencyCode, $"inv{invoiceId}-{Guid.NewGuid():N}"[..Math.Min(40, 36 + invoiceId.ToString().Length)], invoice.InvoiceNumber, ct);
        var lastKnown = open?.Id ?? 0;
        return Session(await unitOfWork.InTransactionAsync(async () =>
        {
            var current = await invoices.Query().FirstOrDefaultSafeAsync(i => i.OrganizationId == organizationId && i.Id == invoiceId, ct);
            if (current is null || !IsUnpaid(current.InvoiceStatus)) throw new ConflictException("This invoice is already paid or cancelled.");
            // Two people pressed "Pay now": both get the first order, so the invoice can't be paid twice.
            if (await OpenOrders(organizationId, invoiceId, name).Where(p => p.Id > lastKnown).Select(p => p.GatewayOrderRef).FirstOrDefaultSafeAsync(ct) is { } first) return first;
            await payments.AddAsync(PaymentTransaction.Open(current, name, Now, created), ct);
            await audit.RecordAsync(organizationId, "billing.payment_started", "invoice", invoiceId, newValues: new { current.InvoiceNumber, gateway = name }, ct: ct);
            await unitOfWork.SaveChangesAsync(ct);
            return created;
        }, PlanActivator.LockKey(organizationId), ct));
    }

    public async Task<OnlinePaymentResultDto> ConfirmAsync(long organizationId, long invoiceId, ConfirmOnlinePaymentRequest request, CancellationToken ct = default)
    {
        var name = gateway.Name;
        var order = await payments.Query().Where(p => p.OrganizationId == organizationId && p.InvoiceId == invoiceId && p.GatewayName == name && p.GatewayOrderRef == request.OrderId)
            .Select(p => new { p.Id, p.GatewayOrderRef }).FirstOrDefaultSafeAsync(ct) ?? throw new NotFoundException("Payment not found.");
        if (!gateway.IsConfigured || !gateway.VerifyCheckout(order.GatewayOrderRef!, request.PaymentId, request.Signature))
            throw new AppException("We couldn't verify this payment. If money left your account, contact us with the payment ID.");
        try
        {
            // The signature carries no amount and no status, so ask the gateway for both.
            var payment = (await gateway.ListPaymentsAsync(order.GatewayOrderRef!, ct))?.FirstOrDefault(p => p.PaymentRef == request.PaymentId);
            return new(payment is { IsCaptured: true } ? await SettleAsync(organizationId, order.Id, payment, ct) : OnlinePaymentState.Processing);
        }
        catch (PaymentGatewayException)
        {
            return new(OnlinePaymentState.Processing); // the webhook finishes it
        }
    }

    public async Task HandleWebhookAsync(string gatewayName, byte[] body, Func<string, string?> header, CancellationToken ct = default)
    {
        if (!gateway.IsConfigured || !string.Equals(gatewayName, gateway.Name, StringComparison.OrdinalIgnoreCase)) throw new NotFoundException("Unknown payment gateway.");
        var received = gateway.ReadEvent(body, header) ?? throw new AppException("The signature is not valid.");
        if (received is not { Kind: not GatewayEventKind.Other, Payment: { } payment }) return;

        using var _ = tenantScope.EnterPlatform();
        var (name, orderRef, paymentRef) = (gateway.Name, payment.OrderRef, payment.PaymentRef);
        var row = await payments.Query().Where(p => p.GatewayName == name && ((orderRef != null && p.GatewayOrderRef == orderRef) || p.GatewayPaymentRef == paymentRef))
            .OrderBy(p => p.Id).Select(p => new { p.Id, p.OrganizationId }).FirstOrDefaultSafeAsync(ct);
        if (row is null)
        {
            // Another product may use the same gateway account.
            logger.LogWarning("Payment event {Type} {Event} is for an order that is not ours: {Order}", received.Type, received.EventRef, orderRef);
            return;
        }
        await unitOfWork.InTransactionAsync(async () =>
        {
            var eventRef = received.EventRef;
            if (await events.Query().AnySafeAsync(e => e.GatewayName == name && e.EventRef == eventRef, ct)) return false;
            await events.AddAsync(PaymentGatewayEvent.Create(name, eventRef, received.Type, Now), ct);
            if (received.Kind == GatewayEventKind.PaymentFailed) await RecordFailureAsync(row.Id, payment, ct);
            else await ApplyAsync(row.Id, payment, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return true;
        }, PlanActivator.LockKey(row.OrganizationId), ct);
    }

    public async Task RefreshAsync(long paymentId, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var row = await payments.Query().Where(p => p.Id == paymentId).Select(p => new { p.OrganizationId, p.GatewayOrderRef }).FirstOrDefaultSafeAsync(ct);
        if (row?.GatewayOrderRef is not { } orderRef || await gateway.ListPaymentsAsync(orderRef, ct) is not { } made) return;
        foreach (var payment in made.Where(p => p.IsCaptured)) await SettleAsync(row.OrganizationId, paymentId, payment, ct);
    }

    public async Task<IReadOnlyList<ReceivedPaymentDto>> ListReceivedAsync(CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var flagged = await payments.Query().Where(p => p.ReviewReason != null && p.ReviewedAt == null).OrderBy(p => p.Id).Take(500).ToListSafeAsync(ct);
        var latest = await payments.Query().Where(p => p.PaidAt != null).OrderByDescending(p => p.PaidAt).Take(200).ToListSafeAsync(ct);
        List<PaymentTransaction> all = [.. flagged, .. latest.Where(p => !IsInReview(p))];
        var orgIds = all.Select(p => p.OrganizationId).Distinct().ToList();
        var invoiceIds = all.Where(p => p.InvoiceId != null).Select(p => p.InvoiceId!.Value).Distinct().ToList();
        var names = (await organizations.Query().Where(o => orgIds.Contains(o.Id)).ToListSafeAsync(ct)).ToDictionary(o => o.Id, o => o.Name);
        var numbers = (await invoices.Query().Where(i => invoiceIds.Contains(i.Id)).ToListSafeAsync(ct)).ToDictionary(i => i.Id, i => i.InvoiceNumber);
        return [.. all.Select(p => new ReceivedPaymentDto(p.Id, names.GetValueOrDefault(p.OrganizationId, ""), numbers.GetValueOrDefault(p.InvoiceId ?? 0), p.GatewayName, p.GatewayPaymentRef, p.GatewayOrderRef,
            p.Amount, p.CurrencyCode, p.Status, p.RefundedAmount, p.PaidAt, p.ReviewReason, IsInReview(p)))];
    }

    public async Task CloseReviewAsync(long paymentId, string note, CancellationToken ct = default)
    {
        var text = string.IsNullOrWhiteSpace(note) || note.Trim().Length > 500 ? throw new AppException("Write what you did, in 500 characters or fewer.") : note.Trim();
        using var _ = tenantScope.EnterPlatform();
        var organizationId = await payments.Query().Where(p => p.Id == paymentId).Select(p => p.OrganizationId).FirstOrDefaultSafeAsync(ct);
        if (organizationId == 0) throw new NotFoundException("Payment not found.");
        await unitOfWork.InTransactionAsync(async () =>
        {
            var payment = await payments.Query().FirstOrDefaultSafeAsync(p => p.Id == paymentId, ct) ?? throw new NotFoundException("Payment not found.");
            payment.CloseReview(Now);
            await audit.RecordAsync(organizationId, "billing.payment_review_closed", "invoice", payment.InvoiceId, newValues: new { reference = payment.GatewayPaymentRef, note = text }, ct: ct);
            return await unitOfWork.SaveChangesAsync(ct);
        }, PlanActivator.LockKey(organizationId), ct);
    }

    private Task<OnlinePaymentState> SettleAsync(long organizationId, long rowId, GatewayPayment payment, CancellationToken ct) => unitOfWork.InTransactionAsync(async () =>
    {
        var state = await ApplyAsync(rowId, payment, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return state;
    }, PlanActivator.LockKey(organizationId), ct);

    /// <summary>
    /// Records a payment the gateway reports as collected, once, and starts the plan when it fits the unpaid invoice exactly.
    /// Then takes over the refunded total. A full refund of the payment that started a plan takes back the time it paid for.
    /// </summary>
    private async Task<OnlinePaymentState> ApplyAsync(long rowId, GatewayPayment payment, CancellationToken ct)
    {
        // Authorized only, or returned to the customer without being collected.
        if (!payment.IsCaptured) return OnlinePaymentState.Processing;
        var order = await payments.Query().FirstOrDefaultSafeAsync(p => p.Id == rowId, ct) ?? throw new NotFoundException("Payment not found.");
        var (name, reference) = (order.GatewayName, payment.PaymentRef);
        var invoice = await invoices.Query().FirstOrDefaultSafeAsync(i => i.Id == order.InvoiceId, ct) ?? throw new NotFoundException("Invoice not found.");
        var entry = await payments.Query().FirstOrDefaultSafeAsync(p => p.GatewayName == name && p.GatewayPaymentRef == reference, ct);
        var startedPlan = entry is { ReviewReason: null };
        if (entry is null)
        {
            entry = order;
            if (order.GatewayPaymentRef is not null)
            {
                // A second payment on the same order.
                entry = PaymentTransaction.Open(invoice, name, Now);
                await payments.AddAsync(entry, ct);
            }
            entry.Receive(reference, payment.Amount, payment.Currency, Now);
            await unitOfWork.SaveChangesAsync(ct);

            // The money came after the agreed period was over: there is nothing to start, so it has to go back.
            if (invoice.HasLapsed(Now)) invoice.Void();
            PaymentReviewReason? problem = (payment.Amount, payment.Currency) != (invoice.TotalAmount, invoice.CurrencyCode) ? PaymentReviewReason.AmountMismatch
                : invoice.InvoiceStatus == InvoiceStatus.Paid ? PaymentReviewReason.InvoicePaid
                : !IsUnpaid(invoice.InvoiceStatus) ? PaymentReviewReason.InvoiceVoid : null;
            // Already refunded in full: the event order was reversed, and there is nothing left to use or to return.
            if (payment.RefundedAmount < payment.Amount)
            {
                if (problem is { } reason)
                {
                    entry.FlagForReview(reason);
                    logger.LogWarning("Payment {Payment} of organization {Organization} needs a review: {Reason}", entry.Id, entry.OrganizationId, reason);
                    await audit.RecordAsync(entry.OrganizationId, "billing.payment_needs_review", "invoice", invoice.Id,
                        newValues: new { invoice.InvoiceNumber, reference, reason = reason.ToString(), payment.Amount, payment.Currency }, ct: ct);
                }
                else
                {
                    await activator.ActivateAsync(entry, invoice, ct);
                    startedPlan = true;
                }
            }
        }
        if (entry.RecordRefund(payment.RefundedAmount, Now))
        {
            await audit.RecordAsync(entry.OrganizationId, "billing.payment_refunded", "invoice", invoice.Id,
                newValues: new { invoice.InvoiceNumber, reference, entry.RefundedAmount, entry.Amount, currency = entry.CurrencyCode }, ct: ct);
            if (startedPlan && entry.Status == PaymentStatus.Refunded) await activator.TakeBackAsync(entry, invoice, ct);
        }
        return entry.ReviewReason is null && entry.Status is PaymentStatus.Succeeded or PaymentStatus.PartiallyRefunded ? OnlinePaymentState.Paid : OnlinePaymentState.Review;
    }

    private async Task RecordFailureAsync(long rowId, GatewayPayment payment, CancellationToken ct)
    {
        // The order stays open: the customer can try again. A failure that arrives after the success says nothing new.
        if (await payments.Query().FirstOrDefaultSafeAsync(p => p.Id == rowId, ct) is not { Status: PaymentStatus.Pending } order) return;
        order.Touch(Now);
        await audit.RecordAsync(order.OrganizationId, "billing.payment_failed", "invoice", order.InvoiceId, newValues: new { reference = payment.PaymentRef, gateway = order.GatewayName, reason = payment.ErrorCode }, ct: ct);
    }

    private IQueryable<PaymentTransaction> OpenOrders(long organizationId, long invoiceId, string name) => payments.Query()
        .Where(p => p.OrganizationId == organizationId && p.InvoiceId == invoiceId && p.GatewayName == name && p.GatewayOrderRef != null && p.Status == PaymentStatus.Pending).OrderByDescending(p => p.Id);

    private static bool IsUnpaid(InvoiceStatus status) => status is InvoiceStatus.Issued or InvoiceStatus.Overdue;
    private static bool IsInReview(PaymentTransaction p) => p.ReviewReason is not null && p.ReviewedAt is null;
}

/// <summary>Finds payments whose webhook never arrived. Looks at orders used in the last week, also of cancelled invoices.</summary>
public sealed class OnlinePaymentTask(IPaymentGateway gateway, IRepository<PaymentTransaction> payments, IServiceScopeFactory scopes, TimeProvider clock, ILogger<OnlinePaymentTask> logger) : IDailyTask
{
    public string Name => "online payments";

    public async Task RunAsync(CancellationToken ct = default)
    {
        if (!gateway.IsConfigured) return;
        var (name, since) = (gateway.Name, clock.GetUtcNow().UtcDateTime.AddDays(-7));
        var ids = await payments.Query().Where(p => p.GatewayName == name && p.GatewayOrderRef != null && p.GatewayPaymentRef == null && p.UpdatedAt >= since)
            .OrderByDescending(p => p.UpdatedAt).Select(p => p.Id).Take(500).ToListSafeAsync(ct);
        foreach (var id in ids)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IOnlinePaymentService>().RefreshAsync(id, ct);
            }
            catch (PaymentGatewayException)
            {
                logger.LogWarning("The daily payment check stopped: the gateway can't be reached.");
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "The daily payment check failed for payment {Payment}", id);
            }
        }
    }
}
