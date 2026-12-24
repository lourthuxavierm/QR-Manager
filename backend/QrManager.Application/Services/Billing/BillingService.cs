using Microsoft.Extensions.Options;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Billing;

public sealed record PlanDto(string Code, string Name, string? Description, decimal MonthlyPrice, decimal AnnualPrice, string Currency, bool SelfService, IReadOnlyList<EntitlementDto> Entitlements);
public sealed record SubscriptionDto(string PlanCode, string PlanName, SubscriptionStatus Status, BillingCycle? BillingCycle, DateTime? CurrentPeriodEnd, bool CancelsAtPeriodEnd,
    DateTime? AccessEndsAt, int DynamicCodesUsed, IReadOnlyList<EntitlementDto> Entitlements);
public sealed record InvoiceDto(long Id, string Number, DateOnly Date, DateOnly? DueDate, string Description, decimal Subtotal, decimal TaxAmount, decimal Total, string Currency, InvoiceStatus Status, string? PaymentInstructions,
    bool CanPayOnline = false, bool PaymentInReview = false, decimal RefundedAmount = 0);
public sealed record CheckoutRequest(string PlanCode, BillingCycle BillingCycle);
public sealed record PendingPaymentDto(long PaymentId, long OrganizationId, string OrganizationName, string InvoiceNumber, string PlanName, BillingCycle? BillingCycle, decimal Amount, string Currency, DateTime CreatedAt, string? OnlineGateway = null);

public interface IBillingService
{
    Task<IReadOnlyList<PlanDto>> ListPlansAsync(CancellationToken ct = default);
    Task<SubscriptionDto> GetSubscriptionAsync(long organizationId, CancellationToken ct = default);
    /// <summary>Issues an invoice for a plan. The plan changes only when the payment is confirmed.</summary>
    Task<InvoiceDto> CheckoutAsync(long organizationId, CheckoutRequest request, CancellationToken ct = default);
    Task CancelAsync(long organizationId, CancellationToken ct = default);
    Task<IReadOnlyList<InvoiceDto>> ListInvoicesAsync(long organizationId, CancellationToken ct = default);
    Task VoidInvoiceAsync(long organizationId, long invoiceId, CancellationToken ct = default);
    Task<IReadOnlyList<PendingPaymentDto>> ListPendingPaymentsAsync(CancellationToken ct = default);
    /// <summary>A payment the platform team received outside the gateway. Works with and without a gateway.</summary>
    Task ConfirmPaymentAsync(long paymentId, string reference, CancellationToken ct = default);
    /// <summary>Daily maintenance: past due, expired and cancelled statuses, and overdue invoices. Returns the number of changes.</summary>
    Task<int> AgeSubscriptionsAsync(CancellationToken ct = default);
}

