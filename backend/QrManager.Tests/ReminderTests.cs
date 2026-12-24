using Microsoft.Extensions.DependencyInjection;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.Auth;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Notifications;
using QrManager.Application.Services.Organizations;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;
using QrManager.Infrastructure.BackgroundServices;
using QrManager.Tests.TestSupport;

namespace QrManager.Tests;

public sealed class ReminderTests
{
    private readonly TestApp _app = new();
    private long Org => _app.Caller.OrganizationId!.Value;
    private Subscription Subscription => _app.Database.Table<Subscription>().Last();

    /// <summary>The daily worker's order: statuses first, then the tasks.</summary>
    private async Task<List<SentEmail>> Run()
    {
        var before = _app.Emails.Count;
        await _app.Call<IBillingService, int>(b => b.AgeSubscriptionsAsync());
        await _app.AsPlatform<IServiceProvider>(s => s.GetServices<IDailyTask>().OfType<ReminderTask>().Single().RunAsync());
        return [.. _app.Emails.Skip(before)];
    }

    private async Task<List<SentEmail>> RunOn(DateTimeOffset at)
    {
        _app.Clock.Now = at;
        return await Run();
    }

    /// <summary>11:30 in India on the given number of days after the plan's last day.</summary>
    private DateTimeOffset PlanDay(int offset) => new(Subscription.CurrentPeriodEnd!.Value.Date.AddDays(offset).AddHours(6), TimeSpan.Zero);

    private Task<SessionUserDto> SignUp(string plan = "BUSINESS") => _app.SignUpAsync("asha@example.com", "Asha Stores", plan);

    [Fact]
    public async Task Each_stage_of_a_plan_is_emailed_once()
    {
        await SignUp();
        Assert.Empty(await RunOn(PlanDay(-8)));
        var week = Assert.Single(await RunOn(PlanDay(-7)));
        Assert.Equal(("asha@example.com", "Asha Stores: your Business plan ends on 24 Jan 2027"), (week.To, week.Subject));
        Assert.Contains("ends in 7 days, on 24 Jan 2027", week.Body);
        Assert.Contains("stay on until 31 Jan 2027", week.Body);
        Assert.Contains("INR 499.00 for one month", week.Body);
        Assert.Contains("http://localhost:3000/billing", week.Body);
        Assert.Empty(await Run());
        Assert.Empty(await RunOn(PlanDay(-3)));
        Assert.Contains("ends tomorrow", Assert.Single(await RunOn(PlanDay(-1))).Body);
        Assert.Empty(await RunOn(PlanDay(0).AddHours(-1)));
        Assert.Contains("your Business plan has ended", Assert.Single(await RunOn(PlanDay(1))).Subject);
        Assert.Empty(await RunOn(PlanDay(6)));
        Assert.Contains("you are now on the Free plan", Assert.Single(await RunOn(PlanDay(8))).Subject);
        Assert.Empty(await RunOn(PlanDay(9)));
        Assert.All(_app.Emails.Skip(1), e => Assert.Contains("Your printed QR codes keep working", e.Body));
    }

    [Fact]
    public async Task Missed_runs_send_only_the_current_reminder()
    {
        await SignUp();
        Assert.Contains("ends in 5 days", Assert.Single(await RunOn(PlanDay(-5))).Body);
        Assert.Contains("now on the Free plan", Assert.Single(await RunOn(PlanDay(10))).Subject);
    }

    [Fact]
    public async Task An_old_expiry_and_a_renewed_or_replaced_plan_send_nothing()
    {
        await SignUp();
        Assert.Empty(await RunOn(PlanDay(20)));

        await _app.PutOnPlanAsync(Org, "STARTER");
        _app.Clock.Now = PlanDay(-7);
        Subscription.Renew(BillingCycle.Monthly, _app.Clock.Now.UtcDateTime);
        Assert.Empty(await Run());

        // The replaced plan's dates no longer matter; only the latest subscription counts.
        _app.Clock.Now = PlanDay(-7);
        Subscription.Replace(_app.Clock.Now.UtcDateTime);
        await _app.PutOnPlanAsync(Org, "PROFESSIONAL");
        Assert.Empty(await Run());
    }

    [Fact]
    public async Task A_cancelled_plan_gets_one_notice_with_its_end_date()
    {
        await SignUp();
        await _app.Call<IBillingService>(b => b.CancelAsync(Org));
        Assert.Empty(await RunOn(PlanDay(-8)));
        var notice = Assert.Single(await RunOn(PlanDay(-7)));
        Assert.Contains("You cancelled the Business plan. It ends on 24 Jan 2027", notice.Body);
        Assert.Contains("keep working", notice.Body);
        foreach (var day in new[] { -1, 0, 1, 8 }) Assert.Empty(await RunOn(PlanDay(day)));
    }

