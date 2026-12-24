-- Custom short-link domains and white-label branding (ADR-0011).
SET search_path = antony_qr, public;

-- The token is published in the customer's DNS, so it is no secret and the page must be able to show it again.
ALTER TABLE domain_verifications RENAME COLUMN verification_token_hash TO verification_token;
ALTER TABLE domain_verifications
    ADD COLUMN is_default      BOOLEAN NOT NULL DEFAULT FALSE,
    ADD COLUMN retired_at      TIMESTAMPTZ,
    ADD COLUMN last_checked_at TIMESTAMPTZ,
    ADD COLUMN txt_found       BOOLEAN,
    ADD COLUMN cname_found     BOOLEAN,
    ADD COLUMN failing_since   TIMESTAMPTZ,
    ADD COLUMN warned_at       TIMESTAMPTZ,
    ADD COLUMN created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    ADD COLUMN updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    ADD COLUMN updated_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    ADD CONSTRAINT uq_domain_verification_org_record UNIQUE (org_id,record_id),
    ADD CONSTRAINT ck_domain_verification_name CHECK (domain_name = lower(domain_name) AND domain_name LIKE '%.%.%'),
    ADD CONSTRAINT ck_domain_verification_verified CHECK (verification_status <> 'VERIFIED' OR verified_at IS NOT NULL),
    ADD CONSTRAINT ck_domain_verification_default CHECK (NOT is_default OR (verification_status = 'VERIFIED' AND retired_at IS NULL));

-- Many organizations may claim a domain; only one can own it.
CREATE UNIQUE INDEX uq_domain_verified_owner ON domain_verifications(domain_name) WHERE verification_status = 'VERIFIED';
CREATE UNIQUE INDEX uq_domain_default ON domain_verifications(org_id) WHERE is_default;

-- The domain printed inside a dynamic code. NULL is the platform's own short-link domain. It never changes after the code is
-- created, and a domain that a code uses can't be deleted.
ALTER TABLE qr_codes
    ADD COLUMN short_domain_id BIGINT,
    ADD CONSTRAINT fk_qr_codes_short_domain FOREIGN KEY (org_id,short_domain_id)
        REFERENCES domain_verifications(org_id,record_id) ON DELETE RESTRICT,
    ADD CONSTRAINT ck_qr_codes_short_domain CHECK (short_domain_id IS NULL OR qr_mode = 'DYNAMIC');
CREATE INDEX ix_qr_codes_short_domain ON qr_codes(org_id,short_domain_id) WHERE short_domain_id IS NOT NULL;

CREATE TABLE organization_branding (
    record_id    BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id       BIGINT NOT NULL REFERENCES organizations(record_id) ON DELETE CASCADE,
    brand_name   VARCHAR(80) NOT NULL,
    logo         TEXT,
    accent_color CHAR(7) NOT NULL,
    support_url  VARCHAR(2048),
    created_at   TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by   BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    updated_at   TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_by   BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    CONSTRAINT uq_organization_branding_org UNIQUE (org_id),
    CONSTRAINT ck_organization_branding_color CHECK (accent_color ~ '^#[0-9A-F]{6}$'),
    CONSTRAINT ck_organization_branding_logo CHECK (logo IS NULL OR (length(logo) <= 205000 AND logo ~ '^data:image/(png|jpeg|webp);base64,')),
    CONSTRAINT ck_organization_branding_support CHECK (support_url IS NULL OR support_url LIKE 'https://%')
);
ALTER TABLE organization_branding ENABLE ROW LEVEL SECURITY;
ALTER TABLE organization_branding FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON organization_branding
    USING (org_id = current_org_id() OR is_platform_scope()) WITH CHECK (org_id = current_org_id() OR is_platform_scope());
