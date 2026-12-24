using QrManager.Application.Common.Exceptions;
using QrManager.Application.Services.Analytics;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.QrCodes;
using QrManager.Application.Services.Security;
using QrManager.Application.Common.Interfaces;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;
using QrManager.Tests.TestSupport;

namespace QrManager.Tests;

public sealed class BillingTests
{
    private readonly TestApp _app = new();
    private long Org => _app.Caller.OrganizationId!.Value;

    private Task<SubscriptionDto> Current() => _app.Call<IBillingService, SubscriptionDto>(b => b.GetSubscriptionAsync(Org));
    private Task<InvoiceDto> Buy(string plan, BillingCycle cycle = BillingCycle.Monthly) => _app.Call<IBillingService, InvoiceDto>(b => b.CheckoutAsync(Org, new(plan, cycle)));
    private async Task Confirm()
    {
        var payment = Assert.Single(await _app.Call<IBillingService, IReadOnlyList<PendingPaymentDto>>(b => b.ListPendingPaymentsAsync()));
        await _app.Call<IBillingService>(b => b.ConfirmPaymentAsync(payment.PaymentId, "UTR123"));
    }

    [Fact]
    public async Task A_plan_starts_when_its_payment_is_confirmed_and_not_before()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        var invoice = await Buy("BUSINESS");
        Assert.Equal((499m, 0m, 499m), (invoice.Subtotal, invoice.TaxAmount, invoice.Total));
        Assert.Equal("FREE", (await Current()).PlanCode);
        await Assert.ThrowsAsync<ConflictException>(() => Buy("STARTER"));

        await Confirm();