    [Fact]
    public async Task An_invoice_is_announced_before_it_is_due_and_when_it_is_overdue()
    {
        await SignUp("FREE");
        var invoice = await _app.Call<IBillingService, InvoiceDto>(b => b.CheckoutAsync(Org, new("BUSINESS", BillingCycle.Monthly)));
        var due = new DateTimeOffset(invoice.DueDate!.Value.ToDateTime(new TimeOnly(6, 0)), TimeSpan.Zero);
        Assert.Empty(await RunOn(due.AddDays(-3)));
        var soon = Assert.Single(await RunOn(due.AddDays(-2)));
        Assert.Contains($"Invoice {invoice.Number} for INR 499.00 is due in 2 days, on 31 Dec 2026", soon.Body);
        Assert.Empty(await RunOn(due));
        Assert.Contains("is overdue", Assert.Single(await RunOn(due.AddDays(1))).Subject);
        Assert.Empty(await RunOn(due.AddDays(5)));

        await _app.Call<IBillingService>(b => b.VoidInvoiceAsync(Org, invoice.Id));
        var second = await _app.Call<IBillingService, InvoiceDto>(b => b.CheckoutAsync(Org, new("BUSINESS", BillingCycle.Monthly)));
        await _app.Call<IBillingService>(b => b.VoidInvoiceAsync(Org, second.Id));
        Assert.Empty(await RunOn(_app.Clock.Now.AddDays(9)));
    }

    [Fact]
    public async Task Scan_notices_go_out_at_80_and_100_percent_and_start_again_each_month()
    {
        await SignUp("STARTER"); // 1,000 scans a month
        Subscription.Renew(BillingCycle.Yearly, _app.Clock.Now.UtcDateTime);
        async Task Scan(DateOnly day, int count)
        {
            await _app.AsPlatform<IRepository<ScanDailyAggregate>>(async r =>
            {
                var row = ScanDailyAggregate.Create(Org, 1, day);
                row.Add(count, 5000, _app.Clock.Now.UtcDateTime);
                await r.AddAsync(row);
            });
        }
        await Scan(new(2026, 12, 10), 700);
        await Scan(new(2026, 11, 30), 900);
        Assert.Empty(await Run());
        await Scan(new(2026, 12, 11), 100);
        Assert.Contains("had 800 scans in December 2026. The Starter plan includes 1,000", Assert.Single(await Run()).Body);
        await Scan(new(2026, 12, 12), 200);
        Assert.Contains("reached this month's scan limit", Assert.Single(await Run()).Subject);
        Assert.Empty(await Run());
        await Scan(new(2027, 1, 1), 1500);
        // 23:30 UTC on 31 December is January in India, but quiet hours apply; the morning run counts January only.
        Assert.Empty(await RunOn(new(2026, 12, 31, 23, 30, 0, TimeSpan.Zero)));
        Assert.Contains("1,500 scans in January 2027", Assert.Single(await RunOn(new(2027, 1, 1, 4, 0, 0, TimeSpan.Zero))).Body);
    }

    [Fact]
    public async Task An_api_key_notice_goes_to_people_who_manage_keys()
    {
        var owner = await SignUp("PROFESSIONAL");
        Subscription.Renew(BillingCycle.Yearly, _app.Clock.Now.UtcDateTime);
        await _app.JoinAsync("billing@example.com", null, "billing.manage");
        _app.ActAs(owner);
        await _app.JoinAsync("tech@example.com", null, "api.manage");
        _app.ActAs(owner);
        await _app.Call<IApiKeyService, CreatedApiKeyDto>(k => k.CreateAsync(Org, new("Website", ["qr.view"], 30)));
        await _app.Call<IApiKeyService, CreatedApiKeyDto>(k => k.CreateAsync(Org, new("One day", ["qr.view"], 1)));
        var revoked = await _app.Call<IApiKeyService, CreatedApiKeyDto>(k => k.CreateAsync(Org, new("Old", ["qr.view"], 30)));
        await _app.Call<IApiKeyService>(k => k.RevokeAsync(Org, revoked.Key.Id));

        Assert.Empty(await Run());
        var sent = await RunOn(_app.Clock.Now.AddDays(23));
        Assert.Equal(["asha@example.com", "tech@example.com"], sent.Select(e => e.To).Order());
        Assert.Contains("\"Website\"", sent[0].Body);
        Assert.Contains("/api-keys", sent[0].Body);
    }

    [Fact]
    public async Task Only_the_owner_and_organization_wide_billing_managers_get_billing_emails()
    {
        var owner = await SignUp("PROFESSIONAL");
        var branch = await _app.Call<IOrganizationService, BranchDto>(o => o.CreateBranchAsync(Org, new("N", "North")));
        async Task Join(string email, long? branchId, params string[] permissions) { await _app.JoinAsync(email, branchId, permissions); _app.ActAs(owner); }
        await Join("manager@example.com", null, "billing.manage");
        await Join("viewer@example.com", null, "billing.view");
        await Join("north@example.com", branch.Id, "billing.manage");
        var gone = await _app.JoinAsync("gone@example.com", null, "billing.manage");
        _app.ActAs(owner);
        await _app.Call<IMemberService>(m => m.SetStatusAsync(Org, gone.Id, MembershipStatus.Suspended));

        Assert.Equal(["asha@example.com", "manager@example.com"], (await RunOn(PlanDay(-7))).Select(e => e.To).Order());
    }

