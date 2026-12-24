using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using QrManager.API.Authorization;
using QrManager.API.Startup;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Services.Auth;
using SignInResult = QrManager.Application.Services.Auth.SignInResult;

namespace QrManager.API.Controllers;

public sealed record SignupRequestBody(string Email, string Name, string OrganizationName);
public sealed record TokenPasswordBody(string Token, string Password)
{
    public override string ToString() => nameof(TokenPasswordBody); // never the secret, whatever logs the request
}
public sealed record LoginBody(string Email, string Password)
{
    public override string ToString() => nameof(LoginBody); // never the secret, whatever logs the request
}
public sealed record RefreshBody(string? RefreshToken = null)
{
    public override string ToString() => nameof(RefreshBody); // never the secret, whatever logs the request
}
public sealed record EmailBody(string Email);
public sealed record TokenBody(string Token)
{
    public override string ToString() => nameof(TokenBody); // never the secret, whatever logs the request
}
public sealed record AcceptInvitationBody(string Token, string Password, string? Name = null)
{
    public override string ToString() => nameof(AcceptInvitationBody); // never the secret, whatever logs the request
}
public sealed record ChangePasswordBody(string CurrentPassword, string NewPassword)
{
    public override string ToString() => nameof(ChangePasswordBody); // never the secret, whatever logs the request
}
public sealed record RenameBody(string Name);
public sealed record SwitchOrganizationBody(long OrganizationId, string? RefreshToken = null)
{
    public override string ToString() => nameof(SwitchOrganizationBody); // never the secret, whatever logs the request
}
public sealed record TwoStepSignInBody(string Token, string Code)
{
    public override string ToString() => nameof(TwoStepSignInBody); // never the secret, whatever logs the request
}

[Route("api/v1/auth")]
[EnableRateLimiting(RateLimits.SignIn)]
public sealed class AuthController(IAuthService auth, ITwoStepService twoStep, RefreshTokenCookie cookie) : BaseApiController
{
    [AllowAnonymous, HttpPost("signup")]
    public async Task<IActionResult> Signup(SignupRequestBody body, CancellationToken ct)
    {
        await auth.RequestSignupAsync(body.Email, body.Name, body.OrganizationName, ct);
        return Done("Check your email for a confirmation link.");
    }

    [AllowAnonymous, HttpPost("signup/confirm")]
    public async Task<IActionResult> ConfirmSignup(TokenPasswordBody body, CancellationToken ct) => Session(await auth.ConfirmSignupAsync(body.Token, body.Password, ClientIp, ct));

    [AllowAnonymous, HttpPost("login")]
    public async Task<IActionResult> Login(LoginBody body, CancellationToken ct) => SignIn(await auth.LoginAsync(body.Email, body.Password, ClientIp, ct));

    /// <summary>The second step: the challenge of the first one with a code from the authenticator app or a recovery code.</summary>
    [AllowAnonymous, HttpPost("login/two-step")]
    public async Task<IActionResult> CompleteLogin(TwoStepSignInBody body, CancellationToken ct) => Session(await twoStep.CompleteSignInAsync(body.Token, body.Code, ClientIp, ct));

    [AllowAnonymous, HttpPost("refresh"), EnableRateLimiting(RateLimits.Session)]
    public async Task<IActionResult> Refresh(RefreshBody body, CancellationToken ct)
    {
        var token = RefreshTokenCookie.Read(Request, body.RefreshToken) ?? throw new SignInException("Sign in to continue.");
        try
        {
            return Session(await auth.RefreshAsync(token, ClientIp, ct));
        }
        catch (SignInException)
        {
            cookie.Clear(HttpContext);
            throw;
        }
    }

    [AllowAnonymous, HttpPost("logout"), EnableRateLimiting(RateLimits.Session)]
    public async Task<IActionResult> Logout(RefreshBody body, CancellationToken ct)
    {
        await auth.LogoutAsync(RefreshTokenCookie.Read(Request, body.RefreshToken), ct);
        cookie.Clear(HttpContext);
        return Done("Signed out.");
    }

    [AllowAnonymous, HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(EmailBody body, CancellationToken ct)
    {
        await auth.RequestPasswordResetAsync(body.Email, ct);
        return Done("If an account exists for this address, we sent a reset link.");
    }

    [AllowAnonymous, HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(TokenPasswordBody body, CancellationToken ct)
    {
        await auth.ResetPasswordAsync(body.Token, body.Password, ct);
        return Done("Your password was changed. Sign in with the new one.");
    }

    [AllowAnonymous, HttpPost("invitations/preview")]
    public async Task<IActionResult> PreviewInvitation(TokenBody body, CancellationToken ct) => OkResponse(await auth.PreviewInvitationAsync(body.Token, ct));

    [AllowAnonymous, HttpPost("invitations/accept")]
    public async Task<IActionResult> AcceptInvitation(AcceptInvitationBody body, CancellationToken ct) => SignIn(await auth.AcceptInvitationAsync(body.Token, body.Name, body.Password, ClientIp, ct));

    [RequireMember(AllowWithoutTwoStep = true), HttpGet("me"), DisableRateLimiting]
    public async Task<IActionResult> Me(CancellationToken ct) => OkResponse(await auth.GetSessionAsync(UserId, OrgId, ct));

    [RequireMember, HttpPut("me")]
    public async Task<IActionResult> Rename(RenameBody body, CancellationToken ct)
    {
        await auth.RenameAsync(UserId, body.Name, ct);
        return OkResponse(await auth.GetSessionAsync(UserId, OrgId, ct));
    }

    [HttpPost("switch-organization")]
    public async Task<IActionResult> SwitchOrganization(SwitchOrganizationBody body, CancellationToken ct) =>
        Session(await auth.SwitchOrganizationAsync(UserId, body.OrganizationId, RefreshTokenCookie.Read(Request, body.RefreshToken), ClientIp, ct));

    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordBody body, CancellationToken ct)
    {
        await auth.ChangePasswordAsync(UserId, body.CurrentPassword, body.NewPassword, ct);
        cookie.Clear(HttpContext);
        return Done("Your password was changed. Sign in again on every device.");
    }

    private IActionResult Session(AuthResult result) => OkResponse(cookie.Send(HttpContext, result));
    private IActionResult SignIn(SignInResult result) => OkResponse(cookie.Send(HttpContext, result));
}
