using Microsoft.Extensions.DependencyInjection;
using QrManager.Application;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Auth;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Notifications;
using QrManager.Application.Services.Branding;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Tests.TestSupport;

public sealed class FakeCurrentUser : ICurrentUserService
{
    public long? OrganizationId { get; set; }
    public long? UserId { get; set; }
    public long? ApiKeyId { get; set; }
}

public sealed class FakeClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 12, 24, 6, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
}

public sealed record SentEmail(string To, string Subject, string Body)
{
    public string Token => Body[(Body.IndexOf("#token=", StringComparison.Ordinal) + 7)..].Split('\n')[0];
}

/// <summary>The real services on in-memory tables. Each call runs in its own scope, like a request.</summary>
public sealed class TestApp : IEmailSender, ITokenService, IPasswordHasher, IQrMatrixEncoder, IScanQueue, ISecretProtector
{
    public const string Password = "correct-horse-battery";
    private readonly ServiceProvider _provider;

    public TestApp()
    {
        PlanCatalogue.Seed(Database);
        var services = new ServiceCollection();
        services.AddLogging();
        services.Configure<AppOptions>(o => o.ShortLinkBaseUrl = "https://qr.example.com/r");
        services.AddQrManagerApplication();
        services.AddSingleton<TimeProvider>(Clock);
        services.AddSingleton(Database);
        services.AddSingleton<ICurrentUserService>(Caller);
        services.AddScoped(typeof(IRepository<>), typeof(InMemoryRepository<>));
        services.AddScoped<IUnitOfWork, InMemoryUnitOfWork>();
        services.AddScoped<IScanStore, InMemoryScanStore>();
        services.AddSingleton<IReminderLedger, InMemoryReminderLedger>();
        services.AddScoped<IApiUsageCleaner, InMemoryApiUsageCleaner>();
        services.AddScoped<IWebhookStore, InMemoryWebhookStore>();
        services.AddScoped<IRetentionStore, InMemoryRetentionStore>();
        services.AddSingleton<IWebhookSender>(WebhookReceiver);
        services.AddSingleton<IRequestContext>(Request);
        services.AddSingleton<IEmailSender>(this);
        services.AddSingleton<ITokenService>(this);
        services.AddSingleton<IPasswordHasher>(this);
        services.AddSingleton<IQrMatrixEncoder>(this);
        services.AddSingleton<IScanQueue>(this);
        services.AddSingleton<ISecretProtector>(this);
        services.AddSingleton<IPaymentGateway>(Gateway);
        services.AddSingleton<IDnsLookup>(Dns);
        services.AddSingleton<IExternalIdentityProvider>(Google);
        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    public InMemoryDatabase Database { get; } = new();
    public FakeCurrentUser Caller { get; } = new();
    public FakeClock Clock { get; } = new();
    public FakePaymentGateway Gateway { get; } = new();
    public FakeDns Dns { get; } = new();
    public FakeWebhookReceiver WebhookReceiver { get; } = new();
    public FakeRequestContext Request { get; } = new();
    public FakeIdentityProvider Google { get; } = new();
    public List<SentEmail> Emails { get; } = [];
    /// <summary>Makes the mail server refuse the addresses it returns true for.</summary>
    public Func<string, bool> RefusesEmail { get; set; } = _ => false;
    public List<QueuedScan> Scans { get; } = [];

    public async Task<TResult> Call<TService, TResult>(Func<TService, Task<TResult>> call) where TService : notnull
    {
        await using var scope = _provider.CreateAsyncScope();
        return await call(scope.ServiceProvider.GetRequiredService<TService>());
    }

    public Task Call<TService>(Func<TService, Task> call) where TService : notnull =>
        Call<TService, bool>(async s => { await call(s); return true; });

    public Task AsPlatform<TService>(Func<TService, Task> call) where TService : notnull => Call<IServiceProvider>(async s =>
    {
        using var platform = s.GetRequiredService<ITenantScope>().EnterPlatform();
        await call(s.GetRequiredService<TService>());
    });

    /// <summary>Signs up a new organization, puts it on a plan and makes its owner the caller.</summary>
    public async Task<SessionUserDto> SignUpAsync(string email, string organization, string plan = "FREE")
    {
        await Call<IAuthService>(a => a.RequestSignupAsync(email, "Asha Rao", organization));
        var user = (await Call<IAuthService, AuthResult>(a => a.ConfirmSignupAsync(Emails[^1].Token, Password, null))).User;
        if (plan != "FREE") await PutOnPlanAsync(user.OrganizationId, plan);
        ActAs(user);
        return user;
    }

    public Task PutOnPlanAsync(long organizationId, string plan) => AsPlatform<IRepository<Subscription>>(r =>
        r.AddAsync(Subscription.Start(organizationId, Database.Table<SubscriptionPlan>().Single(p => p.PlanCode == plan).Id, BillingCycle.Monthly, Clock.Now.UtcDateTime)));

    public void ActAs(SessionUserDto user) => (Caller.UserId, Caller.OrganizationId, Caller.ApiKeyId) = (user.Id, user.OrganizationId, null);

    /// <summary>Invites and joins a member with a new role that has the given permissions, and makes them the caller.</summary>
    public async Task<SessionUserDto> JoinAsync(string email, long? branchId, params string[] permissions)
    {
        var organization = Caller.OrganizationId!.Value;
        var role = await Call<Application.Services.Organizations.IMemberService, Application.Services.Organizations.RoleDto>(m =>
            m.SaveRoleAsync(organization, null, new($"Role {email}", null, [.. permissions])));
        await Call<Application.Services.Organizations.IMemberService>(m => m.InviteAsync(organization, new(email, role.Id, branchId)));
        var user = (await Call<IAuthService, SignInResult>(a => a.AcceptInvitationAsync(Emails[^1].Token, "Ravi Das", Password, null))).RequireSession().User;
        ActAs(user);
        return user;
    }

    Task IEmailSender.SendAsync(string to, string subject, string body, CancellationToken ct)
    {
        if (RefusesEmail(to)) throw new InvalidOperationException("Mailbox unavailable.");
        lock (Emails) Emails.Add(new SentEmail(to, subject, body));
        return Task.CompletedTask;
    }

    (string Token, DateTime ExpiresAt) ITokenService.CreateAccessToken(User user, long organizationId) => ($"access:{user.Id}:{organizationId}", Clock.Now.UtcDateTime.AddMinutes(15));
    string IPasswordHasher.HashPassword(string password) => "hashed:" + password;
    bool IPasswordHasher.VerifyPassword(string hashedPassword, string providedPassword) => hashedPassword == "hashed:" + providedPassword;

    string ISecretProtector.Protect(string plainText, string purpose) => $"protected:{purpose}:{plainText}";
    string ISecretProtector.Unprotect(string protectedText, string purpose) => protectedText[$"protected:{purpose}:".Length..];

    /// <summary>The right shape for the renderer; the content is not a real code.</summary>
    bool[,] IQrMatrixEncoder.Encode(string text, bool highCorrection)
    {
        var matrix = new bool[25, 25];
        for (var i = 0; i < 25; i++) for (var j = 0; j < 25; j++) matrix[i, j] = (i * j + i) % 3 == 0;
        return matrix;
    }

    bool IScanQueue.TryEnqueue(ScanEvent scan, DateOnly localDate)
    {
        Scans.Add(new QueuedScan(scan, localDate));
        return true;
    }
}
