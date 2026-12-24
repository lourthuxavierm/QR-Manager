using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Branding;
using QrManager.Application.Services.Campaigns;
using QrManager.Application.Services.Platform;
using QrManager.Application.Services.QrCodes;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;
using QrManager.Infrastructure.Services;
using QrManager.Tests.TestSupport;

namespace QrManager.Tests;

public sealed class DomainTests
{
    private const string Name = "qr.theirshop.com";
    private readonly TestApp _app = new();
    private long Org => _app.Caller.OrganizationId!.Value;

    private Task<DomainDto> Add(string name = Name) => _app.Call<IDomainService, DomainDto>(d => d.AddAsync(Org, name));
    private Task<DomainListDto> List() => _app.Call<IDomainService, DomainListDto>(d => d.ListAsync(Org));
    private Task SetDefault(long? id) => _app.Call<IDomainService>(d => d.SetDefaultAsync(Org, id));
    private Task<QrCodeDetail> Create(string name = "Menu", string url = "https://example.com/menu") => _app.Call<IQrCodeService, QrCodeDetail>(q =>
        q.CreateAsync(Org, new(name, QrType.Url, QrMode.Dynamic, new() { ["url"] = url })));
    private Task<QrCodeDetail> Get(long id) => _app.Call<IQrCodeService, QrCodeDetail>(q => q.GetAsync(Org, id));
    private Task<long?> Owner(string host) => _app.Call<IDomainDirectory, long?>(d => d.FindOwnerAsync(host));
    private Task RunDaily() => _app.AsPlatform<IEnumerable<IDailyTask>>(t => t.Single(x => x.Name == "custom domains").RunAsync());

    private Task<DomainCheckDto> Check(long id)
    {
        _app.Clock.Now += TimeSpan.FromSeconds(11); // past the pause between checks
        return _app.Call<IDomainService, DomainCheckDto>(d => d.CheckAsync(Org, id));
    }

    private async Task<DomainDto> Verified(string name = Name)
    {
        var domain = await Add(name);
        _app.Dns.Publish(domain);
        var result = await Check(domain.Id);
        Assert.Null(result.Problem);
        return result.Domain;
    }

    private async Task<RedirectOutcome> Scan(QrCodeDetail code, long? domainOwner) => (await _app.Call<IRedirectService, RedirectResult>(r =>
        r.ResolveAsync(code.ShortUrl!.Split('/')[^1], new ScanRequest("Mozilla/5.0", null, null, false, DomainOrganizationId: domainOwner)))).Outcome;

    [Theory]
    [InlineData("QR.TheirShop.com", "qr.theirshop.com")]
    [InlineData(" https://qr.theirshop.co.in/ ", "qr.theirshop.co.in")]
    [InlineData("qr.theirshop.com.", "qr.theirshop.com")]
    [InlineData("qr.bücher.de", "qr.xn--bcher-kva.de")]
    [InlineData("क्यूआर.दुकान.भारत", null)]
    public void A_domain_is_stored_as_lowercase_ascii(string typed, string? expected)
    {
        var name = DomainName.Normalize(typed);
        Assert.True(name.All(char.IsAscii));
        if (expected is not null) Assert.Equal(expected, name);
        Assert.Equal(name, DomainName.Normalize(name));
    }

    [Theory]
    [InlineData("")]
    [InlineData("localhost")]
    [InlineData("shop")]
    [InlineData("192.168.1.20")]
    [InlineData("[::1]")]
    [InlineData("::1")]
    [InlineData("a.b.localhost")]
    [InlineData("qr.shop.internal")]
    [InlineData("com")]
    [InlineData("co.in")]
    [InlineData("theirshop.com")]
    [InlineData("theirshop.co.in")]
    [InlineData("*.theirshop.com")]
    [InlineData("qr_1.theirshop.com")]
    [InlineData("-qr.theirshop.com")]
    [InlineData("qr..theirshop.com")]
    [InlineData("qr.theirshop.com/path")]
    [InlineData("qr.theirshop.com:8080")]
    [InlineData("user@qr.theirshop.com")]
    [InlineData("xn--a.theirshop.com\u0000")]
    public void Names_no_customer_can_own_are_refused(string typed) => Assert.Throws<AppException>(() => DomainName.Normalize(typed));

