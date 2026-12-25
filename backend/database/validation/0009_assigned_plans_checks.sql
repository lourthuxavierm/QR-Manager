-- Every query returns violations: a healthy database returns 0 rows for each.

-- 1. A paid invoice for an agreed period that does not say when its time started. A refund could not take it back.
SELECT 'agreed_period_without_start' AS check_name, record_id::text AS subject
FROM antony_qr.invoices WHERE billing_cycle = 'CUSTOM' AND invoice_status = 'PAID' AND access_from IS NULL;

-- 2. An unpaid offer more than two days after its agreed end. The daily maintenance cancels it.
SELECT 'lapsed_offer_still_open' AS check_name, record_id::text AS subject
FROM antony_qr.invoices WHERE invoice_status IN ('ISSUED','OVERDUE') AND access_until < now() - INTERVAL '2 days';
