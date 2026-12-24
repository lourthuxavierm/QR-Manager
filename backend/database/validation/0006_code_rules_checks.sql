-- Every query returns violations: a healthy database returns 0 rows for each.

-- 1. A flag on the code that differs from its rows. With a missing flag the rule is ignored; without the row the code stays closed.
SELECT 'code_rule_flags' AS check_name, q.record_id::text AS subject
FROM antony_qr.qr_codes q
WHERE q.has_schedule <> EXISTS (SELECT 1 FROM antony_qr.qr_schedules s WHERE s.org_id = q.org_id AND s.qr_code_id = q.record_id)
   OR q.has_password <> EXISTS (SELECT 1 FROM antony_qr.qr_password_settings p WHERE p.org_id = q.org_id AND p.qr_code_id = q.record_id)
   OR q.has_visitor_rules <> EXISTS (SELECT 1 FROM antony_qr.qr_rules r WHERE r.org_id = q.org_id AND r.qr_code_id = q.record_id AND r.is_enabled);

-- 2. A visitor rule without a destination or without conditions. The redirect skips it.
SELECT 'incomplete_rule' AS check_name, r.record_id::text AS subject
FROM antony_qr.qr_rules r
WHERE NOT EXISTS (SELECT 1 FROM antony_qr.qr_rule_destinations d WHERE d.org_id = r.org_id AND d.rule_id = r.record_id)
   OR NOT EXISTS (SELECT 1 FROM antony_qr.qr_rule_conditions c WHERE c.org_id = r.org_id AND c.rule_id = r.record_id);
