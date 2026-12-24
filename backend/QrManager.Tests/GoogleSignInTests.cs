using System.Security.Cryptography;
using System.Text;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Services.Auth;
using QrManager.Application.Services.Organizations;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Tests.TestSupport;

namespace QrManager.Tests;

public sealed class GoogleSignInTests
{
    private readonly TestApp _app = new();

    private long Me => _app.Caller.UserId!.Value;
    private long Org => _app.Caller.OrganizationId!.Value;
    private List<UserExternalLogin> Logins => _app.Database.Table<UserExternalLogin>();
    private static ExternalIdentity Identity(string email, string subject = "g-1", bool verified = true) => new(subject, email, verified, "Asha Rao");

    private Task<ExternalSignInResult> Complete(string cookie, string? password = null, string? organization = null) =>
        _app.Call<IExternalSignInService, ExternalSignInResult>(g => g.CompleteAsync(cookie, new(password, organization), null));
    private Task<string> Callback(string? cookie, string? state, string? code = "code", string? error = null) =>
        _app.Call<IExternalSignInService, string>(g => g.HandleCallbackAsync(cookie, state, code, error));

    /// <summary>Goes to Google and comes back. Returns the cookie of the browser.</summary>
    private async Task<string> Visit(ExternalIdentity identity, string? invitation = null, string? next = null)
    {
        _app.Google.Identity = identity;
        var started = await _app.Call<IExternalSignInService, StartedExternalSignIn>(g => g.StartAsync(next, invitation));
        Assert.Equal("/login/google", await Callback(started.CookieToken, _app.Google.State));
        return started.CookieToken;
    }

    private async Task<string> VisitToLink(ExternalIdentity identity)
    {
        _app.Google.Identity = identity;
        var started = await _app.Call<IExternalSignInService, StartedExternalSignIn>(g => g.StartLinkAsync(Me, TestApp.Password));
        Assert.Equal("/account?google=answered", await Callback(started.CookieToken, _app.Google.State));
        return started.CookieToken;
    }

    private Task LinkAsync(string cookie) => _app.Call<IExternalSignInService>(g => g.CompleteLinkAsync(cookie, Me, Org));

    private async Task<string> TurnOnTwoStep()
    {
        var key = (await _app.Call<ITwoStepService, TwoStepSetupDto>(t => t.BeginSetupAsync(Me, TestApp.Password, null))).Key;
        await _app.Call<ITwoStepService, RecoveryCodesDto>(t => t.ConfirmSetupAsync(Me, Org, Code(key), null));
        _app.Clock.Now += TimeSpan.FromMinutes(1);
        return key;
    }

    private string Code(string key) => Totp.Code(Totp.FromBase32(key), Totp.Step(_app.Clock.Now));

    private async Task<string> Invite(string email)
    {
        var asha = await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        var role = _app.Database.Table<Role>().Single(r => r.OrganizationId == asha.OrganizationId);
        await _app.Call<IMemberService>(m => m.InviteAsync(asha.OrganizationId, new(email, role.Id)));
        return _app.Emails[^1].Token;
    }

    [Fact]
    public async Task A_new_person_names_the_organization_and_has_an_account()
    {
        var cookie = await Visit(Identity("New@Example.com"), next: "/campaigns");
        var ask = await Complete(cookie);
        Assert.Equal(ExternalSignInStatus.OrganizationRequired, ask.Status);
        Assert.Empty(_app.Database.Table<User>());

        var done = await Complete(cookie, organization: "New Stores");
        Assert.Equal(ExternalSignInStatus.SignedIn, done.Status);
        Assert.Equal("/campaigns", done.Next);
        Assert.True(done.SignIn!.RequireSession().User.IsOwner);
        Assert.Null(_app.Database.Table<User>().Single().PasswordHash);
        await Assert.ThrowsAsync<SignInException>(() => Complete(cookie, organization: "Again"));

        // The next visit is matched by subject, also after the address at Google changed.
        Assert.Equal(ExternalSignInStatus.SignedIn, (await Complete(await Visit(Identity("changed@example.com", verified: false)))).Status);
        Assert.Single(_app.Database.Table<User>());
    }

