-- Plans that the platform team assigns at an agreed price until an agreed day.
SET search_path = antony_qr, public;

ALTER TABLE subscriptions
    DROP CONSTRAINT ck_subscriptions_cycle,
    ADD CONSTRAINT ck_subscriptions_cycle CHECK (billing_cycle IN ('MONTHLY','YEARLY','CUSTOM')),
    ADD CONSTRAINT ck_subscriptions_custom_end CHECK (billing_cycle <> 'CUSTOM' OR current_period_end IS NOT NULL);

ALTER TABLE invoices
    ADD COLUMN access_from  TIMESTAMPTZ,
    ADD COLUMN access_until TIMESTAMPTZ,
    ADD CONSTRAINT ck_invoices_cycle CHECK (billing_cycle IN ('MONTHLY','YEARLY','CUSTOM')),
    ADD CONSTRAINT ck_invoices_agreed_period CHECK ((billing_cycle IS NOT DISTINCT FROM 'CUSTOM') = (access_until IS NOT NULL)),
    ADD CONSTRAINT ck_invoices_access CHECK (access_from IS NULL OR access_from < access_until);
