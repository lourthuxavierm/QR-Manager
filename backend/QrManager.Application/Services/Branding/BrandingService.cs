using Microsoft.Extensions.Logging;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.QrCodes;
using QrManager.Application.Services.Security;
using QrManager.Domain.Common;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Branding;

public sealed record BrandDto(string Name, string? Logo, string AccentColor, string? SupportUrl);
/// <param name="Included">False when the plan has no branding (any more): the settings are kept but not shown.</param>
public sealed record BrandingDto(bool Included, BrandDto? Brand);
/// <summary>What every member's screen needs: the brand in the sidebar and how new short links start.</summary>
public sealed record WorkspaceBrandDto(BrandDto? Brand, string ShortLinkStart);

public interface IBrandingService
{
    Task<BrandingDto> GetAsync(long organizationId, CancellationToken ct = default);
    Task<BrandingDto> SaveAsync(long organizationId, BrandDto brand, CancellationToken ct = default);
    /// <summary>Back to the standard look.</summary>
    Task ResetAsync(long organizationId, CancellationToken ct = default);
    /// <summary>For any member of the organization.</summary>
    Task<WorkspaceBrandDto> GetWorkspaceAsync(long organizationId, CancellationToken ct = default);
    /// <summary>
    /// The brand of the public page of a code, or null for the standard look. Call it only when a page is shown, never for a redirect.
    /// It never fails: a page without a logo is better than no page.
    /// </summary>
    /// <param name="domainOrganizationId">Owner of the custom host the visitor used, if any.</param>
    Task<BrandDto?> FindForPageAsync(string shortCode, long? domainOrganizationId, CancellationToken ct = default);
}

public sealed class BrandingService(IRepository<OrganizationBranding> brands, IRepository<QrCode> codes, IRepository<Organization> organizations, IShortLinks shortLinks,
    IDestinationPolicy policy, IEntitlementService entitlements, IAccessService access, IAuditLogService audit, IUnitOfWork unitOfWork, ITenantScope tenantScope,
    ILogger<BrandingService> logger) : IBrandingService
{
    /// <summary>WCAG AA for normal text: buttons carry white text in the accent colour, and links use it on white.</summary>
    public const double MinContrast = 4.5;

    public async Task<BrandingDto> GetAsync(long organizationId, CancellationToken ct = default)
    {
        await RequireAccessAsync(ct);
        var plan = await entitlements.GetAsync(organizationId, ct);
        return new BrandingDto(plan.Allows(Features.WhiteLabel), Map(await FindAsync(organizationId, ct)));
    }

    public async Task<BrandingDto> SaveAsync(long organizationId, BrandDto brand, CancellationToken ct = default)
    {
        await RequireAccessAsync(ct);
        await entitlements.RequireAsync(organizationId, Features.WhiteLabel, ct);
        var name = BrandName.Checked(brand.Name);
        var color = Guard.Color(brand.AccentColor, "Accent colour");
        if (QrDesignSpec.Contrast(color, "#FFFFFF") < MinContrast) throw new AppException("White text is hard to read on this accent colour. Choose a darker one.");
        var logo = string.IsNullOrWhiteSpace(brand.Logo) ? null : brand.Logo;
        if (logo is not null) ImageDataUrl.Check(logo, allowWebP: true);
        string? support = null;
        if (!string.IsNullOrWhiteSpace(brand.SupportUrl))
        {
            support = await policy.CheckAsync(brand.SupportUrl, ct);
            if (!support.StartsWith("https://", StringComparison.Ordinal)) throw new AppException("The support link must start with https://.");
        }

        var row = await FindAsync(organizationId, ct);
        var before = Audited(row);
        var newLogo = row?.Logo != logo;
        if (row is null)
        {
            row = OrganizationBranding.Create(organizationId);
            row.Update(name, logo, color, support);
            await brands.AddAsync(row, ct);
        }
        else row.Update(name, logo, color, support);
        await audit.RecordAsync(organizationId, "branding.updated", "branding", organizationId, before, Audited(row, newLogo), ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
        return new BrandingDto(true, Map(row));
    }

    public async Task ResetAsync(long organizationId, CancellationToken ct = default)
    {
        await RequireAccessAsync(ct);
        if (await FindAsync(organizationId, ct) is not { } row) return;
        brands.Remove(row);
        await audit.RecordAsync(organizationId, "branding.removed", "branding", organizationId, Audited(row), ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<WorkspaceBrandDto> GetWorkspaceAsync(long organizationId, CancellationToken ct = default) =>
        new(await ActiveBrandAsync(organizationId, ct), await shortLinks.StartForNewCodesAsync(organizationId, ct));

    public async Task<BrandDto?> FindForPageAsync(string shortCode, long? domainOrganizationId, CancellationToken ct = default)
    {
        try
        {
            using var _ = tenantScope.EnterPlatform();
            var owner = domainOrganizationId ?? await codes.Query().Where(c => c.ShortCode == shortCode).Select(c => (long?)c.OrganizationId).FirstOrDefaultSafeAsync(ct);
            // A brand gives a page trust, so an organization we blocked does not get one.
            if (owner is not { } id || !await organizations.Query().AnySafeAsync(o => o.Id == id && o.RecordStatus != RecordStatus.Blocked, ct)) return null;
            if (await ActiveBrandAsync(id, ct) is not { } brand) return null;
            return brand.SupportUrl is { } link && await policy.IsBlockedAsync(link, ct) ? brand with { SupportUrl = null } : brand;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "The branding of a public page could not be read; the standard page is shown.");
            return null;
        }
    }

    private async Task<BrandDto?> ActiveBrandAsync(long organizationId, CancellationToken ct) =>
        await FindAsync(organizationId, ct) is { } row && (await entitlements.GetAsync(organizationId, ct)).Allows(Features.WhiteLabel) ? Map(row) : null;

    private Task<OrganizationBranding?> FindAsync(long organizationId, CancellationToken ct) =>
        brands.Query().FirstOrDefaultSafeAsync(b => b.OrganizationId == organizationId, ct);

    private async Task RequireAccessAsync(CancellationToken ct) => (await access.GetAsync(ct)).Require("branding.manage", null);

    /// <summary>The logo itself would fill the audit log.</summary>
    private static object? Audited(OrganizationBranding? b, bool? logoChanged = null) =>
        b is null ? null : new { name = b.BrandName, accentColor = b.AccentColor, supportUrl = b.SupportUrl, hasLogo = b.Logo is not null, logoChanged };

    private static BrandDto? Map(OrganizationBranding? b) => b is null ? null : new(b.BrandName, b.Logo, b.AccentColor, b.SupportUrl);
}
