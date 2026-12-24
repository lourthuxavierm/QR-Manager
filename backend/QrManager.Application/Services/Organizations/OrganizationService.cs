using Microsoft.Extensions.Options;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Organizations;

public sealed record OrganizationDto(long Id, string Name, string Slug, string? LegalName, string? TaxIdentifier, string DefaultCurrency, string Timezone, bool RequireTwoStep);
public sealed record UpdateOrganizationRequest(string Name, string? LegalName, string? TaxIdentifier, string Timezone);

public sealed record BranchDto(long Id, string Code, string Name, string? Email, string? Phone, string? AddressLine1, string? City, string? State, string? PostalCode, RecordStatus Status);
public sealed record SaveBranchRequest(string Code, string Name, string? Email = null, string? Phone = null, string? AddressLine1 = null, string? City = null, string? State = null, string? PostalCode = null);
public sealed record ChangeStatusRequest(RecordStatus Status);

public interface IOrganizationService
{
    Task<OrganizationDto> GetAsync(long organizationId, CancellationToken ct = default);
    Task<OrganizationDto> UpdateAsync(long organizationId, UpdateOrganizationRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<BranchDto>> ListBranchesAsync(long organizationId, CancellationToken ct = default);
    Task<BranchDto> CreateBranchAsync(long organizationId, SaveBranchRequest request, CancellationToken ct = default);
    Task<BranchDto> UpdateBranchAsync(long organizationId, long id, SaveBranchRequest request, CancellationToken ct = default);
    Task<BranchDto> ChangeBranchStatusAsync(long organizationId, long id, RecordStatus status, CancellationToken ct = default);
}

public sealed class OrganizationService(IRepository<Organization> organizations, IRepository<Branch> branches, IUnitOfWork unitOfWork,
    IEntitlementService entitlements, IAccessService access, IAuditLogService audit) : IOrganizationService
{
    public async Task<OrganizationDto> GetAsync(long organizationId, CancellationToken ct = default) => Map(await FindAsync(organizationId, ct));

    public async Task<OrganizationDto> UpdateAsync(long organizationId, UpdateOrganizationRequest request, CancellationToken ct = default)
    {
        var organization = await FindAsync(organizationId, ct);
        var before = Map(organization);
        organization.UpdateProfile(request.Name, request.LegalName, request.TaxIdentifier, request.Timezone);
        await audit.RecordAsync(organizationId, "organization.updated", "organization", organizationId, before, Map(organization), ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
        return Map(organization);
    }

    public async Task<IReadOnlyList<BranchDto>> ListBranchesAsync(long organizationId, CancellationToken ct = default)
    {
        var query = branches.Query().Where(b => b.OrganizationId == organizationId);
        if ((await access.GetAsync(ct)).BranchLimit("branches.view") is { } limit) query = query.Where(b => limit.Contains(b.Id));
        return [.. (await query.OrderBy(b => b.BranchName).ToListSafeAsync(ct)).Select(Map)];
    }

    public async Task<BranchDto> CreateBranchAsync(long organizationId, SaveBranchRequest request, CancellationToken ct = default)
    {
        await entitlements.RequireAsync(organizationId, Features.Branches, ct);
        (await access.GetAsync(ct)).Require("branches.manage", null);
        var branch = Branch.Create(organizationId, request.Code);
        if (await branches.Query().AnySafeAsync(b => b.OrganizationId == organizationId && b.BranchCode == branch.BranchCode, ct))
            throw new ConflictException($"Branch code {branch.BranchCode} is already used.");
        Apply(branch, request);
        await branches.AddAsync(branch, ct);
        await unitOfWork.SaveChangesAsync(ct);
        await audit.RecordAsync(organizationId, "branch.created", "branch", branch.Id, newValues: Map(branch), ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
        return Map(branch);
    }

    public async Task<BranchDto> UpdateBranchAsync(long organizationId, long id, SaveBranchRequest request, CancellationToken ct = default)
    {
        var branch = await FindBranchAsync(organizationId, id, ct);
        var before = Map(branch);
        Apply(branch, request);
        await audit.RecordAsync(organizationId, "branch.updated", "branch", id, before, Map(branch), ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
        return Map(branch);
    }

    public async Task<BranchDto> ChangeBranchStatusAsync(long organizationId, long id, RecordStatus status, CancellationToken ct = default)
    {
        var branch = await FindBranchAsync(organizationId, id, ct);
        var before = branch.RecordStatus;
        branch.ChangeStatus(status);
        await audit.RecordAsync(organizationId, "branch.status_changed", "branch", id, new { status = before.ToString() }, new { status = status.ToString() }, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
        return Map(branch);
    }

    private static void Apply(Branch b, SaveBranchRequest r) => b.Update(r.Name, r.Email, r.Phone, r.AddressLine1, r.City, r.State, r.PostalCode);

    private async Task<Organization> FindAsync(long id, CancellationToken ct) =>
        await organizations.Query().FirstOrDefaultSafeAsync(o => o.Id == id, ct) ?? throw new NotFoundException("Organization not found.");

    private async Task<Branch> FindBranchAsync(long organizationId, long id, CancellationToken ct)
    {
        var branch = await branches.Query().FirstOrDefaultSafeAsync(b => b.OrganizationId == organizationId && b.Id == id, ct);
        return branch is not null && (await access.GetAsync(ct)).Covers("branches.manage", id) ? branch : throw new NotFoundException("Branch not found.");
    }

    private static OrganizationDto Map(Organization o) => new(o.Id, o.Name, o.Slug, o.LegalName, o.TaxIdentifier, o.DefaultCurrency, o.Timezone, o.RequireTwoStep);
    private static BranchDto Map(Branch b) => new(b.Id, b.BranchCode, b.BranchName, b.Email, b.Phone, b.AddressLine1, b.City, b.State, b.PostalCode, b.RecordStatus);
}
