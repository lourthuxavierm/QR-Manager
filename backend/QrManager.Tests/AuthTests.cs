using QrManager.Application.Common.Exceptions;
using QrManager.Application.Services.Auth;
using QrManager.Domain.Entities;
using QrManager.Tests.TestSupport;

namespace QrManager.Tests;

public sealed class AuthTests
{
    private readonly TestApp _app = new();

    private async Task<AuthResult> Login(string password = TestApp.Password) =>
        (await _app.Call<IAuthService, SignInResult>(a => a.LoginAsync("Asha@Example.com", password, null))).RequireSession();
    private Task<AuthResult> Refresh(string token) => _app.Call<IAuthService, AuthResult>(a => a.RefreshAsync(token, null));

    [Fact]
    public async Task The_account_exists_only_after_the_email_is_confirmed()
    {
        await _app.Call<IAuthService>(a => a.RequestSignupAsync("asha@example.com", "Asha", "Asha Stores"));
        Assert.Empty(_app.Database.Table<User>());
        var token = _app.Emails[0].Token;

        var session = await _app.Call<IAuthService, AuthResult>(a => a.ConfirmSignupAsync(token, TestApp.Password, null));

        Assert.True(session.User.IsOwner);
        Assert.Contains("roles.manage", session.User.Permissions);
        Assert.Equal(["super_admin"], _app.Database.Table<Role>().Select(r => r.RoleCode));
        await Assert.ThrowsAsync<AppException>(() => _app.Call<IAuthService, AuthResult>(a => a.ConfirmSignupAsync(token, TestApp.Password, null)));
    }

    [Fact]
    public async Task Signing_up_with_a_used_address_looks_the_same_and_creates_nothing()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        await _app.Call<IAuthService>(a => a.RequestSignupAsync("ASHA@example.com", "Someone", "Other"));
        Assert.Contains("already have", _app.Emails[^1].Subject);
        Assert.Single(_app.Database.Table<SignupRequest>());
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_for_fifteen_minutes()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        for (var i = 0; i < 5; i++) await Assert.ThrowsAsync<SignInException>(() => Login("wrong"));
        Assert.Contains("15 minutes", (await Assert.ThrowsAsync<SignInException>(() => Login())).Message);
        _app.Clock.Now += TimeSpan.FromMinutes(16);
        await Login();
    }

    [Fact]
    public async Task Using_a_replaced_refresh_token_ends_every_session()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        var first = await Login();
        var second = await Refresh(first.RefreshToken);
        _app.Clock.Now += RefreshToken.RepeatWindow;
        await Assert.ThrowsAsync<SignInException>(() => Refresh(first.RefreshToken));
        await Assert.ThrowsAsync<SignInException>(() => Refresh(second.RefreshToken));
    }

    [Fact]
    public async Task A_lost_answer_can_be_asked_for_again_and_leaves_one_working_token()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        var elsewhere = await Login();
        var first = await Login();
        var lost = await Refresh(first.RefreshToken);
        var again = await Refresh(first.RefreshToken);
        var third = await Refresh(first.RefreshToken);
        _app.Clock.Now += TimeSpan.FromMinutes(10);
        await Refresh(third.RefreshToken);
        await Refresh(elsewhere.RefreshToken);
        // Someone who copied an answer on the way is still found out.
        await Assert.ThrowsAsync<SignInException>(() => Refresh(lost.RefreshToken));
        Assert.DoesNotContain(_app.Database.Table<RefreshToken>(), t => t.IsActive(_app.Clock.Now.UtcDateTime));
        Assert.NotEqual(lost.RefreshToken, again.RefreshToken);
    }

    [Fact]
    public async Task Signing_out_also_ends_the_token_whose_answer_was_lost()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        var first = await Login();
        var lost = await Refresh(first.RefreshToken);
        await _app.Call<IAuthService>(a => a.LogoutAsync(first.RefreshToken));
        await Assert.ThrowsAsync<SignInException>(() => Refresh(first.RefreshToken));
        await Assert.ThrowsAsync<SignInException>(() => Refresh(lost.RefreshToken));
    }

    [Fact]
    public async Task A_replaced_token_does_not_bring_back_a_session_that_was_ended()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        var first = await Login();
        var second = await Refresh(first.RefreshToken);
        await _app.Call<IAuthService>(a => a.LogoutAsync(second.RefreshToken));
        await Assert.ThrowsAsync<SignInException>(() => Refresh(first.RefreshToken));
    }

    [Fact]
    public async Task A_password_reset_works_once_and_signs_out_everywhere()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        var session = await Login();
        await _app.Call<IAuthService>(a => a.RequestPasswordResetAsync("asha@example.com"));
        var token = _app.Emails[^1].Token;
        await _app.Call<IAuthService>(a => a.ResetPasswordAsync(token, "another-long-password"));

        await Assert.ThrowsAsync<SignInException>(() => Refresh(session.RefreshToken));
        await Assert.ThrowsAsync<SignInException>(() => Login());
        await Login("another-long-password");
        await Assert.ThrowsAsync<AppException>(() => _app.Call<IAuthService>(a => a.ResetPasswordAsync(token, "third-long-password")));
    }

    [Fact]
    public async Task No_one_can_switch_to_an_organization_they_do_not_belong_to()
    {
        var other = await _app.SignUpAsync("ravi@example.com", "Ravi Traders");
        var asha = await _app.SignUpAsync("asha@example.com", "Asha Stores");
        await Assert.ThrowsAsync<NotFoundException>(() => _app.Call<IAuthService, AuthResult>(a => a.SwitchOrganizationAsync(asha.Id, other.OrganizationId, null, null)));
    }

    [Fact]
    public async Task An_invited_person_with_an_account_must_use_their_own_password()
    {
        await _app.SignUpAsync("ravi@example.com", "Ravi Traders");
        var asha = await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        var role = _app.Database.Table<Role>().Single(r => r.OrganizationId == asha.OrganizationId);
        await _app.Call<Application.Services.Organizations.IMemberService>(m => m.InviteAsync(asha.OrganizationId, new("ravi@example.com", role.Id)));
        var token = _app.Emails[^1].Token;
        await Assert.ThrowsAsync<SignInException>(() => _app.Call<IAuthService, SignInResult>(a => a.AcceptInvitationAsync(token, null, "attacker-password", null)));
        var joined = await _app.Call<IAuthService, SignInResult>(a => a.AcceptInvitationAsync(token, null, TestApp.Password, null));
        Assert.Equal(2, joined.RequireSession().User.Organizations.Count);
    }
}