        Assert.Equal("BUSINESS", (await Current()).PlanCode);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _app.Call<IBillingService>(b => b.ConfirmPaymentAsync(_app.Database.Table<PaymentTransaction>()[0].Id, "UTR123")));
        await Assert.ThrowsAsync<AppException>(() => Buy("ENTERPRISE"));
    }

    [Fact]
    public async Task Renewing_early_adds_to_the_paid_period_and_upgrading_replaces_the_plan()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        await Buy("STARTER");
        await Confirm();
        var end = (await Current()).CurrentPeriodEnd!.Value;
        await Buy("STARTER");
        await Confirm();
        Assert.Equal(end.AddMonths(1), (await Current()).CurrentPeriodEnd);
        await Buy("PROFESSIONAL", BillingCycle.Yearly);
        await Confirm();
        Assert.Equal("PROFESSIONAL", (await Current()).PlanCode);
        Assert.Equal([SubscriptionStatus.Cancelled, SubscriptionStatus.Active], _app.Database.Table<Subscription>().Select(s => s.Status));
    }

    [Fact]
    public async Task Cancelling_keeps_the_plan_until_the_period_ends()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "BUSINESS");
        await _app.Call<IBillingService>(b => b.CancelAsync(Org));
        Assert.True((await Current()).CancelsAtPeriodEnd);
        _app.Clock.Now += TimeSpan.FromDays(20);
        Assert.Equal("BUSINESS", (await Current()).PlanCode);
        _app.Clock.Now += TimeSpan.FromDays(12);
        Assert.Equal("FREE", (await Current()).PlanCode);
    }

    [Fact]
    public async Task Daily_maintenance_moves_an_unpaid_subscription_to_past_due_then_expired()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "BUSINESS");
        var subscription = _app.Database.Table<Subscription>().Single();
        _app.Clock.Now += TimeSpan.FromDays(33);
        await _app.Call<IBillingService, int>(b => b.AgeSubscriptionsAsync());
        Assert.Equal(SubscriptionStatus.PastDue, subscription.Status);
        _app.Clock.Now += TimeSpan.FromDays(7);
        await _app.Call<IBillingService, int>(b => b.AgeSubscriptionsAsync());
        Assert.Equal(SubscriptionStatus.Expired, subscription.Status);
    }

    [Fact]
    public async Task An_api_key_has_only_its_scopes_and_stops_when_revoked_expired_or_unpaid()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        Task<CreatedApiKeyDto> New() => _app.Call<IApiKeyService, CreatedApiKeyDto>(k => k.CreateAsync(Org, new("Website", ["qr.view"], 90)));
        Task<(long KeyId, long OrganizationId)?> Check(string s) => _app.Call<IApiKeyService, (long, long)?>(k => k.AuthenticateAsync(s));
        await Assert.ThrowsAsync<AppException>(() => _app.Call<IApiKeyService, CreatedApiKeyDto>(k => k.CreateAsync(Org, new("Bad", ["users.manage"]))));
        var (first, second) = (await New(), await New());
        Assert.DoesNotContain(_app.Database.Table<ApiKey>(), k => k.SecretHash.Contains(first.Secret));

        Assert.Equal((first.Key.Id, Org), await Check(first.Secret));
        Assert.Null(await Check(first.Secret[..^1] + (first.Secret[^1] == 'A' ? 'B' : 'A')));
        (_app.Caller.ApiKeyId, _app.Caller.UserId, var owner) = (first.Key.Id, null, _app.Caller.UserId);
        var access = await _app.Call<IAccessService, AccessContext>(a => a.GetAsync());
        Assert.True(access.Has("qr.view") && !access.Has("qr.create"));

        (_app.Caller.ApiKeyId, _app.Caller.UserId) = (null, owner);
        await _app.Call<IApiKeyService>(k => k.RevokeAsync(Org, first.Key.Id));
        Assert.Null(await Check(first.Secret));
        _app.Clock.Now += TimeSpan.FromDays(40); // the plan lapsed
        Assert.Null(await Check(second.Secret));
        await _app.PutOnPlanAsync(Org, "PROFESSIONAL");
        Assert.NotNull(await Check(second.Secret));
        _app.Clock.Now += TimeSpan.FromDays(51);
        await _app.PutOnPlanAsync(Org, "PROFESSIONAL");
        Assert.Null(await Check(second.Secret)); // 91 days old
    }

    [Fact]
    public async Task Reports_count_real_scans_compare_periods_and_fill_empty_days()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "STARTER");
        var code = await _app.Call<IQrCodeService, QrCodeDetail>(q => q.CreateAsync(Org, new("=Menu", QrType.Url, QrMode.Dynamic, new() { ["url"] = "https://example.com" })));
        async Task Scan(int daysAgo, bool bot = false)
        {
            var at = _app.Clock.Now.UtcDateTime.AddDays(-daysAgo);
            await _app.AsPlatform<IScanStore>(s => s.SaveAsync([new(ScanEvent.Create(Org, code.Id, at, "Mobile", "Chrome", "Android", "IN", null, bot), DateOnly.FromDateTime(at))]));
        }
        await Scan(0); await Scan(0); await Scan(2); await Scan(1, bot: true); await Scan(8);
        var today = DateOnly.FromDateTime(_app.Clock.Now.UtcDateTime);

        var report = await _app.Call<IAnalyticsService, AnalyticsSummary>(a => a.GetSummaryAsync(Org, new(today.AddDays(-6), today)));

        Assert.Equal((3, 1, 1), (report.Scans, report.PreviousScans, report.FilteredBots));
        Assert.Equal([0, 0, 0, 0, 1, 0, 2], report.Daily.Select(d => (int)d.Scans));
        Assert.Equal(new CategoryScans("Mobile", 3), Assert.Single(report.Devices));
        Assert.Null(report.DetailsFrom);
        // The longest report ending today still has its details; one day earlier does not.
        Assert.Null((await _app.Call<IAnalyticsService, AnalyticsSummary>(a => a.GetSummaryAsync(Org, new(today.AddDays(-365), today)))).DetailsFrom);
        Assert.Equal(today.AddDays(-365), (await _app.Call<IAnalyticsService, AnalyticsSummary>(a => a.GetSummaryAsync(Org, new(today.AddDays(-366), today.AddDays(-1))))).DetailsFrom);
        var csv = System.Text.Encoding.UTF8.GetString((await _app.Call<IAnalyticsService, Application.Common.Models.FileResult>(a => a.ExportAsync(Org, new()))).Content);
        Assert.Contains(",'=Menu,2,0", csv);
        await Assert.ThrowsAsync<AppException>(() => _app.Call<IAnalyticsService, AnalyticsSummary>(a => a.GetSummaryAsync(Org, new(today, today.AddDays(-1)))));
    }
}
