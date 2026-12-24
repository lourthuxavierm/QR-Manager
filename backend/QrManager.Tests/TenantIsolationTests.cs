using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Analytics;
using QrManager.Application.Services.Auth;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Branding;
using QrManager.Application.Services.Campaigns;
using QrManager.Application.Services.Notifications;
using QrManager.Application.Services.CodeRules;
using QrManager.Application.Services.Organizations;
using QrManager.Application.Services.QrCodes;
using QrManager.Application.Services.Security;
using QrManager.Application.Services.Webhooks;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;
using QrManager.Tests.TestSupport;

namespace QrManager.Tests;

/// <summary>Organization A tries every operation with organization B's IDs, then branch and role limits inside one organization.</summary>
public sealed class TenantIsolationTests
{
    private readonly TestApp _app = new();
    private long Org => _app.Caller.OrganizationId!.Value;

    private Task<QrCodeDetail> Create(long? branch = null, string name = "Menu") => _app.Call<IQrCodeService, QrCodeDetail>(q =>
        q.CreateAsync(Org, new(name, QrType.Url, QrMode.Dynamic, new() { ["url"] = "https://example.com" }, branch)));

    private Task NotFound<TService>(Func<TService, Task> call) where TService : notnull => Assert.ThrowsAsync<NotFoundException>(() => _app.Call(call));

