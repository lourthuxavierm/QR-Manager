using QrManager.Domain.Common;
using QrManager.Domain.Enums;

namespace QrManager.Domain.Entities;

public sealed class SubscriptionPlan : Entity
{
    public const string FreeCode = "FREE";

    private SubscriptionPlan() { }

    public string PlanCode { get; private set; } = string.Empty;
    public string PlanName { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public decimal MonthlyPrice { get; private set; }
    public decimal AnnualPrice { get; private set; }
    public string CurrencyCode { get; private set; } = "INR";
    public bool IsPublic { get; private set; } = true;
    public RecordStatus RecordStatus { get; private set; } = RecordStatus.Active;

    /// <summary>False for Free (always on) and for plans priced on request.</summary>
    public bool IsSelfService => MonthlyPrice > 0 && IsPublic && RecordStatus == RecordStatus.Active;

    /// <summary>The list price. An agreed period has none, so it is 0.</summary>
    public decimal PriceFor(BillingCycle cycle) => cycle switch { BillingCycle.Yearly => AnnualPrice, BillingCycle.Monthly => MonthlyPrice, _ => 0 };

    public static SubscriptionPlan Create(string code, string name, string description, decimal monthly, decimal annual) =>
        new() { PlanCode = code, PlanName = name, Description = description, MonthlyPrice = monthly, AnnualPrice = annual };
}

public sealed class PlanEntitlement : Entity
{
    private PlanEntitlement() { }

    public long PlanId { get; private set; }
    public string FeatureCode { get; private set; } = string.Empty;
    /// <summary>Null means unlimited.</summary>
    public long? LimitValue { get; private set; }
    public bool IsEnabled { get; private set; }

    public static PlanEntitlement Create(long planId, string feature, long? limit, bool enabled) =>
        new() { PlanId = planId, FeatureCode = feature, LimitValue = limit, IsEnabled = enabled };
}

public sealed class Subscription : AuditableEntity, ITenantOwned
{
    /// <summary>Paid features stay on this long after an unpaid period ends.</summary>
    public static readonly TimeSpan GracePeriod = TimeSpan.FromDays(7);

    private Subscription() { }

    public long OrganizationId { get; private set; }
    public long PlanId { get; private set; }
    public SubscriptionStatus Status { get; private set; }
    public BillingCycle BillingCycle { get; private set; }
    public DateTime StartsAt { get; private set; }
    public DateTime? CurrentPeriodStart { get; private set; }
    public DateTime? CurrentPeriodEnd { get; private set; }
    public DateTime? CancelledAt { get; private set; }

    public static Subscription Start(long organizationId, long planId, BillingCycle cycle, DateTime utcNow) => new()
    {
        OrganizationId = Guard.Id(organizationId, "Organization"),
        PlanId = Guard.Id(planId, "Plan"),
        BillingCycle = cycle,
        Status = SubscriptionStatus.Active,
        StartsAt = utcNow,
        CurrentPeriodStart = utcNow,
        CurrentPeriodEnd = AddCycle(utcNow, cycle),
    };

    /// <summary>A plan with an agreed end instead of a month or a year.</summary>
    public static Subscription StartUntil(long organizationId, long planId, DateTime until, DateTime utcNow)
    {
        if (until <= utcNow) throw new ArgumentException("The agreed end date has passed.");
        return new Subscription
        {
            OrganizationId = Guard.Id(organizationId, "Organization"),
            PlanId = Guard.Id(planId, "Plan"),
            BillingCycle = BillingCycle.Custom,
            Status = SubscriptionStatus.Active,
            StartsAt = utcNow,
            CurrentPeriodStart = utcNow,
            CurrentPeriodEnd = until,
        };
    }

