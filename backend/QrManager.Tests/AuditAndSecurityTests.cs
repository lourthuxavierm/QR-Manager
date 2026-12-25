using System.Text;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Auth;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Campaigns;
using QrManager.Application.Services.Organizations;
using QrManager.Application.Services.QrCodes;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;
using QrManager.Tests.TestSupport;

namespace QrManager.Tests;

public sealed class AuditAndSecurityTests
{
    private readonly TestApp _app = new();
    private long Org => _app.Caller.OrganizationId!.Value;

    private Task<PagedResult<AuditLogDto>> List(AuditFilter? filter = null) => _app.Call<IAuditLogService, PagedResult<AuditLogDto>>(a => a.ListAsync(Org, new(1, 100), filter ?? new()));
    private Task<PagedResult<SecurityEventDto>> Security() => _app.Call<ISecurityEventService, PagedResult<SecurityEventDto>>(s => s.ListAsync(Org, new(1, 100)));
    private Task Rename(string name) => _app.Call<IOrganizationService, OrganizationDto>(o => o.UpdateAsync(Org, new(name, null, null, "Asia/Kolkata")));
    private async Task<AuthResult> Login(string email, string password) => (await _app.Call<IAuthService, SignInResult>(a => a.LoginAsync(email, password, null))).RequireSession();

    [Fact]
    public async Task The_address_is_kept_for_people_only_and_shown_only_with_the_extended_log()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        await Rename("Asha");
        var key = await _app.Call<IApiKeyService, CreatedApiKeyDto>(k => k.CreateAsync(Org, new("Website", ["qr.view", "qr.create"])));
        _app.Caller.UserId = null;
        _app.Caller.ApiKeyId = key.Key.Id;
        await _app.Call<IQrCodeService, QrCodeDetail>(q => q.CreateAsync(Org, new("Note", QrType.Text, QrMode.Static, new() { ["text"] = "Hello" })));

        var rows = _app.Database.Table<AuditLog>();
        Assert.Equal("8.8.4.4", rows.Single(l => l.ActionCode == "organization.updated").IpAddress);
        var byKey = rows.Single(l => l.ActionCode == "qr.created");
        Assert.Equal(AuditActorType.ApiKey, byKey.ActorType);
        Assert.Null(byKey.IpAddress);
        Assert.Null(byKey.UserAgent);

        _app.ActAs((await Login("asha@example.com", TestApp.Password)).User);
        var basic = (await List()).Items;
        Assert.Equal("Website", basic.Single(l => l.Action == "qr.created").ActorName);
        Assert.All(basic, l => Assert.Null(l.IpAddress));
        await Assert.ThrowsAsync<PlanLimitException>(() => List(new(From: _app.Clock.Now.UtcDateTime)));
        await Assert.ThrowsAsync<PlanLimitException>(() => List(new(PersonId: 1)));
        await Assert.ThrowsAsync<PlanLimitException>(() => _app.Call<IAuditLogService, FileResult>(a => a.ExportAsync(Org, null, new())));
        await Assert.ThrowsAsync<PlanLimitException>(Security);

