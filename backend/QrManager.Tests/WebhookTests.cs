using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Auth;
using QrManager.Application.Services.QrCodes;
using QrManager.Application.Services.Security;
using QrManager.Application.Services.Webhooks;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;
using QrManager.Infrastructure.Services;
using QrManager.Tests.TestSupport;

namespace QrManager.Tests;

public sealed class WebhookTests
{
    private const string Url = "https://hooks.example.com/qr";
    private readonly TestApp _app = new();
    private long Org => _app.Caller.OrganizationId!.Value;
    private List<WebhookDelivery> Deliveries => _app.Database.Table<WebhookDelivery>();

    private Task<WebhookSecretDto> CreateHook(params string[] events) => _app.Call<IWebhookService, WebhookSecretDto>(w =>
        w.CreateAsync(Org, new(Url, [.. events.DefaultIfEmpty("qr_code.created")])));

    private Task<QrCodeDetail> CreateCode() => _app.Call<IQrCodeService, QrCodeDetail>(q =>
        q.CreateAsync(Org, new("Menu", QrType.Url, QrMode.Dynamic, new() { ["url"] = "https://example.com/menu" })));

    private async Task<int> Deliver()
    {
        // The worker has no signed-in caller.
        var (user, org) = (_app.Caller.UserId, _app.Caller.OrganizationId);
        (_app.Caller.UserId, _app.Caller.OrganizationId) = (null, null);
        var claim = Guid.NewGuid().ToString("N");
        IReadOnlyList<long> ids = [];
        await _app.AsPlatform<IWebhookStore>(async s => ids = await s.ClaimAsync(claim, 100, 100, TimeSpan.FromMinutes(1)));
        foreach (var id in ids) await _app.AsPlatform<IWebhookDeliveryService>(d => d.DeliverAsync(id, claim));
        (_app.Caller.UserId, _app.Caller.OrganizationId) = (user, org);
        return ids.Count;
    }