    /// <summary>Entitlements apply until the period ends, plus the grace period unless the customer cancelled.</summary>
    public bool GrantsAccess(DateTime utcNow) =>
        Status is SubscriptionStatus.Active or SubscriptionStatus.Trialing or SubscriptionStatus.PastDue
        && (CurrentPeriodEnd is null || utcNow < (CancelledAt is null ? CurrentPeriodEnd.Value.Add(GracePeriod) : CurrentPeriodEnd.Value));

    public void Renew(BillingCycle cycle, DateTime utcNow)
    {
        var from = CurrentPeriodEnd is { } end && end > utcNow ? end : utcNow;
        BillingCycle = cycle;
        Status = SubscriptionStatus.Active;
        CancelledAt = null;
        CurrentPeriodStart ??= utcNow;
        if (from == utcNow) CurrentPeriodStart = utcNow;
        CurrentPeriodEnd = AddCycle(from, cycle);
    }

    /// <summary>Extends the plan to an agreed end. Time that is already paid is never shortened.</summary>
    public void RenewUntil(DateTime until, DateTime utcNow)
    {
        if (until <= utcNow) throw new ArgumentException("The agreed end date has passed.");
        if (CurrentPeriodEnd is not { } end || end <= utcNow) CurrentPeriodStart = utcNow;
        if (CurrentPeriodEnd is null || CurrentPeriodEnd < until) CurrentPeriodEnd = until;
        BillingCycle = BillingCycle.Custom;
        Status = SubscriptionStatus.Active;
        CancelledAt = null;
    }

    /// <summary>Stops renewal. Access continues until the end of the paid period.</summary>
    public void CancelAtPeriodEnd(DateTime utcNow)
    {
        if (CancelledAt is not null) throw new InvalidOperationException("The subscription is already cancelled.");
        CancelledAt = utcNow;
    }

    /// <summary>Ends it now, because another plan replaces it.</summary>
    public void Replace(DateTime utcNow)
    {
        CancelledAt ??= utcNow;
        Status = SubscriptionStatus.Cancelled;
    }

    /// <summary>
    /// The payment for one cycle was returned in full: that cycle is taken off the end. Ends the plan now, without the grace
    /// period, when no paid time is left; with <paramref name="othersPaid"/> a cycle that another payment covers is kept.
    /// Returns true when something changed.
    /// </summary>
    public bool TakeBack(BillingCycle cycle, bool othersPaid, DateTime utcNow)
    {
        if (CurrentPeriodEnd is not { } end || Status is not (SubscriptionStatus.Active or SubscriptionStatus.Trialing or SubscriptionStatus.PastDue)) return false;
        var earlier = cycle == BillingCycle.Yearly ? end.AddYears(-1) : end.AddMonths(-1);
        if (earlier > utcNow)
        {
            CurrentPeriodEnd = earlier;
            return true;
        }
        if (othersPaid) return false;
        EndNow(end, utcNow);
        return true;
    }

    /// <summary>
    /// The payment for an agreed period was returned in full: the end goes back to where it was before. Changes nothing when a
    /// later payment moved the end again. Returns true when something changed.
    /// </summary>
    public bool TakeBackPeriod(DateTime from, DateTime until, DateTime utcNow)
    {
        if (CurrentPeriodEnd is not { } end || end != until || Status is not (SubscriptionStatus.Active or SubscriptionStatus.Trialing or SubscriptionStatus.PastDue)) return false;
        if (from > utcNow) CurrentPeriodEnd = from;
        else EndNow(end, utcNow);
        return true;
    }

    private void EndNow(DateTime end, DateTime utcNow)
    {
        if (end > utcNow) CurrentPeriodEnd = utcNow;
        CancelledAt ??= utcNow;
        Status = SubscriptionStatus.Cancelled;
    }

    /// <summary>Daily maintenance: moves the status when the paid period or the grace period ends. Returns true when it changed.</summary>
    public bool Age(DateTime utcNow)
    {
        if (CurrentPeriodEnd is not { } end || Status is not (SubscriptionStatus.Active or SubscriptionStatus.Trialing or SubscriptionStatus.PastDue)) return false;
        var next = !GrantsAccess(utcNow)
            ? CancelledAt is null ? SubscriptionStatus.Expired : SubscriptionStatus.Cancelled
            : utcNow >= end ? SubscriptionStatus.PastDue : Status;
        if (next == Status) return false;
        Status = next;
        return true;
    }

