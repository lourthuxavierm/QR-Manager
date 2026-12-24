-- Least-privilege role for the API. Run once per database, as the database owner, after the migrations:
--   psql "$OWNER_URL" -v app_password="'<random password>'" -f backend/database/roles/create_app_role.sql
-- The API must connect as qrmanager_app: an owner or superuser can bypass row-level security. Run migrations as the owner.
SELECT 'CREATE ROLE qrmanager_app LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS'
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'qrmanager_app') \gexec
ALTER ROLE qrmanager_app PASSWORD :app_password;

GRANT USAGE ON SCHEMA antony_qr TO qrmanager_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA antony_qr TO qrmanager_app;
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA antony_qr TO qrmanager_app;
-- History that the application may add to but not rewrite.
REVOKE UPDATE, DELETE ON antony_qr.audit_logs, antony_qr.qr_scan_events FROM qrmanager_app;
GRANT DELETE ON antony_qr.qr_scan_events TO qrmanager_app; -- scan retention
-- API usage log: add and delete (retention), never change.
REVOKE UPDATE ON antony_qr.api_usage_logs FROM qrmanager_app;
-- Deleting a reminder's row would send its email again.
REVOKE DELETE ON antony_qr.reminder_deliveries FROM qrmanager_app;
REVOKE UPDATE ON antony_qr.security_events FROM qrmanager_app; -- DELETE stays for their retention
REVOKE INSERT, UPDATE, DELETE ON antony_qr.permissions, antony_qr.subscription_plans, antony_qr.plan_entitlements FROM qrmanager_app;
ALTER DEFAULT PRIVILEGES IN SCHEMA antony_qr GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO qrmanager_app;
ALTER DEFAULT PRIVILEGES IN SCHEMA antony_qr GRANT USAGE, SELECT ON SEQUENCES TO qrmanager_app;
