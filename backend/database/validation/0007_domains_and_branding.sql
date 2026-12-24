-- Every query returns violations: a healthy database returns 0 rows for each.

-- 1. A code printed with a domain that was never verified.
SELECT 'code_on_unverified_domain' AS check_name, q.record_id::text AS subject
FROM antony_qr.qr_codes q JOIN antony_qr.domain_verifications d ON d.org_id = q.org_id AND d.record_id = q.short_domain_id
WHERE d.verified_at IS NULL;

-- 2. A domain with two verified owners.
SELECT 'domain_with_two_owners' AS check_name, domain_name AS subject
FROM antony_qr.domain_verifications WHERE verification_status = 'VERIFIED' GROUP BY domain_name HAVING count(*) > 1;