    private static DateTime AddCycle(DateTime from, BillingCycle cycle) => cycle switch
    {
        BillingCycle.Yearly => from.AddYears(1),
        BillingCycle.Monthly => from.AddMonths(1),
        _ => throw new ArgumentException("An agreed period needs its end date."),
    };
}

public sealed class Invoice : CreatedEntity, ITenantOwned
{
    private Invoice() { }

    public long OrganizationId { get; private set; }
    public long? SubscriptionId { get; private set; }
    public string InvoiceNumber { get; private set; } = string.Empty;
    public DateOnly InvoiceDate { get; private set; }
    public DateOnly? DueDate { get; private set; }
    public long? PlanId { get; private set; }
    public BillingCycle? BillingCycle { get; private set; }
    public string CurrencyCode { get; private set; } = "INR";
    public decimal Subtotal { get; private set; }
    public decimal TaxAmount { get; private set; }
    public decimal TotalAmount { get; private set; }
    public InvoiceStatus InvoiceStatus { get; private set; }
    /// <summary>Only for an agreed period: the plan's end before this invoice was paid, or the moment it started. Set when it is paid.</summary>
    public DateTime? AccessFrom { get; private set; }
    /// <summary>Only for an agreed period: the plan lasts until then.</summary>
    public DateTime? AccessUntil { get; private set; }

    public bool IsUnpaid => InvoiceStatus is InvoiceStatus.Issued or InvoiceStatus.Overdue;
    /// <summary>Nobody paid before the agreed period was over, so there is nothing left to buy.</summary>
    public bool HasLapsed(DateTime utcNow) => IsUnpaid && AccessUntil <= utcNow;

    public static Invoice IssueForPlan(long organizationId, SubscriptionPlan plan, BillingCycle cycle, string number, decimal taxRatePercent, DateOnly today) =>
        Issue(organizationId, plan, cycle, plan.PriceFor(cycle), number, taxRatePercent, today);

    /// <param name="price">Agreed with the customer, before tax.</param>
    public static Invoice IssueAtAgreedPrice(long organizationId, SubscriptionPlan plan, decimal price, DateTime accessUntil, string number, decimal taxRatePercent, DateOnly today)
    {
        if (price is < 1 or > 100_000_000) throw new ArgumentException("Enter a price between 1 and 100,000,000.");
        if (decimal.Round(price, 2) != price) throw new ArgumentException("Enter a price with at most 2 decimals.");
        var invoice = Issue(organizationId, plan, Enums.BillingCycle.Custom, price, number, taxRatePercent, today);
        invoice.AccessUntil = accessUntil;
        return invoice;
    }

    private static Invoice Issue(long organizationId, SubscriptionPlan plan, BillingCycle cycle, decimal subtotal, string number, decimal taxRatePercent, DateOnly today)
    {
        var tax = Math.Round(subtotal * taxRatePercent / 100m, 2, MidpointRounding.AwayFromZero);
        return new Invoice
        {
            OrganizationId = Guard.Id(organizationId, "Organization"),
            PlanId = Guard.Id(plan.Id, "Plan"),
            BillingCycle = cycle,
            InvoiceNumber = number,
            InvoiceDate = today,
            DueDate = today.AddDays(7),
            CurrencyCode = plan.CurrencyCode,
            Subtotal = subtotal,
            TaxAmount = tax,
            TotalAmount = subtotal + tax,
            InvoiceStatus = InvoiceStatus.Issued,
        };
    }

    public void MarkPaid(long subscriptionId)
    {
        if (InvoiceStatus is not (InvoiceStatus.Issued or InvoiceStatus.Overdue)) throw new InvalidOperationException("Only an unpaid invoice can be paid.");
        InvoiceStatus = InvoiceStatus.Paid;
        SubscriptionId = subscriptionId;
    }