    [Fact]
    public async Task An_event_arrives_signed_with_only_public_fields()
    {
        var owner = await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        var hook = await CreateHook("qr_code.created", "member.joined");
        var code = await CreateCode();
        await _app.JoinAsync("ravi@example.com", null, "qr.view");
        _app.ActAs(owner);
        await Deliver();

        var (first, second) = (_app.WebhookReceiver.Received[0], _app.WebhookReceiver.Received[1]);
        var json = JsonDocument.Parse(first.Body).RootElement;
        Assert.Equal("qr_code.created", json.GetProperty("type").GetString());
        Assert.Equal("2026-12-24T06:00:00Z", json.GetProperty("created_at").GetString());
        Assert.Equal(Org, json.GetProperty("organization_id").GetInt64());
        Assert.Equal(code.Id, json.GetProperty("data").GetProperty("id").GetInt64());
        Assert.Equal("dynamic", json.GetProperty("data").GetProperty("mode").GetString());
        Assert.Equal("https://example.com/menu", json.GetProperty("data").GetProperty("destination_url").GetString());
        Assert.Equal(json.GetProperty("id").GetString(), first.Headers["QrManager-Event-Id"]);
        Assert.DoesNotContain("ravi@example.com", second.Body);

        var parts = first.Headers[WebhookSignature.Header].Split(',');
        var expected = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(hook.Secret), Encoding.UTF8.GetBytes($"{parts[0][2..]}.{first.Body}")));
        Assert.Equal("v1=" + expected, parts[1]);
        Assert.Equal(_app.Clock.Now.ToUnixTimeSeconds().ToString(), parts[0][2..]);
    }

    [Fact]
    public async Task Archiving_has_its_own_event_and_other_events_are_not_queued()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        await CreateHook("qr_code.archived");
        var code = await CreateCode();
        await _app.Call<IQrCodeService, QrCodeDetail>(q => q.ChangeStatusAsync(Org, code.Id, QrLifecycleStatus.Paused));
        Assert.Empty(Deliveries);
        await _app.Call<IQrCodeService, QrCodeDetail>(q => q.ChangeStatusAsync(Org, code.Id, QrLifecycleStatus.Archived));
        Assert.Equal("qr_code.archived", Assert.Single(Deliveries).EventType);
    }

    [Fact]
    public void Every_event_that_audit_rows_can_cause_is_listed_with_every_field_public()
    {
        var data = WebhookEvents.FromAudit("billing.payment_confirmed", 5, null, new { InvoiceNumber = "INV-1", reference = "UTR 123" })!.Value;
        Assert.Equal("""{"invoice_id":5,"invoice_number":"INV-1"}""", data.Data.ToJsonString());
        Assert.Equal("""{"id":7,"qr_code_id":9}""", WebhookEvents.FromAudit("campaign.code_removed", 7, new { qrCodeId = 9 }, null)!.Value.Data.ToJsonString());
        Assert.Null(WebhookEvents.FromAudit("api_key.created", 1, null, new { KeyName = "x" }));
    }

    [Fact]
    public async Task The_stored_secret_is_not_the_shown_one_and_the_old_one_signs_for_a_day()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        var hook = await CreateHook();
        Assert.StartsWith("protected:", Assert.Single(_app.Database.Table<WebhookEndpoint>()).SecretProtected);
        Assert.DoesNotContain(_app.Database.Table<AuditLog>(), l => (l.NewValues + l.OldValues).Contains(hook.Secret));

        var rotated = await _app.Call<IWebhookService, WebhookSecretDto>(w => w.RotateSecretAsync(Org, hook.Webhook.Id));
        Assert.NotEqual(hook.Secret, rotated.Secret);
        Assert.Equal(_app.Clock.Now.UtcDateTime.AddHours(24), rotated.Webhook.OldSecretUntil);
        await CreateCode();
        await Deliver();
        Assert.Equal(3, _app.WebhookReceiver.Received[^1].Headers[WebhookSignature.Header].Split(',').Length);

        _app.Clock.Now += TimeSpan.FromHours(25);
        await CreateCode();
        await Deliver();
        Assert.Equal(2, _app.WebhookReceiver.Received[^1].Headers[WebhookSignature.Header].Split(',').Length);
    }

    [Fact]
    public async Task Failures_are_retried_for_about_a_day_and_the_event_id_stays()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        await CreateHook();
        await CreateCode();
        _app.WebhookReceiver.Answer = () => new(500, "down", null);
        var start = _app.Clock.Now;
        var delivery = Assert.Single(Deliveries);
        while (delivery.Status == WebhookDeliveryStatus.Pending)
        {
            await Deliver();
            if (delivery.NextAttemptAt is not { } next) break;
            Assert.Equal(0, await Deliver()); // not before its time
            _app.Clock.Now = next;
        }

        Assert.Equal(WebhookDeliveryStatus.Failed, delivery.Status);
        Assert.Equal(8, _app.WebhookReceiver.Received.Count);
        Assert.InRange((_app.Clock.Now - start).TotalHours, 23, 26);
        Assert.Single(_app.WebhookReceiver.Received.Select(r => r.Headers["QrManager-Event-Id"]).Distinct());
        Assert.True(Assert.Single(_app.Database.Table<WebhookEndpoint>()).IsEnabled); // one bad day is not enough

        _app.WebhookReceiver.Answer = () => new(204, null, null);
        await _app.Call<IWebhookService>(w => w.SendAgainAsync(Org, delivery.WebhookEndpointId, delivery.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _app.Call<IWebhookService>(w => w.SendAgainAsync(Org, delivery.WebhookEndpointId, delivery.Id)));
        await Deliver();
        Assert.Equal(WebhookDeliveryStatus.Succeeded, delivery.Status);
        Assert.Null(Assert.Single(_app.Database.Table<WebhookEndpoint>()).FailingSince);
    }

    [Fact]
    public async Task An_endpoint_that_fails_for_days_is_turned_off_once_and_the_owner_is_told()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        await CreateHook();
        _app.WebhookReceiver.Answer = () => new(null, null, "No answer within 10 seconds.");
        _app.Emails.Clear();
        await CreateCode();
        await Deliver();
        for (var hour = 0; hour < 100; hour++)
        {
            _app.Clock.Now += TimeSpan.FromHours(1);
            if (hour is 30 or 60) { await CreateCode(); await CreateCode(); }
            await Deliver();
        }

        var endpoint = Assert.Single(_app.Database.Table<WebhookEndpoint>());
        Assert.False(endpoint.IsEnabled);
        Assert.NotNull(endpoint.TurnedOffAt);
        var mail = Assert.Single(_app.Emails);
        Assert.Equal("asha@example.com", mail.To);
        Assert.Contains("hooks.example.com", mail.Body);
        Assert.Equal(AuditActorType.System, Assert.Single(_app.Database.Table<AuditLog>(), l => l.ActionCode == "webhook.turned_off").ActorType);

        var on = await _app.Call<IWebhookService, WebhookDto>(w => w.UpdateAsync(Org, endpoint.Id, new(Url, ["qr_code.created"])));
        Assert.Null(on.TurnedOffByFailures);
        Assert.Null(on.FailingSince);
    }

    [Fact]
    public async Task After_the_plan_ends_nothing_is_sent_but_webhooks_can_be_turned_off_and_deleted()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        var hook = (await CreateHook("qr_code.created", "qr_code.updated")).Webhook;
        var code = await CreateCode();
        _app.Clock.Now += TimeSpan.FromDays(60);
        await Deliver();
        Assert.Empty(_app.WebhookReceiver.Received);
        Assert.Equal(WebhookDeliveryStatus.Cancelled, Assert.Single(Deliveries).Status);
        await _app.Call<IQrCodeService, QrCodeDetail>(q => q.UpdateAsync(Org, code.Id, new("New name")));
        Assert.Single(Deliveries);

        Assert.False((await _app.Call<IWebhookService, WebhookListDto>(w => w.ListAsync(Org))).IncludedInPlan);
        await Assert.ThrowsAsync<PlanLimitException>(() => CreateHook());
        await Assert.ThrowsAsync<PlanLimitException>(() => _app.Call<IWebhookService>(w => w.SendTestAsync(Org, hook.Id)));
        await _app.Call<IWebhookService, WebhookDto>(w => w.UpdateAsync(Org, hook.Id, new(Url, ["qr_code.created"], null, false)));
        await _app.Call<IWebhookService>(w => w.DeleteAsync(Org, hook.Id));
        Assert.Empty(_app.Database.Table<WebhookEndpoint>());
    }

    [Theory]
    [InlineData("http://example.com/hook")]
    [InlineData("https://example.com:8443/hook")]
    [InlineData("https://127.0.0.1/hook")]
    [InlineData("https://8.8.8.8/hook")]
    [InlineData("https://0x7f.1/hook")]
    [InlineData("https://[::1]/hook")]
    [InlineData("https://localhost/hook")]
    [InlineData("https://user:pass@example.com/hook")]
    [InlineData("ftp://example.com")]
    public async Task Unsafe_links_are_refused(string url)
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        await Assert.ThrowsAsync<AppException>(() => _app.Call<IWebhookService, WebhookSecretDto>(w => w.CreateAsync(Org, new(url, ["qr_code.created"]))));
    }

    [Fact]
    public async Task There_is_a_limit_and_unknown_events_are_refused()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        await Assert.ThrowsAsync<AppException>(() => CreateHook("webhook.test"));
        for (var i = 0; i < WebhookEndpoint.MaxPerOrganization; i++) await CreateHook();
        await Assert.ThrowsAsync<AppException>(() => CreateHook());
    }

    [Fact]
    public async Task A_branch_role_can_not_manage_webhooks()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        var branch = await _app.Call<Application.Services.Organizations.IOrganizationService, Application.Services.Organizations.BranchDto>(o => o.CreateBranchAsync(Org, new("N", "North")));
        await _app.JoinAsync("ravi@example.com", branch.Id, "webhooks.manage");
        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Call<IWebhookService, WebhookListDto>(w => w.ListAsync(Org)));
        await Assert.ThrowsAsync<ForbiddenException>(() => CreateHook());
    }

    [Fact]
    public async Task Two_workers_never_take_the_same_row_and_one_customer_can_not_take_every_slot()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        await CreateHook();
        for (var i = 0; i < 10; i++) await CreateCode();
        await _app.SignUpAsync("ravi@example.com", "Ravi Traders", "PROFESSIONAL");
        await CreateHook();
        await CreateCode();

        async Task<IReadOnlyList<long>> Claim(string by)
        {
            IReadOnlyList<long> ids = [];
            await _app.AsPlatform<IWebhookStore>(async s => ids = await s.ClaimAsync(by, 32, 4, TimeSpan.FromMinutes(2)));
            return ids;
        }
        Assert.Equal(5, (await Claim("a")).Count);
        Assert.Empty(await Claim("b"));
        _app.Clock.Now += TimeSpan.FromMinutes(3); // worker a died
        Assert.Equal(5, (await Claim("b")).Count);
    }

    [Fact]
    public async Task The_daily_summary_is_written_once_for_each_finished_day()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        await CreateHook(WebhookEvents.DailySummary);
        var code = await CreateCode();
        await _app.AsPlatform<IRepository<ScanDailyAggregate>>(async r =>
        {
            var day = ScanDailyAggregate.Create(Org, code.Id, new DateOnly(2026, 12, 24));
            day.Add(12, 3, _app.Clock.Now.UtcDateTime);
            await r.AddAsync(day);
        });
        Task Run() => _app.AsPlatform<IEnumerable<IDailyTask>>(t => t.Single(x => x.Name == "webhook scan summaries").RunAsync());
        await Run();
        Assert.Empty(Deliveries); // the day is not over
        _app.Clock.Now += TimeSpan.FromDays(1);
        await Run();
        await Run();
        Assert.Contains("""{"date":"2026-12-24","timezone":"Asia/Kolkata","scans":12,"scanned_qr_codes":1,"top_qr_codes":[{"id":""", Assert.Single(Deliveries).Payload);
        _app.Clock.Now += TimeSpan.FromDays(2); // a skipped day is caught up
        await Run();
        Assert.Equal(3, Deliveries.Count);
        _app.Clock.Now += TimeSpan.FromDays(40);
        await _app.AsPlatform<IEnumerable<IDailyTask>>(t => t.Single(x => x.Name == "webhook delivery retention").RunAsync());
        Assert.Empty(Deliveries);
    }

    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("1.1.1.1", true)]
    [InlineData("172.15.0.1", true)]
    [InlineData("172.32.0.1", true)]
    [InlineData("2606:4700::1111", true)]
    [InlineData("::ffff:8.8.8.8", true)]
    [InlineData("0.0.0.0", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("127.8.8.8", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("168.63.129.16", false)]
    [InlineData("172.16.0.1", false)]
    [InlineData("172.31.255.255", false)]
    [InlineData("192.0.0.1", false)]
    [InlineData("192.168.1.1", false)]
    [InlineData("198.18.0.1", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("240.0.0.1", false)]
    [InlineData("255.255.255.255", false)]
    [InlineData("::", false)]
    [InlineData("::1", false)]
    [InlineData("::ffff:127.0.0.1", false)]
    [InlineData("::ffff:169.254.169.254", false)]
    [InlineData("::ffff:10.0.0.1", false)]
    [InlineData("::127.0.0.1", false)]
    [InlineData("64:ff9b::a9fe:a9fe", false)]
    [InlineData("fe80::1", false)]
    [InlineData("fc00::1", false)]
    [InlineData("fd00:ec2::254", false)]
    [InlineData("ff02::1", false)]
    [InlineData("2001::1", false)]
    [InlineData("2001:db8::1", false)]
    [InlineData("2002:7f00:1::", false)]
    public void Only_public_addresses_may_be_used(string address, bool allowed) => Assert.Equal(allowed, PublicAddress.IsPublic(IPAddress.Parse(address)));

    [Theory]
    [InlineData("https://localhost/")]
    [InlineData("https://127.0.0.1/")]
    [InlineData("https://[::ffff:169.254.169.254]/latest/meta-data")]
    [InlineData("https://10.0.0.1/")]
    [InlineData("https://8.8.8.8:444/")]
    public async Task The_sender_refuses_the_address_when_it_connects(string url)
    {
        using var sender = new WebhookSender(WebhookSender.CreateHandler());
        var response = await sender.SendAsync(url, "{}", new Dictionary<string, string>());
        Assert.Null(response.Status);
        Assert.Equal("The address is not a public internet address, so we did not connect.", response.Error);
    }

    [Fact]
    public async Task The_sender_reads_at_most_one_kilobyte_and_does_not_follow_redirects()
    {
        Assert.False(WebhookSender.CreateHandler().AllowAutoRedirect);
        Assert.False(WebhookSender.CreateHandler().UseProxy);
        using var sender = new WebhookSender(new Answering(new string('a', 5000).Insert(3, "\0")));
        var response = await sender.SendAsync(Url, "{}", new Dictionary<string, string> { ["X-Test"] = "1" });
        Assert.Equal(200, response.Status);
        Assert.Equal(1023, response.Body!.Length);
    }

    private sealed class Answering(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
    }
}
