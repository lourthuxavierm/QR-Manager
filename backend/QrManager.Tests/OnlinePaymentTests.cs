using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.Billing;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;
using QrManager.Tests.TestSupport;

namespace QrManager.Tests;

public sealed class OnlinePaymentTests
{
    private readonly TestApp _app = new();
    private long Org => _app.Caller.OrganizationId!.Value;
    private FakePaymentGateway Gateway => _app.Gateway;

    private async Task<InvoiceDto> InvoiceAsync(string plan = "BUSINESS")
    {
        Gateway.IsConfigured = true;
        if (_app.Caller.OrganizationId is null) await _app.SignUpAsync("asha@example.com", "Asha Stores");
        return await _app.Call<IBillingService, InvoiceDto>(b => b.CheckoutAsync(Org, new(plan, BillingCycle.Monthly)));
    }
    private Task<PaymentSessionDto> Start(long invoiceId) => _app.Call<IOnlinePaymentService, PaymentSessionDto>(p => p.StartAsync(Org, invoiceId));
    private async Task<OnlinePaymentState> Confirm(long invoiceId, GatewayPayment paid, string? signature = null) => (await _app.Call<IOnlinePaymentService, OnlinePaymentResultDto>(p =>
        p.ConfirmAsync(Org, invoiceId, new(paid.OrderRef!, paid.PaymentRef, signature ?? FakePaymentGateway.Sign(paid.OrderRef!, paid.PaymentRef))))).State;
    /// <summary>Like the real endpoint: no one is signed in.</summary>
    private async Task Webhook(string eventRef, GatewayPayment? payment, GatewayEventKind kind = GatewayEventKind.PaymentChanged)
    {
        var caller = (_app.Caller.UserId, _app.Caller.OrganizationId);
        (_app.Caller.UserId, _app.Caller.OrganizationId) = (null, null);
        try { await _app.Call<IOnlinePaymentService>(p => p.HandleWebhookAsync("razorpay", Gateway.Event(eventRef, payment, kind), _ => null)); }
        finally { (_app.Caller.UserId, _app.Caller.OrganizationId) = caller; }
    }
    private async Task<string> Plan() => (await _app.Call<IBillingService, SubscriptionDto>(b => b.GetSubscriptionAsync(Org))).PlanCode;
    private async Task<InvoiceDto> Reload(long id) => (await _app.Call<IBillingService, IReadOnlyList<InvoiceDto>>(b => b.ListInvoicesAsync(Org))).Single(i => i.Id == id);
    private Task<IReadOnlyList<ReceivedPaymentDto>> Received() => _app.Call<IOnlinePaymentService, IReadOnlyList<ReceivedPaymentDto>>(p => p.ListReceivedAsync());
    private Task<IReadOnlyList<PendingPaymentDto>> Pending() => _app.Call<IBillingService, IReadOnlyList<PendingPaymentDto>>(b => b.ListPendingPaymentsAsync());
    private int Audited(string action) => _app.Database.Table<AuditLog>().Count(a => a.ActionCode == action);