    public void StartAccess(DateTime from) => AccessFrom = from;

    public void MarkOverdue()
    {
        if (InvoiceStatus == InvoiceStatus.Issued) InvoiceStatus = InvoiceStatus.Overdue;
    }

    public void Void()
    {
        if (InvoiceStatus == InvoiceStatus.Paid) throw new InvalidOperationException("A paid invoice can't be voided.");
        InvoiceStatus = InvoiceStatus.Void;
    }
}

public sealed class InvoiceLine : Entity, ITenantOwned
{
    private InvoiceLine() { }

    public long OrganizationId { get; private set; }
    public long InvoiceId { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal TaxRate { get; private set; }
    public decimal LineTotal { get; private set; }

    public static InvoiceLine Create(Invoice invoice, string description, decimal taxRatePercent) => new()
    {
        OrganizationId = invoice.OrganizationId, InvoiceId = Guard.Id(invoice.Id, "Invoice"), Description = Guard.Required(description, 500, "Description"),
        Quantity = 1, UnitPrice = invoice.Subtotal, TaxRate = taxRatePercent, LineTotal = invoice.TotalAmount,
    };
}

/// <summary>
/// Money for an invoice. An invoice starts with one MANUAL row, confirmed by the platform team; each online order adds a
/// row with the gateway's order reference. The first row that is paid activates the plan.
/// </summary>
public sealed class PaymentTransaction : Entity, ITenantOwned
{
    public const string ManualGateway = "MANUAL";

    private PaymentTransaction() { }

    public long OrganizationId { get; private set; }
    public long? InvoiceId { get; private set; }
    public string GatewayName { get; private set; } = string.Empty;
    public string? GatewayOrderRef { get; private set; }
    public string? GatewayPaymentRef { get; private set; }
    public decimal Amount { get; private set; }
    public string CurrencyCode { get; private set; } = "INR";
    public PaymentStatus Status { get; private set; }
    public DateTime? PaidAt { get; private set; }
    public decimal RefundedAmount { get; private set; }
    /// <summary>Why the money could not be used for the invoice. Set when it probably has to be refunded.</summary>
    public PaymentReviewReason? ReviewReason { get; private set; }
    public DateTime? ReviewedAt { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    /// <param name="orderRef">The gateway's order. Null for a manual payment, and for a second payment made on the same order.</param>
    public static PaymentTransaction Open(Invoice invoice, string gateway, DateTime utcNow, string? orderRef = null) => new()
    {
        OrganizationId = invoice.OrganizationId, InvoiceId = Guard.Id(invoice.Id, "Invoice"), GatewayName = gateway, GatewayOrderRef = Guard.Optional(orderRef, 100, "Order reference"),
        Amount = invoice.TotalAmount, CurrencyCode = invoice.CurrencyCode, CreatedAt = utcNow, UpdatedAt = utcNow,
    };

    public void Succeed(string reference, DateTime utcNow)
    {
        if (Status != PaymentStatus.Pending) throw new InvalidOperationException("Only a pending payment can be confirmed.");
        GatewayPaymentRef = Guard.Required(reference, 200, "Payment reference");
        Status = PaymentStatus.Succeeded;
        PaidAt = utcNow;
        UpdatedAt = utcNow;
    }

    public void Fail(DateTime utcNow)
    {
        if (Status != PaymentStatus.Pending) throw new InvalidOperationException("Only a pending payment can be rejected.");
        Status = PaymentStatus.Failed;
        UpdatedAt = utcNow;
    }

    /// <summary>
    /// Records what a gateway really collected. A closed row is accepted too: money can arrive after the invoice was cancelled.
    /// </summary>
    public void Receive(string reference, decimal amount, string currency, DateTime utcNow)
    {
        if (Status is not (PaymentStatus.Pending or PaymentStatus.Failed)) throw new InvalidOperationException("This payment was already received.");
        GatewayPaymentRef = Guard.Required(reference, 200, "Payment reference");
        (Amount, CurrencyCode) = (amount, currency);
        Status = PaymentStatus.Succeeded;
        PaidAt = utcNow;
        UpdatedAt = utcNow;
    }

    public void FlagForReview(PaymentReviewReason reason) => ReviewReason = reason;

    public void CloseReview(DateTime utcNow)
    {
        if (ReviewReason is null || ReviewedAt is not null) throw new InvalidOperationException("This payment is not waiting for a review.");
        ReviewedAt = utcNow;
        UpdatedAt = utcNow;
    }

    /// <summary>Takes the gateway's running total, so events may repeat or arrive in any order. Returns true when it changed.</summary>
    public bool RecordRefund(decimal refundedTotal, DateTime utcNow)
    {
        var total = Math.Min(refundedTotal, Amount);
        if (Status is not (PaymentStatus.Succeeded or PaymentStatus.PartiallyRefunded) || total <= RefundedAmount) return false;
        RefundedAmount = total;
        Status = total == Amount ? PaymentStatus.Refunded : PaymentStatus.PartiallyRefunded;
        if (ReviewReason is not null && Status == PaymentStatus.Refunded) ReviewedAt ??= utcNow;
        UpdatedAt = utcNow;
        return true;
    }

    /// <summary>The customer opened or tried this order again, so it stays in the daily check.</summary>
    public void Touch(DateTime utcNow) => UpdatedAt = utcNow;
}

/// <summary>A gateway event that was handled, so a repeated delivery changes nothing. Holds no customer data.</summary>
public sealed class PaymentGatewayEvent : Entity
{
    private PaymentGatewayEvent() { }