    [Fact]
    public async Task Another_organizations_records_look_missing_on_every_operation()
    {
        await _app.SignUpAsync("ravi@example.com", "Ravi Traders", "PROFESSIONAL");
        var code = await Create();
        var campaign = await _app.Call<ICampaignService, CampaignDto>(c => c.SaveAsync(Org, null, new("Diwali")));
        var branch = await _app.Call<IOrganizationService, BranchDto>(o => o.CreateBranchAsync(Org, new("BLR", "Bengaluru")));
        var template = await _app.Call<ITemplateService, TemplateDto>(t => t.SaveAsync(Org, null, new("Blue", null, new("#0A3D91"))));
        var job = await _app.Call<IBulkService, BulkResultDto>(b => b.RunAsync(Org, new("Job", "name,url\nA,example.com")));
        var key = await _app.Call<IApiKeyService, CreatedApiKeyDto>(k => k.CreateAsync(Org, new("Site", ["qr.view"])));
        var invoice = await _app.Call<IBillingService, InvoiceDto>(b => b.CheckoutAsync(Org, new("BUSINESS", BillingCycle.Monthly)));
        _app.Gateway.IsConfigured = true;
        var order = (await _app.Call<IOnlinePaymentService, PaymentSessionDto>(p => p.StartAsync(Org, invoice.Id))).OrderId!;
        var hook = (await _app.Call<IWebhookService, WebhookSecretDto>(w => w.CreateAsync(Org, new("https://hooks.example.com/a", ["qr_code.updated"])))).Webhook;
        await _app.Call<IWebhookService>(w => w.SendTestAsync(Org, hook.Id));
        var delivery = Assert.Single(_app.Database.Table<WebhookDelivery>());
        var role = _app.Database.Table<Role>().Single();
        var ravi = _app.Caller.UserId!.Value;

        await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        await NotFound<IQrCodeService>(q => q.GetAsync(Org, code.Id));
        await NotFound<IQrCodeService>(q => q.UpdateAsync(Org, code.Id, new("X")));
        await NotFound<IQrCodeService>(q => q.UpdateDesignAsync(Org, code.Id, new()));
        await NotFound<IQrCodeService>(q => q.ChangeDestinationAsync(Org, code.Id, new("https://evil.example")));
        await NotFound<IQrCodeService>(q => q.ChangeStatusAsync(Org, code.Id, QrLifecycleStatus.Paused));
        await NotFound<IQrCodeService>(q => q.ListDestinationsAsync(Org, code.Id));
        await NotFound<IQrCodeService>(q => q.ExportAsync(Org, code.Id, "svg", 500));
        await NotFound<ICodeRuleService>(r => r.GetAsync(Org, code.Id));
        await NotFound<ICodeRuleService>(r => r.SaveScheduleAsync(Org, code.Id, new(false)));
        await NotFound<ICodeRuleService>(r => r.SavePasswordAsync(Org, code.Id, new(true, "a-new-password")));
        await NotFound<ICodeRuleService>(r => r.SaveRulesAsync(Org, code.Id, new([])));
        await NotFound<ICodeRuleService>(r => r.TestAsync(Org, code.Id, new()));
        await NotFound<ICampaignService>(c => c.GetAsync(Org, campaign.Id));
        await NotFound<ICampaignService>(c => c.SaveAsync(Org, campaign.Id, new("X")));
        await NotFound<ICampaignService>(c => c.AddCodesAsync(Org, campaign.Id, [code.Id]));
        await NotFound<IOrganizationService>(o => o.UpdateBranchAsync(Org, branch.Id, new("X", "X")));
        await NotFound<ITemplateService>(t => t.SaveAsync(Org, template.Id, new("X", null, new())));
        await NotFound<IBulkService>(b => b.DownloadAsync(Org, job.JobId!.Value, "svg"));
        await NotFound<IApiKeyService>(k => k.RevokeAsync(Org, key.Key.Id));
        await NotFound<IBillingService>(b => b.VoidInvoiceAsync(Org, invoice.Id));
        await NotFound<IOnlinePaymentService>(p => p.StartAsync(Org, invoice.Id));
        await NotFound<IOnlinePaymentService>(p => p.ConfirmAsync(Org, invoice.Id, new(order, "pay_1", FakePaymentGateway.Sign(order, "pay_1"))));
        await NotFound<IWebhookService>(w => w.UpdateAsync(Org, hook.Id, new("https://evil.example/a", ["qr_code.updated"])));
        await NotFound<IWebhookService>(w => w.DeleteAsync(Org, hook.Id));
        await NotFound<IWebhookService>(w => w.RotateSecretAsync(Org, hook.Id));
        await NotFound<IWebhookService>(w => w.SendTestAsync(Org, hook.Id));
        await NotFound<IWebhookService>(w => w.ListDeliveriesAsync(Org, hook.Id, new(), null));
        await NotFound<IWebhookService>(w => w.SendAgainAsync(Org, hook.Id, delivery.Id));
        await NotFound<IAnalyticsService>(a => a.GetSummaryAsync(Org, new(QrCodeId: code.Id)));
        await NotFound<IMemberService>(m => m.SetStatusAsync(Org, ravi, MembershipStatus.Suspended));
        await NotFound<IMemberService>(m => m.ResetTwoStepAsync(Org, ravi));
        await NotFound<IMemberService>(m => m.InviteAsync(Org, new("new@example.com", role.Id)));

        // A foreign ID inside a request is refused too.
        await Assert.ThrowsAsync<AppException>(() => Create(branch.Id));
        var own = await _app.Call<ICampaignService, CampaignDto>(c => c.SaveAsync(Org, null, new("Mine")));
        await NotFound<ICampaignService>(c => c.AddCodesAsync(Org, own.Id, [code.Id]));

        Assert.Empty((await _app.Call<IQrCodeService, PagedResult<QrCodeListItem>>(q => q.ListAsync(Org, new()))).Items);
        var ownHook = (await _app.Call<IWebhookService, WebhookSecretDto>(w => w.CreateAsync(Org, new("https://hooks.example.com/b", ["qr_code.updated"])))).Webhook;
        await NotFound<IWebhookService>(w => w.SendAgainAsync(Org, ownHook.Id, delivery.Id));
        Assert.Equal(ownHook.Id, Assert.Single((await _app.Call<IWebhookService, WebhookListDto>(w => w.ListAsync(Org))).Webhooks).Id);
        Assert.DoesNotContain((await _app.Call<IAuditLogService, PagedResult<AuditLogDto>>(a => a.ListAsync(Org, new(1, 100), new("webhook", hook.Id)))).Items, _ => true);

        Assert.Empty(await _app.Call<ITemplateService, IReadOnlyList<TemplateDto>>(t => t.ListAsync(Org)));
        Assert.Single(await _app.Call<IMemberService, IReadOnlyList<MemberDto>>(m => m.ListAsync(Org)));
    }

