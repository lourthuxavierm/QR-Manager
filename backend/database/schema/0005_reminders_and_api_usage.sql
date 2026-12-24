-- Reminder emails (ADR-0009): the organization's choices, and one row per event and recipient so each email is sent once.
-- API usage log: the organization's calendar day, required columns and indexes.
SET search_path = antony_qr, public;

CREATE TABLE reminder_settings (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL REFERENCES organizations(record_id) ON DELETE RESTRICT,
    plan_reminders       BOOLEAN NOT NULL DEFAULT TRUE,
    invoice_reminders    BOOLEAN NOT NULL DEFAULT TRUE,
    scan_limit_reminders BOOLEAN NOT NULL DEFAULT TRUE,
    api_key_reminders    BOOLEAN NOT NULL DEFAULT TRUE,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    CONSTRAINT uq_reminder_settings_org UNIQUE (org_id)
);

-- notification_logs does not fit: it has no event key, no attempt count and no row-level security, and it stores the address.
-- This table holds no address and no email text. A row that stays SENDING was interrupted: its email may have gone out, so it is never sent again.
CREATE TABLE reminder_deliveries (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL REFERENCES organizations(record_id) ON DELETE RESTRICT,
    user_id         BIGINT NOT NULL,
    reminder_key    VARCHAR(120) NOT NULL,
    status          VARCHAR(20) NOT NULL DEFAULT 'SENDING',
    attempts        INTEGER NOT NULL DEFAULT 1,
    claimed_at      TIMESTAMPTZ NOT NULL,
    sent_at         TIMESTAMPTZ,
    FOREIGN KEY (org_id,user_id) REFERENCES organization_users(org_id,user_id) ON DELETE RESTRICT,
    CONSTRAINT uq_reminder_deliveries_event UNIQUE (org_id,user_id,reminder_key),
    CONSTRAINT ck_reminder_deliveries_status CHECK (status IN ('SENDING','SENT','FAILED')),
    CONSTRAINT ck_reminder_deliveries_sent CHECK ((status = 'SENT') = (sent_at IS NOT NULL)),
    CONSTRAINT ck_reminder_deliveries_attempts CHECK (attempts >= 1)
);

DO $$
DECLARE
    t TEXT;
BEGIN
    FOREACH t IN ARRAY ARRAY['reminder_settings','reminder_deliveries']
    LOOP
        EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
        EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY', t);
        EXECUTE format(
            'CREATE POLICY tenant_isolation ON %I USING (org_id = current_org_id() OR is_platform_scope()) WITH CHECK (org_id = current_org_id() OR is_platform_scope())',
            t
        );
    END LOOP;
END $$;

-- Nothing wrote api_usage_logs before this version, so it is empty.
ALTER TABLE api_usage_logs
    ADD COLUMN usage_date DATE NOT NULL, -- calendar day in the organization's time zone, like qr_scan_daily_aggregates.scan_date
    ALTER COLUMN api_key_id SET NOT NULL,
    ALTER COLUMN response_status SET NOT NULL,
    ALTER COLUMN duration_ms SET NOT NULL;
CREATE INDEX ix_api_usage_org_date ON api_usage_logs(org_id,usage_date);
CREATE INDEX ix_api_usage_key_time ON api_usage_logs(org_id,api_key_id,occurred_at DESC);
-- For retention. Rows arrive in time order, so a block range index is enough and costs almost nothing per insert.
CREATE INDEX ix_api_usage_time ON api_usage_logs USING brin (occurred_at);