    [Fact]
    public async Task Our_own_and_blocked_domains_cannot_be_claimed()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        await _app.Call<IPlatformService, BlockedDomainDto>(p => p.BlockDomainAsync("bad-site.com", null));
        // Ours is qr.example.com in these tests: itself, below it and beside it.
        foreach (var name in new[] { "qr.example.com", "a.qr.example.com", "shop.example.com", "qr.bad-site.com" }) await Assert.ThrowsAsync<AppException>(() => Add(name));
        Assert.Empty((await List()).Domains);
    }

    [Fact]
    public async Task The_plan_and_the_limit_are_checked()
    {
        await _app.SignUpAsync("ravi@example.com", "Ravi Traders", "PROFESSIONAL");
        await Assert.ThrowsAsync<PlanLimitException>(() => Add());
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        for (var i = 0; i < DomainService.MaxDomains; i++) await Add($"qr{i}.theirshop.com");
        await Assert.ThrowsAsync<ConflictException>(() => Add("QR1.theirshop.com"));
        await Assert.ThrowsAsync<AppException>(() => Add("one-more.theirshop.com"));
    }

    [Fact]
    public async Task A_domain_is_verified_only_with_both_records()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        var domain = await Add();
        Assert.Contains("neither", (await Check(domain.Id)).Problem);
        _app.Dns.Add("_qrmanager." + Name, DnsRecordType.Txt, "qrmanager-verification=wrong");
        _app.Dns.Add(Name, DnsRecordType.Cname, "somewhere.else.com");
        Assert.NotNull((await Check(domain.Id)).Problem);
        await Assert.ThrowsAsync<InvalidOperationException>(() => SetDefault(domain.Id));

        _app.Dns.Add("_qrmanager." + Name, DnsRecordType.Txt, domain.Records[0].Value);
        var half = await Check(domain.Id);
        Assert.Contains("CNAME", half.Problem);
        Assert.Equal([true, false], half.Domain.Records.Select(r => r.Found));
        Assert.Null(await Owner(Name));

        // An earlier good answer for one record does not count when DNS is silent about it now.
        _app.Dns.IsDown = true;
        Assert.Equal(DomainStatus.Pending, (await Check(domain.Id)).Domain.Status);
        _app.Dns.IsDown = false;
        _app.Dns.Remove(Name, DnsRecordType.Cname);
        _app.Dns.Add(Name, DnsRecordType.Cname, "QR.example.com.");
        Assert.Equal(DomainStatus.Verified, (await Check(domain.Id)).Domain.Status);
        Assert.Equal(Org, await Owner("QR.theirshop.com."));
        await Assert.ThrowsAsync<AppException>(() => _app.Call<IDomainService, DomainCheckDto>(d => d.CheckAsync(Org, domain.Id))); // at once again
    }

    [Fact]
    public async Task Changing_the_default_domain_never_changes_a_printed_code()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        var before = await Create("Before");
        var (first, second) = (await Verified(), await Verified("go.theirshop.com"));
        await SetDefault(first.Id);
        var printed = await Create("Printed");
        Assert.StartsWith("https://qr.theirshop.com/r/", printed.ShortUrl);
        Assert.Equal(printed.ShortUrl, printed.Content);
        Assert.Equal("https://qr.example.com/r/" + printed.ShortUrl!.Split('/')[^1], printed.StandardUrl);
        var bulk = await _app.Call<IBulkService, BulkResultDto>(b => b.RunAsync(Org, new("Tables", "name,url,mode\nT1,https://example.com/1,dynamic")));

        await SetDefault(second.Id);
        Assert.StartsWith("https://go.theirshop.com/r/", (await Create("Next")).ShortUrl);
        await _app.Call<IDomainService>(d => d.SetRetiredAsync(Org, first.Id, true));
        await SetDefault(null);
        Assert.StartsWith("https://qr.example.com/r/", (await Create("Last")).ShortUrl);

        Assert.Equal((printed.ShortUrl, printed.Content), await Links(printed.Id));
        Assert.Equal((before.ShortUrl, before.Content), await Links(before.Id));
        var list = await _app.Call<IQrCodeService, PagedResult<QrCodeListItem>>(q => q.ListAsync(Org, new()));
        Assert.Equal(printed.ShortUrl, list.Items.Single(c => c.Id == printed.Id).ShortUrl);
        Assert.StartsWith("https://qr.theirshop.com/r/", list.Items.Single(c => c.Name == "T1").ShortUrl);
        Assert.Equal(1, bulk.Valid);
    }

    private async Task<(string?, string)> Links(long id) => await Get(id) is var c ? (c.ShortUrl, c.Content) : default;

    [Fact]
    public async Task A_used_domain_can_only_be_retired()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        var domain = await Verified();
        await SetDefault(domain.Id);
        var code = await Create();
        await _app.Call<IQrCodeService, QrCodeDetail>(q => q.ChangeStatusAsync(Org, code.Id, QrLifecycleStatus.Archived));
        await Assert.ThrowsAsync<AppException>(() => _app.Call<IDomainService>(d => d.RemoveAsync(Org, domain.Id)));
        await _app.Call<IDomainService>(d => d.SetRetiredAsync(Org, domain.Id, true));
        Assert.True((await List()).Domains.Single() is { IsRetired: true, IsDefault: false, CodeCount: 1 });
        await Assert.ThrowsAsync<InvalidOperationException>(() => SetDefault(domain.Id));
        Assert.Equal(Org, await Owner(Name));

        var unused = await Verified("go.theirshop.com");
        await _app.Call<IDomainService>(d => d.RemoveAsync(Org, unused.Id));
        Assert.Null(await Owner("go.theirshop.com"));
    }

    [Fact]
    public async Task A_custom_host_serves_only_its_own_organization()
    {
        var ravi = await _app.SignUpAsync("ravi@example.com", "Ravi Traders", "ENTERPRISE");
        var foreign = await Create();
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        var old = await Create();
        await SetDefault((await Verified()).Id);
        var code = await Create();
        Assert.Equal(RedirectOutcome.Redirect, await Scan(code, Org));
        Assert.Equal(RedirectOutcome.Redirect, await Scan(old, Org));
        Assert.Equal(RedirectOutcome.Redirect, await Scan(code, null)); // the fallback on our own host
        Assert.Equal(RedirectOutcome.NotFound, await Scan(foreign, Org));
        Assert.Equal(RedirectOutcome.NotFound, await Scan(code, 0)); // unknown host
        Assert.Equal(RedirectOutcome.Redirect, await Scan(foreign, ravi.OrganizationId));
    }

    [Fact]
    public async Task A_lapsed_plan_keeps_domains_resolving_and_prints_new_codes_on_ours()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        await SetDefault((await Verified()).Id);
        var code = await Create();
        _app.Clock.Now += TimeSpan.FromDays(90);
        Assert.Equal(Org, await Owner(Name));
        Assert.Equal(RedirectOutcome.Redirect, await Scan(code, Org));
        Assert.Equal(code.ShortUrl, (await Get(code.Id)).ShortUrl);
        Assert.False((await List()).Included);

        await _app.PutOnPlanAsync(Org, "BUSINESS");
        Assert.StartsWith("https://qr.example.com/r/", (await Create("New")).ShortUrl);
    }

    [Fact]
    public async Task A_silent_dns_changes_nothing_and_a_missing_record_only_flags_the_domain()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        var domain = await Verified();
        await SetDefault(domain.Id);
        var code = await Create();
        _app.Emails.Clear();

        _app.Dns.IsDown = true;
        await RunDaily();
        Assert.Null((await List()).Domains.Single().FailingSince);
        _app.Dns.IsDown = false;
        _app.Dns.Remove(Name, DnsRecordType.Cname);
        await RunDaily();
        await RunDaily(); // a second instance on the same day

        var failing = (await List()).Domains.Single();
        Assert.NotNull(failing.FailingSince);
        Assert.Equal((DomainStatus.Verified, true), (failing.Status, failing.IsDefault));
        Assert.Contains("CNAME", Assert.Single(_app.Emails).Body);
        Assert.Equal(RedirectOutcome.Redirect, await Scan(code, await Owner(Name)));
        Assert.StartsWith("https://qr.example.com/r/", (await Create("Safe")).ShortUrl);

        _app.Dns.Add(Name, DnsRecordType.Cname, "qr.example.com");
        await RunDaily();
        Assert.Null((await List()).Domains.Single().FailingSince);
        Assert.StartsWith("https://qr.theirshop.com/r/", (await Create("Again")).ShortUrl);
    }

    [Fact]
    public async Task A_claim_does_not_block_the_real_owner_and_a_domain_can_change_hands()
    {
        var squatter = await _app.SignUpAsync("ravi@example.com", "Ravi Traders", "ENTERPRISE");
        await Add();
        var asha = await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        var owned = await Verified();
        await SetDefault(owned.Id);
        var code = await Create();

        // The domain is sold: the new owner proves control, but the old one is released only after a week without its record.
        _app.ActAs(squatter);
        var claim = (await List()).Domains.Single();
        _app.Dns.Publish(claim);
        Assert.Contains("Another organization", (await Check(claim.Id)).Problem);
        _app.Dns.Remove("_qrmanager." + Name, DnsRecordType.Txt);
        _app.Dns.Add("_qrmanager." + Name, DnsRecordType.Txt, claim.Records[0].Value);
        Assert.Contains("Another organization", (await Check(claim.Id)).Problem);
        await RunDaily();
        _app.Clock.Now += TimeSpan.FromDays(3);
        Assert.NotNull((await Check(claim.Id)).Problem);
        Assert.Equal(asha.OrganizationId, await Owner(Name));
        _app.Clock.Now += TimeSpan.FromDays(5);
        Assert.Null((await Check(claim.Id)).Problem);
        Assert.Equal(squatter.OrganizationId, await Owner(Name));

        _app.ActAs(asha);
        Assert.True((await List()).Domains.Single() is { Status: DomainStatus.Revoked, IsDefault: false });
        Assert.Equal(code.ShortUrl, (await Get(code.Id)).ShortUrl);
        Assert.Equal(RedirectOutcome.Redirect, await Scan(code, null));
        Assert.Null(Assert.Single(_app.Database.Table<AuditLog>(), a => a.ActionCode == "domain.released").ActorUserId);
    }

    [Fact]
    public async Task No_code_may_point_to_any_short_link_of_this_service()
    {
        await _app.SignUpAsync("ravi@example.com", "Ravi Traders", "ENTERPRISE");
        await Verified();
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "STARTER");
        foreach (var url in new[] { "https://qr.example.com/r/abc", "http://QR.example.com./r/abc", "https://qr.theirshop.com/r/abc", "http://qr.theirshop.com" })
            await Assert.ThrowsAsync<AppException>(() => Create(url: url));
        await Create(url: "https://theirshop.com/r/abc");
    }

    [Fact]
    public async Task Blocking_a_website_also_switches_off_its_short_link_domain()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        await Verified();
        Assert.Equal(Org, await Owner(Name));
        await _app.Call<IPlatformService, BlockedDomainDto>(p => p.BlockDomainAsync("theirshop.com", "Phishing"));
        _app.Clock.Now += TimeSpan.FromMinutes(2);
        Assert.Null(await Owner(Name));
    }

    [Theory]
    [InlineData("localhost", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("api", true)]
    [InlineData("api.default.svc.cluster.local", true)]
    [InlineData("QR.example.com", true)]
    [InlineData("app.example.net", true)]
    [InlineData("qr-manager.azurewebsites.net", true)]
    [InlineData("other.azurewebsites.net", false)]
    [InlineData("qr.theirshop.com", false)]
    public void Our_hosts_are_known_without_a_lookup(string host, bool own) =>
        Assert.Equal(own, new ShortLinkHosts(Options.Create(new AppOptions { ShortLinkBaseUrl = "https://qr.example.com/r", WebBaseUrl = "https://app.example.net" }),
            Options.Create(new CustomDomainOptions { OwnHosts = "x.example.org, qr-manager.azurewebsites.net" })).IsOwn(host));

    [Theory]
    [InlineData("""{"Status":0,"TC":false,"Answer":[{"name":"a.","type":5,"TTL":60,"data":"x."},{"name":"x.","type":16,"TTL":60,"data":"\"qrmanager-\" \"verification=a\""}]}""", "qrmanager-verification=a")]
    [InlineData("""{"Status":0,"Answer":[{"name":"a.","type":16,"data":"plain"}]}""", "plain")]
    [InlineData("""{"Status":3}""", "")]
    [InlineData("""{"Status":0}""", "")]
    [InlineData("""{"Status":2}""", null)]
    [InlineData("""<html>""", null)]
    public async Task Dns_answers_are_told_apart_from_dns_failures(string body, string? expected)
    {
        var lookup = new DnsOverHttpsLookup(new HttpClient(new Answer(HttpStatusCode.OK, body)), Options.Create(new CustomDomainOptions()), NullLogger<DnsOverHttpsLookup>.Instance);
        var found = await lookup.FindAsync("_qrmanager.qr.theirshop.com", DnsRecordType.Txt);
        Assert.Equal(expected, found is null ? null : string.Join('|', found));
    }

    [Fact]
    public async Task A_failing_dns_service_gives_no_answer()
    {
        var lookup = new DnsOverHttpsLookup(new HttpClient(new Answer(HttpStatusCode.BadGateway, "")), Options.Create(new CustomDomainOptions()), NullLogger<DnsOverHttpsLookup>.Instance);
        Assert.Null(await lookup.FindAsync("qr.theirshop.com", DnsRecordType.Cname));
    }

    private sealed class Answer(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/dns-json") });
    }
}
