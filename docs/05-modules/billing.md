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

**Status:** Built with manual payment confirmation. No gateway or reminder emails.
