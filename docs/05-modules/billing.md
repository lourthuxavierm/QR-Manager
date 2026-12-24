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

## Paying an invoice

| Way | When | Who confirms |
|---|---|---|
| By hand | Always, and the default | Platform > Payments, after the money arrived |
| Online with Razorpay | Only when all three `Razorpay__` settings are set | Razorpay's webhook, or the server's own check |

- "Pay now" on an unpaid invoice opens the Razorpay window for the amount of the invoice.
- A failed or closed payment can be tried again on the same order.
- Money that can't be used is flagged under Platform > Payments: the invoice was already paid or cancelled, or the amount is different.
  Refund it in the Razorpay dashboard. The full refund closes the review.
- A refund is shown on the invoice. A full refund takes back the time it paid for, so the plan ends when no other payment covers it.

See [ADR-0007](../10-decisions/ADR-0007-online-payments.md).

## Turning on Razorpay

1. In the Razorpay dashboard, set payment capture to automatic and keep the gateway fee with the business.
2. Add the webhook `https://<web app or API host>/api/v1/public/payment-webhooks/razorpay` with a new random secret and the events
   `payment.captured`, `order.paid`, `payment.failed` and `refund.processed`. Set an alert email: Razorpay turns off a webhook that fails for 24 hours.
3. Set `Razorpay__KeyId`, `Razorpay__KeySecret` and `Razorpay__WebhookSecret` on the API and restart it. Use test keys first.
4. In staging, pay one invoice with a test UPI ID and one with a test card. Close the browser before the end once, and refund one payment.

**Status:** Built with confirmation by hand and online payment. Not yet tried with a real Razorpay account. No automatic refunds.
