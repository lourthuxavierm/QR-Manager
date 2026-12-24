using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using QrManager.API.Authorization;
using QrManager.API.Startup;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Auth;
using QrManager.Application.Services.Organizations;

namespace QrManager.API.Controllers;

public sealed record TwoStepSetupBody(string Password, string? Code = null)
{
    public override string ToString() => nameof(TwoStepSetupBody); // never the secret, whatever logs the request
}
public sealed record CodeBody(string Code)
{
    public override string ToString() => nameof(CodeBody); // never the secret, whatever logs the request
}
public sealed record PasswordCodeBody(string Password, string Code)
{
    public override string ToString() => nameof(PasswordCodeBody); // never the secret, whatever logs the request
}
public sealed record PasswordBody(string Password)
{
    public override string ToString() => nameof(PasswordBody); // never the secret, whatever logs the request
}
public sealed record TwoStepRequirementBody(bool Required);
public sealed record StartExternalSignInBody(string? Next = null, string? InvitationToken = null);
public sealed record ExternalSignInBody(ExternalSignInStatus Status, string Next, string? Email, string? Name, bool HasPassword, SessionBody? Session);

/// <summary>
/// The caller's own two-step verification. Needs a signed-in person and no permission, also when the organization requires
/// two-step verification and they have not turned it on yet: this is where they do. Guesses are limited by the lockout, so
/// people in one office don't use up the sign-in limit of their shared address.
/// </summary>
[Route("api/v1/auth/two-step")]
[EnableRateLimiting(RateLimits.Session)]
public sealed class TwoStepController(ITwoStepService twoStep) : BaseApiController
{
    [HttpGet, DisableRateLimiting]
    public async Task<IActionResult> Status(CancellationToken ct) => OkResponse(await twoStep.GetStatusAsync(UserId, ct));

    [HttpPost("setup")]
    public async Task<IActionResult> Setup(TwoStepSetupBody body, CancellationToken ct) => OkResponse(await twoStep.BeginSetupAsync(UserId, body.Password, body.Code, ct));

    [HttpPost("confirm")]
    public async Task<IActionResult> Confirm(CodeBody body, CancellationToken ct) =>
        OkResponse(await twoStep.ConfirmSetupAsync(UserId, OrgId, body.Code, RefreshTokenCookie.Read(Request), ct));

    [HttpPost("recovery-codes")]
    public async Task<IActionResult> RecoveryCodes(PasswordCodeBody body, CancellationToken ct) => OkResponse(await twoStep.RegenerateRecoveryCodesAsync(UserId, OrgId, body.Password, body.Code, ct));

    [HttpPost("turn-off")]
    public async Task<IActionResult> TurnOff(PasswordCodeBody body, CancellationToken ct)
    {
        await twoStep.TurnOffAsync(UserId, OrgId, body.Password, body.Code, ct);
        return Done("Two-step verification is off.");
    }

    /// <summary>The owner decides whether every member needs two-step verification.</summary>
    [RequireMember, HttpPut("/api/v1/organization/two-step")]
    public async Task<IActionResult> SetRequirement(TwoStepRequirementBody body, CancellationToken ct)
    {
        await twoStep.SetRequirementAsync(OrgId, body.Required, ct);
        return Done(body.Required ? "Every member now needs two-step verification." : "Two-step verification is optional now.");
    }

    [RequirePermission("users.manage"), HttpPost("/api/v1/members/{userId:long}/reset-two-step")]
    public async Task<IActionResult> ResetMember(long userId, [FromServices] IMemberService members, CancellationToken ct)
    {
        await members.ResetTwoStepAsync(OrgId, userId, ct);
        return Done("Two-step verification was reset.");
    }
}

/// <summary>Sign-in with Google. The provider's answer and every token stay in cookies and bodies; URLs carry only a page name.</summary>
[Route("api/v1/auth")]
[EnableRateLimiting(RateLimits.SignIn)]
public sealed class ExternalSignInController(IExternalSignInService external, ExternalSignInCookie visit, RefreshTokenCookie refresh, IOptions<AppOptions> options) : BaseApiController
{
    /// <summary>Which buttons the sign-in page shows.</summary>
    [AllowAnonymous, HttpGet("providers"), EnableRateLimiting(RateLimits.Session)]
    public IActionResult Providers() => OkResponse(new { Google = external.IsAvailable });

    [AllowAnonymous, HttpPost("google/start")]
    public async Task<IActionResult> Start(StartExternalSignInBody body, CancellationToken ct) => Started(await external.StartAsync(body.Next, body.InvitationToken, ct));

    [AllowAnonymous, HttpGet("google/callback"), EnableRateLimiting(RateLimits.Session)]
    public async Task<IActionResult> Callback([FromQuery] string? code, [FromQuery] string? state, [FromQuery] string? error, CancellationToken ct) =>
        Redirect(options.Value.WebBaseUrl.TrimEnd('/') + await external.HandleCallbackAsync(visit.Read(Request), state, code, error, ct));

    [AllowAnonymous, HttpPost("google/complete")]
    public async Task<IActionResult> Complete(CompleteExternalSignInRequest body, CancellationToken ct)
    {
        var result = await external.CompleteAsync(visit.Read(Request), body, ClientIp, ct);
        if (result.SignIn is not null) visit.Clear(HttpContext);
        return OkResponse(new ExternalSignInBody(result.Status, result.Next, result.Email, result.Name, result.HasPassword,
            result.SignIn is { } signIn ? refresh.Send(HttpContext, signIn) : null));
    }

    [HttpGet("google/link"), DisableRateLimiting]
    public async Task<IActionResult> Linked(CancellationToken ct) => OkResponse(await external.ListAsync(UserId, ct));

    [HttpPost("google/link/start"), EnableRateLimiting(RateLimits.Session)]
    public async Task<IActionResult> StartLink(PasswordBody body, CancellationToken ct) => Started(await external.StartLinkAsync(UserId, body.Password, ct));

    [HttpPost("google/link/complete"), EnableRateLimiting(RateLimits.Session)]
    public async Task<IActionResult> CompleteLink(CancellationToken ct)
    {
        await external.CompleteLinkAsync(visit.Read(Request), UserId, OrgId, ct);
        visit.Clear(HttpContext);
        return Done("Your Google account is linked.");
    }

    [HttpPost("google/unlink"), EnableRateLimiting(RateLimits.Session)]
    public async Task<IActionResult> Unlink(PasswordBody body, CancellationToken ct)
    {
        await external.UnlinkAsync(UserId, OrgId, body.Password, ct);
        return Done("Your Google account was unlinked.");
    }

    private IActionResult Started(StartedExternalSignIn started)
    {
        visit.Issue(HttpContext, started);
        return OkResponse(new { started.Url });
    }
}
