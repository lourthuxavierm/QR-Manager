using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Notifications;
using QrManager.Application.Services.Platform;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;
using QrManager.Tests.TestSupport;

namespace QrManager.Tests;

public sealed class AssignedPlanTests
{
    private readonly TestApp _app = new();
    private long Org => _app.Caller.OrganizationId!.Value;
    private DateTime Now => _app.Clock.Now.UtcDateTime;
    private DateOnly In(int days) => DateOnly.FromDateTime(Now).AddDays(days);

    private Task SignUp() => _app.SignUpAsync("asha@example.com", "Asha Stores");
    private async Task<InvoiceDto> Assign(DateOnly end, decimal price = 25_000m, string plan = "ENTERPRISE") => (await _app.Call<IBillingService, AssignedPlanDto>(b => b.AssignPlanAsync(Org, new(plan, price, end)))).Invoice;
    private Task<SubscriptionDto> Current() => _app.Call<IBillingService, SubscriptionDto>(b => b.GetSubscriptionAsync(Org));
    private Task Confirm() => _app.Call<IBillingService>(async b => await b.ConfirmPaymentAsync(Assert.Single(await b.ListPendingPaymentsAsync()).PaymentId, "UTR1"));
    private Task Age() => _app.Call<IBillingService>(b => b.AgeSubscriptionsAsync());
    private Task<PagedResult<CustomerDto>> Customers(string? search = null) => _app.Call<ICustomerService, PagedResult<CustomerDto>>(c => c.ListAsync(new(Search: search)));
    /// <summary>The end of a day in Asia/Kolkata, the default time zone.</summary>
    private static DateTime EndOf(DateOnly day) => day.ToDateTime(new TimeOnly(18, 29, 59), DateTimeKind.Utc);

    /// <summary>Pays online and returns the payment, so that a test can refund it.</summary>
    private async Task<GatewayPayment> PayOnline(InvoiceDto invoice)
    {
        _app.Gateway.IsConfigured = true;
        var session = await _app.Call<IOnlinePaymentService, PaymentSessionDto>(p => p.StartAsync(Org, invoice.Id));
        var paid = _app.Gateway.Pay(session.OrderId!);
        await Webhook($"evt_{paid.PaymentRef}", paid);
        return paid;
    }
    private Task Webhook(string eventRef, GatewayPayment payment) => _app.Call<IOnlinePaymentService>(p => p.HandleWebhookAsync("razorpay", _app.Gateway.Event(eventRef, payment, GatewayEventKind.PaymentChanged), _ => null));
    private Task Refund(GatewayPayment paid) => Webhook($"refund_{paid.PaymentRef}", paid with { RefundedAmount = paid.Amount });

    [Fact]
    public async Task Enterprise_starts_when_the_agreed_price_is_paid_and_lasts_until_the_agreed_day()
    {
        await SignUp();
        var invoice = await Assign(In(100));
        Assert.Equal((25_000m, 25_000m, InvoiceStatus.Issued), (invoice.Subtotal, invoice.Total, invoice.Status));
        Assert.StartsWith("Antony QR Manager Enterprise, until ", invoice.Description);
        Assert.Equal("FREE", (await Current()).PlanCode);

        await Confirm();

        var current = await Current();
        Assert.Equal(("ENTERPRISE", BillingCycle.Custom, EndOf(In(100))), (current.PlanCode, current.BillingCycle!.Value, current.CurrentPeriodEnd!.Value));
        await _app.Call<IEntitlementService>(e => e.RequireAsync(Org, Features.CustomDomain));
        await _app.Call<IEntitlementService>(e => e.RequireAsync(Org, Features.WhiteLabel));
    }

    [Fact]
    public async Task Customers_still_cant_buy_it_themselves()
    {
        await SignUp();
        await Assert.ThrowsAsync<AppException>(() => _app.Call<IBillingService, InvoiceDto>(b => b.CheckoutAsync(Org, new("ENTERPRISE", BillingCycle.Yearly))));
        await Assert.ThrowsAsync<AppException>(() => _app.Call<IBillingService, InvoiceDto>(b => b.CheckoutAsync(Org, new("BUSINESS", BillingCycle.Custom))));
    }

