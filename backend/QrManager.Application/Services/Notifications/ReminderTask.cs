using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Notifications;

/// <summary>One row per event and recipient, claimed before sending, so API instances and restarts never send the same email twice.</summary>
public interface IReminderLedger
{
    /// <summary>
    /// True for exactly one caller: when the event is new for this person, or its last attempt failed at least an hour ago
    /// and attempts are left. A claim without a result stays closed, because its email may have gone out.
    /// </summary>
    Task<bool> TryClaimAsync(long organizationId, long userId, string key, DateTime utcNow, CancellationToken ct = default);
    Task CompleteAsync(long organizationId, long userId, string key, bool sent, DateTime utcNow);
}

public static class ReminderRetry
{
    public const int MaxAttempts = 3;
    /// <summary>Keeps several instances that run at the same moment from using up the attempts.</summary>
    public static readonly TimeSpan Wait = TimeSpan.FromHours(1);
}

/// <summary>
/// Daily reminder emails to the owner and to the members who manage billing (or API keys) for the whole organization
/// (ADR-0009). Outside 08:00 to 21:00 in India it does nothing; the maintenance worker always has a run at 09:30.
/// </summary>
public sealed class ReminderTask(IRepository<Organization> organizations, IRepository<Subscription> subscriptions, IRepository<SubscriptionPlan> plans,
    IRepository<PlanEntitlement> entitlements, IRepository<Invoice> invoices, IRepository<ScanDailyAggregate> scans, IRepository<ApiKey> apiKeys,
    IRepository<OrganizationMembership> memberships, IRepository<User> users, IRepository<ReminderSettings> settings, IAccessService access, IReminderLedger ledger,
    IEmailSender email, IOptions<AppOptions> options, TimeProvider clock, ILogger<ReminderTask> logger) : IDailyTask
{
    private const int BatchSize = 200;
    private static readonly TimeSpan India = new(5, 30, 0);

    public string Name => "reminders";

    public static bool IsDaytimeInIndia(DateTimeOffset now) => now.ToOffset(India).Hour is >= 8 and < 21;

    public async Task RunAsync(CancellationToken ct = default)
    {
        if (!IsDaytimeInIndia(clock.GetUtcNow())) return;
        var catalogue = (await plans.Query().ToListSafeAsync(ct)).ToDictionary(p => p.Id);
        var features = (await entitlements.Query().Where(e => e.IsEnabled).ToListSafeAsync(ct)).ToLookup(e => e.PlanId);
        var free = catalogue.Values.First(p => p.PlanCode == SubscriptionPlan.FreeCode);
        for (long last = 0; ;)
        {
            var batch = await organizations.Query().Where(o => o.Id > last && o.RecordStatus == RecordStatus.Active).OrderBy(o => o.Id).Take(BatchSize).ToListSafeAsync(ct);
            if (batch.Count == 0) return;
            last = batch[^1].Id;
            await RunBatchAsync(batch, catalogue, features, free, ct);
        }
    }

    private async Task RunBatchAsync(List<Organization> batch, Dictionary<long, SubscriptionPlan> catalogue, ILookup<long, PlanEntitlement> features, SubscriptionPlan free, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var ids = batch.Select(o => o.Id).ToList();
        var subscribed = (await subscriptions.Query().Where(s => ids.Contains(s.OrganizationId)).ToListSafeAsync(ct)).ToLookup(s => s.OrganizationId);
        var unpaid = (await invoices.Query().Where(i => ids.Contains(i.OrganizationId) && (i.InvoiceStatus == InvoiceStatus.Issued || i.InvoiceStatus == InvoiceStatus.Overdue)).ToListSafeAsync(ct)).ToLookup(i => i.OrganizationId);
        var soon = now.AddDays(9);
        var expiring = (await apiKeys.Query().Where(k => ids.Contains(k.OrganizationId) && k.RevokedAt == null && k.ExpiresAt > now && k.ExpiresAt < soon).ToListSafeAsync(ct)).ToLookup(k => k.OrganizationId);
        // Early enough for the month of every time zone; each organization then counts its own.
        var yesterday = DateOnly.FromDateTime(now).AddDays(-1);
        var monthStart = new DateOnly(yesterday.Year, yesterday.Month, 1);
        var scanned = (await scans.Query().Where(d => ids.Contains(d.OrganizationId) && d.ScanDate >= monthStart)
            .GroupBy(d => new { d.OrganizationId, d.ScanDate }).Select(g => new { g.Key.OrganizationId, g.Key.ScanDate, Scans = g.Sum(d => d.EligibleScans) }).ToListSafeAsync(ct)).ToLookup(d => d.OrganizationId);

        foreach (var organization in batch)
        {
            try
            {
                var latest = subscribed[organization.Id].MaxBy(s => s.Id);
                // The same rule as EntitlementService.GetAsync, without its queries for every organization.
                var plan = latest?.GrantsAccess(now) == true ? catalogue[latest.PlanId] : free;
                var today = organization.LocalDate(now);
                var used = scanned[organization.Id].Where(d => d.ScanDate.Year == today.Year && d.ScanDate.Month == today.Month).Sum(d => d.Scans);
                List<Reminder?> due =
                [
                    latest is null ? null : Reminders.ForPlan(latest, catalogue[latest.PlanId], organization.Timezone, options.Value.InvoiceTaxRatePercent > 0, now),
                    .. unpaid[organization.Id].Select(i => Reminders.ForInvoice(i, today)),
                    Reminders.ForScans(used, features[plan.Id].FirstOrDefault(f => f.FeatureCode == Features.MonthlyScans)?.LimitValue, plan.PlanName, today),
                    .. features[plan.Id].Any(f => f.FeatureCode == Features.ApiAccess) ? expiring[organization.Id].Select(k => Reminders.ForApiKey(k, organization.Timezone, now)) : [],
                ];
                if (due.OfType<Reminder>().ToList() is { Count: > 0 } reminders) await SendAsync(organization, reminders, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Reminders failed for organization {OrganizationId}.", organization.Id);
            }
        }
    }

    private async Task SendAsync(Organization organization, List<Reminder> reminders, CancellationToken ct)
    {
        var choice = await settings.Query().FirstOrDefaultSafeAsync(s => s.OrganizationId == organization.Id, ct) ?? ReminderSettings.Create(organization.Id);
        var members = await memberships.Query().Where(m => m.OrganizationId == organization.Id && m.MembershipStatus == MembershipStatus.Active).Select(m => m.UserId).ToListSafeAsync(ct);
        var people = (await users.Query().Where(u => members.Contains(u.Id)).ToListSafeAsync(ct)).ToDictionary(u => u.Id);
        foreach (var userId in members.Order())
        {
            var rights = await access.LoadUserAsync(userId, organization.Id, ct);
            foreach (var reminder in reminders)
            {
                if (!rights.Covers(reminder.Category == ReminderCategory.ApiKey ? "api.manage" : "billing.manage", null)) continue;
                if (IsOn(choice, reminder.Category) || (reminder.Essential && rights.IsOwner)) await SendOneAsync(organization, people[userId], reminder, ct);
            }
        }
    }

    /// <summary>A failure is recorded for the next run and never stops the other recipients.</summary>
    private async Task SendOneAsync(Organization organization, User user, Reminder reminder, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            if (!await ledger.TryClaimAsync(organization.Id, user.Id, reminder.Key, clock.GetUtcNow().UtcDateTime, ct)) return;
            var sent = false;
            try
            {
                // Not tied to shutdown: an email that is already on its way must get its result recorded.
                using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
                await email.SendAsync(user.Email, $"{Reminders.OneLine(organization.Name, 80)}: {reminder.Subject}", Body(organization, user, reminder), timeout.Token);
                sent = true;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Reminder {Key} for organization {OrganizationId} could not be sent to user {UserId}.", reminder.Key, organization.Id, user.Id);
            }
            await ledger.CompleteAsync(organization.Id, user.Id, reminder.Key, sent, clock.GetUtcNow().UtcDateTime);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Reminder {Key} for organization {OrganizationId} and user {UserId} could not be recorded.", reminder.Key, organization.Id, user.Id);
        }
    }

    private string Body(Organization organization, User user, Reminder reminder)
    {
        var web = options.Value.WebBaseUrl.TrimEnd('/');
        var role = reminder.Category == ReminderCategory.ApiKey ? "API keys" : "billing";
        return $"Hello {Reminders.OneLine(user.DisplayName)},\n\nOrganization: {Reminders.OneLine(organization.Name)}\n\n{reminder.Text}\n\n{web}{reminder.Page}\n\n"
            + $"You get this email because you manage {role} for this organization. An administrator can choose which reminders are sent: {web}/organization";
    }

    private static bool IsOn(ReminderSettings s, ReminderCategory category) => category switch
    {
        ReminderCategory.Plan => s.PlanReminders,
        ReminderCategory.Invoice => s.InvoiceReminders,
        ReminderCategory.ScanLimit => s.ScanLimitReminders,
        _ => s.ApiKeyReminders,
    };
}
