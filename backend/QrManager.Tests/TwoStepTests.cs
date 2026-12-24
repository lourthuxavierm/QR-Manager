using System.Text;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Services.Auth;
using QrManager.Application.Services.Organizations;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;
using QrManager.Tests.TestSupport;

namespace QrManager.Tests;

public sealed class TotpTests
{
    /// <summary>RFC 6238, appendix B, SHA-1.</summary>
    [Theory]
    [InlineData(59L, "94287082")]
    [InlineData(1111111109L, "07081804")]
    [InlineData(1111111111L, "14050471")]
    [InlineData(1234567890L, "89005924")]
    [InlineData(2000000000L, "69279037")]
    [InlineData(20000000000L, "65353130")]
    public void Codes_match_the_RFC_vectors(long time, string expected)
    {
        var key = Encoding.ASCII.GetBytes("12345678901234567890");
        var step = Totp.Step(DateTimeOffset.FromUnixTimeSeconds(time));
        Assert.Equal(expected, Totp.Code(key, step, 8));
        Assert.Equal(expected[2..], Totp.Code(key, step));
    }

    [Fact]
    public void A_code_works_one_step_early_or_late_and_no_further()
    {
        const string secret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";
        Assert.Equal("12345678901234567890", Encoding.ASCII.GetString(Totp.FromBase32(secret)));
        var now = DateTimeOffset.FromUnixTimeSeconds(1234567890);
        for (var offset = -2; offset <= 2; offset++)
        {
            var code = Totp.Code(Totp.FromBase32(secret), Totp.Step(now) + offset);
            Assert.Equal(Math.Abs(offset) < 2 ? Totp.Step(now) + offset : (long?)null, Totp.Match(secret, code, now));
        }
        Assert.Null(Totp.Match(secret, "", now));
    }
}

public sealed class TwoStepTests
{
    private readonly TestApp _app = new();
    private string _key = "";
    private IReadOnlyList<string> _recovery = [];

    private long Org => _app.Caller.OrganizationId!.Value;
    private long Me => _app.Caller.UserId!.Value;
    private User Person(long id) => _app.Database.Table<User>().Single(u => u.Id == id);

    private string Code(int steps = 0) => Totp.Code(Totp.FromBase32(_key), Totp.Step(_app.Clock.Now) + steps);
    private void NextCode() => _app.Clock.Now += TimeSpan.FromSeconds(60);
    private Task<SignInResult> Login(string email, string password = TestApp.Password) => _app.Call<IAuthService, SignInResult>(a => a.LoginAsync(email, password, null));
    private Task<AuthResult> Finish(string token, string code) => _app.Call<ITwoStepService, AuthResult>(t => t.CompleteSignInAsync(token, code, null));
    private Task<AuthResult> Refresh(string token) => _app.Call<IAuthService, AuthResult>(a => a.RefreshAsync(token, null));

    private async Task TurnOn(string? keep = null)
    {
        _key = (await _app.Call<ITwoStepService, TwoStepSetupDto>(t => t.BeginSetupAsync(Me, TestApp.Password, null))).Key;
        _recovery = (await _app.Call<ITwoStepService, RecoveryCodesDto>(t => t.ConfirmSetupAsync(Me, Org, Code(), keep))).RecoveryCodes;
        NextCode();
    }

    private async Task<string> Challenge(string email = "asha@example.com") => (await Login(email)).TwoStep!.Token;

    [Fact]
    public async Task A_password_alone_gives_a_challenge_and_no_session()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        await TurnOn();
        var sessions = _app.Database.Table<RefreshToken>().Count;

        var result = await Login("asha@example.com");

