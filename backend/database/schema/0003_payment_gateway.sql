-- Online payments: refunds, payments that need a review, and gateway events that were already handled.
SET search_path = antony_qr, public;

ALTER TABLE payment_transactions
    ADD COLUMN refunded_amount NUMERIC(18,2) NOT NULL DEFAULT 0,
    ADD COLUMN review_reason   VARCHAR(30),
    ADD COLUMN reviewed_at     TIMESTAMPTZ,
    ADD CONSTRAINT ck_payment_refunded CHECK (refunded_amount >= 0 AND refunded_amount <= amount),
    ADD CONSTRAINT ck_payment_review_reason CHECK (review_reason IN ('INVOICE_PAID','INVOICE_VOID','AMOUNT_MISMATCH')),
    ADD CONSTRAINT ck_payment_reviewed CHECK (reviewed_at IS NULL OR review_reason IS NOT NULL);

-- One row per gateway order and one per gateway payment. References typed by hand may repeat: one transfer can pay two invoices.
CREATE UNIQUE INDEX uq_payments_gateway_order ON payment_transactions(gateway_name,gateway_order_ref)
    WHERE gateway_order_ref IS NOT NULL;
CREATE UNIQUE INDEX uq_payments_gateway_payment ON payment_transactions(gateway_name,gateway_payment_ref)
    WHERE gateway_payment_ref IS NOT NULL AND gateway_name <> 'MANUAL';
CREATE INDEX ix_payments_org_invoice ON payment_transactions(org_id,invoice_id);
CREATE INDEX ix_payments_in_review ON payment_transactions(record_id)
    WHERE review_reason IS NOT NULL AND reviewed_at IS NULL;

CREATE TABLE payment_gateway_events (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    gateway_name    VARCHAR(60) NOT NULL,
    event_ref       VARCHAR(100) NOT NULL,
    event_type      VARCHAR(60) NOT NULL,
    received_at     TIMESTAMPTZ NOT NULL DEFAULT now(),
    CONSTRAINT uq_payment_gateway_events UNIQUE (gateway_name,event_ref)
);
-- No org_id: events belong to the platform, and no tenant may read or write them.
ALTER TABLE payment_gateway_events ENABLE ROW LEVEL SECURITY;
ALTER TABLE payment_gateway_events FORCE ROW LEVEL SECURITY;
CREATE POLICY platform_only ON payment_gateway_events USING (is_platform_scope()) WITH CHECK (is_platform_scope());