    public string GatewayName { get; private set; } = string.Empty;
    public string EventRef { get; private set; } = string.Empty;
    public string EventType { get; private set; } = string.Empty;
    public DateTime ReceivedAt { get; private set; }

    public static PaymentGatewayEvent Create(string gateway, string eventRef, string type, DateTime utcNow) => new()
    {
        GatewayName = gateway, EventRef = Guard.Required(eventRef, 100, "Event"), EventType = Guard.Required(type, 60, "Event type"), ReceivedAt = utcNow,
    };
}

/// <summary>An API key. The secret is shown once at creation; only its SHA-256 hash is stored.</summary>
public sealed class ApiKey : CreatedEntity, ITenantOwned
{
    private ApiKey() { }

    public long OrganizationId { get; private set; }
    public string KeyName { get; private set; } = string.Empty;
    public string KeyPrefix { get; private set; } = string.Empty;
    public string SecretHash { get; private set; } = string.Empty;
    public DateTime? ExpiresAt { get; private set; }
    public DateTime? LastUsedAt { get; private set; }
    public DateTime? RevokedAt { get; private set; }

    public static ApiKey Create(long organizationId, string name, string prefix, string secretHash, DateTime? expiresAt) => new()
    {
        OrganizationId = Guard.Id(organizationId, "Organization"), KeyName = Guard.Required(name, 120, "Key name"),
        KeyPrefix = prefix, SecretHash = secretHash, ExpiresAt = expiresAt,
    };

    public bool IsActive(DateTime utcNow) => RevokedAt is null && (ExpiresAt is null || ExpiresAt > utcNow);

    public void Revoke(DateTime utcNow) => RevokedAt ??= utcNow;

    public void MarkUsed(DateTime utcNow) => LastUsedAt = utcNow;
}

public sealed class ApiKeyScope
{
    private ApiKeyScope() { }

    public long ApiKeyId { get; private set; }
    public string ScopeCode { get; private set; } = string.Empty;

    public static ApiKeyScope Create(long apiKeyId, string scope) => new() { ApiKeyId = apiKeyId, ScopeCode = scope };
}
