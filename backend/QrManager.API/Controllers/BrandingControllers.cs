using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using QrManager.API.Authorization;
using QrManager.API.Startup;
using QrManager.Application.Services.Branding;

namespace QrManager.API.Controllers;

[Route("api/v1/branding")]
public sealed class BrandingController(IBrandingService branding) : BaseApiController
{
    /// <summary>For the sidebar and the create page of every member.</summary>
    [RequireMember, HttpGet("workspace")]
    public async Task<IActionResult> Workspace(CancellationToken ct) => OkResponse(await branding.GetWorkspaceAsync(OrgId, ct));

    [RequirePermission("branding.manage"), HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct) => OkResponse(await branding.GetAsync(OrgId, ct));

    [RequirePermission("branding.manage"), HttpPut]
    public async Task<IActionResult> Save(BrandDto body, CancellationToken ct) => OkResponse(await branding.SaveAsync(OrgId, body, ct));

    [RequirePermission("branding.manage"), HttpDelete]
    public async Task<IActionResult> Reset(CancellationToken ct)
    {
        await branding.ResetAsync(OrgId, ct);
        return Done("Branding removed.");
    }
}

[Route("api/v1/domains")]
[RequirePermission("branding.manage")]
public sealed class DomainController(IDomainService domains) : BaseApiController
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => OkResponse(await domains.ListAsync(OrgId, ct));

    [HttpPost]
    public async Task<IActionResult> Add(AddDomainRequest body, CancellationToken ct) => OkResponse(await domains.AddAsync(OrgId, body.Domain, ct));

    /// <summary>Limited, because each call makes DNS lookups.</summary>
    [HttpPost("{id:long}/check"), EnableRateLimiting(RateLimits.DnsCheck)]
    public async Task<IActionResult> Check(long id, CancellationToken ct) => OkResponse(await domains.CheckAsync(OrgId, id, ct));

    [HttpPut("default")]
    public async Task<IActionResult> SetDefault(DefaultDomainRequest body, CancellationToken ct)
    {
        await domains.SetDefaultAsync(OrgId, body.DomainId, ct);
        return Done("New codes use this domain now.");
    }

    [HttpPut("{id:long}/retired")]
    public async Task<IActionResult> SetRetired(long id, RetireDomainRequest body, CancellationToken ct)
    {
        await domains.SetRetiredAsync(OrgId, id, body.Retired, ct);
        return Done(body.Retired ? "Domain retired." : "Domain is available again.");
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Remove(long id, CancellationToken ct)
    {
        await domains.RemoveAsync(OrgId, id, ct);
        return Done("Domain removed.");
    }
}