    [Fact]
    public async Task Wrong_prices_dates_and_plans_are_refused()
    {
        await SignUp();
        await Assert.ThrowsAsync<ArgumentException>(() => Assign(In(100), 0));
        await Assert.ThrowsAsync<ArgumentException>(() => Assign(In(100), 10.005m));
        await Assert.ThrowsAsync<AppException>(() => Assign(In(6)));
        await Assert.ThrowsAsync<AppException>(() => Assign(In(6 * 366)));
        await Assert.ThrowsAsync<AppException>(() => Assign(In(100), plan: "FREE"));
        await Assert.ThrowsAsync<NotFoundException>(() => _app.Call<IBillingService, AssignedPlanDto>(b => b.AssignPlanAsync(999, new("ENTERPRISE", 1, In(100)))));
        Assert.Empty(_app.Database.Table<Invoice>());
    }

    [Fact]
    public async Task Renewing_needs_a_later_end_date_and_moves_the_end()
    {
        await SignUp();
        await Assign(In(100));
        await Confirm();
        await Assert.ThrowsAsync<AppException>(() => Assign(In(100)));
        await Assign(In(200));
        await Confirm();
        Assert.Equal(EndOf(In(200)), (await Current()).CurrentPeriodEnd);
        Assert.Single(_app.Database.Table<Subscription>());
    }

    [Fact]
    public async Task An_unpaid_invoice_blocks_a_second_one_until_the_platform_team_cancels_it()
    {
        await SignUp();
        var wrong = await Assign(In(100), 2_500m);
        await Assert.ThrowsAsync<ConflictException>(() => Assign(In(100)));
        await _app.Call<IBillingService>(b => b.VoidInvoiceForCustomerAsync(Org, wrong.Id));
        Assert.Equal(25_000m, (await Assign(In(100))).Total);
    }

    [Fact]
    public async Task The_people_who_manage_billing_get_the_invoice_by_email_and_hear_when_it_is_cancelled()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        var owner = (_app.Caller.UserId, _app.Caller.OrganizationId);
        await _app.JoinAsync("billing@example.com", null, "billing.manage");
        (_app.Caller.UserId, _app.Caller.OrganizationId) = owner;
        await _app.JoinAsync("codes@example.com", null, "qr.view");
        var before = _app.Emails.Count;

        var assigned = await _app.Call<IBillingService, AssignedPlanDto>(b => b.AssignPlanAsync(Org, new("ENTERPRISE", 25_000m, In(100))));
        Assert.Equal(2, assigned.EmailedTo);
        var sent = _app.Emails.Skip(before).ToList();
        Assert.Equal(["asha@example.com", "billing@example.com"], sent.Select(e => e.To));
        Assert.All(sent, e => Assert.Contains("INR 25,000.00", e.Body));
        Assert.All(sent, e => Assert.Contains(assigned.Invoice.Number, e.Subject));

