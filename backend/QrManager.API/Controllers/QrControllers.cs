using Microsoft.AspNetCore.Mvc;
using QrManager.API.Authorization;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Analytics;
using QrManager.Application.Services.Campaigns;
using QrManager.Application.Services.Organizations;
using QrManager.Application.Services.QrCodes;

namespace QrManager.API.Controllers;

[Route("api/v1/qr-codes")]
public sealed class QrCodeController(IQrCodeService codes) : BaseApiController
{
    [RequirePermission("qr.view"), HttpGet]
    public async Task<IActionResult> List([FromQuery] QrCodeListQuery query, CancellationToken ct) => OkResponse(await codes.ListAsync(OrgId, query, ct));

    [RequirePermission("qr.view"), HttpGet("tags")]
    public async Task<IActionResult> Tags(CancellationToken ct) => OkResponse(await codes.ListTagsAsync(OrgId, ct));

    [RequirePermission("qr.create"), HttpPost]
    public async Task<IActionResult> Create(CreateQrCodeRequest body, CancellationToken ct) => OkResponse(await codes.CreateAsync(OrgId, body, ct));

    [RequirePermission("qr.view"), HttpGet("{id:long}")]
    public async Task<IActionResult> Get(long id, CancellationToken ct) => OkResponse(await codes.GetAsync(OrgId, id, ct));

    [RequirePermission("qr.update"), HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, UpdateQrCodeRequest body, CancellationToken ct) => OkResponse(await codes.UpdateAsync(OrgId, id, body, ct));

    [RequirePermission("qr.update"), HttpPut("{id:long}/design")]
    public async Task<IActionResult> UpdateDesign(long id, QrDesignSpec body, CancellationToken ct) => OkResponse(await codes.UpdateDesignAsync(OrgId, id, body, ct));

    [RequirePermission("qr.update"), HttpPut("{id:long}/destination")]
    public async Task<IActionResult> ChangeDestination(long id, ChangeDestinationRequest body, CancellationToken ct) => OkResponse(await codes.ChangeDestinationAsync(OrgId, id, body, ct));

    [RequirePermission("qr.view"), HttpGet("{id:long}/destinations")]
    public async Task<IActionResult> Destinations(long id, CancellationToken ct) => OkResponse(await codes.ListDestinationsAsync(OrgId, id, ct));

    /// <summary>Archiving needs qr.archive, pausing and activating qr.update; the service checks which.</summary>
    [RequirePermission("qr.view"), HttpPut("{id:long}/status")]
    public async Task<IActionResult> ChangeStatus(long id, ChangeLifecycleRequest body, CancellationToken ct) => OkResponse(await codes.ChangeStatusAsync(OrgId, id, body.Status, ct));

    [RequirePermission("qr.view"), HttpGet("{id:long}/export")]
    public async Task<IActionResult> Export(long id, CancellationToken ct, [FromQuery] string format = "svg", [FromQuery] int size = 1000) => FileResponse(await codes.ExportAsync(OrgId, id, format, size, ct));
}

[Route("api/v1/templates")]
public sealed class TemplateController(ITemplateService templates) : BaseApiController
{
    [RequirePermission("template.view"), HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => OkResponse(await templates.ListAsync(OrgId, ct));

    [RequirePermission("template.manage"), HttpPost]
    public async Task<IActionResult> Create(SaveTemplateRequest body, CancellationToken ct) => OkResponse(await templates.SaveAsync(OrgId, null, body, ct));

    [RequirePermission("template.manage"), HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, SaveTemplateRequest body, CancellationToken ct) => OkResponse(await templates.SaveAsync(OrgId, id, body, ct));

    [RequirePermission("template.manage"), HttpDelete("{id:long}")]
    public async Task<IActionResult> Archive(long id, CancellationToken ct)
    {
        await templates.ArchiveAsync(OrgId, id, ct);
        return Done("Template archived.");
    }
}

[Route("api/v1/campaigns")]
public sealed class CampaignController(ICampaignService campaigns) : BaseApiController
{
    [RequirePermission("campaign.view"), HttpGet]
    public async Task<IActionResult> List([FromQuery] PagedQuery query, CancellationToken ct) => OkResponse(await campaigns.ListAsync(OrgId, query, ct));

    [RequirePermission("campaign.view"), HttpGet("{id:long}")]
    public async Task<IActionResult> Get(long id, CancellationToken ct) => OkResponse(await campaigns.GetAsync(OrgId, id, ct));

    [RequirePermission("campaign.manage"), HttpPost]
    public async Task<IActionResult> Create(SaveCampaignRequest body, CancellationToken ct) => OkResponse(await campaigns.SaveAsync(OrgId, null, body, ct));

    [RequirePermission("campaign.manage"), HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, SaveCampaignRequest body, CancellationToken ct) => OkResponse(await campaigns.SaveAsync(OrgId, id, body, ct));

    [RequirePermission("campaign.manage"), HttpPut("{id:long}/status")]
    public async Task<IActionResult> ChangeStatus(long id, ChangeStatusRequest body, CancellationToken ct) => OkResponse(await campaigns.ChangeStatusAsync(OrgId, id, body.Status, ct));

    [RequirePermission("campaign.manage"), HttpPost("{id:long}/qr-codes")]
    public async Task<IActionResult> AddCodes(long id, CampaignCodesRequest body, CancellationToken ct)
    {
        await campaigns.AddCodesAsync(OrgId, id, body.QrCodeIds, ct);
        return Done("QR codes added.");
    }

    [RequirePermission("campaign.manage"), HttpDelete("{id:long}/qr-codes/{qrCodeId:long}")]
    public async Task<IActionResult> RemoveCode(long id, long qrCodeId, CancellationToken ct)
    {
        await campaigns.RemoveCodeAsync(OrgId, id, qrCodeId, ct);
        return Done("QR code removed from the campaign.");
    }
}

[Route("api/v1/bulk-jobs")]
[RequirePermission("bulk.manage")]
public sealed class BulkController(IBulkService bulk) : BaseApiController
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => OkResponse(await bulk.ListAsync(OrgId, ct));

    [HttpPost]
    public async Task<IActionResult> Run(BulkRequest body, CancellationToken ct) => OkResponse(await bulk.RunAsync(OrgId, body, ct));

    [HttpGet("{id:long}/download")]
    public async Task<IActionResult> Download(long id, CancellationToken ct, [FromQuery] string format = "svg") => FileResponse(await bulk.DownloadAsync(OrgId, id, format, ct));
}

[Route("api/v1/analytics")]
public sealed class AnalyticsController(IAnalyticsService analytics) : BaseApiController
{
    [RequirePermission("qr.view"), HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard(CancellationToken ct) => OkResponse(await analytics.GetDashboardAsync(OrgId, ct));

    [RequirePermission("analytics.view"), HttpGet("summary")]
    public async Task<IActionResult> Summary([FromQuery] AnalyticsQuery query, CancellationToken ct) => OkResponse(await analytics.GetSummaryAsync(OrgId, query, ct));

    [RequirePermission("analytics.view"), HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery] AnalyticsQuery query, CancellationToken ct) => FileResponse(await analytics.ExportAsync(OrgId, query, ct));
}
