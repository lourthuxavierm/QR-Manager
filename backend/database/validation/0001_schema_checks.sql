-- Every query returns violations: a healthy database returns 0 rows for each.

-- 1. A tenant table without forced row-level security. Partitions are reached only through their parent.
SELECT 'missing_rls' AS check_name, c.relname AS subject
FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace JOIN pg_attribute a ON a.attrelid = c.oid AND a.attname = 'org_id'
WHERE n.nspname = 'antony_qr' AND c.relkind IN ('r', 'p') AND NOT c.relispartition
  AND NOT (c.relrowsecurity AND c.relforcerowsecurity) AND c.relname NOT IN ('refresh_tokens', 'security_events', 'notification_logs');

-- 2. An organization without exactly one owner.
SELECT 'owner_count' AS check_name, o.record_id::text AS subject
FROM antony_qr.organizations o LEFT JOIN antony_qr.organization_users m ON m.org_id = o.record_id AND m.is_owner
GROUP BY o.record_id HAVING count(m.record_id) <> 1;

-- 3. A dynamic code without exactly one current destination.
SELECT 'current_destination' AS check_name, q.record_id::text AS subject
FROM antony_qr.qr_codes q LEFT JOIN antony_qr.qr_destinations d ON d.org_id = q.org_id AND d.qr_code_id = q.record_id AND d.is_current
WHERE q.qr_mode = 'DYNAMIC' GROUP BY q.record_id HAVING count(d.record_id) <> 1;

-- 4. The API role can bypass tenant isolation.
SELECT 'app_role_bypasses_rls' AS check_name, rolname AS subject
FROM pg_roles WHERE rolname = 'qrmanager_app' AND (rolsuper OR rolbypassrls);
