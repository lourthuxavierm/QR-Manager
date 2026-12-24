using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Auth;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Branding;
using QrManager.Application.Services.CodeRules;
using QrManager.Application.Services.QrCodes;
using QrManager.Application.Services.Security;
using QrManager.Application.Services.Webhooks;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;
using QrManager.Tests.TestSupport;

namespace QrManager.Tests;

/// <summary>Rules that need two features at once.</summary>
public sealed class FeatureInteractionTests
{
    private const string Agent = "Mozilla/5.0 (iPhone) Safari/604.1";
    private readonly TestApp _app = new();
    private long Org => _app.Caller.OrganizationId!.Value;

    private Task<QrCodeDetail> CreateCode() => _app.Call<IQrCodeService, QrCodeDetail>(q => q.CreateAsync(Org, new("Menu", QrType.Url, QrMode.Dynamic, new() { ["url"] = "https://example.com/menu" })));
    private Task<RedirectResult> Unlock(string code, string password, long? domainOwner) =>
        _app.Call<IRedirectService, RedirectResult>(r => r.UnlockAsync(code, password, "a", new(Agent, null, null, false, DomainOrganizationId: domainOwner)));

    [Fact]
    public async Task A_protected_code_on_a_custom_domain_opens_only_on_its_owners_host_and_survives_the_plan()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        var asha = Org;
        var domain = await _app.Call<IDomainService, DomainDto>(d => d.AddAsync(Org, "qr.ashastores.com"));
        _app.Dns.Publish(domain);
        _app.Clock.Now += TimeSpan.FromSeconds(11);
        await _app.Call<IDomainService, DomainCheckDto>(d => d.CheckAsync(Org, domain.Id));
        await _app.Call<IDomainService>(d => d.SetDefaultAsync(Org, domain.Id));
        var code = await CreateCode();
        Assert.StartsWith("https://qr.ashastores.com/", code.ShortUrl);
        await _app.Call<ICodeRuleService, CodeRulesDto>(r => r.SavePasswordAsync(Org, code.Id, new(true, "open sesame 42")));
        var shortCode = code.ShortUrl!.Split('/')[^1];

        // Another customer's host does not even say that the code asks for a password.
        Assert.Equal(new RedirectResult(RedirectOutcome.NotFound), await Unlock(shortCode, "open sesame 42", asha + 1));
        Assert.Equal(new RedirectResult(RedirectOutcome.NotFound), await _app.Call<IRedirectService, RedirectResult>(r => r.ResolveAsync(shortCode, new(Agent, null, null, false, DomainOrganizationId: asha + 1))));

        _app.Clock.Now += TimeSpan.FromDays(400); // long after the plan ended
        Assert.Equal(RedirectOutcome.WrongPassword, (await Unlock(shortCode, "wrong password", asha)).Outcome);
        Assert.Equal("https://example.com/menu", (await Unlock(shortCode, "open sesame 42", asha)).Url);
        Assert.Equal("https://example.com/menu", (await Unlock(shortCode, "open sesame 42", null)).Url);
    }

    [Fact]
    public async Task A_payment_reported_by_the_gateway_reaches_the_customers_webhook_once()
    {
        _app.Gateway.IsConfigured = true;
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        await _app.Call<IWebhookService, WebhookSecretDto>(w => w.CreateAsync(Org, new("https://hooks.example.com/a", ["payment.confirmed"])));
        var invoice = await _app.Call<IBillingService, InvoiceDto>(b => b.CheckoutAsync(Org, new("PROFESSIONAL", BillingCycle.Monthly)));
        var order = (await _app.Call<IOnlinePaymentService, PaymentSessionDto>(p => p.StartAsync(Org, invoice.Id))).OrderId!;
        var paid = new GatewayPayment("pay_1", order, invoice.Total, "INR", false, true, 0, null);
        (_app.Caller.UserId, _app.Caller.OrganizationId) = (null, null); // like the real endpoint
        await _app.Call<IOnlinePaymentService>(p => p.HandleWebhookAsync("razorpay", _app.Gateway.Event("evt_1", paid, GatewayEventKind.PaymentChanged), _ => null));
        await _app.Call<IOnlinePaymentService>(p => p.HandleWebhookAsync("razorpay", _app.Gateway.Event("evt_2", paid, GatewayEventKind.PaymentChanged), _ => null));

        Assert.Contains(invoice.Number, Assert.Single(_app.Database.Table<WebhookDelivery>()).Payload);
        Assert.Equal(AuditActorType.System, _app.Database.Table<AuditLog>().Single(a => a.ActionCode == "billing.payment_confirmed").ActorType);
    }

    [Fact]
    public async Task A_sign_in_counts_after_the_second_step_and_a_wrong_code_is_a_security_event()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        var me = _app.Caller.UserId!.Value;
        var key = (await _app.Call<ITwoStepService, TwoStepSetupDto>(t => t.BeginSetupAsync(me, TestApp.Password, null))).Key;
        string Code() => Totp.Code(Totp.FromBase32(key), Totp.Step(_app.Clock.Now));
        await _app.Call<ITwoStepService, RecoveryCodesDto>(t => t.ConfirmSetupAsync(me, Org, Code(), null));
        _app.Clock.Now += TimeSpan.FromMinutes(1);
        int Count(string type) => _app.Database.Table<SecurityEvent>().Count(e => e.EventType == type);
        var before = Count(SecurityEvents.SignedIn);

        var token = (await _app.Call<IAuthService, SignInResult>(a => a.LoginAsync("asha@example.com", TestApp.Password, null))).TwoStep!.Token;
        await Assert.ThrowsAsync<SignInException>(() => _app.Call<ITwoStepService, AuthResult>(t => t.CompleteSignInAsync(token, "000000", null)));
        Assert.Equal((before, 1), (Count(SecurityEvents.SignedIn), Count(SecurityEvents.SignInFailed)));

        await _app.Call<ITwoStepService, AuthResult>(t => t.CompleteSignInAsync(token, Code(), null));
        Assert.Equal(before + 1, Count(SecurityEvents.SignedIn));
    }
}
