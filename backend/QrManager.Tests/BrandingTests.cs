using QrManager.API.Controllers;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Services.Branding;
using QrManager.Application.Services.Platform;
using QrManager.Application.Services.QrCodes;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;
using QrManager.Tests.TestSupport;

namespace QrManager.Tests;

public sealed class BrandingTests
{
    private static readonly string Png = "data:image/png;base64," + Convert.ToBase64String([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2]);
    private static readonly string WebP = "data:image/webp;base64," + Convert.ToBase64String([.. "RIFF1234WEBPVP8 "u8]);
    private static readonly BrandDto Brand = new("Asha Stores", Png, "#0A3D91", "https://help.example.org/contact");
    private readonly TestApp _app = new();
    private long Org => _app.Caller.OrganizationId!.Value;

    private Task<BrandingDto> Save(BrandDto brand) => _app.Call<IBrandingService, BrandingDto>(b => b.SaveAsync(Org, brand));
    private Task<BrandDto?> OnPage(string code, long? domainOwner = null) => _app.Call<IBrandingService, BrandDto?>(b => b.FindForPageAsync(code, domainOwner));
    private async Task<string> Code() => (await _app.Call<IQrCodeService, QrCodeDetail>(q =>
        q.CreateAsync(Org, new("Menu", QrType.Url, QrMode.Dynamic, new() { ["url"] = "https://example.com" })))).ShortUrl!.Split('/')[^1];

    [Fact]
    public async Task A_brand_shows_while_the_plan_has_it_and_is_kept_afterwards()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        var code = await Code();
        Assert.Null(await OnPage(code));
        await Save(Brand);
        Assert.Equal(Brand, await OnPage(code));
        Assert.Equal(Brand, (await _app.Call<IBrandingService, WorkspaceBrandDto>(b => b.GetWorkspaceAsync(Org))).Brand);

