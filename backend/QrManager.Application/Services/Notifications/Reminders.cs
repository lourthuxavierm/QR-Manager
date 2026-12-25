using System.Globalization;
using System.Text;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Notifications;

public enum ReminderCategory { Plan, Invoice, ScanLimit, ApiKey }

/// <param name="Key">Names the event, e.g. one plan period's last-day notice. An event is emailed once per person.</param>
/// <param name="Essential">Reaches the owner even when the category is switched off.</param>
/// <param name="Page">Page of the web app that the email links to.</param>
public sealed record Reminder(string Key, ReminderCategory Category, bool Essential, string Subject, string Text, string Page);

/// <summary>
/// Decides which reminder is due now. Each subject has at most one: the current stage. So a missed run sends the right
/// reminder late instead of several outdated ones. Dates are days in the organization's time zone.
/// </summary>
public static class Reminders
{
    private const string CodesWork = "Your printed QR codes keep working on every plan.";
    /// <summary>How long after the event a notice is still news, e.g. after the reminders were switched off for a while.</summary>
    private const int PlanNoticeDays = 7, OverdueNoticeDays = 30;

    /// <param name="subscription">The organization's latest subscription.</param>
    public static Reminder? ForPlan(Subscription subscription, SubscriptionPlan plan, string timezone, bool taxAdded, DateTime utcNow)
    {
        if (subscription is not { CurrentPeriodEnd: { } end, Status: SubscriptionStatus.Active or SubscriptionStatus.Trialing or SubscriptionStatus.PastDue or SubscriptionStatus.Expired }) return null;
        DateOnly Day(DateTime utc) => Organization.LocalDate(timezone, utc);
        var (endDay, graceEnd) = (Day(end), end.Add(Subscription.GracePeriod));
        var days = endDay.DayNumber - Day(utcNow).DayNumber;
        var period = string.Create(CultureInfo.InvariantCulture, $"{subscription.Id}:{end:yyyyMMddHHmm}");
        var name = OneLine(plan.PlanName);

        // Nobody can renew an agreed period on the Billing page.
        var agreed = subscription.BillingCycle == BillingCycle.Custom;

        if (subscription.CancelledAt is not null)
            return utcNow >= end || days > 7 ? null : new($"plan-ends-on:{period}", ReminderCategory.Plan, false, $"your {name} plan ends on {Date(endDay)}",
                $"You cancelled the {name} plan. It ends on {Date(endDay)}, and then the organization moves to the Free plan. You can choose a plan again at any time.\n\n{CodesWork}", "/billing");
        if (utcNow >= graceEnd)
            return utcNow >= graceEnd.AddDays(PlanNoticeDays) ? null : new($"plan-free:{period}", ReminderCategory.Plan, true, "you are now on the Free plan",
                $"The {name} plan ended on {Date(endDay)} and was not renewed, so the organization is now on the Free plan. Paid features are off, and you can't create new dynamic codes until {(agreed ? "you have a paid plan again. Contact us to continue it" : "you choose a plan")}.\n\n{CodesWork}", "/billing");
        if (utcNow >= end)
            return new($"plan-ended:{period}", ReminderCategory.Plan, true, $"your {name} plan has ended",
                $"The paid period of the {name} plan ended on {Date(endDay)}. Your paid features stay on until {Date(Day(graceEnd))}. {(agreed ? "Contact us before then" : "Renew before then")} to keep them.{Price(subscription, plan, taxAdded)}\n\n{CodesWork}", "/billing");
        if (days > 7) return null;
        return new($"plan-ends-{(days <= 1 ? 1 : 7)}d:{period}", ReminderCategory.Plan, false, $"your {name} plan ends on {Date(endDay)}",
            $"The {name} plan ends {In(days)}, on {Date(endDay)}. {(agreed ? "Contact us to renew it and" : "Renew it to")} keep your paid features. If you don't, they stay on until {Date(Day(graceEnd))}, and then the organization moves to the Free plan.{Price(subscription, plan, taxAdded)}\n\n{CodesWork}", "/billing");
    }