        await _app.PutOnPlanAsync(Org, "ENTERPRISE");
        Assert.Equal("8.8.4.4", (await List()).Items.Single(l => l.Action == "organization.updated").IpAddress);
    }

    [Fact]
    public async Task The_platform_team_leaves_no_name_or_address_in_a_customers_log()
    {
        var staff = await _app.SignUpAsync("staff@example.com", "Antony Soft");
        var customer = await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        var invoice = await _app.Call<IBillingService, InvoiceDto>(b => b.CheckoutAsync(Org, new("BUSINESS", BillingCycle.Monthly)));
        _app.ActAs(staff);
        await _app.Call<IBillingService>(b => b.ConfirmPaymentAsync(_app.Database.Table<PaymentTransaction>().Single(p => p.InvoiceId == invoice.Id).Id, "UTR 1"));
        await _app.PutOnPlanAsync(customer.OrganizationId, "ENTERPRISE");
        _app.ActAs(customer);
        var row = (await List()).Items.Single(l => l.Action == "billing.payment_confirmed");
        Assert.Equal(AuditActorType.Staff, row.ActorType!.Value);
        Assert.Null(row.ActorName);
        Assert.Null(row.IpAddress);
    }

    [Fact]
    public async Task Filters_narrow_the_list()
    {
        var owner = await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        await _app.JoinAsync("ravi@example.com", null, "campaign.manage", "campaign.view");
        _app.Clock.Now += TimeSpan.FromDays(1);
        var from = _app.Clock.Now.UtcDateTime;
        var campaign = await _app.Call<ICampaignService, CampaignDto>(c => c.SaveAsync(Org, null, new("Diwali")));
        var ravi = _app.Caller.UserId!.Value;
        _app.ActAs(owner);
        await Rename("Asha");

        Assert.Equal("campaign.created", Assert.Single((await List(new(Group: "campaign"))).Items).Action);
        Assert.Equal(2, (await List(new(From: from))).TotalCount);
        Assert.DoesNotContain((await List(new(To: from))).Items, l => l.OccurredAt >= from);
        Assert.Equal(2, (await List(new(PersonId: ravi))).TotalCount); // joined, campaign
        Assert.Single((await List(new("campaign", campaign.Id))).Items);
        var options = await _app.Call<IAuditLogService, AuditOptionsDto>(a => a.GetOptionsAsync(Org));
        Assert.True(options is { Advanced: true, Security: true, People.Count: 2 });
    }

    [Fact]
    public async Task An_export_is_safe_to_open_and_is_audited()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        await _app.Call<IAuthService>(a => a.RenameAsync(_app.Caller.UserId!.Value, "=HYPERLINK(\"http://evil\")"));
        await Rename("Asha, \"best\"");
        var file = await _app.Call<IAuditLogService, FileResult>(a => a.ExportAsync(Org, null, new(Group: "organization")));
        var lines = Csv.Parse(Encoding.UTF8.GetString(file.Content).TrimStart('\uFEFF'));
        Assert.Equal(3, lines.Count);
        Assert.Equal("'=HYPERLINK(\"http://evil\")", lines[1][5]);
        Assert.All(lines, l => Assert.Equal(11, l.Count));
        Assert.Contains("\"rows\":2", _app.Database.Table<AuditLog>().Single(l => l.ActionCode == "audit.exported").NewValues);
    }

    [Fact]
    public async Task The_owner_sees_sign_ins_and_password_changes()
    {
        var owner = await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        for (var i = 0; i < 5; i++) await Assert.ThrowsAsync<SignInException>(() => Login("asha@example.com", "wrong"));
        await Assert.ThrowsAsync<SignInException>(() => Login("asha@example.com", "wrong")); // locked: not recorded again
        await Assert.ThrowsAsync<SignInException>(() => Login("nobody@example.com", "wrong"));
        await _app.Call<IAuthService>(a => a.RequestPasswordResetAsync("asha@example.com"));
        await _app.Call<IAuthService>(a => a.ResetPasswordAsync(_app.Emails[^1].Token, "another-good-secret"));

        var events = (await Security()).Items;
        Assert.Equal(4, events.Count(e => e.Event == SecurityEvents.SignInFailed));
        Assert.Single(events, e => e.Event == SecurityEvents.AccountLocked);
        Assert.Single(events, e => e.Event == SecurityEvents.PasswordReset);
        Assert.Single(events, e => e.Event == SecurityEvents.SignedIn);
        Assert.All(events, e => Assert.Equal("8.8.4.4", e.IpAddress));

        await _app.JoinAsync("ravi@example.com", null, "audit.view");
        await Assert.ThrowsAsync<ForbiddenException>(Security);
        Assert.False((await _app.Call<IAuditLogService, AuditOptionsDto>(a => a.GetOptionsAsync(Org))).Security);
        _app.Clock.Now += TimeSpan.FromDays(367);
        await _app.AsPlatform<IEnumerable<IDailyTask>>(t => t.Single(x => x.Name == "security event retention").RunAsync());
        Assert.Empty(_app.Database.Table<SecurityEvent>());
    }

    [Fact]
    public async Task An_owner_learns_nothing_about_a_members_other_organization()
    {
        var other = await _app.SignUpAsync("ravi@example.com", "Ravi Traders", "ENTERPRISE");
        await Assert.ThrowsAsync<SignInException>(() => Login("ravi@example.com", "wrong")); // before he joined
        var asha = await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        var role = await _app.Call<IMemberService, RoleDto>(m => m.SaveRoleAsync(Org, null, new("Reader", null, ["qr.view"])));
        await _app.Call<IMemberService>(m => m.InviteAsync(Org, new("ravi@example.com", role.Id)));
        await _app.Call<IAuthService, SignInResult>(a => a.AcceptInvitationAsync(_app.Emails[^1].Token, null, TestApp.Password, null));

        await Login("ravi@example.com", TestApp.Password); // opens Ravi Traders, his first organization
        await Assert.ThrowsAsync<SignInException>(() => Login("ravi@example.com", "wrong"));

        var seen = (await Security()).Items.Where(e => e.PersonName != null && e.Event != SecurityEvents.SignedIn || e.OccurredAt == default).ToList();
        var failed = Assert.Single(seen);
        Assert.Equal(SecurityEvents.SignInFailed, failed.Event);
        Assert.Null(failed.IpAddress);
        Assert.Null(failed.UserAgent);
        Assert.Equal(2, (await Security()).Items.Count(e => e.Event == SecurityEvents.SignedIn)); // Asha's sign-up and Ravi joining, not his own shop
        Assert.Equal("8.8.4.4", _app.Database.Table<SecurityEvent>().Single(e => e.OrganizationId == null).IpAddress);

        _app.ActAs(other);
        Assert.Equal(2, (await Security()).Items.Count(e => e.Event == SecurityEvents.SignInFailed));
    }

    [Fact]
    public async Task A_refused_key_is_recorded_once_an_hour()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        var key = await _app.Call<IApiKeyService, CreatedApiKeyDto>(k => k.CreateAsync(Org, new("Website", ["qr.view"])));
        await _app.Call<IApiKeyService>(k => k.RevokeAsync(Org, key.Key.Id));
        Task<(long, long)?> Use(string secret) => _app.Call<IApiKeyService, (long, long)?>(k => k.AuthenticateAsync(secret));
        for (var i = 0; i < 3; i++) Assert.Null(await Use(key.Secret));
        Assert.Null(await Use("qrm_unknownprefx_" + new string('a', 43)));
        var refused = Assert.Single((await Security()).Items, e => e.Event == SecurityEvents.ApiKeyRefused);
        Assert.Equal("Website", refused.ApiKeyName);
        Assert.Equal("revoked", refused.Reason);
        _app.Clock.Now += TimeSpan.FromHours(2);
        await Use(key.Secret);
        Assert.Equal(2, (await Security()).Items.Count(e => e.Event == SecurityEvents.ApiKeyRefused));
    }

    [Fact]
    public async Task Reusing_a_copied_session_is_recorded_as_serious()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        var session = await Login("asha@example.com", TestApp.Password);
        await _app.Call<IAuthService, AuthResult>(a => a.RefreshAsync(session.RefreshToken, null));
        _app.Clock.Now += RefreshToken.RepeatWindow;
        for (var i = 0; i < 2; i++) await Assert.ThrowsAsync<SignInException>(() => _app.Call<IAuthService, AuthResult>(a => a.RefreshAsync(session.RefreshToken, null)));
        Assert.Equal(SecuritySeverity.High, Assert.Single((await Security()).Items, e => e.Event == SecurityEvents.SessionsRevoked).Severity);
    }
}
