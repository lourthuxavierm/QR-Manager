# ADR-0007: Online payments with Razorpay

- **Status:** Accepted
- **Date:** 2026-12-24
- **Extends:** [ADR-0005](ADR-0005-billing-without-a-gateway.md). Payments confirmed by hand keep working and are the default.

## Decision

- Razorpay Standard Checkout for INR, behind `IPaymentGateway`. Another provider needs a new implementation of that interface, its
  own payment window in the frontend and its hosts in the content security policy.
- Online payment is off until the key ID, key secret and webhook secret are all set.
- `PlanActivator` is the only place that starts or renews a plan. A confirmation by hand and an online payment both use it, under
  the same `billing:{org}` lock.
- The server creates the order from the invoice. The browser never sends an amount.
- **The webhook is the source of truth.** The signature in the browser's answer proves that a payment belongs to an order. It does
  not prove the amount, or that the money was collected. So the server also asks Razorpay before it starts the plan, and leaves
  the rest to the webhook when Razorpay can't answer.
- Four paths can report a payment: the browser, a webhook, "Pay now" on an order that is already paid, and a daily check of orders used
  in the last 7 days. All four call the same method, which brings our record to the state Razorpay reports.
- Events may repeat and arrive in any order. Handled event IDs are stored. The event ID header is not covered by the signature,
  so the unique payment reference is what really prevents a second activation. Refunds use the running total, not single amounts.
- The plan starts only when amount and currency equal the invoice exactly and the invoice is unpaid. Any other money is recorded and
  flagged for the platform team: invoice already paid, invoice cancelled, or different amount.
- Card, phone and email details in the events are never stored or logged. We send Razorpay the amount and the invoice number.
- The payment script loads only when someone presses "Pay now".

## Refunds

- There are no automatic refunds. The platform team refunds in the Razorpay dashboard, and the webhook marks the payment as refunded.
- A full refund of the payment that started or renewed a plan takes that month or year off the end. When no paid time is left, the plan ends
  at once, without the 7 days of grace. Time that a later payment covers stays. A partial refund changes nothing.
- A refund of a replaced plan, a double payment or a payment in review does not touch the current plan.
- Printed codes keep working after a refund, as after any other end of a plan.
- A payment confirmed by hand has no refund record in the app yet.

## Consequences

- Automatic capture must be on in the Razorpay dashboard. Without it a payment is only authorized, no plan starts, and
  Razorpay returns the money later.
- Customers must not be charged the gateway fee on top of the invoice. The amount would then differ, and every payment would be flagged.
- After the webhook secret changes, Razorpay still signs older retries with the old secret and we refuse them. The daily check finds those payments.
- After a switch from test to live keys, old orders are unknown to Razorpay. "Pay now" then creates a new order.
- The daily check is a safety net for lost webhooks, not a replacement for them.
- Razorpay publishes no official list of hosts for a content security policy. Check the report-only policy in staging with test keys before enforcing it.

## Sources

Razorpay documentation, read on 2026-12-24: [Standard Checkout integration](https://razorpay.com/docs/payments/payment-gateway/web-integration/standard/integration-steps),
[create an order](https://razorpay.com/docs/api/orders/create/), [validate webhooks](https://razorpay.com/docs/webhooks/validate-test),
[webhook best practices](https://razorpay.com/docs/webhooks/best-practices), [refund events](https://razorpay.com/docs/webhooks/refunds),
[payment status recovery](https://razorpay.com/docs/payments/payment-gateway/payment-status-recovery).
