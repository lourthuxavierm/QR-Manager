# Billing Module

## Scope
Plans, subscriptions, invoices, payments, usage limits and entitlements.

## Proposed commercial hypothesis
The case study proposes a freemium model: free static QR generation, with paid dynamic management, team workflows, analytics, bulk operations, API usage and enterprise controls.

Illustrative prices in the case study are hypotheses, not validated market prices:
- Free: ₹0
- Starter: ₹199/month
- Business: ₹499/month
- Professional: ₹999/month
- Enterprise: custom

## Lifecycle policy
Static QR codes should remain independent of a paid subscription. Dynamic-code cancellation or failed-payment behavior must include advance notice, a defined grace period and a transparent fallback/paused state. Do not silently disable a printed QR code.

## Reminder emails
Sent once per event to the owner and to members who manage billing for the whole organization ([ADR-0009](../10-decisions/ADR-0009-reminders-and-api-usage-log.md)):
- Plan: 7 days and 1 day before the end, when the grace period starts, and when the organization is on Free. A cancelled plan gets one notice.
- Invoice: 2 days before it is due, and when it is overdue.
- Scans: at 80% and 100% of the monthly limit.

Every plan email says that printed codes keep working. The Organization page switches categories off. An ended plan and an overdue invoice always reach the owner.

**Status:** Built with manual payment confirmation and reminder emails. No gateway.