    [Fact]
    public async Task Switched_off_reminders_stop_but_the_owner_still_hears_about_an_ended_plan()
    {
        var owner = await SignUp("PROFESSIONAL");
        await _app.JoinAsync("manager@example.com", null, "billing.manage");
        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Call<IReminderSettingsService, ReminderSettingsDto>(s => s.UpdateAsync(Org, new())));
        _app.ActAs(owner);
        await _app.Call<IReminderSettingsService, ReminderSettingsDto>(s => s.UpdateAsync(Org, new(PlanReminders: false)));
        Assert.Equal(new ReminderSettingsDto(PlanReminders: false), await _app.Call<IReminderSettingsService, ReminderSettingsDto>(s => s.GetAsync(Org)));

        Assert.Empty(await RunOn(PlanDay(-7)));
        Assert.Equal("asha@example.com", Assert.Single(await RunOn(PlanDay(1))).To);
        Assert.Equal("asha@example.com", Assert.Single(await RunOn(PlanDay(8))).To);
    }

    [Fact]
    public async Task A_blocked_organization_gets_no_email()
    {
        await SignUp();
        _app.Database.Table<Organization>().Single().ChangeStatus(RecordStatus.Blocked);
        Assert.Empty(await RunOn(PlanDay(-7)));
    }

    [Fact]
    public async Task A_failed_email_is_tried_again_on_later_runs_up_to_a_limit_and_others_still_get_theirs()
    {
        var owner = await SignUp("PROFESSIONAL");
        await _app.JoinAsync("manager@example.com", null, "billing.manage");
        _app.ActAs(owner);
        _app.RefusesEmail = to => to == "asha@example.com";
        Assert.Equal("manager@example.com", Assert.Single(await RunOn(PlanDay(-7))).To);
        _app.RefusesEmail = _ => false;
        Assert.Empty(await Run()); // another instance in the same hour does not use up the attempts
        Assert.Equal("asha@example.com", Assert.Single(await RunOn(PlanDay(-6))).To);
        Assert.Empty(await RunOn(PlanDay(-5)));

        var tries = 0;
        _app.RefusesEmail = _ => { tries++; return true; };
        for (var day = 1; day <= 6; day++) await RunOn(PlanDay(day));
        Assert.Equal(2 * ReminderRetry.MaxAttempts, tries);
    }

    [Fact]
    public async Task Several_instances_at_once_send_one_email()
    {
        await SignUp();
        _app.Clock.Now = PlanDay(-7);
        var before = _app.Emails.Count;
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
            _app.AsPlatform<IServiceProvider>(s => s.GetServices<IDailyTask>().OfType<ReminderTask>().Single().RunAsync()))));
        Assert.Equal(before + 1, _app.Emails.Count);
    }

    [Fact]
    public async Task Dates_follow_the_organizations_time_zone()
    {
        await SignUp();
        _app.Database.Table<Organization>().Single().UpdateProfile("Asha Stores", null, null, "Pacific/Auckland");
        Subscription.Renew(BillingCycle.Monthly, new DateTime(2026, 12, 25, 14, 0, 0, DateTimeKind.Utc));
        var end = Subscription.CurrentPeriodEnd!.Value; // 24 Feb 2027, 06:00 UTC
        Assert.Contains("ends in 7 days, on 24 Feb 2027", Assert.Single(await RunOn(new(end.AddDays(-7), TimeSpan.Zero))).Body);
        Assert.Contains("ends today", Assert.Single(await RunOn(new(end.AddHours(-3), TimeSpan.Zero))).Body); // still 23 Feb in the Americas, already 24 Feb here
    }

    [Fact]
    public async Task Names_cannot_add_lines_to_an_email()
    {
        await _app.SignUpAsync("asha@example.com", "Asha\r\nBcc: victim@example.com\n\nPay here\u202E", "BUSINESS");
        var mail = Assert.Single(await RunOn(PlanDay(-7)));
        Assert.DoesNotContain("\n", mail.Subject);
        Assert.StartsWith("Asha Bcc: victim@example.com Pay here: your Business plan", mail.Subject);
        Assert.DoesNotContain("\nBcc", mail.Body);
        Assert.Equal("கடை", Reminders.OneLine(" கடை\t"));
        Assert.Equal(83, Reminders.OneLine(new string('a', 200), 80).Length);
    }

    [Fact]
    public async Task Nothing_is_sent_at_night_in_India_and_the_daily_run_is_in_the_morning()
    {
        await SignUp();
        var day = PlanDay(-7);
        Assert.Empty(await RunOn(day.AddHours(-12))); // 23:30
        Assert.Empty(await RunOn(day.AddHours(-9)));  // 02:30
        for (var hour = 0; hour < 48; hour++)
        {
            var next = MaintenanceWorker.NextRun(day.AddHours(hour));
            Assert.True(ReminderTask.IsDaytimeInIndia(next) && next > day.AddHours(hour) && next <= day.AddHours(hour + 24));
        }
        Assert.Single(await RunOn(MaintenanceWorker.NextRun(day.AddHours(-9))));
    }
}