    public static Reminder? ForInvoice(Invoice invoice, DateOnly today)
    {
        if (invoice is not { DueDate: { } due, InvoiceStatus: InvoiceStatus.Issued or InvoiceStatus.Overdue }) return null;
        var days = due.DayNumber - today.DayNumber;
        var what = $"Invoice {OneLine(invoice.InvoiceNumber)} for {Money(invoice.TotalAmount, invoice.CurrencyCode)}";
        const string How = "The Billing page shows how to pay. If you have paid already, you don't need to do anything. If you no longer want the plan, cancel the invoice there.";
        return days switch
        {
            > 2 or < -OverdueNoticeDays => null,
            >= 0 => new($"invoice-due:{invoice.Id}", ReminderCategory.Invoice, false, $"invoice {OneLine(invoice.InvoiceNumber)} is due on {Date(due)}", $"{what} is due {In(days)}, on {Date(due)}. {How}\n\n{CodesWork}", "/billing"),
            _ => new($"invoice-overdue:{invoice.Id}", ReminderCategory.Invoice, true, $"invoice {OneLine(invoice.InvoiceNumber)} is overdue", $"{what} was due on {Date(due)} and is not paid yet. {How}\n\n{CodesWork}", "/billing"),
        };
    }

    /// <param name="limit">Part of the key, so a bigger plan bought during the month gets its own notices.</param>
    public static Reminder? ForScans(long used, long? limit, string planName, DateOnly today)
    {
        if (limit is not > 0 || used * 100 < limit * 80) return null;
        var full = used >= limit;
        var month = today.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
        return new(string.Create(CultureInfo.InvariantCulture, $"scans-{(full ? 100 : 80)}:{today:yyyyMM}:{limit}"), ReminderCategory.ScanLimit, false,
            full ? "you reached this month's scan limit" : "you used 80% of this month's scans",
            string.Create(CultureInfo.InvariantCulture, $"Your QR codes had {used:N0} scans in {month}. The {OneLine(planName)} plan includes {limit:N0} a month.")
            + (full ? " All codes keep working and scans are still counted. If you need more every month, choose a bigger plan." : " All codes keep working if you go over the limit.") + $"\n\n{CodesWork}", "/billing");
    }

    public static Reminder? ForApiKey(ApiKey key, string timezone, DateTime utcNow)
    {
        // A key made for a week or less needs no warning.
        if (!key.IsActive(utcNow) || key.ExpiresAt is not { } expires || expires - key.CreatedAt <= TimeSpan.FromDays(7)) return null;
        var day = Organization.LocalDate(timezone, expires);
        var days = day.DayNumber - Organization.LocalDate(timezone, utcNow).DayNumber;
        return days > 7 ? null : new($"api-key-expires:{key.Id}", ReminderCategory.ApiKey, false, $"an API key expires on {Date(day)}",
            $"The API key \"{OneLine(key.KeyName)}\" (qrm_{key.KeyPrefix}...) expires {In(days)}, on {Date(day)}. Systems that use it stop working then. Create a new key, move your systems to it, and revoke the old one.\n\nPrinted QR codes don't depend on API keys and keep working.", "/api-keys");
    }

    /// <summary>
    /// Names are typed by customers. A line break could add a header to the email or fake a paragraph in it, and a text
    /// direction mark can disguise a link, so both become a space.
    /// </summary>
    public static string OneLine(string? value, int maxLength = 200)
    {
        var text = new StringBuilder();
        foreach (var c in value ?? "")
        {
            var unsafeCharacter = char.IsControl(c) || c is '\u2028' or '\u2029' or '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069');
            if (!unsafeCharacter && c != ' ') text.Append(c);
            else if (text.Length > 0 && text[^1] != ' ') text.Append(' ');
        }
        var clean = text.ToString().Trim();
        if (clean.Length <= maxLength) return clean;
        return clean[..(char.IsHighSurrogate(clean[maxLength - 1]) ? maxLength - 1 : maxLength)].TrimEnd() + "...";
    }

    private static string Price(Subscription s, SubscriptionPlan plan, bool taxAdded) => plan.PriceFor(s.BillingCycle) is var price and > 0
        ? $" The price is {Money(price, plan.CurrencyCode)} for one {(s.BillingCycle == BillingCycle.Yearly ? "year" : "month")}{(taxAdded ? ", plus tax" : "")}." : "";

    private static string In(int days) => days switch { <= 0 => "today", 1 => "tomorrow", _ => $"in {days} days" };
    private static string Date(DateOnly day) => day.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
    private static string Money(decimal amount, string currency) => string.Create(CultureInfo.InvariantCulture, $"{currency} {amount:N2}");
}
