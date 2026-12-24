-- Every query returns violations: a healthy database returns 0 rows for each.

-- 1. Online money that was collected but neither paid its invoice nor waits for a review.
SELECT 'online_payment_unaccounted' AS check_name, p.record_id::text AS subject
FROM antony_qr.payment_transactions p JOIN antony_qr.invoices i ON i.org_id = p.org_id AND i.record_id = p.invoice_id
WHERE p.gateway_name <> 'MANUAL' AND p.status IN ('SUCCEEDED','PARTIALLY_REFUNDED') AND p.review_reason IS NULL AND i.invoice_status <> 'PAID';

-- 2. An invoice paid by more than one payment that nobody was asked to review.
SELECT 'invoice_paid_twice' AS check_name, p.invoice_id::text AS subject
FROM antony_qr.payment_transactions p
WHERE p.status IN ('SUCCEEDED','PARTIALLY_REFUNDED') AND p.review_reason IS NULL AND p.invoice_id IS NOT NULL
GROUP BY p.invoice_id HAVING count(*) > 1;