        await _app.Call<IBillingService>(b => b.VoidInvoiceForCustomerAsync(Org, assigned.Invoice.Id));
        Assert.Equal(before + 4, _app.Emails.Count);
        Assert.Contains("Don't pay it", _app.Emails[^1].Body);
    }

    [Fact]
    public async Task A_mail_failure_keeps_the_invoice_and_is_reported()
    {
        await SignUp();
        _app.RefusesEmail = _ => true;
        var assigned = await _app.Call<IBillingService, AssignedPlanDto>(b => b.AssignPlanAsync(Org, new("ENTERPRISE", 25_000m, In(100))));
        Assert.Equal(0, assigned.EmailedTo);
        Assert.Single(_app.Database.Table<Invoice>());
    }

    [Fact]
    public async Task An_offer_nobody_paid_is_cancelled_after_its_end_and_cant_be_confirmed()
    {
        await SignUp();
        await Assign(In(10));
        _app.Clock.Now = _app.Clock.Now.AddDays(12);
        await Assert.ThrowsAsync<ConflictException>(Confirm);
        await Age();
        Assert.Equal(InvoiceStatus.Void, Assert.Single(_app.Database.Table<Invoice>()).InvoiceStatus);
        Assert.Empty(await _app.Call<IBillingService, IReadOnlyList<PendingPaymentDto>>(b => b.ListPendingPaymentsAsync()));
        Assert.Equal("FREE", (await Current()).PlanCode);
    }

    [Fact]
    public async Task Online_money_that_arrives_after_the_end_is_flagged_for_a_refund()
    {
        await SignUp();
        _app.Gateway.IsConfigured = true;
        var invoice = await Assign(In(10));
        var session = await _app.Call<IOnlinePaymentService, PaymentSessionDto>(p => p.StartAsync(Org, invoice.Id));
        _app.Clock.Now = _app.Clock.Now.AddDays(12);
        await Webhook("evt_late", _app.Gateway.Pay(session.OrderId!));
        Assert.Equal(PaymentReviewReason.InvoiceVoid, Assert.Single(_app.Database.Table<PaymentTransaction>(), p => p.GatewayPaymentRef != null).ReviewReason);
        Assert.Equal("FREE", (await Current()).PlanCode);
    }

    [Fact]
    public async Task A_full_refund_ends_the_plan_and_a_refunded_renewal_restores_the_earlier_end()
    {
        await SignUp();
        var first = await PayOnline(await Assign(In(100)));
        var second = await PayOnline(await Assign(In(200)));
        await Refund(second);
        Assert.Equal(EndOf(In(100)), (await Current()).CurrentPeriodEnd);
        await Refund(first);
        Assert.Equal("FREE", (await Current()).PlanCode);
    }

    [Fact]
    public async Task Refunding_an_earlier_payment_keeps_an_end_date_that_was_agreed_later()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        var month = await PayOnline(await _app.Call<IBillingService, InvoiceDto>(b => b.CheckoutAsync(Org, new("BUSINESS", BillingCycle.Monthly))));
        _app.Clock.Now = _app.Clock.Now.AddDays(1);
        await PayOnline(await Assign(In(200), plan: "BUSINESS"));
        var end = (await Current()).CurrentPeriodEnd;
        await Refund(month);
        Assert.Equal(end, (await Current()).CurrentPeriodEnd);
    }

    [Fact]
    public void Reminders_say_contact_us_because_the_billing_page_cant_renew_it()
    {
        var plan = _app.Database.Table<SubscriptionPlan>().Single(p => p.PlanCode == "ENTERPRISE");
        var reminder = Reminders.ForPlan(Subscription.StartUntil(1, plan.Id, Now.AddDays(5), Now), plan, "Asia/Kolkata", true, Now)!;
        Assert.Contains("Contact us to renew it", reminder.Text);
        Assert.DoesNotContain("The price is", reminder.Text);
    }

    [Fact]
    public async Task The_customer_list_shows_plans_and_finds_people_by_name_or_owner_email()
    {
        await _app.SignUpAsync("ravi@example.com", "Ravi Textiles", "BUSINESS");
        await SignUp();
        await Assign(In(100));
        var all = await Customers();
        Assert.Equal(["Asha Stores", "Ravi Textiles"], all.Items.Select(c => c.Name));
        Assert.Equal(("FREE", "asha@example.com", 25_000m), (all.Items[0].PlanCode, all.Items[0].OwnerEmail, all.Items[0].UnpaidInvoice!.Total));
        Assert.Equal("BUSINESS", all.Items[1].PlanCode);
        Assert.Equal("Ravi Textiles", Assert.Single((await Customers("RAVI@")).Items).Name);
        Assert.Equal("Asha Stores", Assert.Single((await Customers("asha st")).Items).Name);
    }
}
