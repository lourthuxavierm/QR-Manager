using Microsoft.AspNetCore.Mvc;
using QrManager.API.Authorization;
using QrManager.Application.Services.CodeRules;

namespace QrManager.API.Controllers;

/// <summary>Schedule, password and visitor rules of a dynamic code. One GET returns all three, and every change answers with the same body.</summary>
[Route("api/v1/qr-codes/{id:long}")]
public sealed class CodeRulesController(ICodeRuleService rules, IConfiguration configuration) : BaseApiController
{
    [RequirePermission("qr.view"), HttpGet("rules")]
    public async Task<IActionResult> Get(long id, CancellationToken ct) => Answer(await rules.GetAsync(OrgId, id, ct));

    [RequirePermission("qr.update"), HttpPut("rules")]
    public async Task<IActionResult> SaveRules(long id, SaveVisitorRulesRequest body, CancellationToken ct) => Answer(await rules.SaveRulesAsync(OrgId, id, body, ct));

    [RequirePermission("qr.update"), HttpPut("schedule")]
    public async Task<IActionResult> SaveSchedule(long id, SaveScheduleRequest body, CancellationToken ct) => Answer(await rules.SaveScheduleAsync(OrgId, id, body, ct));

    [RequirePermission("qr.update"), HttpPut("password")]
    public async Task<IActionResult> SavePassword(long id, SaveCodePasswordRequest body, CancellationToken ct) => Answer(await rules.SavePasswordAsync(OrgId, id, body, ct));

    /// <summary>Changes nothing and counts no scan.</summary>
    [RequirePermission("qr.view"), HttpPost("rules/test")]
    public async Task<IActionResult> Test(long id, TestVisitorRequest body, CancellationToken ct) => OkResponse(await rules.TestAsync(OrgId, id, body, ct));

    private IActionResult Answer(CodeRulesDto result) =>
        OkResponse(result with { CountryAvailable = !string.IsNullOrEmpty(configuration[RedirectController.CountryHeaderSetting]) });
}