        _app.Clock.Now += TimeSpan.FromDays(90);
        Assert.Null(await OnPage(code));
        Assert.Null((await _app.Call<IBrandingService, WorkspaceBrandDto>(b => b.GetWorkspaceAsync(Org))).Brand);
        var kept = await _app.Call<IBrandingService, BrandingDto>(b => b.GetAsync(Org));
        Assert.Equal((false, Brand), (kept.Included, kept.Brand));
        await Assert.ThrowsAsync<PlanLimitException>(() => Save(Brand));
    }

    [Fact]
    public async Task Changes_are_audited_without_the_image()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        await Save(Brand);
        await Save(Brand with { Name = "Asha", Logo = WebP });
        await _app.Call<IBrandingService>(b => b.ResetAsync(Org));
        var entries = _app.Database.Table<AuditLog>().Where(a => a.EntityType == "branding").ToList();
        Assert.Equal(["branding.updated", "branding.updated", "branding.removed"], entries.Select(e => e.ActionCode));
        Assert.All(entries, e => Assert.DoesNotContain("base64", e.OldValues + e.NewValues));
        Assert.Contains("\"logoChanged\":true", entries[1].NewValues);
        Assert.Null((await _app.Call<IBrandingService, BrandingDto>(b => b.GetAsync(Org))).Brand);
    }

    [Theory]
    [InlineData("QR Manager")]
    [InlineData("Antony QR")]
    [InlineData("ANTONY-SOFT Technologies")]
    [InlineData("Ant0nyS0ft")]
    [InlineData("QR M\u0430nager")] // Cyrillic a
    [InlineData("Q\u200BR M\u00E1nager")] // zero-width space, accent
    [InlineData("\uFF31\uFF32 Manager")] // full-width QR
    [InlineData("Asha\u202Eserots")] // reversed text
    [InlineData("")]
    public void A_brand_cannot_look_like_ours(string name) => Assert.Throws<AppException>(() => BrandName.Checked(name));

    [Theory]
    [InlineData("आशा स्टोर्स")]
    [InlineData("Manager's Choice QR")]
    [InlineData("ക്യാ\u200Dഫെ")]
    public void Ordinary_names_are_kept_as_typed(string name) => Assert.Equal(name, BrandName.Checked(name));

    [Fact]
    public async Task Bad_values_are_refused()
    {
        await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        await _app.Call<IPlatformService, BlockedDomainDto>(p => p.BlockDomainAsync("bad-site.com", null));
        string[] logos = [
            "data:image/svg+xml;base64,PHN2Zy8+", "data:image/png;base64," + Convert.ToBase64String("<svg/>"u8), Png.Replace("png", "jpeg"), Png.Replace("png", "webp"),
            "https://example.com/logo.png", Png + "\"><script>", "data:image/png;base64," + Convert.ToBase64String([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. new byte[ImageMax]])];
        foreach (var logo in logos) await Assert.ThrowsAsync<AppException>(() => Save(Brand with { Logo = logo }));
        foreach (var link in new[] { "http://example.org", "javascript:alert(1)", "https://shop.bad-site.com", "https://10.0.0.1/" })
            await Assert.ThrowsAsync<AppException>(() => Save(Brand with { SupportUrl = link }));
        await Assert.ThrowsAsync<AppException>(() => Save(Brand with { AccentColor = "#FFD400" }));
        await Assert.ThrowsAsync<ArgumentException>(() => Save(Brand with { AccentColor = "red" }));
        Assert.Empty(_app.Database.Table<OrganizationBranding>());
        await Save(Brand with { Logo = WebP, SupportUrl = null });
    }

    private const int ImageMax = Application.Common.Models.ImageDataUrl.MaxBytes;

    [Fact]
    public async Task A_page_shows_the_right_brand_and_drops_a_blocked_support_link()
    {
        var asha = await _app.SignUpAsync("asha@example.com", "Asha Stores", "ENTERPRISE");
        var code = await Code();
        await Save(Brand);
        var ravi = await _app.SignUpAsync("ravi@example.com", "Ravi Traders", "ENTERPRISE");
        Assert.Equal("Asha Stores", (await OnPage(code))!.Name);
        // On Ravi's domain, Asha's code is unknown: the page must not say whose it is.
        Assert.Null(await OnPage(code, ravi.OrganizationId));
        Assert.Equal("Asha Stores", (await OnPage("unknown1", asha.OrganizationId))!.Name);
        Assert.Null(await OnPage("unknown1"));
        Assert.Null(await OnPage(code, 0));

        await _app.Call<IPlatformService, BlockedDomainDto>(p => p.BlockDomainAsync("example.org", null));
        Assert.Null((await OnPage(code))!.SupportUrl);
        _app.Database.Table<Organization>().Single(o => o.Id == asha.OrganizationId).ChangeStatus(RecordStatus.Blocked);
        Assert.Null(await OnPage(code));
    }

    [Fact]
    public void The_page_encodes_the_brand_and_always_offers_a_report()
    {
        var html = PublicPage.Render(200, "Paused", "Later", "https://app.example.com/report", new("<b>\"Asha\"</b>", Png, "#0A3D91", "https://help.example.org/?a=\"><script>")).Content!;
        Assert.DoesNotContain("<script>", html);
        Assert.DoesNotContain("<b>\"Asha\"", html);
        Assert.Contains("Report a problem with this link", html);
        Assert.Contains("background:#0A3D91", html);
        Assert.DoesNotContain("provided by QR Manager", html);
        Assert.DoesNotContain("href", PublicPage.Render(200, "a", "b", "r", new("Asha", null, null, "javascript:alert(1)")).Content!.Replace("href=\"r\"", ""));
        // A form asks for input, so the page names who runs it.
        Assert.Contains("provided by QR Manager", PublicPage.Render(200, "Password", "Enter it", "r", new("Asha"), "<form></form>").Content);
    }
}