    [Fact]
    public async Task An_equal_email_never_opens_an_existing_account_without_its_password()
    {
        var asha = await _app.SignUpAsync("asha@example.com", "Asha Stores");
        var cookie = await Visit(Identity("asha@example.com"));
        Assert.Equal(ExternalSignInStatus.PasswordRequired, (await Complete(cookie)).Status);
        Assert.Equal(ExternalSignInStatus.PasswordRequired, (await Complete(cookie, organization: "Mine now")).Status);
        await Assert.ThrowsAsync<SignInException>(() => Complete(cookie, "wrong"));
        Assert.Empty(Logins);

        var done = await Complete(cookie, TestApp.Password);
        Assert.Equal(asha.Id, done.SignIn!.RequireSession().User.Id);
        Assert.Contains("Google sign-in was added", _app.Emails[^1].Subject);
        Assert.Equal(ExternalSignInStatus.SignedIn, (await Complete(await Visit(Identity("asha@example.com")))).Status);
        // Another Google account with the same address is not the linked one.
        Assert.Equal(ExternalSignInStatus.PasswordRequired, (await Complete(await Visit(Identity("asha@example.com", "g-2")))).Status);
        await Assert.ThrowsAsync<SignInException>(async () => await Complete(await Visit(Identity("asha@example.com", "g-2")), TestApp.Password));
    }

