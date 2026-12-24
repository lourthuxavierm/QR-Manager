# ADR-0005: Billing without a payment gateway

- **Status:** Accepted for the pilot
- **Date:** 2026-12-24

## Decision

- Choosing a plan issues an invoice. The plan starts when a platform administrator confirms the payment.
- `IBillingService.ConfirmPaymentAsync` is the single place that activates a plan. A gateway webhook must call it after checking its signature.
- Renewing early adds to the paid period. Changing plan starts a new period at once, with no credit for unused time.
- After an unpaid period, paid features stay on for 7 days. A cancelled plan ends with its period.
- Invoices add no GST: `App__InvoiceTaxRatePercent` is 0. Set it only once the company is GST-registered, and check the invoice format with an accountant.

## Open

- Payment gateway. Prices and limits are the case study's examples and need validation.
- Credit for unused time on an upgrade, and reminder emails before a plan ends.
