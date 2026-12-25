# ADR-0013: Plans at an agreed price

- **Status:** Accepted
- **Date:** 2026-12-25
- **Extends:** [ADR-0005](ADR-0005-billing-without-a-gateway.md) and [ADR-0007](ADR-0007-online-payments.md)

## Context

Enterprise has no list price, so customers can't buy it. Nobody else could give it to them either, and its features reached no one.

## Decision

- The platform team issues an invoice for any paid plan with an agreed price and an agreed last day (billing cycle `CUSTOM`).
- **The plan starts when that invoice is paid**, like every other plan. `PlanActivator` stays the only place that starts one.
- The end is a fixed day, not a length. A late payment does not move it. The end date must be more than 7 days away, because an
  invoice is due after 7 days.
- `invoices.access_until` holds the agreed end. `invoices.access_from` holds the end before the payment, so a full refund can restore it.
- An unpaid invoice is cancelled when its agreed end has passed. Online money that still arrives is flagged for a refund.
- An agreed end date never shortens time that is already paid for.

## Alternatives

- **Start before the payment.** Large customers sometimes ask for it. It needs a rule for what happens when they never pay, so it is left out.
- **Free assignment (price 0).** Left out: it would start at once, without a payment that a second person sees.
- **A separate Enterprise screen for entitlements per customer.** Not needed until a customer negotiates different limits.

## Consequences

- The migration only adds columns and widens a check. Going back turns assigned plans into yearly plans with the same end date.
- Customers can't renew an assigned plan on the Billing page. Reminders tell them to contact us.
