-- Every query returns violations: a healthy database returns 0 rows for each.

-- 1. Two-step verification is on, but there is no authenticator to check codes with: the person can't sign in.
SELECT 'two_step_without_authenticator' AS check_name, u.record_id::text AS subject
FROM antony_qr.users u LEFT JOIN antony_qr.user_authenticators a ON a.user_id = u.record_id
WHERE u.mfa_enabled AND a.secret_protected IS NULL;

-- 2. An active account with no way to sign in.
SELECT 'no_sign_in_method' AS check_name, u.record_id::text AS subject
FROM antony_qr.users u
WHERE u.record_status = 'ACTIVE' AND u.password_hash IS NULL
  AND NOT EXISTS (SELECT 1 FROM antony_qr.user_external_logins l WHERE l.user_id = u.record_id);