    [Fact]
    public async Task Another_organizations_api_usage_and_reminder_choices_are_invisible()
    {
        await _app.SignUpAsync("ravi@example.com", "Ravi Traders", "PROFESSIONAL");
        var key = (await _app.Call<IApiKeyService, CreatedApiKeyDto>(k => k.CreateAsync(Org, new("Site", ["qr.view"])))).Key.Id;
        await _app.Call<IApiUsageService>(u => u.SaveAsync([new(Org, key, "GET", "/api/v1/qr-codes", 200, 5, null, _app.Clock.Now.UtcDateTime)]));
        await _app.Call<IReminderSettingsService, ReminderSettingsDto>(r => r.UpdateAsync(Org, new(false, false, false, false)));

        await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        await NotFound<IApiUsageService>(u => u.ListAsync(Org, new(ApiKeyId: key)));
        await NotFound<IApiUsageService>(u => u.GetSummaryAsync(Org, new(ApiKeyId: key)));
        Assert.Empty((await _app.Call<IApiUsageService, PagedResult<ApiCallDto>>(u => u.ListAsync(Org, new()))).Items);
        Assert.Equal(0, (await _app.Call<IApiUsageService, ApiUsageSummary>(u => u.GetSummaryAsync(Org, new()))).Requests);
        Assert.Equal(new ReminderSettingsDto(), await _app.Call<IReminderSettingsService, ReminderSettingsDto>(r => r.GetAsync(Org)));
    }