        Assert.Null(result.Session);
        Assert.Equal(sessions, _app.Database.Table<RefreshToken>().Count);
        var session = await Finish(result.TwoStep!.Token, Code());
        Assert.Equal(Org, session.User.OrganizationId);
        await Assert.ThrowsAsync<SignInException>(() => Finish(result.TwoStep.Token, Code(1)));
    }

    [Fact]
    public async Task A_code_works_once_even_in_another_sign_in()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        await TurnOn();
        var (first, second) = (await Challenge(), await Challenge());
        var code = Code();
        var results = await Task.WhenAll(new[] { first, second }.Select(async token =>
        {
            try { await Finish(token, code); return true; }
            catch (SignInException) { return false; }
        }));
        Assert.Single(results, r => r);
        // An older code of the same window is refused as well.
        await Assert.ThrowsAsync<SignInException>(async () => await Finish(await Challenge(), Code(-1)));
        await Finish(await Challenge(), Code(1));
    }

    [Fact]
    public async Task The_code_that_confirmed_the_setup_cannot_sign_in()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        _key = (await _app.Call<ITwoStepService, TwoStepSetupDto>(t => t.BeginSetupAsync(Me, TestApp.Password, null))).Key;
        await _app.Call<ITwoStepService, RecoveryCodesDto>(t => t.ConfirmSetupAsync(Me, Org, Code(), null));
        await Assert.ThrowsAsync<SignInException>(async () => await Finish(await Challenge(), Code()));
    }

    [Fact]
    public async Task A_challenge_ends_after_five_minutes()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        await TurnOn();
        var token = await Challenge();
        _app.Clock.Now += TimeSpan.FromMinutes(5);
        Assert.Contains("expired", (await Assert.ThrowsAsync<SignInException>(() => Finish(token, Code()))).Message);
        Assert.Contains("expired", (await Assert.ThrowsAsync<SignInException>(() => Finish("made-up", Code()))).Message);
    }

    [Fact]
    public async Task Entering_the_password_again_gives_no_extra_guesses()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        await TurnOn();
        for (var i = 0; i < 5; i++) await Assert.ThrowsAsync<SignInException>(async () => await Finish(await Challenge(), "000000"));
        Assert.Contains("15 minutes", (await Assert.ThrowsAsync<SignInException>(() => Login("asha@example.com"))).Message);

        // Neither does resetting the password, which also leaves two-step verification on.
        await _app.Call<IAuthService>(a => a.RequestPasswordResetAsync("asha@example.com"));
        await _app.Call<IAuthService>(a => a.ResetPasswordAsync(_app.Emails[^1].Token, "another-long-password"));
        await Assert.ThrowsAsync<SignInException>(() => Login("asha@example.com", "another-long-password"));
        _app.Clock.Now += TimeSpan.FromMinutes(16);
        Assert.NotNull((await Login("asha@example.com", "another-long-password")).TwoStep);
    }

    [Fact]
    public async Task One_challenge_allows_five_wrong_codes()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        await TurnOn();
        var token = await Challenge();
        for (var i = 0; i < 5; i++) await Assert.ThrowsAsync<SignInException>(() => Finish(token, "000000"));
        Assert.NotNull(_app.Database.Table<SignInChallenge>().Single().UsedAt);
    }

    [Fact]
    public async Task Platform_administrators_must_use_it_and_cannot_turn_it_off()
    {
        await _app.SignUpAsync("staff@example.com", "Antony Soft");
        Person(Me).GrantPlatformAdmin();
        Assert.True((await Login("staff@example.com")).RequireSession().User.TwoStepRequired);
        Assert.Empty((await Login("staff@example.com")).RequireSession().User.Permissions);
        await TurnOn();
        Assert.False((await Finish(await Challenge("staff@example.com"), Code())).User.TwoStepRequired);
        NextCode();
        Assert.Contains("administrator role", (await Assert.ThrowsAsync<AppException>(() => _app.Call<ITwoStepService>(t => t.TurnOffAsync(Me, Org, TestApp.Password, Code())))).Message);
    }

    [Fact]
    public async Task A_recovery_code_works_once_and_the_person_is_told()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        await TurnOn();
        Assert.Equal(10, _recovery.Distinct().Count());
        Assert.DoesNotContain(_app.Database.Table<UserRecoveryCode>(), c => _recovery.Contains(c.CodeHash));

        await Finish(await Challenge(), _recovery[0].ToUpperInvariant().Replace('-', ' '));
        Assert.Contains("9 codes left", _app.Emails[^1].Body);
        await Assert.ThrowsAsync<SignInException>(async () => await Finish(await Challenge(), _recovery[0]));

        var fresh = await _app.Call<ITwoStepService, RecoveryCodesDto>(t => t.RegenerateRecoveryCodesAsync(Me, Org, TestApp.Password, Code()));
        await Assert.ThrowsAsync<SignInException>(async () => await Finish(await Challenge(), _recovery[1]));
        await Finish(await Challenge(), fresh.RecoveryCodes[0]);
    }

    [Fact]
    public async Task Turning_it_on_signs_out_the_other_sessions_only()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        var (here, elsewhere) = ((await Login("asha@example.com")).RequireSession(), (await Login("asha@example.com")).RequireSession());
        await TurnOn(here.RefreshToken);
        await Assert.ThrowsAsync<SignInException>(() => Refresh(elsewhere.RefreshToken));
        // The access token of the ended session still lives a few minutes. It must not buy a new session.
        await Assert.ThrowsAsync<SignInException>(() => _app.Call<IAuthService, AuthResult>(a => a.SwitchOrganizationAsync(Me, Org, elsewhere.RefreshToken, null)));
        await Refresh(here.RefreshToken);
        Assert.Contains("Two-step verification is on", _app.Emails[^1].Subject);
    }

    [Fact]
    public async Task Turning_it_off_needs_the_password_and_a_code()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        await TurnOn();
        await Assert.ThrowsAsync<AppException>(() => _app.Call<ITwoStepService>(t => t.TurnOffAsync(Me, Org, "wrong", Code())));
        await Assert.ThrowsAsync<AppException>(() => _app.Call<ITwoStepService>(t => t.TurnOffAsync(Me, Org, TestApp.Password, "000000")));
        await _app.Call<ITwoStepService>(t => t.TurnOffAsync(Me, Org, TestApp.Password, Code()));
        Assert.NotNull((await Login("asha@example.com")).Session);
        Assert.Empty(_app.Database.Table<UserAuthenticator>());
        Assert.Empty(_app.Database.Table<UserRecoveryCode>());
    }

    [Fact]
    public async Task The_old_phone_works_until_the_new_one_is_confirmed()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        await TurnOn();
        await Assert.ThrowsAsync<AppException>(() => _app.Call<ITwoStepService, TwoStepSetupDto>(t => t.BeginSetupAsync(Me, TestApp.Password, null)));
        var next = await _app.Call<ITwoStepService, TwoStepSetupDto>(t => t.BeginSetupAsync(Me, TestApp.Password, Code()));
        NextCode();
        await Finish(await Challenge(), Code());
        var old = _key;
        _key = next.Key;
        await _app.Call<ITwoStepService, RecoveryCodesDto>(t => t.ConfirmSetupAsync(Me, Org, Code(), null));
        NextCode();
        await Finish(await Challenge(), Code());
        NextCode();
        _key = old;
        await Assert.ThrowsAsync<SignInException>(async () => await Finish(await Challenge(), Code()));
    }

    [Fact]
    public async Task An_invitation_accepted_with_a_password_still_needs_the_code()
    {
        await _app.SignUpAsync("ravi@example.com", "Ravi Traders");
        await TurnOn();
        var asha = await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        var role = _app.Database.Table<Role>().Single(r => r.OrganizationId == asha.OrganizationId);
        await _app.Call<IMemberService>(m => m.InviteAsync(asha.OrganizationId, new("ravi@example.com", role.Id)));
        var result = await _app.Call<IAuthService, SignInResult>(a => a.AcceptInvitationAsync(_app.Emails[^1].Token, null, TestApp.Password, null));
        Assert.Null(result.Session);
        Assert.Equal(asha.OrganizationId, (await Finish(result.TwoStep!.Token, Code())).User.OrganizationId);
    }

    [Fact]
    public async Task An_organization_can_require_it_and_members_without_it_lose_access_until_they_set_it_up()
    {
        var asha = await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        var ravi = await _app.JoinAsync("ravi@example.com", null, "qr.view", "users.manage");
        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Call<ITwoStepService>(t => t.SetRequirementAsync(Org, true)));

        _app.ActAs(asha);
        await Assert.ThrowsAsync<AppException>(() => _app.Call<ITwoStepService>(t => t.SetRequirementAsync(Org, true)));
        await TurnOn();
        await _app.Call<ITwoStepService>(t => t.SetRequirementAsync(Org, true));
        var ashaKey = _key;

        // Checked on every request, so the session Ravi already has stops working at once.
        _app.ActAs(ravi);
        var access = await _app.Call<IAccessService, AccessContext>(a => a.GetAsync());
        Assert.True(access.NeedsTwoStep);
        Assert.False(access.IsActive || access.Has("qr.view"));
        var profile = await _app.Call<IAuthService, SessionUserDto>(a => a.GetSessionAsync(ravi.Id, Org));
        Assert.True(profile.TwoStepRequired);
        Assert.Empty(profile.Permissions);
        await TurnOn();
        Assert.True((await _app.Call<IAccessService, AccessContext>(a => a.GetAsync())).Has("qr.view"));
        Assert.Contains("requires", (await Assert.ThrowsAsync<AppException>(() => _app.Call<ITwoStepService>(t => t.TurnOffAsync(Me, Org, TestApp.Password, Code())))).Message);

        // API keys are not people.
        (_app.Caller.UserId, _app.Caller.ApiKeyId) = (null, 1);
        Assert.False((await _app.Call<IAccessService, AccessContext>(a => a.GetAsync())).NeedsTwoStep);

        _app.ActAs(asha);
        _key = ashaKey;
        await Assert.ThrowsAsync<AppException>(() => _app.Call<ITwoStepService>(t => t.TurnOffAsync(Me, Org, TestApp.Password, Code())));
        await _app.Call<ITwoStepService>(t => t.SetRequirementAsync(Org, false));
        await _app.Call<ITwoStepService>(t => t.TurnOffAsync(Me, Org, TestApp.Password, Code()));
    }

    [Fact]
    public async Task Ownership_goes_only_to_someone_who_meets_the_requirement()
    {
        var asha = await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        var ravi = await _app.JoinAsync("ravi@example.com", null, "qr.view");
        _app.ActAs(asha);
        await TurnOn();
        await _app.Call<ITwoStepService>(t => t.SetRequirementAsync(Org, true));
        await Assert.ThrowsAsync<AppException>(() => _app.Call<IMemberService>(m => m.TransferOwnershipAsync(Org, ravi.Id)));
    }

    [Fact]
    public async Task An_administrator_can_reset_only_a_member_who_belongs_nowhere_else()
    {
        var asha = await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        await TurnOn();
        var ravi = await _app.JoinAsync("ravi@example.com", null, "qr.view");
        await TurnOn();
        _app.ActAs(asha);
        var helper = await _app.JoinAsync("mina@example.com", null, "users.manage");

        // Less access than Ravi, and the owner is out of reach for everyone.
        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Call<IMemberService>(m => m.ResetTwoStepAsync(Org, ravi.Id)));
        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Call<IMemberService>(m => m.ResetTwoStepAsync(Org, asha.Id)));
        await Assert.ThrowsAsync<AppException>(() => _app.Call<IMemberService>(m => m.ResetTwoStepAsync(Org, helper.Id)));

        _app.ActAs(asha);
        await _app.Call<IMemberService>(m => m.ResetTwoStepAsync(Org, ravi.Id));
        Assert.False(Person(ravi.Id).MfaEnabled);
        Assert.DoesNotContain(_app.Database.Table<RefreshToken>(), t => t.UserId == ravi.Id && t.RevokedAt is null);
        Assert.Equal("ravi@example.com", _app.Emails[^1].To);
        Assert.NotNull((await Login("ravi@example.com")).Session);
    }

    [Fact]
    public async Task A_member_of_two_organizations_cannot_be_reset_by_one_of_them()
    {
        var ravi = await _app.SignUpAsync("ravi@example.com", "Ravi Traders");
        await TurnOn();
        var asha = await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        var role = _app.Database.Table<Role>().Single(r => r.OrganizationId == asha.OrganizationId);
        await _app.Call<IMemberService>(m => m.InviteAsync(Org, new("ravi@example.com", role.Id)));
        await _app.Call<IAuthService, SignInResult>(a => a.AcceptInvitationAsync(_app.Emails[^1].Token, null, TestApp.Password, null));
        await Assert.ThrowsAsync<AppException>(() => _app.Call<IMemberService>(m => m.ResetTwoStepAsync(Org, ravi.Id)));
        Assert.True(Person(ravi.Id).MfaEnabled);
    }

    [Fact]
    public async Task Secrets_are_never_audited()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        await TurnOn();
        var audited = string.Join('\n', _app.Database.Table<AuditLog>().Select(l => l.OldValues + l.NewValues));
        Assert.DoesNotContain(_key, audited);
        Assert.DoesNotContain(_recovery[0], audited);
        Assert.Contains(_app.Database.Table<AuditLog>(), l => l.ActionCode == "account.two_step_on");
    }

    [Fact]
    public async Task Half_finished_sign_ins_are_removed_a_day_later()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        await TurnOn();
        await Challenge();
        await _app.Call<IExternalSignInService, StartedExternalSignIn>(g => g.StartAsync(null, null));
        _app.Clock.Now += TimeSpan.FromDays(2);
        await Challenge();
        await _app.AsPlatform<IEnumerable<Application.Common.Interfaces.IDailyTask>>(async tasks => { foreach (var task in tasks) await task.RunAsync(); });
        Assert.Single(_app.Database.Table<SignInChallenge>());
        Assert.Empty(_app.Database.Table<ExternalSignIn>());
    }
}
