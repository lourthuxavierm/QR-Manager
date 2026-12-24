using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Campaigns;
using QrManager.Application.Services.Platform;
using QrManager.Application.Services.QrCodes;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;
using QrManager.Tests.TestSupport;

namespace QrManager.Tests;

public sealed class QrCodeTests
{
    private const string Phone = "Mozilla/5.0 (Linux; Android 15) AppleWebKit/537.36 Chrome/131.0 Mobile Safari/537.36";
    private readonly TestApp _app = new();
    private long Org => _app.Caller.OrganizationId!.Value;

    private static CreateQrCodeRequest Link(string url = "https://example.com/menu", QrMode mode = QrMode.Dynamic, string name = "Menu", params string[] tags) =>
        new(name, QrType.Url, mode, new() { ["url"] = url }, Tags: [.. tags]);

    private Task<QrCodeDetail> Create(CreateQrCodeRequest request) => _app.Call<IQrCodeService, QrCodeDetail>(q => q.CreateAsync(Org, request));
    private Task<RedirectResult> Scan(QrCodeDetail code, string? agent = Phone) =>
        _app.Call<IRedirectService, RedirectResult>(r => r.ResolveAsync(code.ShortUrl!.Split('/')[^1], new ScanRequest(agent, null, "in", false)));

    [Fact]
    public async Task Static_codes_are_free_and_hold_the_content_itself()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        var code = await Create(Link(mode: QrMode.Static));
        Assert.Equal("https://example.com/menu", code.Content);
        Assert.Null(code.ShortUrl);
        Assert.Equal("dynamic_qr_limit", (await Assert.ThrowsAsync<PlanLimitException>(() => Create(Link()))).Feature);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _app.Call<IQrCodeService, QrCodeDetail>(q => q.ChangeStatusAsync(Org, code.Id, QrLifecycleStatus.Paused)));
    }

    [Fact]
    public async Task Changing_a_destination_keeps_the_printed_code_and_the_history()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "STARTER");
        var code = await Create(Link());
        Assert.Equal((RedirectOutcome.Redirect, "https://example.com/menu"), await Outcome(code));

        var changed = await _app.Call<IQrCodeService, QrCodeDetail>(q => q.ChangeDestinationAsync(Org, code.Id, new("https://example.com/new", "New menu")));

        Assert.Equal(code.Content, changed.Content);
        Assert.Equal((RedirectOutcome.Redirect, "https://example.com/new"), await Outcome(code));
        var history = await _app.Call<IQrCodeService, IReadOnlyList<DestinationDto>>(q => q.ListDestinationsAsync(Org, code.Id));
        Assert.Equal([2, 1], history.Select(h => h.Version));
        Assert.Single(history, h => h.IsCurrent);
        Assert.Contains(_app.Database.Table<AuditLog>(), a => a.ActionCode == "qr.destination_changed");
        await Assert.ThrowsAsync<AppException>(() => _app.Call<IQrCodeService, QrCodeDetail>(q => q.ChangeDestinationAsync(Org, code.Id, new("javascript:alert(1)"))));
    }

    private async Task<(RedirectOutcome, string?)> Outcome(QrCodeDetail code) => await Scan(code) is var r ? (r.Outcome, r.Url) : default;

    [Fact]
    public async Task Paused_and_archived_codes_do_not_redirect_and_are_not_counted()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "STARTER");
        var code = await Create(Link());
        Task<QrCodeDetail> Set(QrLifecycleStatus s) => _app.Call<IQrCodeService, QrCodeDetail>(q => q.ChangeStatusAsync(Org, code.Id, s));
        await Set(QrLifecycleStatus.Paused);
        Assert.Equal(RedirectOutcome.Paused, (await Scan(code)).Outcome);
        await Set(QrLifecycleStatus.Active);
        await Set(QrLifecycleStatus.Archived);
        Assert.Equal(RedirectOutcome.Archived, (await Scan(code)).Outcome);
        Assert.Empty(_app.Scans);
    }

    [Fact]
    public async Task A_lapsed_plan_stops_new_dynamic_codes_but_never_a_printed_one()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "STARTER");
        var code = await Create(Link());
        _app.Clock.Now += TimeSpan.FromDays(33);
        await Create(Link(name: "During the grace period"));
        _app.Clock.Now += TimeSpan.FromDays(30);
        await Assert.ThrowsAsync<PlanLimitException>(() => Create(Link()));
        Assert.Equal(RedirectOutcome.Redirect, (await Scan(code)).Outcome);
    }

    [Fact]
    public async Task The_plan_limit_counts_codes_that_are_not_archived()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "STARTER");
        var first = await Create(Link());
        for (var i = 1; i < 10; i++) await Create(Link(name: $"Code {i}"));
        await Assert.ThrowsAsync<PlanLimitException>(() => Create(Link()));
        await _app.Call<IQrCodeService, QrCodeDetail>(q => q.ChangeStatusAsync(Org, first.Id, QrLifecycleStatus.Archived));
        await Create(Link());
        await Assert.ThrowsAsync<PlanLimitException>(() => _app.Call<IQrCodeService, QrCodeDetail>(q => q.ChangeStatusAsync(Org, first.Id, QrLifecycleStatus.Active)));
    }

    [Fact]
    public async Task Bots_are_marked_and_the_day_follows_the_organization_time_zone()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "STARTER");
        var code = await Create(Link());
        _app.Clock.Now = new DateTimeOffset(2026, 12, 24, 19, 0, 0, TimeSpan.Zero); // 00:30 on the 25th in India
        await Scan(code);
        await Scan(code, "WhatsApp/2.24");
        Assert.All(_app.Scans, s => Assert.Equal(new DateOnly(2026, 12, 25), s.LocalDate));
        Assert.Equal([true, false], _app.Scans.Select(s => s.Scan.IsEligible));
        Assert.Equal("IN", _app.Scans[0].Scan.CountryCode);
    }

    [Fact]
    public async Task Blocking_a_domain_stops_codes_that_already_point_there()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "STARTER");
        var code = await Create(Link("https://shop.bad-site.com/x"));
        await _app.Call<IPlatformService, BlockedDomainDto>(p => p.BlockDomainAsync("bad-site.com", "Phishing"));
        Assert.Equal(RedirectOutcome.Blocked, (await Scan(code)).Outcome);
        await Assert.ThrowsAsync<AppException>(() => Create(Link("https://bad-site.com")));
    }

    [Fact]
    public async Task An_abuse_report_can_block_a_code_and_the_owner_cannot_undo_it()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "STARTER");
        var code = await Create(Link());
        await _app.Call<IPlatformService>(p => p.ReportAbuseAsync(new(code.ShortUrl!, "Phishing")));
        var report = Assert.Single(await _app.Call<IPlatformService, IReadOnlyList<AbuseReportDto>>(p => p.ListReportsAsync(true)));
        await _app.Call<IPlatformService>(p => p.ReviewReportAsync(report.Id, true));
        Assert.Equal(RedirectOutcome.Blocked, (await Scan(code)).Outcome);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _app.Call<IQrCodeService, QrCodeDetail>(q => q.ChangeStatusAsync(Org, code.Id, QrLifecycleStatus.Active)));
    }

    [Fact]
    public async Task Search_tags_and_paging_narrow_the_library()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores");
        await Create(Link(mode: QrMode.Static, name: "Diwali poster", tags: ["Print", "diwali"]));
        await Create(Link(mode: QrMode.Static, name: "Table card", tags: "print"));
        Task<PagedResult<QrCodeListItem>> List(QrCodeListQuery q) => _app.Call<IQrCodeService, PagedResult<QrCodeListItem>>(s => s.ListAsync(Org, q));
        Assert.Equal(2, (await List(new(Tag: "PRINT"))).TotalCount);
        Assert.Equal("Diwali poster", Assert.Single((await List(new(Search: "DIWALI"))).Items).Name);
        var second = await List(new(PageNumber: 2, PageSize: 1));
        Assert.Equal((2, 1), (second.TotalCount, second.Items.Count));
        Assert.Equal(["diwali", "print"], await _app.Call<IQrCodeService, IReadOnlyList<string>>(q => q.ListTagsAsync(Org)));
    }

    [Fact]
    public async Task Bulk_creates_the_valid_rows_and_explains_the_others()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "PROFESSIONAL");
        const string csv = "name,url,mode,tags\nTable 1,https://example.com/1,dynamic,print|table\nTable 2,ftp://example.com,static,\nTable 3,example.com/3,,\n,https://example.com/4,static,";
        Task<BulkResultDto> Run(bool check) => _app.Call<IBulkService, BulkResultDto>(b => b.RunAsync(Org, new("Tables", csv, ValidateOnly: check)));

        var preview = await Run(true);
        Assert.Equal((4, 2, 2), (preview.Total, preview.Valid, preview.Invalid));
        Assert.Empty(_app.Database.Table<QrCode>());

        var result = await Run(false);
        Assert.Equal(2, _app.Database.Table<QrCode>().Count);
        Assert.Equal([3, 5], result.Rows.Where(r => !r.Valid).Select(r => r.Row));
        var zip = await _app.Call<IBulkService, FileResult>(b => b.DownloadAsync(Org, result.JobId!.Value, "svg"));
        using var archive = new System.IO.Compression.ZipArchive(new MemoryStream(zip.Content));
        Assert.Equal(["002 Table 1.svg", "004 Table 3.svg"], archive.Entries.Select(e => e.FullName));
    }
}