/// <summary>
/// Plans, invoices and payments confirmed by the platform team. Online payments are in <see cref="OnlinePaymentService"/>;
/// both start the plan through <see cref="IPlanActivator"/> (ADR-0005, ADR-0007).
/// </summary>
public sealed class BillingService(IRepository<SubscriptionPlan> plans, IRepository<PlanEntitlement> planEntitlements, IRepository<Subscription> subscriptions,
    IRepository<Invoice> invoices, IRepository<InvoiceLine> lines, IRepository<PaymentTransaction> payments, IRepository<Organization> organizations, IRepository<QrCode> codes,
    IEntitlementService entitlements, IPlanActivator activator, IPaymentGateway gateway, IUnitOfWork unitOfWork, ITenantScope tenantScope, IAuditLogService audit, IOptions<AppOptions> options, TimeProvider clock) : IBillingService
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<PlanDto>> ListPlansAsync(CancellationToken ct = default)
    {
        var all = await plans.Query().Where(p => p.IsPublic && p.RecordStatus == RecordStatus.Active).OrderBy(p => p.Id).ToListSafeAsync(ct);
        var features = await planEntitlements.Query().ToListSafeAsync(ct);
        return [.. all.Select(p => new PlanDto(p.PlanCode, p.PlanName, p.Description, p.MonthlyPrice, p.AnnualPrice, p.CurrencyCode, p.IsSelfService,
            [.. features.Where(f => f.PlanId == p.Id).Select(f => new EntitlementDto(f.FeatureCode, f.IsEnabled, f.LimitValue))]))];
    }

    public async Task<SubscriptionDto> GetSubscriptionAsync(long organizationId, CancellationToken ct = default)
    {
        var access = await entitlements.GetAsync(organizationId, ct);
        var used = await codes.Query().Where(c => c.OrganizationId == organizationId && c.QrMode == QrMode.Dynamic && c.LifecycleStatus != QrLifecycleStatus.Archived).CountSafeAsync(ct);
        var s = access.Subscription;
        return new SubscriptionDto(access.Plan.PlanCode, access.Plan.PlanName, s?.Status ?? SubscriptionStatus.Active, s?.BillingCycle, s?.CurrentPeriodEnd, s?.CancelledAt is not null,
            s?.CurrentPeriodEnd is { } end ? s.CancelledAt is null ? end.Add(Subscription.GracePeriod) : end : null, used, [.. access.Entitlements.Values]);
    }

    public async Task<InvoiceDto> CheckoutAsync(long organizationId, CheckoutRequest request, CancellationToken ct = default)
    {
        var plan = await plans.Query().FirstOrDefaultSafeAsync(p => p.PlanCode == request.PlanCode, ct);
        if (plan is null || !plan.IsSelfService) throw new AppException("This plan can't be bought online. Contact us.");
        var tax = options.Value.InvoiceTaxRatePercent;
        var invoice = await unitOfWork.InTransactionAsync(async () =>
        {
            if (await invoices.Query().AnySafeAsync(i => i.OrganizationId == organizationId && (i.InvoiceStatus == InvoiceStatus.Issued || i.InvoiceStatus == InvoiceStatus.Overdue), ct))
                throw new ConflictException("You already have an unpaid invoice. Pay or cancel it first.");
            var today = DateOnly.FromDateTime(Now);
            var count = await invoices.Query().Where(i => i.OrganizationId == organizationId).CountSafeAsync(ct);
            var created = Invoice.IssueForPlan(organizationId, plan, request.BillingCycle, $"QRM-{organizationId}-{count + 1:0000}", tax, today);
            await invoices.AddAsync(created, ct);
            await unitOfWork.SaveChangesAsync(ct);
            await lines.AddAsync(InvoiceLine.Create(created, Describe(plan, request.BillingCycle), tax), ct);
            await payments.AddAsync(PaymentTransaction.Open(created, PaymentTransaction.ManualGateway, Now), ct);
            await audit.RecordAsync(organizationId, "billing.invoice_issued", "invoice", created.Id, newValues: new { created.InvoiceNumber, plan.PlanCode, created.TotalAmount }, ct: ct);
            await unitOfWork.SaveChangesAsync(ct);
            return created;
        }, PlanActivator.LockKey(organizationId), ct);
        return Map(invoice, plan);
    }

    public async Task CancelAsync(long organizationId, CancellationToken ct = default)
    {
        var current = (await entitlements.GetAsync(organizationId, ct)).Subscription ?? throw new AppException("There is no paid subscription to cancel.");
        current.CancelAtPeriodEnd(Now);
        await audit.RecordAsync(organizationId, "billing.subscription_cancelled", "subscription", current.Id, newValues: new { accessUntil = current.CurrentPeriodEnd }, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<InvoiceDto>> ListInvoicesAsync(long organizationId, CancellationToken ct = default)
    {
        var all = await invoices.Query().Where(i => i.OrganizationId == organizationId).OrderByDescending(i => i.Id).Take(200).ToListSafeAsync(ct);
        var catalogue = (await plans.Query().ToListSafeAsync(ct)).ToDictionary(p => p.Id);
        var notable = await payments.Query().Where(p => p.OrganizationId == organizationId && (p.RefundedAmount > 0 || (p.ReviewReason != null && p.ReviewedAt == null))).ToListSafeAsync(ct);
        return [.. all.Select(i => Map(i, i.PlanId is { } id ? catalogue.GetValueOrDefault(id) : null) with
        {
            PaymentInReview = notable.Any(p => p.InvoiceId == i.Id && p.ReviewReason is not null && p.ReviewedAt is null),
            RefundedAmount = notable.Where(p => p.InvoiceId == i.Id).Sum(p => p.RefundedAmount),
        })];
    }

    public async Task VoidInvoiceAsync(long organizationId, long invoiceId, CancellationToken ct = default)
    {
        await unitOfWork.InTransactionAsync(async () =>
        {
            var invoice = await invoices.Query().FirstOrDefaultSafeAsync(i => i.OrganizationId == organizationId && i.Id == invoiceId, ct) ?? throw new NotFoundException("Invoice not found.");
            invoice.Void();
            foreach (var payment in await payments.Query().Where(p => p.OrganizationId == organizationId && p.InvoiceId == invoiceId && p.Status == PaymentStatus.Pending).ToListSafeAsync(ct)) payment.Fail(Now);
            await audit.RecordAsync(organizationId, "billing.invoice_voided", "invoice", invoiceId, ct: ct);
            return await unitOfWork.SaveChangesAsync(ct);
        }, PlanActivator.LockKey(organizationId), ct);
    }

    public async Task<IReadOnlyList<PendingPaymentDto>> ListPendingPaymentsAsync(CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        // One manual row per unpaid invoice. An online order is a second row for the same money, so it only adds a hint.
        var open = await payments.Query().Where(p => p.Status == PaymentStatus.Pending && p.GatewayName == PaymentTransaction.ManualGateway).OrderBy(p => p.Id).Take(500).ToListSafeAsync(ct);
        var orgIds = open.Select(p => p.OrganizationId).Distinct().ToList();
        var invoiceIds = open.Where(p => p.InvoiceId != null).Select(p => p.InvoiceId!.Value).ToList();
        var names = (await organizations.Query().Where(o => orgIds.Contains(o.Id)).ToListSafeAsync(ct)).ToDictionary(o => o.Id, o => o.Name);
        var bills = (await invoices.Query().Where(i => invoiceIds.Contains(i.Id)).ToListSafeAsync(ct)).ToDictionary(i => i.Id);
        var online = (await payments.Query().Where(p => p.Status == PaymentStatus.Pending && p.GatewayOrderRef != null).OrderBy(p => p.Id)
            .Select(p => new { p.InvoiceId, p.GatewayName }).ToListSafeAsync(ct)).ToLookup(p => p.InvoiceId, p => p.GatewayName);
        var catalogue = (await plans.Query().ToListSafeAsync(ct)).ToDictionary(p => p.Id, p => p.PlanName);
        return [.. open.Where(p => p.InvoiceId is { } i && bills.ContainsKey(i)).Select(p =>
        {
            var bill = bills[p.InvoiceId!.Value];
            return new PendingPaymentDto(p.Id, p.OrganizationId, names.GetValueOrDefault(p.OrganizationId, ""), bill.InvoiceNumber, catalogue.GetValueOrDefault(bill.PlanId ?? 0, ""), bill.BillingCycle, p.Amount, p.CurrencyCode, p.CreatedAt, online[p.InvoiceId].LastOrDefault());
        })];
    }

    public async Task ConfirmPaymentAsync(long paymentId, string reference, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        // Only the organization is read here: the payment itself is loaded under the lock, so a double confirmation is refused.
        var organizationId = await payments.Query().Where(p => p.Id == paymentId && p.GatewayName == PaymentTransaction.ManualGateway).Select(p => p.OrganizationId).FirstOrDefaultSafeAsync(ct);
        if (organizationId == 0) throw new NotFoundException("Payment not found.");
        await unitOfWork.InTransactionAsync(async () =>
        {
            var payment = await payments.Query().FirstOrDefaultSafeAsync(p => p.Id == paymentId, ct) ?? throw new NotFoundException("Payment not found.");
            var invoice = await invoices.Query().FirstOrDefaultSafeAsync(i => i.Id == payment.InvoiceId, ct) ?? throw new AppException("This payment has no plan invoice.");
            payment.Succeed(reference, Now);
            await activator.ActivateAsync(payment, invoice, ct);
            return await unitOfWork.SaveChangesAsync(ct);
        }, PlanActivator.LockKey(organizationId), ct);
    }

    public async Task<int> AgeSubscriptionsAsync(CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var (now, today) = (Now, DateOnly.FromDateTime(Now));
        var due = await subscriptions.Query().Where(s => s.CurrentPeriodEnd != null && s.CurrentPeriodEnd <= now
            && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trialing || s.Status == SubscriptionStatus.PastDue)).ToListSafeAsync(ct);
        var changed = due.Count(s => s.Age(now));
        var late = await invoices.Query().Where(i => i.InvoiceStatus == InvoiceStatus.Issued && i.DueDate < today).ToListSafeAsync(ct);
        foreach (var invoice in late) invoice.MarkOverdue();
        await unitOfWork.SaveChangesAsync(ct);
        return changed + late.Count;
    }

    private InvoiceDto Map(Invoice i, SubscriptionPlan? plan) => new(i.Id, i.InvoiceNumber, i.InvoiceDate, i.DueDate, plan is null ? "" : Describe(plan, i.BillingCycle ?? BillingCycle.Monthly),
        i.Subtotal, i.TaxAmount, i.TotalAmount, i.CurrencyCode, i.InvoiceStatus, i.InvoiceStatus is InvoiceStatus.Issued or InvoiceStatus.Overdue ? options.Value.PaymentInstructions : null,
        gateway.IsConfigured && gateway.Supports(i.CurrencyCode) && i.InvoiceStatus is InvoiceStatus.Issued or InvoiceStatus.Overdue);

    private static string Describe(SubscriptionPlan plan, BillingCycle cycle) => $"Antony QR Manager {plan.PlanName}, {(cycle == BillingCycle.Yearly ? "one year" : "one month")}";
}
