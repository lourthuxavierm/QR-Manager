-- Webhook deliveries that can be claimed by several workers, the source of audit rows, and security events per organization (ADR-0012).
-- webhook_endpoints, webhook_deliveries and security_events have never been written to, so their columns can still change shape.
SET search_path = antony_qr, public;

-- --------------------------------------------------------------------------
-- 1. Webhook endpoints: signing needs the secret back, so it is stored encrypted instead of hashed.
-- --------------------------------------------------------------------------
ALTER TABLE webhook_endpoints
    DROP COLUMN secret_hash,
    DROP COLUMN subscribed_events,
    ADD COLUMN subscribed_events JSONB NOT NULL,
    ADD COLUMN description VARCHAR(160),
    ADD COLUMN secret_protected TEXT NOT NULL,
    ADD COLUMN previous_secret_protected TEXT,
    ADD COLUMN previous_secret_expires_at TIMESTAMPTZ,
    ADD COLUMN failing_since TIMESTAMPTZ,
    ADD COLUMN turned_off_at TIMESTAMPTZ,
    ADD CONSTRAINT ck_webhook_endpoints_events CHECK (jsonb_typeof(subscribed_events) = 'array' AND subscribed_events <> '[]'::jsonb),
    ADD CONSTRAINT ck_webhook_endpoints_old_secret CHECK ((previous_secret_protected IS NULL) = (previous_secret_expires_at IS NULL));
COMMENT ON COLUMN webhook_endpoints.turned_off_at IS 'Set when the system turned the endpoint off after days of failures; null when a person did.';

-- --------------------------------------------------------------------------
-- 2. Deliveries: written in the same transaction as the change they describe, then claimed with a lease.
-- --------------------------------------------------------------------------
DROP INDEX ix_webhook_deliveries_pending;
ALTER TABLE webhook_deliveries
    DROP CONSTRAINT ck_webhook_attempt,
    ALTER COLUMN attempt_number SET DEFAULT 0,
    -- The exact bytes that are signed and sent: jsonb would reorder them.
    ALTER COLUMN payload TYPE TEXT USING payload::TEXT,
    ADD COLUMN event_type VARCHAR(80) NOT NULL,
    ADD COLUMN status VARCHAR(20) NOT NULL DEFAULT 'PENDING'
        CONSTRAINT ck_webhook_deliveries_status CHECK (status IN ('PENDING','SUCCEEDED','FAILED','CANCELLED')),
    ADD COLUMN locked_until TIMESTAMPTZ,
    ADD COLUMN locked_by VARCHAR(40),
    ADD COLUMN last_attempt_at TIMESTAMPTZ,
    ADD COLUMN error_message VARCHAR(300),
    ADD CONSTRAINT ck_webhook_deliveries_attempts CHECK (attempt_number >= 0),
    ADD CONSTRAINT ck_webhook_deliveries_pending CHECK (status <> 'PENDING' OR next_attempt_at IS NOT NULL),
    ADD CONSTRAINT ck_webhook_deliveries_delivered CHECK ((status = 'SUCCEEDED') = (delivered_at IS NOT NULL)),
    -- One delivery of an event per endpoint. It also stops two instances from writing the same daily summary.
    ADD CONSTRAINT uq_webhook_deliveries_event UNIQUE (org_id, webhook_endpoint_id, event_id);
CREATE INDEX ix_webhook_deliveries_due ON webhook_deliveries(org_id, next_attempt_at, record_id) WHERE status = 'PENDING';
CREATE INDEX ix_webhook_deliveries_endpoint ON webhook_deliveries(org_id, webhook_endpoint_id, record_id DESC);
CREATE INDEX ix_webhook_deliveries_created ON webhook_deliveries(created_at);

-- --------------------------------------------------------------------------
-- 3. Audit rows say what kind of caller acted. Null on rows written before this script.
-- --------------------------------------------------------------------------
ALTER TABLE audit_logs
    ADD COLUMN actor_type VARCHAR(20)
        CONSTRAINT ck_audit_logs_actor_type CHECK (actor_type IN ('USER','API_KEY','STAFF','SYSTEM')),
    ADD COLUMN actor_api_key_id BIGINT,
    ADD CONSTRAINT fk_audit_logs_api_key FOREIGN KEY (org_id, actor_api_key_id)
        REFERENCES api_keys(org_id, record_id) ON DELETE SET NULL (actor_api_key_id),
    -- Addresses are kept for people who act in the app, and for nobody else.
    ADD CONSTRAINT ck_audit_logs_address CHECK (ip_address IS NULL OR actor_type = 'USER');
CREATE INDEX ix_audit_logs_org_actor ON audit_logs(org_id, actor_user_id, occurred_at DESC);
CREATE INDEX ix_audit_logs_org_entity ON audit_logs(org_id, entity_type, entity_record_id, occurred_at DESC);

-- --------------------------------------------------------------------------
-- 4. Security events: one row per organization that may see the event. Rows without one are for the platform only.
-- --------------------------------------------------------------------------
ALTER TABLE security_events
    ADD COLUMN reason VARCHAR(40),
    ADD COLUMN user_agent VARCHAR(200),
    ADD COLUMN api_key_id BIGINT,
    ADD CONSTRAINT fk_security_events_api_key FOREIGN KEY (org_id, api_key_id)
        REFERENCES api_keys(org_id, record_id) ON DELETE SET NULL (api_key_id);
CREATE INDEX ix_security_events_occurred ON security_events(occurred_at);
ALTER TABLE security_events ENABLE ROW LEVEL SECURITY;
ALTER TABLE security_events FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON security_events
    USING (org_id = current_org_id() OR is_platform_scope()) WITH CHECK (org_id = current_org_id() OR is_platform_scope());