    [Fact]
    public async Task Without_a_gateway_invoices_are_still_paid_by_hand()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        var invoice = await _app.Call<IBillingService, InvoiceDto>(b => b.CheckoutAsync(Org, new("BUSINESS", BillingCycle.Monthly)));
        Assert.False(invoice.CanPayOnline);
        await Assert.ThrowsAsync<AppException>(() => Start(invoice.Id));
        await Assert.ThrowsAsync<NotFoundException>(() => Webhook("evt_1", null));
        await _app.Call<IBillingService>(async b => await b.ConfirmPaymentAsync(Assert.Single(await b.ListPendingPaymentsAsync()).PaymentId, "UTR1"));
        Assert.Equal("BUSINESS", await Plan());
    }

    [Fact]
    public async Task An_order_is_for_the_invoice_amount_and_is_reused()
    {
        var invoice = await InvoiceAsync();
        Assert.True(invoice.CanPayOnline);
        var first = await Start(invoice.Id);
        Assert.Equal((OnlinePaymentState.Open, 49_900L, "INR", "rzp_test_key"), (first.State, first.AmountMinor!.Value, first.Currency, first.PublicKey));
        Assert.Equal(first.OrderId, (await Start(invoice.Id)).OrderId);
        var order = Assert.Single(Gateway.Orders);
        Assert.Equal(499m, order.Amount);
        Assert.True(order.Receipt.Length <= 40);
        Assert.Equal("RAZORPAY", Assert.Single(await Pending()).OnlineGateway); // still one line for the platform team
        Assert.Equal("FREE", await Plan());
    }

    [Fact]
    public async Task Two_people_who_press_pay_now_get_the_same_order()
    {
        var invoice = await InvoiceAsync();
        PaymentSessionDto? second = null;
        Gateway.DuringCreate = async () => second = await Start(invoice.Id);
        Assert.Equal((await Start(invoice.Id)).OrderId, second!.OrderId);
        Assert.Single(_app.Database.Table<PaymentTransaction>(), p => p.GatewayOrderRef != null);
    }

    [Fact]
    public async Task A_webhook_activates_the_plan_once_even_when_repeated_and_combined_with_the_browser()
    {
        var invoice = await InvoiceAsync();
        var paid = Gateway.Pay((await Start(invoice.Id)).OrderId!);
        await Webhook("evt_1", paid);
        var end = _app.Database.Table<Subscription>().Single().CurrentPeriodEnd;
        await Webhook("evt_1", paid);
        await Webhook("evt_2", paid); // order.paid for the same payment
        Assert.Equal(OnlinePaymentState.Paid, await Confirm(invoice.Id, paid));

        Assert.Equal(("BUSINESS", InvoiceStatus.Paid), (await Plan(), (await Reload(invoice.Id)).Status));
        Assert.Equal(end, _app.Database.Table<Subscription>().Single().CurrentPeriodEnd);
        Assert.Equal(1, Audited("billing.payment_confirmed"));
        Assert.Empty(await Pending());
        await Assert.ThrowsAsync<ConflictException>(() => Start(invoice.Id));
    }

    [Fact]
    public async Task Webhook_browser_and_manual_confirmation_at_the_same_time_start_one_period()
    {
        var invoice = await InvoiceAsync();
        var manual = Assert.Single(await Pending()).PaymentId;
        var paid = Gateway.Pay((await Start(invoice.Id)).OrderId!);
        var body = Gateway.Event("evt_1", paid);
        async Task ByHand()
        {
            try { await _app.Call<IBillingService>(b => b.ConfirmPaymentAsync(manual, "UTR1")); }
            catch (InvalidOperationException) { } // the online payment was first
        }
        await Task.WhenAll([.. Enumerable.Range(0, 10).Select(_ => Task.Run(() => _app.Call<IOnlinePaymentService>(p => p.HandleWebhookAsync("razorpay", body, _ => null)))),
            Task.Run(() => Confirm(invoice.Id, paid)), Task.Run(ByHand)]);

        Assert.Equal(_app.Clock.Now.UtcDateTime.AddMonths(1), _app.Database.Table<Subscription>().Single().CurrentPeriodEnd);
        Assert.Equal(1, Audited("billing.payment_confirmed"));
        // When the manual confirmation won, the online money is a second payment for the same invoice.
        var byHand = _app.Database.Table<PaymentTransaction>().Single(p => p.Id == manual).Status == PaymentStatus.Succeeded;
        Assert.Equal(byHand, (await Received()).Any(p => p.NeedsReview));
    }

    [Fact]
    public async Task The_browser_answer_is_bound_to_the_stored_order_and_needs_collected_money()
    {
        var invoice = await InvoiceAsync();
        var paid = Gateway.Pay((await Start(invoice.Id)).OrderId!, captured: false);
        await Assert.ThrowsAsync<AppException>(() => Confirm(invoice.Id, paid, "signed:other"));
        await Assert.ThrowsAsync<NotFoundException>(() => Confirm(invoice.Id, paid with { OrderRef = "order_other" }));
        await Assert.ThrowsAsync<NotFoundException>(() => Confirm(invoice.Id + 1, paid));
        // Signed correctly, but only authorized.
        Assert.Equal(OnlinePaymentState.Processing, await Confirm(invoice.Id, paid));
        Assert.Equal(OnlinePaymentState.Processing, (await Start(invoice.Id)).State);
        // The gateway can't be asked: the webhook finishes it.
        Gateway.IsDown = true;
        Assert.Equal(OnlinePaymentState.Processing, await Confirm(invoice.Id, paid));
        Assert.Equal("FREE", await Plan());
    }

    [Theory]
    [InlineData(1, "INR")]
    [InlineData(500, "INR")]
    [InlineData(499, "USD")]
    public async Task A_wrong_amount_or_currency_never_starts_a_plan(int amount, string currency)
    {
        var invoice = await InvoiceAsync();
        await Webhook("evt_1", Gateway.Pay((await Start(invoice.Id)).OrderId!, amount, currency));
        Assert.Equal(("FREE", InvoiceStatus.Issued), (await Plan(), (await Reload(invoice.Id)).Status));
        var flagged = Assert.Single(await Received());
        Assert.Equal((PaymentReviewReason.AmountMismatch, (decimal)amount, currency), (flagged.ReviewReason!.Value, flagged.Amount, flagged.Currency));
        Assert.True((await Reload(invoice.Id)).PaymentInReview);
        await Assert.ThrowsAsync<ConflictException>(() => Start(invoice.Id));
        await _app.Call<IOnlinePaymentService>(p => p.CloseReviewAsync(flagged.PaymentId, "Refunded in the dashboard"));
        Assert.Equal(OnlinePaymentState.Open, (await Start(invoice.Id)).State);
    }

    [Fact]
    public async Task Money_for_a_cancelled_or_already_paid_invoice_is_flagged_and_changes_no_plan()
    {
        var cancelled = await InvoiceAsync();
        var late = Gateway.Pay((await Start(cancelled.Id)).OrderId!);
        await _app.Call<IBillingService>(b => b.VoidInvoiceAsync(Org, cancelled.Id));
        await Webhook("evt_1", late);
        Assert.Equal("FREE", await Plan());

        var invoice = await InvoiceAsync();
        var order = (await Start(invoice.Id)).OrderId!;
        await _app.Call<IBillingService>(async b => await b.ConfirmPaymentAsync(Assert.Single(await b.ListPendingPaymentsAsync()).PaymentId, "UTR1"));
        var end = _app.Database.Table<Subscription>().Single().CurrentPeriodEnd;
        await Webhook("evt_2", Gateway.Pay(order));
        await Webhook("evt_3", Gateway.Pay(order)); // two payments on one order

        Assert.Equal(end, _app.Database.Table<Subscription>().Single().CurrentPeriodEnd);
        var flagged = (await Received()).Where(p => p.NeedsReview).ToList();
        Assert.Equal([PaymentReviewReason.InvoiceVoid, PaymentReviewReason.InvoicePaid, PaymentReviewReason.InvoicePaid], flagged.Select(p => p.ReviewReason!.Value));
        Assert.Equal(1, Audited("billing.payment_confirmed"));

        await Webhook("evt_4", late with { RefundedAmount = 499m });
        Assert.Equal(2, (await Received()).Count(p => p.NeedsReview)); // the refund closed it
    }

    [Fact]
    public async Task Refunds_use_the_running_total_and_only_a_full_one_ends_the_plan()
    {
        var invoice = await InvoiceAsync();
        var paid = Gateway.Pay((await Start(invoice.Id)).OrderId!);
        await Webhook("evt_1", paid);
        await Webhook("evt_3", paid with { RefundedAmount = 300m });
        await Webhook("evt_2", paid with { RefundedAmount = 100m }); // older, arrives later
        await Webhook("evt_3", paid with { RefundedAmount = 300m });
        Assert.Equal((300m, PaymentStatus.PartiallyRefunded), ((await Reload(invoice.Id)).RefundedAmount, (await Received())[0].Status));
        Assert.Equal("BUSINESS", await Plan());
        await Webhook("evt_4", paid with { RefundedAmount = 499m });
        Assert.Equal(PaymentStatus.Refunded, (await Received())[0].Status);
        await Webhook("evt_5", paid);
        Assert.Equal((499m, "FREE"), ((await Reload(invoice.Id)).RefundedAmount, await Plan()));
        Assert.Equal(2, Audited("billing.payment_refunded"));
    }

    private async Task<GatewayPayment> PayAsync(string eventRef, string plan = "BUSINESS")
    {
        var paid = Gateway.Pay((await Start((await InvoiceAsync(plan)).Id)).OrderId!);
        await Webhook(eventRef, paid);
        return paid;
    }
    private Subscription Live() => _app.Database.Table<Subscription>().Single(s => s.Status == SubscriptionStatus.Active);

    [Fact]
    public async Task A_full_refund_takes_back_only_the_time_it_paid_for()
    {
        var first = await PayAsync("evt_1");
        var end = Live().CurrentPeriodEnd;
        _app.Clock.Now += TimeSpan.FromDays(10);
        var renewal = await PayAsync("evt_2");
        await Webhook("evt_3", renewal with { RefundedAmount = 499m });
        Assert.Equal(("BUSINESS", end), (await Plan(), Live().CurrentPeriodEnd)); // the first month stays

        // The first payment comes back when a later one covers the running month: nothing is taken.
        _app.Clock.Now += TimeSpan.FromDays(25);
        await PayAsync("evt_4");
        end = Live().CurrentPeriodEnd;
        await Webhook("evt_5", first with { RefundedAmount = 499m });
        Assert.Equal(("BUSINESS", end), (await Plan(), Live().CurrentPeriodEnd));
        Assert.Equal(1, Audited("billing.plan_shortened_by_refund"));
    }

    [Fact]
    public async Task Refunding_a_replaced_plan_or_a_double_payment_leaves_the_current_plan_alone()
    {
        var old = await PayAsync("evt_1");
        _app.Clock.Now += TimeSpan.FromDays(3);
        var upgrade = await PayAsync("evt_2", "PROFESSIONAL");
        await Webhook("evt_3", old with { RefundedAmount = 499m });
        var twice = upgrade with { PaymentRef = "pay_twice" };
        await Webhook("evt_4", twice);
        await Webhook("evt_5", twice with { RefundedAmount = twice.Amount });
        Assert.Equal("PROFESSIONAL", await Plan());
        Assert.Equal(0, Audited("billing.plan_shortened_by_refund"));
        await Webhook("evt_6", upgrade with { RefundedAmount = upgrade.Amount });
        Assert.Equal("FREE", await Plan());
    }

    [Fact]
    public async Task Events_in_reverse_order_end_in_the_same_state()
    {
        var invoice = await InvoiceAsync();
        var paid = Gateway.Pay((await Start(invoice.Id)).OrderId!);
        await Webhook("evt_2", paid with { RefundedAmount = 499m });
        await Webhook("evt_1", paid);
        Assert.Equal(("FREE", InvoiceStatus.Issued), (await Plan(), (await Reload(invoice.Id)).Status));
        Assert.Equal(PaymentStatus.Refunded, Assert.Single(await Received()).Status);

        // A failed first attempt that is reported after the successful one.
        var again = Gateway.Pay((await Start(invoice.Id)).OrderId!);
        await Webhook("evt_4", again);
        await Webhook("evt_3", again with { PaymentRef = "pay_failed", IsCaptured = false, ErrorCode = "BAD_REQUEST_ERROR" }, GatewayEventKind.PaymentFailed);
        Assert.Equal(("BUSINESS", 0), (await Plan(), Audited("billing.payment_failed")));
    }

    [Fact]
    public async Task A_failed_attempt_is_recorded_and_the_order_stays_payable()
    {
        var invoice = await InvoiceAsync();
        var order = (await Start(invoice.Id)).OrderId!;
        await Webhook("evt_1", new GatewayPayment("pay_failed", order, 499m, "INR", false, false, 0, "BAD_REQUEST_ERROR"), GatewayEventKind.PaymentFailed);
        Assert.Equal(1, Audited("billing.payment_failed"));
        Assert.Equal(order, (await Start(invoice.Id)).OrderId);
        await Webhook("evt_2", Gateway.Pay(order));
        Assert.Equal("BUSINESS", await Plan());
    }

    [Fact]
    public async Task Unknown_orders_and_wrong_signatures_change_nothing()
    {
        await InvoiceAsync();
        await Webhook("evt_1", new GatewayPayment("pay_1", "order_elsewhere", 499m, "INR", false, true, 0));
        Assert.Empty(_app.Database.Table<PaymentGatewayEvent>());
        await Assert.ThrowsAsync<AppException>(() => _app.Call<IOnlinePaymentService>(p => p.HandleWebhookAsync("razorpay", "forged"u8.ToArray(), _ => null)));
        await Assert.ThrowsAsync<NotFoundException>(() => _app.Call<IOnlinePaymentService>(p => p.HandleWebhookAsync("stripe", "{}"u8.ToArray(), _ => null)));
        Assert.Empty(await Received());
    }

    [Fact]
    public async Task A_lost_webhook_is_found_by_pay_now_and_by_the_daily_check()
    {
        var invoice = await InvoiceAsync();
        Gateway.Pay((await Start(invoice.Id)).OrderId!);
        Assert.Equal(OnlinePaymentState.Paid, (await Start(invoice.Id)).State);
        Assert.Equal("BUSINESS", await Plan());

        var next = await InvoiceAsync();
        Gateway.Pay((await Start(next.Id)).OrderId!);
        Gateway.IsDown = true;
        await _app.AsPlatform<IEnumerable<IDailyTask>>(all => all.Single(t => t.Name == "online payments").RunAsync());
        Assert.Equal(InvoiceStatus.Issued, (await Reload(next.Id)).Status);
        Gateway.IsDown = false;
        await _app.AsPlatform<IEnumerable<IDailyTask>>(all => all.Single(t => t.Name == "online payments").RunAsync());
        Assert.Equal(InvoiceStatus.Paid, (await Reload(next.Id)).Status);
    }
}
