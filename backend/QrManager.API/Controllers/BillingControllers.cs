using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using QrManager.API.Authorization;
using QrManager.API.Startup;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Platform;

namespace QrManager.API.Controllers;

public sealed record ConfirmPaymentBody(string Reference);
public sealed record ReviewReportBody(bool Block);
public sealed record BlockDomainBody(string Domain, string? Reason = null);
public sealed record DomainStatusBody(bool IsActive);

[Route("api/v1/billing")]
public sealed class BillingController(IBillingService billing) : BaseApiController
{
    [RequirePermission("billing.view"), HttpGet("plans")]
    public async Task<IActionResult> Plans(CancellationToken ct) => OkResponse(await billing.ListPlansAsync(ct));

    [RequirePermission("billing.view"), HttpGet("subscription")]
    public async Task<IActionResult> Subscription(CancellationToken ct) => OkResponse(await billing.GetSubscriptionAsync(OrgId, ct));

    [RequirePermission("billing.view"), HttpGet("invoices")]
    public async Task<IActionResult> Invoices(CancellationToken ct) => OkResponse(await billing.ListInvoicesAsync(OrgId, ct));

    [RequirePermission("billing.manage"), HttpPost("checkout")]
    public async Task<IActionResult> Checkout(CheckoutRequest body, CancellationToken ct) => OkResponse(await billing.CheckoutAsync(OrgId, body, ct));

    [RequirePermission("billing.manage"), HttpPost("invoices/{id:long}/void")]
    public async Task<IActionResult> VoidInvoice(long id, CancellationToken ct)
    {
        await billing.VoidInvoiceAsync(OrgId, id, ct);
        return Done("Invoice cancelled.");
    }

    [RequirePermission("billing.manage"), HttpPost("subscription/cancel")]
    public async Task<IActionResult> Cancel(CancellationToken ct)
    {
        await billing.CancelAsync(OrgId, ct);
        return Done("The subscription won't renew.");
    }
}

[Route("api/v1/api-keys")]
[RequirePermission("api.manage")]
public sealed class ApiKeyController(IApiKeyService keys) : BaseApiController
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => OkResponse(await keys.ListAsync(OrgId, ct));

    [HttpGet("scopes")]
    public IActionResult Scopes() => OkResponse(ApiKeyService.AllowedScopes);

    [HttpPost]
    public async Task<IActionResult> Create(CreateApiKeyRequest body, CancellationToken ct) => OkResponse(await keys.CreateAsync(OrgId, body, ct));

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Revoke(long id, CancellationToken ct)
    {
        await keys.RevokeAsync(OrgId, id, ct);
        return Done("API key revoked.");
    }
}

/// <summary>The log of requests made with the organization's API keys.</summary>
[Route("api/v1/api-keys/usage")]
[RequirePermission("api.manage")]
public sealed class ApiUsageController(IApiUsageService usage) : BaseApiController
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] ApiUsageQuery query, CancellationToken ct) => OkResponse(await usage.ListAsync(OrgId, query, ct));

    [HttpGet("summary")]
    public async Task<IActionResult> Summary([FromQuery] ApiUsageQuery query, CancellationToken ct) => OkResponse(await usage.GetSummaryAsync(OrgId, query, ct));
}

[Route("api/v1/public/abuse-reports")]
public sealed class AbuseReportController(IPlatformService platform) : BaseApiController
{
    [AllowAnonymous, HttpPost, EnableRateLimiting(RateLimits.PublicForm)]
    public async Task<IActionResult> Report(ReportAbuseRequest body, CancellationToken ct)
    {
        await platform.ReportAbuseAsync(body, ct);
        return Done("Thank you. We will review this link.");
    }
}

/// <summary>Antony Soft staff: customers and the plans they get at an agreed price.</summary>
[Route("api/v1/platform")]
[Authorize(Policy = PlatformAdminPolicy.Name)]
public sealed class CustomerController(ICustomerService customers, IBillingService billing) : BaseApiController
{
    [HttpGet("customers")]
    public async Task<IActionResult> List([FromQuery] PagedQuery query, CancellationToken ct) => OkResponse(await customers.ListAsync(query, ct));

    [HttpGet("plans")]
    public async Task<IActionResult> Plans(CancellationToken ct) => OkResponse(await billing.ListPlansAsync(ct));

    [HttpPost("customers/{id:long}/plan")]
    public async Task<IActionResult> AssignPlan(long id, AssignPlanRequest body, CancellationToken ct) => OkResponse(await billing.AssignPlanAsync(id, body, ct));

    [HttpPost("customers/{id:long}/invoices/{invoiceId:long}/void")]
    public async Task<IActionResult> VoidInvoice(long id, long invoiceId, CancellationToken ct)
    {
        await billing.VoidInvoiceForCustomerAsync(id, invoiceId, ct);
        return Done("Invoice cancelled.");
    }
}

/// <summary>Antony Soft staff: safety reviews and payment confirmation, across organizations.</summary>
[Route("api/v1/platform")]
[Authorize(Policy = PlatformAdminPolicy.Name)]
public sealed class PlatformController(IPlatformService platform, IBillingService billing) : BaseApiController
{
    [HttpGet("abuse-reports")]
    public async Task<IActionResult> Reports(CancellationToken ct, [FromQuery] bool openOnly = true) => OkResponse(await platform.ListReportsAsync(openOnly, ct));

    [HttpPost("abuse-reports/{id:long}/review")]
    public async Task<IActionResult> Review(long id, ReviewReportBody body, CancellationToken ct)
    {
        await platform.ReviewReportAsync(id, body.Block, ct);
        return Done(body.Block ? "The QR code is blocked." : "Report closed.");
    }

    [HttpGet("blocked-domains")]
    public async Task<IActionResult> Domains(CancellationToken ct) => OkResponse(await platform.ListBlockedDomainsAsync(ct));

    [HttpPost("blocked-domains")]
    public async Task<IActionResult> BlockDomain(BlockDomainBody body, CancellationToken ct) => OkResponse(await platform.BlockDomainAsync(body.Domain, body.Reason, ct));

    [HttpPut("blocked-domains/{id:long}")]
    public async Task<IActionResult> SetDomain(long id, DomainStatusBody body, CancellationToken ct)
    {
        await platform.SetDomainActiveAsync(id, body.IsActive, ct);
        return Done("Domain updated.");
    }

    [HttpGet("payments")]
    public async Task<IActionResult> Payments(CancellationToken ct) => OkResponse(await billing.ListPendingPaymentsAsync(ct));

    [HttpPost("payments/{id:long}/confirm")]
    public async Task<IActionResult> ConfirmPayment(long id, ConfirmPaymentBody body, CancellationToken ct)
    {
        await billing.ConfirmPaymentAsync(id, body.Reference, ct);
        return Done("Payment confirmed. The plan is active.");
    }
}