    [Fact]
    public async Task Guessing_the_password_here_locks_the_account_too()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        var cookie = await Visit(Identity("asha@example.com"));
        for (var i = 0; i < 5; i++) await Assert.ThrowsAsync<SignInException>(() => Complete(cookie, "wrong"));
        Assert.Contains("15 minutes", (await Assert.ThrowsAsync<SignInException>(() => Complete(cookie, TestApp.Password))).Message);
    }

    [Fact]
    public async Task An_email_Google_did_not_verify_is_refused()
    {
        var cookie = await Visit(Identity("new@example.com", verified: false));
        await Assert.ThrowsAsync<SignInException>(() => Complete(cookie, organization: "New Stores"));
        Assert.Empty(_app.Database.Table<User>());
    }

    [Fact]
    public async Task Google_does_not_replace_the_second_step_and_links_only_after_it()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        var key = await TurnOnTwoStep();
        var first = await Complete(await Visit(Identity("asha@example.com")), TestApp.Password);
        Assert.Equal(ExternalSignInStatus.TwoStep, first.Status);
        Assert.Null(first.SignIn!.Session);
        Assert.Empty(Logins);
        await _app.Call<ITwoStepService, AuthResult>(t => t.CompleteSignInAsync(first.SignIn.TwoStep!.Token, Code(key), null));
        Assert.Single(Logins);

        var second = await Complete(await Visit(Identity("asha@example.com")));
        Assert.Equal(ExternalSignInStatus.TwoStep, second.Status);
        Assert.Null(second.SignIn!.Session);
    }

    [Fact]
    public async Task The_answer_must_come_back_to_the_browser_that_asked()
    {
        _app.Google.Identity = Identity("new@example.com");
        var mine = await _app.Call<IExternalSignInService, StartedExternalSignIn>(g => g.StartAsync(null, null));
        var myState = _app.Google.State;
        var stranger = await _app.Call<IExternalSignInService, StartedExternalSignIn>(g => g.StartAsync(null, null));
        Assert.Equal("/login/google?problem=expired", await Callback(mine.CookieToken, _app.Google.State));
        Assert.Equal("/login/google?problem=expired", await Callback(null, myState));
        Assert.Equal("/login/google?problem=expired", await Callback("made-up", myState));
        await Assert.ThrowsAsync<SignInException>(() => Complete(mine.CookieToken));

        Assert.Equal("/login/google", await Callback(stranger.CookieToken, _app.Google.State));
        Assert.Equal("/login/google?problem=expired", await Callback(stranger.CookieToken, _app.Google.State)); // once
        Assert.DoesNotContain(stranger.CookieToken, stranger.Url);
        var expected = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(_app.Google.CodeVerifier!))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.Equal(expected, _app.Google.CodeChallenge);
    }

    [Fact]
    public async Task A_cancelled_or_late_visit_signs_no_one_in()
    {
        var started = await _app.Call<IExternalSignInService, StartedExternalSignIn>(g => g.StartAsync(null, null));
        Assert.Equal("/login/google?problem=cancelled", await Callback(started.CookieToken, _app.Google.State, null, "access_denied"));
        var cookie = await Visit(Identity("new@example.com"));
        _app.Clock.Now += TimeSpan.FromMinutes(11);
        await Assert.ThrowsAsync<SignInException>(() => Complete(cookie, organization: "New Stores"));
    }

    [Theory]
    [InlineData("/campaigns/3?tab=codes", "/campaigns/3?tab=codes")]
    [InlineData("/", "/")]
    [InlineData(null, "/")]
    [InlineData("https://evil.example", "/")]
    [InlineData("//evil.example", "/")]
    [InlineData("/\\evil.example", "/")]
    [InlineData("/\t/evil.example", "/")]
    public void Next_stays_on_this_site(string? next, string expected) => Assert.Equal(expected, ExternalSignInService.SafePath(next));

    [Fact]
    public async Task An_invitation_link_joins_the_person_with_the_invited_address_only()
    {
        var token = await Invite("ravi@example.com");
        await Assert.ThrowsAsync<SignInException>(async () => await Complete(await Visit(Identity("mallory@example.com", "g-9"), token)));
        Assert.DoesNotContain(_app.Database.Table<User>(), u => u.Email == "mallory@example.com");

        var done = await Complete(await Visit(Identity("ravi@example.com", "g-2"), token));
        var user = done.SignIn!.RequireSession().User;
        Assert.Equal(Org, user.OrganizationId);
        Assert.False(user.IsOwner);
        await Assert.ThrowsAsync<AppException>(() => _app.Call<IExternalSignInService, StartedExternalSignIn>(g => g.StartAsync(null, token)));
    }

    [Fact]
    public async Task An_account_without_a_password_can_set_one_and_no_path_breaks_before_that()
    {
        var token = await Invite("ravi@example.com");
        _app.ActAs((await Complete(await Visit(Identity("ravi@example.com")), organization: "Ravi Traders")).SignIn!.RequireSession().User);
        await Assert.ThrowsAsync<SignInException>(() => _app.Call<IAuthService, SignInResult>(a => a.LoginAsync("ravi@example.com", TestApp.Password, null)));
        await Assert.ThrowsAsync<SignInException>(() => _app.Call<IAuthService, SignInResult>(a => a.AcceptInvitationAsync(token, null, TestApp.Password, null)));
        Assert.False((await _app.Call<IAuthService, InvitationPreview>(a => a.PreviewInvitationAsync(token))).HasPassword);
        await Assert.ThrowsAsync<AppException>(() => _app.Call<IAuthService>(a => a.ChangePasswordAsync(Me, "", "another-long-password")));
        await Assert.ThrowsAsync<AppException>(() => _app.Call<ITwoStepService, TwoStepSetupDto>(t => t.BeginSetupAsync(Me, "", null)));
        Assert.Contains("only way", (await Assert.ThrowsAsync<AppException>(() => _app.Call<IExternalSignInService>(g => g.UnlinkAsync(Me, Org, "")))).Message);

        await _app.Call<IAuthService>(a => a.RequestPasswordResetAsync("ravi@example.com"));
        await _app.Call<IAuthService>(a => a.ResetPasswordAsync(_app.Emails[^1].Token, TestApp.Password));
        Assert.NotNull((await _app.Call<IAuthService, SignInResult>(a => a.LoginAsync("ravi@example.com", TestApp.Password, null))).Session);
        await _app.Call<IExternalSignInService>(g => g.UnlinkAsync(Me, Org, TestApp.Password));
        Assert.Empty(Logins);
    }

    [Fact]
    public async Task Linking_belongs_to_the_person_who_started_it()
    {
        var ravi = await _app.SignUpAsync("ravi@example.com", "Ravi Traders");
        var cookie = await VisitToLink(Identity("anything@example.org"));
        var asha = await _app.SignUpAsync("asha@example.com", "Asha Stores");
        await Assert.ThrowsAsync<AppException>(() => LinkAsync(cookie));
        await Assert.ThrowsAsync<SignInException>(() => Complete(cookie, TestApp.Password));

        _app.ActAs(ravi);
        await LinkAsync(cookie);
        Assert.Equal(ravi.Id, Logins.Single().UserId);
        _app.ActAs(asha);
        var again = await VisitToLink(Identity("anything@example.org"));
        await Assert.ThrowsAsync<ConflictException>(() => LinkAsync(again));
        await Assert.ThrowsAsync<AppException>(() => _app.Call<IExternalSignInService, StartedExternalSignIn>(g => g.StartLinkAsync(Me, "wrong")));
    }

    [Fact]
    public async Task Without_settings_there_is_no_button_and_no_visit()
    {
        _app.Google.IsConfigured = false;
        Assert.False(await _app.Call<IExternalSignInService, bool>(g => Task.FromResult(g.IsAvailable)));
        await Assert.ThrowsAsync<NotFoundException>(() => _app.Call<IExternalSignInService, StartedExternalSignIn>(g => g.StartAsync(null, null)));
    }
}
