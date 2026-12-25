using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Platform;

/// <param name="PaidUntil">Null on the Free plan.</param>
public sealed record CustomerDto(long Id, string Name, string? OwnerEmail, string PlanCode, string PlanName, SubscriptionStatus Status, DateTime? PaidUntil, bool CancelsAtPeriodEnd,
    UnpaidInvoiceDto? UnpaidInvoice, DateTime CreatedAt);
public sealed record UnpaidInvoiceDto(long Id, string Number, decimal Total, string Currency);

public interface ICustomerService
{
    /// <summary>Every organization with its plan, newest first. Searches the name and the owner's email.</summary>
    Task<PagedResult<CustomerDto>> ListAsync(PagedQuery query, CancellationToken ct = default);
}

/// <summary>What the platform team needs to find a customer and assign a plan. It shows no codes, scans or members.</summary>
public sealed class CustomerService(IRepository<Organization> organizations, IRepository<OrganizationMembership> memberships, IRepository<User> users, IRepository<Subscription> subscriptions,
    IRepository<SubscriptionPlan> plans, IRepository<Invoice> invoices, ITenantScope tenantScope, TimeProvider clock) : ICustomerService
{
    public async Task<PagedResult<CustomerDto>> ListAsync(PagedQuery query, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var filtered = organizations.Query();
        if (query.Term is { } term)
        {
            var people = users.Query().Where(u => u.Email.ToLower().Contains(term)).Select(u => u.Id);
            var owned = memberships.Query().Where(m => m.IsOwner && people.Contains(m.UserId)).Select(m => m.OrganizationId);
            filtered = filtered.Where(o => o.Name.ToLower().Contains(term) || owned.Contains(o.Id));
        }
        var total = await filtered.CountSafeAsync(ct);
        var page = await filtered.OrderByDescending(o => o.Id).Skip((query.Page - 1) * query.Size).Take(query.Size).ToListSafeAsync(ct);

        var ids = page.Select(o => o.Id).ToList();
        var owners = (await memberships.Query().Where(m => ids.Contains(m.OrganizationId) && m.IsOwner).Select(m => new { m.OrganizationId, m.UserId }).ToListSafeAsync(ct)).ToLookup(m => m.OrganizationId, m => m.UserId);
        var ownerIds = owners.SelectMany(o => o).Distinct().ToList();
        var emails = (await users.Query().Where(u => ownerIds.Contains(u.Id)).Select(u => new { u.Id, u.Email }).ToListSafeAsync(ct)).ToDictionary(u => u.Id, u => u.Email);
        var subscribed = (await subscriptions.Query().Where(s => ids.Contains(s.OrganizationId)).ToListSafeAsync(ct)).ToLookup(s => s.OrganizationId);
        var unpaid = (await invoices.Query().Where(i => ids.Contains(i.OrganizationId) && (i.InvoiceStatus == InvoiceStatus.Issued || i.InvoiceStatus == InvoiceStatus.Overdue)).ToListSafeAsync(ct)).ToLookup(i => i.OrganizationId);
        var catalogue = await plans.Query().ToListSafeAsync(ct);
        var free = catalogue.First(p => p.PlanCode == SubscriptionPlan.FreeCode);
        var now = clock.GetUtcNow().UtcDateTime;

        return new([.. page.Select(o =>
        {
            // The same rule as EntitlementService.GetAsync, without its queries for every organization.
            var live = subscribed[o.Id].MaxBy(s => s.Id) is { } latest && latest.GrantsAccess(now) ? latest : null;
            var plan = live is null ? free : catalogue.First(p => p.Id == live.PlanId);
            return new CustomerDto(o.Id, o.Name, owners[o.Id].Select(id => emails.GetValueOrDefault(id)).FirstOrDefault(), plan.PlanCode, plan.PlanName, live?.Status ?? SubscriptionStatus.Active,
                live?.CurrentPeriodEnd, live?.CancelledAt is not null, unpaid[o.Id].Select(i => new UnpaidInvoiceDto(i.Id, i.InvoiceNumber, i.TotalAmount, i.CurrencyCode)).FirstOrDefault(), o.CreatedAt);
        })], total, query.Page, query.Size);
    }
}