    [Fact]
    public async Task Domains_and_branding_belong_to_one_organization()
    {
        await _app.SignUpAsync("ravi@example.com", "Ravi Traders", "ENTERPRISE");
        var domain = await _app.Call<IDomainService, DomainDto>(d => d.AddAsync(Org, "qr.theirshop.com"));
        await _app.Call<IBrandingService, BrandingDto>(b => b.SaveAsync(Org, new("Ravi", null, "#0A3D91", null)));
        var owner = await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        await NotFound<IDomainService>(d => d.CheckAsync(Org, domain.Id));
        await NotFound<IDomainService>(d => d.SetDefaultAsync(Org, domain.Id));
        await NotFound<IDomainService>(d => d.SetRetiredAsync(Org, domain.Id, true));
        await NotFound<IDomainService>(d => d.RemoveAsync(Org, domain.Id));
        Assert.Empty((await _app.Call<IDomainService, DomainListDto>(d => d.ListAsync(Org))).Domains);
        Assert.Null((await _app.Call<IBrandingService, BrandingDto>(b => b.GetAsync(Org))).Brand);
        Assert.Null((await _app.Call<IBrandingService, WorkspaceBrandDto>(b => b.GetWorkspaceAsync(Org))).Brand);

        // The settings are for the whole organization, so a role for one branch is not enough.
        var branch = await _app.Call<IOrganizationService, BranchDto>(o => o.CreateBranchAsync(Org, new("N", "North")));
        await _app.JoinAsync("meena@example.com", branch.Id, "branding.manage");
        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Call<IDomainService, DomainDto>(d => d.AddAsync(Org, "qr.ashastores.com")));
        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Call<IBrandingService>(b => b.ResetAsync(Org)));
        Assert.Equal(owner.OrganizationId, Org);
    }

    [Fact]
    public async Task A_branch_role_sees_and_changes_only_its_branch()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        var north = await _app.Call<IOrganizationService, BranchDto>(o => o.CreateBranchAsync(Org, new("N", "North")));
        var south = await _app.Call<IOrganizationService, BranchDto>(o => o.CreateBranchAsync(Org, new("S", "South")));
        var (inNorth, inSouth, headOffice) = (await Create(north.Id, "North"), await Create(south.Id, "South"), await Create(null, "Head office"));

        await _app.JoinAsync("ravi@example.com", north.Id, "qr.view", "qr.create", "qr.update", "branches.view");

        Assert.Equal("North", Assert.Single((await _app.Call<IQrCodeService, PagedResult<QrCodeListItem>>(q => q.ListAsync(Org, new()))).Items).Name);
        await _app.Call<IQrCodeService, QrCodeDetail>(q => q.UpdateAsync(Org, inNorth.Id, new("North 2", north.Id)));
        await NotFound<IQrCodeService>(q => q.GetAsync(Org, inSouth.Id));
        await NotFound<IQrCodeService>(q => q.ChangeDestinationAsync(Org, headOffice.Id, new("https://example.com/x")));
        await _app.Call<ICodeRuleService, CodeRulesDto>(r => r.SavePasswordAsync(Org, inNorth.Id, new(true, "north-password")));
        await NotFound<ICodeRuleService>(r => r.SavePasswordAsync(Org, inSouth.Id, new(true, "north-password")));
        await NotFound<ICodeRuleService>(r => r.GetAsync(Org, headOffice.Id));
        await NotFound<IQrCodeService>(q => q.ChangeStatusAsync(Org, inNorth.Id, QrLifecycleStatus.Archived)); // no qr.archive
        await Assert.ThrowsAsync<ForbiddenException>(() => Create(south.Id));
        await Assert.ThrowsAsync<ForbiddenException>(() => Create(null));
        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Call<IQrCodeService, QrCodeDetail>(q => q.UpdateAsync(Org, inNorth.Id, new("Moved", south.Id))));
        Assert.Equal("North", Assert.Single(await _app.Call<IOrganizationService, IReadOnlyList<BranchDto>>(o => o.ListBranchesAsync(Org))).Name);
    }

    [Fact]
    public async Task No_one_can_give_or_take_more_access_than_they_have()
    {
        var owner = await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        var superAdmin = _app.Database.Table<Role>().Single();
        var other = await _app.JoinAsync("meena@example.com", null, "billing.manage");
        _app.ActAs(owner);
        var manager = await _app.JoinAsync("ravi@example.com", null, "users.view", "users.manage", "roles.manage", "qr.view");

        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Call<IMemberService, RoleDto>(m => m.SaveRoleAsync(Org, null, new("Power", null, ["billing.manage"]))));
        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Call<IMemberService>(m => m.SetRolesAsync(Org, manager.Id, new([new(superAdmin.Id)]))));
        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Call<IMemberService>(m => m.InviteAsync(Org, new("friend@example.com", superAdmin.Id))));
        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Call<IMemberService>(m => m.SetStatusAsync(Org, other.Id, MembershipStatus.Suspended)));
        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Call<IMemberService>(m => m.TransferOwnershipAsync(Org, manager.Id)));
        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Call<IMemberService>(m => m.SetStatusAsync(Org, owner.Id, MembershipStatus.Left)));
        await _app.Call<IMemberService, RoleDto>(m => m.SaveRoleAsync(Org, null, new("Reader", null, ["qr.view"])));
    }

    [Fact]
    public async Task Suspension_takes_effect_on_the_next_request()
    {
        var owner = await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        var member = await _app.JoinAsync("ravi@example.com", null, "qr.view");
        _app.ActAs(owner);
        await _app.Call<IMemberService>(m => m.SetStatusAsync(Org, member.Id, MembershipStatus.Suspended));
        _app.ActAs(member);
        Assert.False((await _app.Call<IAccessService, AccessContext>(a => a.GetAsync())).Has("qr.view"));
        await Assert.ThrowsAsync<SignInException>(() => _app.Call<IAuthService, SignInResult>(a => a.LoginAsync("ravi@example.com", TestApp.Password, null)));
    }

    [Fact]
    public async Task There_is_always_exactly_one_owner()
    {
        var owner = await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        var member = await _app.JoinAsync("ravi@example.com", null, "qr.view");
        _app.ActAs(owner);
        await _app.Call<IMemberService>(m => m.TransferOwnershipAsync(Org, member.Id));
        Assert.Equal(member.Id, Assert.Single(_app.Database.Table<OrganizationMembership>(), m => m.IsOwner).UserId);
        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Call<IMemberService>(m => m.TransferOwnershipAsync(Org, member.Id)));
    }
}
