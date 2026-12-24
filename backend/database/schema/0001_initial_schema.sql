-- Antony QR Manager: initial PostgreSQL 16 schema.
-- Applied by the EF migration InitialSchema (embedded resource). Never edit after it has been applied: add a new
-- migration instead. The migration runs it in one transaction, so it has no BEGIN/COMMIT.
--
-- Tenant model: users are global; organization-owned rows carry org_id; the API filters every query by organization
-- and row-level security repeats the check in the database (app.current_org_id, see section 12).

CREATE SCHEMA IF NOT EXISTS antony_qr;
SET LOCAL search_path TO antony_qr, public;

-- Statuses are uppercase VARCHAR values with a CHECK constraint (Billing360 ADR-001 D3), not PostgreSQL enums.

-- --------------------------------------------------------------------------
-- 2. Identity, organizations, branches and RBAC
-- --------------------------------------------------------------------------
CREATE TABLE users (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    email           VARCHAR(254) NOT NULL,
    normalized_email VARCHAR(254) NOT NULL,
    password_hash   TEXT,
    display_name    VARCHAR(200) NOT NULL,
    phone_e164      VARCHAR(20),
    email_verified  BOOLEAN NOT NULL DEFAULT FALSE,
    phone_verified  BOOLEAN NOT NULL DEFAULT FALSE,
    mfa_enabled     BOOLEAN NOT NULL DEFAULT FALSE,
    record_status   VARCHAR(20) NOT NULL DEFAULT 'ACTIVE'
        CONSTRAINT ck_users_record_status CHECK (record_status IN ('DRAFT','ACTIVE','INACTIVE','BLOCKED','ARCHIVED')),
    is_platform_admin BOOLEAN NOT NULL DEFAULT FALSE,
    failed_login_count INTEGER NOT NULL DEFAULT 0,
    locked_until    TIMESTAMPTZ,
    last_login_at   TIMESTAMPTZ,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT,
    updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_by      BIGINT,
    CONSTRAINT uq_users_normalized_email UNIQUE (normalized_email)
);

CREATE TABLE organizations (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    name            VARCHAR(200) NOT NULL,
    slug            VARCHAR(100) NOT NULL,
    legal_name      VARCHAR(250),
    tax_identifier  VARCHAR(40),
    default_currency CHAR(3) NOT NULL DEFAULT 'INR',
    timezone        VARCHAR(100) NOT NULL DEFAULT 'Asia/Kolkata',
    record_status   VARCHAR(20) NOT NULL DEFAULT 'ACTIVE'
        CONSTRAINT ck_organizations_record_status CHECK (record_status IN ('DRAFT','ACTIVE','INACTIVE','BLOCKED','ARCHIVED')),
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    CONSTRAINT uq_organizations_slug UNIQUE (slug),
    CONSTRAINT ck_organizations_currency CHECK (default_currency ~ '^[A-Z]{3}$')
);

CREATE TABLE organization_users (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL REFERENCES organizations(record_id) ON DELETE RESTRICT,
    user_id         BIGINT NOT NULL REFERENCES users(record_id) ON DELETE RESTRICT,
    is_owner        BOOLEAN NOT NULL DEFAULT FALSE,
    membership_status VARCHAR(20) NOT NULL DEFAULT 'ACTIVE',
    joined_at       TIMESTAMPTZ,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    CONSTRAINT uq_organization_users_org_user UNIQUE (org_id,user_id),
    CONSTRAINT ck_organization_users_status CHECK (membership_status IN ('INVITED','ACTIVE','SUSPENDED','LEFT'))
);

CREATE TABLE branches (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL REFERENCES organizations(record_id) ON DELETE RESTRICT,
    branch_code     VARCHAR(50) NOT NULL,
    branch_name     VARCHAR(200) NOT NULL,
    email           VARCHAR(254),
    phone           VARCHAR(30),
    address_line1   VARCHAR(250),
    address_line2   VARCHAR(250),
    city            VARCHAR(100),
    state           VARCHAR(100),
    postal_code     VARCHAR(20),
    country_code    CHAR(2) NOT NULL DEFAULT 'IN',
    timezone        VARCHAR(100),
    record_status   VARCHAR(20) NOT NULL DEFAULT 'ACTIVE'
        CONSTRAINT ck_branches_record_status CHECK (record_status IN ('DRAFT','ACTIVE','INACTIVE','BLOCKED','ARCHIVED')),
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    CONSTRAINT uq_branches_org_code UNIQUE (org_id,branch_code),
    CONSTRAINT uq_branches_org_record UNIQUE (org_id,record_id)
);

CREATE TABLE permissions (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    permission_code VARCHAR(120) NOT NULL UNIQUE,
    permission_name VARCHAR(160) NOT NULL,
    description     TEXT,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE TABLE roles (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT REFERENCES organizations(record_id) ON DELETE CASCADE,
    role_code       VARCHAR(80) NOT NULL,
    role_name       VARCHAR(120) NOT NULL,
    description     TEXT,
    is_system       BOOLEAN NOT NULL DEFAULT FALSE,
    record_status   VARCHAR(20) NOT NULL DEFAULT 'ACTIVE'
        CONSTRAINT ck_roles_record_status CHECK (record_status IN ('DRAFT','ACTIVE','INACTIVE','BLOCKED','ARCHIVED')),
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    CONSTRAINT uq_roles_org_code UNIQUE (org_id,role_code),
    CONSTRAINT uq_roles_org_record UNIQUE (org_id,record_id)
);

CREATE TABLE role_permissions (
    role_id         BIGINT NOT NULL REFERENCES roles(record_id) ON DELETE CASCADE,
    permission_id   BIGINT NOT NULL REFERENCES permissions(record_id) ON DELETE RESTRICT,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    PRIMARY KEY (role_id,permission_id)
);

CREATE TABLE user_roles (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL,
    user_id         BIGINT NOT NULL,
    role_id         BIGINT NOT NULL,
    branch_id       BIGINT,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    CONSTRAINT fk_user_roles_membership FOREIGN KEY (org_id,user_id)
        REFERENCES organization_users(org_id,user_id) ON DELETE CASCADE,
    CONSTRAINT fk_user_roles_role FOREIGN KEY (org_id,role_id)
        REFERENCES roles(org_id,record_id) ON DELETE CASCADE,
    CONSTRAINT fk_user_roles_branch FOREIGN KEY (org_id,branch_id)
        REFERENCES branches(org_id,record_id) ON DELETE CASCADE
);

CREATE TABLE refresh_tokens (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    user_id         BIGINT NOT NULL REFERENCES users(record_id) ON DELETE CASCADE,
    org_id          BIGINT REFERENCES organizations(record_id) ON DELETE CASCADE,
    token_hash      TEXT NOT NULL UNIQUE,
    expires_at      TIMESTAMPTZ NOT NULL,
    revoked_at      TIMESTAMPTZ,
    replaced_by_id  BIGINT REFERENCES refresh_tokens(record_id) ON DELETE SET NULL,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_ip      VARCHAR(64)
);

CREATE TABLE user_sessions (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    user_id         BIGINT NOT NULL REFERENCES users(record_id) ON DELETE CASCADE,
    session_hash    TEXT NOT NULL UNIQUE,
    user_agent      TEXT,
    ip_address      VARCHAR(64),
    expires_at      TIMESTAMPTZ NOT NULL,
    revoked_at      TIMESTAMPTZ,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now()
);

-- Exactly one owner per organization (ownership is transferred, never shared).
CREATE UNIQUE INDEX uq_organization_users_one_owner ON organization_users(org_id) WHERE is_owner;

CREATE UNIQUE INDEX uq_user_roles_assignment ON user_roles(org_id,user_id,role_id,COALESCE(branch_id,0));

-- The account is created only after the email address is confirmed.
CREATE TABLE signup_requests (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    normalized_email VARCHAR(254) NOT NULL,
    display_name    VARCHAR(200) NOT NULL,
    organization_name VARCHAR(200) NOT NULL,
    token_hash      TEXT NOT NULL UNIQUE,
    expires_at      TIMESTAMPTZ NOT NULL,
    used_at         TIMESTAMPTZ,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now()
);
CREATE INDEX ix_signup_requests_email ON signup_requests(normalized_email);

CREATE TABLE password_reset_tokens (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    user_id         BIGINT NOT NULL REFERENCES users(record_id) ON DELETE CASCADE,
    token_hash      TEXT NOT NULL UNIQUE,
    expires_at      TIMESTAMPTZ NOT NULL,
    used_at         TIMESTAMPTZ,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE TABLE organization_invitations (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL REFERENCES organizations(record_id) ON DELETE CASCADE,
    normalized_email VARCHAR(254) NOT NULL,
    role_id         BIGINT NOT NULL,
    branch_id       BIGINT,
    token_hash      TEXT NOT NULL UNIQUE,
    expires_at      TIMESTAMPTZ NOT NULL,
    accepted_at     TIMESTAMPTZ,
    revoked_at      TIMESTAMPTZ,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    FOREIGN KEY (org_id,role_id) REFERENCES roles(org_id,record_id) ON DELETE CASCADE,
    FOREIGN KEY (org_id,branch_id) REFERENCES branches(org_id,record_id) ON DELETE CASCADE
);
CREATE UNIQUE INDEX uq_organization_invitations_open ON organization_invitations(org_id,normalized_email)
    WHERE accepted_at IS NULL AND revoked_at IS NULL;

-- --------------------------------------------------------------------------
-- 3. QR types, tags, QR records, destinations, designs and assets
-- --------------------------------------------------------------------------
CREATE TABLE qr_code_types (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    type_code       VARCHAR(20) NOT NULL UNIQUE
        CONSTRAINT ck_qr_code_types_type_code CHECK (type_code IN ('URL','TEXT','EMAIL','PHONE','SMS','WIFI','VCARD','SOCIAL','PAYMENT')),
    display_name    VARCHAR(100) NOT NULL,
    is_enabled      BOOLEAN NOT NULL DEFAULT TRUE
);

CREATE TABLE qr_codes (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL REFERENCES organizations(record_id) ON DELETE RESTRICT,
    branch_id       BIGINT,
    created_by_user_id BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    qr_name         VARCHAR(200) NOT NULL,
    short_code      VARCHAR(50),
    qr_type         VARCHAR(20) NOT NULL
        CONSTRAINT ck_qr_codes_qr_type CHECK (qr_type IN ('URL','TEXT','EMAIL','PHONE','SMS','WIFI','VCARD','SOCIAL','PAYMENT')),
    qr_mode         VARCHAR(20) NOT NULL
        CONSTRAINT ck_qr_codes_qr_mode CHECK (qr_mode IN ('STATIC','DYNAMIC')),
    lifecycle_status VARCHAR(20) NOT NULL DEFAULT 'ACTIVE'
        CONSTRAINT ck_qr_codes_lifecycle_status CHECK (lifecycle_status IN ('ACTIVE','PAUSED','ARCHIVED','BLOCKED')),
    encoded_payload JSONB,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    archived_at     TIMESTAMPTZ,
    CONSTRAINT uq_qr_codes_short_code UNIQUE (short_code),
    CONSTRAINT uq_qr_codes_org_record UNIQUE (org_id,record_id),
    CONSTRAINT fk_qr_codes_branch FOREIGN KEY (org_id,branch_id)
        REFERENCES branches(org_id,record_id) ON DELETE RESTRICT,
    CONSTRAINT ck_qr_codes_mode_payload CHECK (
        (qr_mode = 'STATIC' AND encoded_payload IS NOT NULL) OR
        (qr_mode = 'DYNAMIC' AND short_code IS NOT NULL)
    )
);

CREATE TABLE qr_destinations (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL,
    qr_code_id      BIGINT NOT NULL,
    destination_url TEXT NOT NULL,
    version_number  INTEGER NOT NULL,
    is_current      BOOLEAN NOT NULL DEFAULT FALSE,
    effective_from  TIMESTAMPTZ NOT NULL DEFAULT now(),
    effective_to    TIMESTAMPTZ,
    change_reason   VARCHAR(500),
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    CONSTRAINT fk_qr_destinations_qr FOREIGN KEY (org_id,qr_code_id)
        REFERENCES qr_codes(org_id,record_id) ON DELETE RESTRICT,
    CONSTRAINT uq_qr_destinations_version UNIQUE (org_id,qr_code_id,version_number),
    CONSTRAINT uq_qr_destinations_org_record UNIQUE (org_id,record_id),
    CONSTRAINT ck_qr_destinations_version CHECK (version_number > 0),
    CONSTRAINT ck_qr_destinations_dates CHECK (effective_to IS NULL OR effective_to >= effective_from),
    CONSTRAINT ck_qr_destinations_url CHECK (destination_url ~* '^https?://')
);
CREATE UNIQUE INDEX uq_qr_destinations_current ON qr_destinations(org_id,qr_code_id)
    WHERE is_current = TRUE;

CREATE TABLE qr_designs (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL,
    qr_code_id      BIGINT NOT NULL,
    design_name     VARCHAR(160) NOT NULL,
    foreground_color CHAR(7) NOT NULL DEFAULT '#000000',
    background_color CHAR(7) NOT NULL DEFAULT '#FFFFFF',
    eye_color       CHAR(7),
    module_pattern  VARCHAR(50),
    eye_pattern     VARCHAR(50),
    logo_asset_id   BIGINT,
    design_config   JSONB NOT NULL DEFAULT '{}'::jsonb,
    is_current      BOOLEAN NOT NULL DEFAULT TRUE,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    CONSTRAINT fk_qr_designs_qr FOREIGN KEY (org_id,qr_code_id)
        REFERENCES qr_codes(org_id,record_id) ON DELETE CASCADE,
    CONSTRAINT ck_qr_designs_colors CHECK (
        foreground_color ~ '^#[0-9A-Fa-f]{6}$' AND background_color ~ '^#[0-9A-Fa-f]{6}$'
    )
);

CREATE TABLE qr_code_assets (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL,
    qr_code_id      BIGINT NOT NULL,
    asset_type      VARCHAR(30) NOT NULL,
    storage_provider VARCHAR(30) NOT NULL DEFAULT 'AZURE_BLOB',
    blob_key        TEXT NOT NULL,
    original_file_name VARCHAR(255),
    content_type    VARCHAR(120) NOT NULL,
    file_size_bytes BIGINT NOT NULL,
    checksum_sha256 CHAR(64),
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    CONSTRAINT fk_qr_assets_qr FOREIGN KEY (org_id,qr_code_id)
        REFERENCES qr_codes(org_id,record_id) ON DELETE CASCADE,
    CONSTRAINT uq_qr_assets_org_record UNIQUE (org_id,record_id),
    CONSTRAINT ck_qr_assets_size CHECK (file_size_bytes > 0)
);

ALTER TABLE qr_designs ADD CONSTRAINT fk_qr_designs_logo_asset
    FOREIGN KEY (org_id,logo_asset_id) REFERENCES qr_code_assets(org_id,record_id) ON DELETE RESTRICT;

CREATE TABLE qr_tags (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL REFERENCES organizations(record_id) ON DELETE CASCADE,
    tag_name        VARCHAR(80) NOT NULL,
    tag_color       CHAR(7),
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    CONSTRAINT uq_qr_tags_org_name UNIQUE (org_id,tag_name),
    CONSTRAINT uq_qr_tags_org_record UNIQUE (org_id,record_id)
);

CREATE TABLE qr_code_tag_mappings (
    org_id          BIGINT NOT NULL,
    qr_code_id      BIGINT NOT NULL,
    tag_id          BIGINT NOT NULL,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    PRIMARY KEY (org_id,qr_code_id,tag_id),
    FOREIGN KEY (org_id,qr_code_id) REFERENCES qr_codes(org_id,record_id) ON DELETE CASCADE,
    FOREIGN KEY (org_id,tag_id) REFERENCES qr_tags(org_id,record_id) ON DELETE CASCADE
);

-- --------------------------------------------------------------------------
-- 4. Campaigns and campaign membership
-- --------------------------------------------------------------------------
CREATE TABLE campaigns (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL REFERENCES organizations(record_id) ON DELETE RESTRICT,
    branch_id       BIGINT,
    campaign_name   VARCHAR(200) NOT NULL,
    campaign_code   VARCHAR(80),
    description     TEXT,
    starts_at       TIMESTAMPTZ,
    ends_at         TIMESTAMPTZ,
    record_status   VARCHAR(20) NOT NULL DEFAULT 'DRAFT'
        CONSTRAINT ck_campaigns_record_status CHECK (record_status IN ('DRAFT','ACTIVE','INACTIVE','BLOCKED','ARCHIVED')),
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    CONSTRAINT uq_campaigns_org_record UNIQUE (org_id,record_id),
    CONSTRAINT uq_campaigns_org_code UNIQUE (org_id,campaign_code),
    CONSTRAINT fk_campaigns_branch FOREIGN KEY (org_id,branch_id)
        REFERENCES branches(org_id,record_id) ON DELETE RESTRICT,
    CONSTRAINT ck_campaigns_dates CHECK (ends_at IS NULL OR starts_at IS NULL OR ends_at > starts_at)
);

CREATE TABLE campaign_qr_codes (
    org_id          BIGINT NOT NULL,
    campaign_id     BIGINT NOT NULL,
    qr_code_id      BIGINT NOT NULL,
    assigned_at     TIMESTAMPTZ NOT NULL DEFAULT now(),
    assigned_by     BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    PRIMARY KEY (org_id,campaign_id,qr_code_id),
    FOREIGN KEY (org_id,campaign_id) REFERENCES campaigns(org_id,record_id) ON DELETE CASCADE,
    FOREIGN KEY (org_id,qr_code_id) REFERENCES qr_codes(org_id,record_id) ON DELETE CASCADE
);

-- Campaign pointer on QR records is intentionally omitted: campaign membership
-- is many-to-many and is represented by campaign_qr_codes.

-- --------------------------------------------------------------------------
-- 5. Redirect rules and schedules
-- --------------------------------------------------------------------------
CREATE TABLE qr_rules (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL,
    qr_code_id      BIGINT NOT NULL,
    rule_name       VARCHAR(160) NOT NULL,
    priority        INTEGER NOT NULL DEFAULT 100,
    is_enabled      BOOLEAN NOT NULL DEFAULT TRUE,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    CONSTRAINT fk_qr_rules_qr FOREIGN KEY (org_id,qr_code_id)
        REFERENCES qr_codes(org_id,record_id) ON DELETE CASCADE,
    CONSTRAINT uq_qr_rules_org_record UNIQUE (org_id,record_id)
);

CREATE TABLE qr_rule_conditions (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL,
    rule_id         BIGINT NOT NULL,
    condition_type  VARCHAR(40) NOT NULL,
    operator        VARCHAR(30) NOT NULL,
    condition_value JSONB NOT NULL,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    CONSTRAINT fk_qr_rule_conditions_rule FOREIGN KEY (org_id,rule_id)
        REFERENCES qr_rules(org_id,record_id) ON DELETE CASCADE
);

CREATE TABLE qr_rule_destinations (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL,
    rule_id         BIGINT NOT NULL,
    destination_url TEXT NOT NULL,
    is_fallback     BOOLEAN NOT NULL DEFAULT FALSE,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    CONSTRAINT fk_qr_rule_destinations_rule FOREIGN KEY (org_id,rule_id)
        REFERENCES qr_rules(org_id,record_id) ON DELETE CASCADE,
    CONSTRAINT ck_qr_rule_destinations_url CHECK (destination_url ~* '^https?://')
);

CREATE TABLE qr_schedules (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL,
    qr_code_id      BIGINT NOT NULL,
    schedule_name   VARCHAR(160) NOT NULL,
    starts_at       TIMESTAMPTZ NOT NULL,
    ends_at         TIMESTAMPTZ,
    timezone        VARCHAR(100) NOT NULL DEFAULT 'Asia/Kolkata',
    is_enabled      BOOLEAN NOT NULL DEFAULT TRUE,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    CONSTRAINT fk_qr_schedules_qr FOREIGN KEY (org_id,qr_code_id)
        REFERENCES qr_codes(org_id,record_id) ON DELETE CASCADE,
    CONSTRAINT ck_qr_schedules_dates CHECK (ends_at IS NULL OR ends_at > starts_at)
);

CREATE TABLE qr_password_settings (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL,
    qr_code_id      BIGINT NOT NULL,
    password_hash   TEXT NOT NULL,
    hint            VARCHAR(160),
    is_enabled      BOOLEAN NOT NULL DEFAULT TRUE,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    CONSTRAINT fk_qr_password_settings_qr FOREIGN KEY (org_id,qr_code_id)
        REFERENCES qr_codes(org_id,record_id) ON DELETE CASCADE,
    CONSTRAINT uq_qr_password_settings_qr UNIQUE (org_id,qr_code_id)
);

-- --------------------------------------------------------------------------
-- 6. Scan analytics: event facts and rollups
-- --------------------------------------------------------------------------
CREATE TABLE qr_scan_events (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY,
    org_id          BIGINT NOT NULL,
    qr_code_id      BIGINT NOT NULL,
    scanned_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    device_type     VARCHAR(30),
    browser_name    VARCHAR(100),
    operating_system VARCHAR(100),
    country_code    CHAR(2),
    region_code     VARCHAR(100),
    referrer_domain VARCHAR(255),
    user_agent_hash CHAR(64),
    is_bot           BOOLEAN NOT NULL DEFAULT FALSE,
    is_eligible      BOOLEAN NOT NULL DEFAULT TRUE,
    event_source     VARCHAR(30) NOT NULL DEFAULT 'REDIRECT',
    PRIMARY KEY (record_id,scanned_at),
    FOREIGN KEY (org_id,qr_code_id) REFERENCES qr_codes(org_id,record_id) ON DELETE RESTRICT
) PARTITION BY RANGE (scanned_at);

-- Initial partitions; create future monthly partitions via a scheduled job.
CREATE TABLE qr_scan_events_2026_12 PARTITION OF qr_scan_events
    FOR VALUES FROM ('2026-12-01 00:00:00+00') TO ('2027-01-01 00:00:00+00');
CREATE TABLE qr_scan_events_2027_01 PARTITION OF qr_scan_events
    FOR VALUES FROM ('2027-01-01 00:00:00+00') TO ('2027-02-01 00:00:00+00');
CREATE TABLE qr_scan_events_default PARTITION OF qr_scan_events DEFAULT;

CREATE INDEX ix_qr_scan_events_org_qr_time ON qr_scan_events(org_id,qr_code_id,scanned_at DESC);
CREATE INDEX ix_qr_scan_events_org_time ON qr_scan_events(org_id,scanned_at DESC)
    WHERE is_eligible = TRUE;
CREATE INDEX ix_qr_scan_events_qr_time ON qr_scan_events(qr_code_id,scanned_at DESC);

CREATE TABLE qr_scan_daily_aggregates (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL,
    qr_code_id      BIGINT NOT NULL,
    scan_date       DATE NOT NULL,
    total_scans     BIGINT NOT NULL DEFAULT 0,
    eligible_scans  BIGINT NOT NULL DEFAULT 0,
    bot_scans       BIGINT NOT NULL DEFAULT 0,
    updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    FOREIGN KEY (org_id,qr_code_id) REFERENCES qr_codes(org_id,record_id) ON DELETE CASCADE,
    CONSTRAINT uq_qr_scan_daily UNIQUE (org_id,qr_code_id,scan_date),
    CONSTRAINT ck_qr_scan_daily_counts CHECK (
        total_scans >= 0 AND eligible_scans >= 0 AND bot_scans >= 0 AND eligible_scans <= total_scans
    )
);

CREATE TABLE qr_scan_hourly_aggregates (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL,
    qr_code_id      BIGINT NOT NULL,
    hour_start      TIMESTAMPTZ NOT NULL,
    total_scans     BIGINT NOT NULL DEFAULT 0,
    eligible_scans  BIGINT NOT NULL DEFAULT 0,
    updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    FOREIGN KEY (org_id,qr_code_id) REFERENCES qr_codes(org_id,record_id) ON DELETE CASCADE,
    CONSTRAINT uq_qr_scan_hourly UNIQUE (org_id,qr_code_id,hour_start),
    CONSTRAINT ck_qr_scan_hourly_counts CHECK (total_scans >= 0 AND eligible_scans >= 0)
);

-- --------------------------------------------------------------------------
-- 7. Bulk generation
-- --------------------------------------------------------------------------
CREATE TABLE bulk_jobs (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL REFERENCES organizations(record_id) ON DELETE RESTRICT,
    branch_id       BIGINT,
    job_name        VARCHAR(200) NOT NULL,
    status          VARCHAR(20) NOT NULL DEFAULT 'QUEUED'
        CONSTRAINT ck_bulk_jobs_status CHECK (status IN ('QUEUED','RUNNING','COMPLETED','FAILED','CANCELLED')),
    input_blob_key  TEXT,
    output_blob_key TEXT,
    total_items     INTEGER NOT NULL DEFAULT 0,
    processed_items INTEGER NOT NULL DEFAULT 0,
    failed_items    INTEGER NOT NULL DEFAULT 0,
    error_summary   TEXT,
    started_at      TIMESTAMPTZ,
    completed_at    TIMESTAMPTZ,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    FOREIGN KEY (org_id,branch_id) REFERENCES branches(org_id,record_id) ON DELETE RESTRICT,
    CONSTRAINT uq_bulk_jobs_org_record UNIQUE (org_id,record_id),
    CONSTRAINT ck_bulk_jobs_counts CHECK (
        total_items >= 0 AND processed_items >= 0 AND failed_items >= 0
    )
);

CREATE TABLE bulk_job_items (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL,
    bulk_job_id     BIGINT NOT NULL,
    row_number      INTEGER NOT NULL,
    input_data      JSONB NOT NULL,
    generated_qr_id BIGINT,
    item_status     VARCHAR(20) NOT NULL DEFAULT 'PENDING',
    error_message   TEXT,
    processed_at    TIMESTAMPTZ,
    FOREIGN KEY (org_id,bulk_job_id) REFERENCES bulk_jobs(org_id,record_id) ON DELETE CASCADE,
    FOREIGN KEY (org_id,generated_qr_id) REFERENCES qr_codes(org_id,record_id) ON DELETE RESTRICT,
    CONSTRAINT uq_bulk_job_items_row UNIQUE (org_id,bulk_job_id,row_number),
    CONSTRAINT ck_bulk_job_items_status CHECK (item_status IN ('PENDING','SUCCESS','FAILED','SKIPPED'))
);

-- --------------------------------------------------------------------------
-- 8. Plans, entitlements, subscriptions, invoices and payments
-- --------------------------------------------------------------------------
CREATE TABLE subscription_plans (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    plan_code       VARCHAR(50) NOT NULL UNIQUE,
    plan_name       VARCHAR(120) NOT NULL,
    description     TEXT,
    monthly_price   NUMERIC(18,2) NOT NULL DEFAULT 0,
    annual_price    NUMERIC(18,2) NOT NULL DEFAULT 0,
    currency_code   CHAR(3) NOT NULL DEFAULT 'INR',
    is_public       BOOLEAN NOT NULL DEFAULT TRUE,
    record_status   VARCHAR(20) NOT NULL DEFAULT 'ACTIVE'
        CONSTRAINT ck_subscription_plans_record_status CHECK (record_status IN ('DRAFT','ACTIVE','INACTIVE','BLOCKED','ARCHIVED')),
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    CONSTRAINT ck_subscription_plans_prices CHECK (monthly_price >= 0 AND annual_price >= 0)
);

CREATE TABLE plan_entitlements (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    plan_id         BIGINT NOT NULL REFERENCES subscription_plans(record_id) ON DELETE CASCADE,
    feature_code    VARCHAR(100) NOT NULL,
    limit_value     BIGINT,
    is_enabled      BOOLEAN NOT NULL DEFAULT TRUE,
    configuration   JSONB NOT NULL DEFAULT '{}'::jsonb,
    CONSTRAINT uq_plan_entitlements_feature UNIQUE (plan_id,feature_code),
    CONSTRAINT ck_plan_entitlements_limit CHECK (limit_value IS NULL OR limit_value >= 0)
);

CREATE TABLE subscriptions (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL REFERENCES organizations(record_id) ON DELETE RESTRICT,
    plan_id         BIGINT NOT NULL REFERENCES subscription_plans(record_id) ON DELETE RESTRICT,
    status          VARCHAR(20) NOT NULL DEFAULT 'TRIALING'
        CONSTRAINT ck_subscriptions_status CHECK (status IN ('TRIALING','ACTIVE','PAST_DUE','CANCELLED','EXPIRED','PAUSED')),
    billing_cycle   VARCHAR(20) NOT NULL DEFAULT 'MONTHLY',
    starts_at       TIMESTAMPTZ NOT NULL DEFAULT now(),
    current_period_start TIMESTAMPTZ,
    current_period_end TIMESTAMPTZ,
    trial_ends_at   TIMESTAMPTZ,
    cancelled_at    TIMESTAMPTZ,
    gateway_customer_ref TEXT,
    gateway_subscription_ref TEXT,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    CONSTRAINT uq_subscriptions_org_record UNIQUE (org_id,record_id),
    CONSTRAINT ck_subscriptions_cycle CHECK (billing_cycle IN ('MONTHLY','YEARLY')),
    CONSTRAINT ck_subscriptions_period CHECK (
        current_period_end IS NULL OR current_period_start IS NULL OR current_period_end > current_period_start
    )
);
CREATE UNIQUE INDEX uq_subscriptions_one_live_per_org ON subscriptions(org_id)
    WHERE status IN ('TRIALING','ACTIVE','PAST_DUE','PAUSED');

CREATE TABLE invoices (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL REFERENCES organizations(record_id) ON DELETE RESTRICT,
    subscription_id BIGINT,
    invoice_number  VARCHAR(60) NOT NULL,
    invoice_date    DATE NOT NULL DEFAULT CURRENT_DATE,
    due_date        DATE,
    plan_id         BIGINT REFERENCES subscription_plans(record_id) ON DELETE RESTRICT,
    billing_cycle   VARCHAR(20),
    currency_code   CHAR(3) NOT NULL DEFAULT 'INR',
    subtotal        NUMERIC(18,2) NOT NULL DEFAULT 0,
    tax_amount      NUMERIC(18,2) NOT NULL DEFAULT 0,
    total_amount    NUMERIC(18,2) NOT NULL DEFAULT 0,
    invoice_status  VARCHAR(20) NOT NULL DEFAULT 'DRAFT',
    external_invoice_url TEXT,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    FOREIGN KEY (org_id,subscription_id) REFERENCES subscriptions(org_id,record_id) ON DELETE RESTRICT,
    CONSTRAINT uq_invoices_org_number UNIQUE (org_id,invoice_number),
    CONSTRAINT uq_invoices_org_record UNIQUE (org_id,record_id),
    CONSTRAINT ck_invoices_amounts CHECK (subtotal >= 0 AND tax_amount >= 0 AND total_amount >= 0),
    CONSTRAINT ck_invoices_status CHECK (invoice_status IN ('DRAFT','ISSUED','PAID','VOID','OVERDUE'))
);

CREATE TABLE invoice_line_items (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL,
    invoice_id      BIGINT NOT NULL,
    description     VARCHAR(500) NOT NULL,
    quantity        NUMERIC(18,4) NOT NULL DEFAULT 1,
    unit_price      NUMERIC(18,4) NOT NULL DEFAULT 0,
    tax_rate        NUMERIC(7,4) NOT NULL DEFAULT 0,
    line_total      NUMERIC(18,2) NOT NULL DEFAULT 0,
    FOREIGN KEY (org_id,invoice_id) REFERENCES invoices(org_id,record_id) ON DELETE CASCADE,
    CONSTRAINT ck_invoice_line_values CHECK (quantity > 0 AND unit_price >= 0 AND tax_rate >= 0 AND line_total >= 0)
);

CREATE TABLE payment_transactions (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL REFERENCES organizations(record_id) ON DELETE RESTRICT,
    invoice_id      BIGINT,
    gateway_name    VARCHAR(60) NOT NULL,
    gateway_order_ref TEXT,
    gateway_payment_ref TEXT,
    idempotency_key VARCHAR(120),
    amount          NUMERIC(18,2) NOT NULL,
    currency_code   CHAR(3) NOT NULL DEFAULT 'INR',
    status          VARCHAR(20) NOT NULL DEFAULT 'PENDING'
        CONSTRAINT ck_payment_transactions_status CHECK (status IN ('PENDING','AUTHORIZED','SUCCEEDED','FAILED','REFUNDED','PARTIALLY_REFUNDED')),
    gateway_response JSONB,
    paid_at         TIMESTAMPTZ,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    FOREIGN KEY (org_id,invoice_id) REFERENCES invoices(org_id,record_id) ON DELETE RESTRICT,
    CONSTRAINT uq_payment_idempotency UNIQUE (org_id,idempotency_key),
    CONSTRAINT ck_payment_amount CHECK (amount > 0)
);

CREATE TABLE usage_records (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL REFERENCES organizations(record_id) ON DELETE RESTRICT,
    subscription_id BIGINT,
    feature_code    VARCHAR(100) NOT NULL,
    quantity        BIGINT NOT NULL,
    usage_period_start TIMESTAMPTZ NOT NULL,
    usage_period_end TIMESTAMPTZ NOT NULL,
    recorded_at     TIMESTAMPTZ NOT NULL DEFAULT now(),
    FOREIGN KEY (org_id,subscription_id) REFERENCES subscriptions(org_id,record_id) ON DELETE RESTRICT,
    CONSTRAINT ck_usage_records_values CHECK (quantity >= 0 AND usage_period_end > usage_period_start)
);

-- --------------------------------------------------------------------------
-- 9. API keys and webhooks
-- --------------------------------------------------------------------------
CREATE TABLE api_keys (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL REFERENCES organizations(record_id) ON DELETE CASCADE,
    key_name        VARCHAR(120) NOT NULL,
    key_prefix      VARCHAR(16) NOT NULL,
    secret_hash     TEXT NOT NULL,
    expires_at      TIMESTAMPTZ,
    last_used_at    TIMESTAMPTZ,
    revoked_at      TIMESTAMPTZ,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    CONSTRAINT uq_api_keys_prefix UNIQUE (key_prefix),
    CONSTRAINT uq_api_keys_org_record UNIQUE (org_id,record_id)
);

CREATE TABLE api_key_scopes (
    api_key_id      BIGINT NOT NULL REFERENCES api_keys(record_id) ON DELETE CASCADE,
    scope_code      VARCHAR(100) NOT NULL,
    PRIMARY KEY (api_key_id,scope_code)
);

CREATE TABLE api_usage_logs (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL,
    api_key_id      BIGINT,
    endpoint        VARCHAR(300) NOT NULL,
    http_method     VARCHAR(10) NOT NULL,
    response_status INTEGER,
    request_id      VARCHAR(100),
    duration_ms     INTEGER,
    occurred_at     TIMESTAMPTZ NOT NULL DEFAULT now(),
    FOREIGN KEY (org_id,api_key_id) REFERENCES api_keys(org_id,record_id) ON DELETE RESTRICT,
    CONSTRAINT ck_api_usage_duration CHECK (duration_ms IS NULL OR duration_ms >= 0)
);

CREATE TABLE webhook_endpoints (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL REFERENCES organizations(record_id) ON DELETE CASCADE,
    endpoint_url    TEXT NOT NULL,
    secret_hash     TEXT NOT NULL,
    subscribed_events TEXT[] NOT NULL DEFAULT '{}',
    is_enabled      BOOLEAN NOT NULL DEFAULT TRUE,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    CONSTRAINT uq_webhook_endpoints_org_record UNIQUE (org_id,record_id),
    CONSTRAINT ck_webhook_endpoint_url CHECK (endpoint_url ~* '^https://')
);

CREATE TABLE webhook_deliveries (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL,
    webhook_endpoint_id BIGINT NOT NULL,
    event_id        VARCHAR(120) NOT NULL,
    payload         JSONB NOT NULL,
    response_status INTEGER,
    response_body   TEXT,
    attempt_number  INTEGER NOT NULL DEFAULT 1,
    next_attempt_at TIMESTAMPTZ,
    delivered_at    TIMESTAMPTZ,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    FOREIGN KEY (org_id,webhook_endpoint_id)
        REFERENCES webhook_endpoints(org_id,record_id) ON DELETE CASCADE,
    CONSTRAINT ck_webhook_attempt CHECK (attempt_number > 0)
);

-- --------------------------------------------------------------------------
-- 10. Templates, notifications and administrative/security audit
-- --------------------------------------------------------------------------
CREATE TABLE qr_templates (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT REFERENCES organizations(record_id) ON DELETE CASCADE,
    template_name   VARCHAR(160) NOT NULL,
    description     TEXT,
    design_config   JSONB NOT NULL DEFAULT '{}'::jsonb,
    preview_blob_key TEXT,
    is_public       BOOLEAN NOT NULL DEFAULT FALSE,
    record_status   VARCHAR(20) NOT NULL DEFAULT 'ACTIVE'
        CONSTRAINT ck_qr_templates_record_status CHECK (record_status IN ('DRAFT','ACTIVE','INACTIVE','BLOCKED','ARCHIVED')),
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL
);

CREATE TABLE notification_templates (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT REFERENCES organizations(record_id) ON DELETE CASCADE,
    template_code   VARCHAR(100) NOT NULL,
    channel         VARCHAR(20) NOT NULL,
    subject_template VARCHAR(300),
    body_template   TEXT NOT NULL,
    is_enabled      BOOLEAN NOT NULL DEFAULT TRUE,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    CONSTRAINT ck_notification_template_channel CHECK (channel IN ('EMAIL','SMS','WHATSAPP','IN_APP'))
);

CREATE TABLE user_notifications (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT REFERENCES organizations(record_id) ON DELETE CASCADE,
    user_id         BIGINT NOT NULL REFERENCES users(record_id) ON DELETE CASCADE,
    title           VARCHAR(200) NOT NULL,
    message         TEXT NOT NULL,
    notification_type VARCHAR(50),
    status          VARCHAR(20) NOT NULL DEFAULT 'QUEUED'
        CONSTRAINT ck_user_notifications_status CHECK (status IN ('QUEUED','SENT','DELIVERED','FAILED','READ')),
    read_at         TIMESTAMPTZ,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE TABLE notification_logs (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT REFERENCES organizations(record_id) ON DELETE CASCADE,
    template_id     BIGINT REFERENCES notification_templates(record_id) ON DELETE SET NULL,
    channel         VARCHAR(20) NOT NULL,
    recipient       VARCHAR(254) NOT NULL,
    status          VARCHAR(20) NOT NULL DEFAULT 'QUEUED'
        CONSTRAINT ck_notification_logs_status CHECK (status IN ('QUEUED','SENT','DELIVERED','FAILED','READ')),
    provider_message_ref TEXT,
    error_message   TEXT,
    sent_at         TIMESTAMPTZ,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE TABLE audit_logs (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT REFERENCES organizations(record_id) ON DELETE SET NULL,
    actor_user_id   BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    branch_id       BIGINT,
    action_code     VARCHAR(120) NOT NULL,
    entity_type     VARCHAR(120) NOT NULL,
    entity_record_id BIGINT,
    old_values      JSONB,
    new_values      JSONB,
    request_id      VARCHAR(100),
    ip_address      VARCHAR(64),
    user_agent      TEXT,
    occurred_at     TIMESTAMPTZ NOT NULL DEFAULT now(),
    FOREIGN KEY (org_id,branch_id) REFERENCES branches(org_id,record_id) ON DELETE SET NULL (branch_id)
);

CREATE TABLE security_events (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT REFERENCES organizations(record_id) ON DELETE SET NULL,
    user_id         BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    event_type      VARCHAR(100) NOT NULL,
    severity        VARCHAR(20) NOT NULL DEFAULT 'INFO',
    details         JSONB NOT NULL DEFAULT '{}'::jsonb,
    ip_address      VARCHAR(64),
    occurred_at     TIMESTAMPTZ NOT NULL DEFAULT now(),
    CONSTRAINT ck_security_event_severity CHECK (severity IN ('INFO','LOW','MEDIUM','HIGH','CRITICAL'))
);

CREATE TABLE abuse_reports (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    qr_code_id      BIGINT REFERENCES qr_codes(record_id) ON DELETE SET NULL,
    reported_url    TEXT,
    reporter_email  VARCHAR(254),
    report_reason   VARCHAR(100) NOT NULL,
    report_details  TEXT,
    review_status   VARCHAR(20) NOT NULL DEFAULT 'OPEN',
    reviewed_by     BIGINT REFERENCES users(record_id) ON DELETE SET NULL,
    reviewed_at     TIMESTAMPTZ,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    CONSTRAINT ck_abuse_report_status CHECK (review_status IN ('OPEN','UNDER_REVIEW','ACTIONED','REJECTED','CLOSED'))
);

CREATE TABLE blocked_domains (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    domain_name     VARCHAR(253) NOT NULL UNIQUE,
    reason          TEXT,
    is_active       BOOLEAN NOT NULL DEFAULT TRUE,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by      BIGINT REFERENCES users(record_id) ON DELETE SET NULL
);

CREATE TABLE domain_verifications (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    org_id          BIGINT NOT NULL REFERENCES organizations(record_id) ON DELETE CASCADE,
    domain_name     VARCHAR(253) NOT NULL,
    verification_token_hash TEXT NOT NULL,
    verification_status VARCHAR(20) NOT NULL DEFAULT 'PENDING',
    verified_at     TIMESTAMPTZ,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    CONSTRAINT uq_domain_verification_org_domain UNIQUE (org_id,domain_name),
    CONSTRAINT ck_domain_verification_status CHECK (verification_status IN ('PENDING','VERIFIED','FAILED','REVOKED'))
);

-- --------------------------------------------------------------------------
-- 11. Indexes for common application access patterns
-- --------------------------------------------------------------------------
CREATE INDEX ix_organization_users_user ON organization_users(user_id);
CREATE INDEX ix_branches_org_status ON branches(org_id,record_status);
CREATE INDEX ix_user_roles_user_org ON user_roles(user_id,org_id);
CREATE INDEX ix_qr_codes_org_created ON qr_codes(org_id,created_at DESC);
CREATE INDEX ix_qr_codes_org_branch ON qr_codes(org_id,branch_id);
CREATE INDEX ix_qr_codes_org_status ON qr_codes(org_id,lifecycle_status);
CREATE INDEX ix_qr_destinations_qr_history ON qr_destinations(org_id,qr_code_id,version_number DESC);
CREATE INDEX ix_campaigns_org_status ON campaigns(org_id,record_status);
CREATE INDEX ix_qr_rules_qr_priority ON qr_rules(org_id,qr_code_id,priority);
CREATE INDEX ix_bulk_jobs_org_created ON bulk_jobs(org_id,created_at DESC);
CREATE INDEX ix_subscriptions_org_status ON subscriptions(org_id,status);
CREATE INDEX ix_invoices_org_date ON invoices(org_id,invoice_date DESC);
CREATE INDEX ix_payments_org_created ON payment_transactions(org_id,created_at DESC);
CREATE INDEX ix_api_usage_org_time ON api_usage_logs(org_id,occurred_at DESC);
CREATE INDEX ix_webhook_deliveries_pending ON webhook_deliveries(next_attempt_at)
    WHERE delivered_at IS NULL;
CREATE INDEX ix_audit_logs_org_time ON audit_logs(org_id,occurred_at DESC);
CREATE INDEX ix_security_events_org_time ON security_events(org_id,occurred_at DESC);
CREATE INDEX ix_user_notifications_user_unread ON user_notifications(user_id,created_at DESC)
    WHERE read_at IS NULL;

-- --------------------------------------------------------------------------
-- 12. Tenant Row-Level Security (RLS)
-- --------------------------------------------------------------------------
-- The API sets app.current_org_id every time it opens a connection (TenantConnectionInterceptor). Missing/invalid context returns no tenant rows.
-- Do not trust org_id supplied by the browser/request body.
CREATE OR REPLACE FUNCTION current_org_id()
RETURNS BIGINT
LANGUAGE SQL
STABLE
AS $$
    SELECT NULLIF(current_setting('app.current_org_id', true), '')::BIGINT
$$;

-- Set only by trusted server code (sign-in, redirect lookup, background jobs, platform administration),
-- never from request input. See ITenantScope.EnterPlatform in the API.
CREATE OR REPLACE FUNCTION is_platform_scope()
RETURNS BOOLEAN
LANGUAGE SQL
STABLE
AS $$
    SELECT COALESCE(current_setting('app.platform_scope', true), '') = 'on'
$$;

DO $$
DECLARE
    t TEXT;
BEGIN
    FOREACH t IN ARRAY ARRAY[
        'organization_users','organization_invitations','branches','user_roles','qr_codes','qr_destinations',
        'qr_scan_events','qr_designs','qr_code_assets','qr_tags','qr_code_tag_mappings','campaigns',
        'campaign_qr_codes','qr_rules','qr_rule_conditions','qr_rule_destinations',
        'qr_schedules','qr_password_settings','qr_scan_daily_aggregates',
        'qr_scan_hourly_aggregates','bulk_jobs','bulk_job_items','subscriptions',
        'invoices','invoice_line_items','payment_transactions','usage_records',
        'api_keys','api_usage_logs','webhook_endpoints','webhook_deliveries',
        'user_notifications','audit_logs','domain_verifications'
    ]
    LOOP
        EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
        EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY', t);
        EXECUTE format(
            'CREATE POLICY tenant_isolation ON %I USING (org_id = current_org_id() OR is_platform_scope()) WITH CHECK (org_id = current_org_id() OR is_platform_scope())',
            t
        );
    END LOOP;

    -- Platform rows (org_id NULL) are readable by every tenant; a tenant may write only its own rows.
    FOREACH t IN ARRAY ARRAY['roles','qr_templates','notification_templates']
    LOOP
        EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
        EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY', t);
        EXECUTE format(
            'CREATE POLICY tenant_isolation ON %I USING (org_id IS NULL OR org_id = current_org_id() OR is_platform_scope()) WITH CHECK (org_id = current_org_id() OR is_platform_scope())',
            t
        );
    END LOOP;
END $$;

-- Scan partitions: called daily by the maintenance worker for the current and the next months.
-- SECURITY DEFINER because the application role does not own the table.
CREATE OR REPLACE FUNCTION ensure_scan_partitions(months_ahead INTEGER)
RETURNS INTEGER
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = antony_qr, pg_temp
AS $$
DECLARE
    m DATE;
    part TEXT;
    created INTEGER := 0;
BEGIN
    FOR i IN 0..LEAST(GREATEST(months_ahead, 0), 24) LOOP
        m := (date_trunc('month', now() AT TIME ZONE 'UTC') + make_interval(months => i))::DATE;
        part := 'qr_scan_events_' || to_char(m, 'YYYY_MM');
        IF to_regclass('antony_qr.' || part) IS NULL THEN
            EXECUTE format('CREATE TABLE %I PARTITION OF qr_scan_events FOR VALUES FROM (%L) TO (%L)',
                part, m::TEXT || ' 00:00:00+00', (m + INTERVAL '1 month')::DATE::TEXT || ' 00:00:00+00');
            created := created + 1;
        END IF;
    END LOOP;
    RETURN created;
END $$;

-- Global reference tables (users, permissions, plan catalogue, QR types,
-- blocked domains) intentionally have no tenant RLS policy.
-- Platform-wide admin access should use a separate, explicitly controlled DB role.
-- The table owner/superuser can bypass RLS unless FORCE RLS applies; production
-- app role must not own these tables and must not have BYPASSRLS.

-- --------------------------------------------------------------------------
-- 13. Reference seed data (DML)
-- --------------------------------------------------------------------------
INSERT INTO qr_code_types(type_code,display_name) VALUES
 ('URL','Website URL'),
 ('TEXT','Plain text'),
 ('EMAIL','Email'),
 ('PHONE','Telephone'),
 ('SMS','SMS'),
 ('WIFI','Wi-Fi'),
 ('VCARD','Contact card'),
 ('SOCIAL','Social or business link'),
 ('PAYMENT','Payment')
ON CONFLICT (type_code) DO NOTHING;

INSERT INTO permissions(permission_code,permission_name,description) VALUES
 ('qr.view','View QR codes','View QR records in permitted organization/branch scope'),
 ('qr.create','Create QR codes','Create static and dynamic QR codes'),
 ('qr.update','Update QR codes','Update QR metadata and dynamic destinations'),
 ('qr.archive','Archive QR codes','Archive QR records'),
 ('analytics.view','View analytics','View eligible scan analytics'),
 ('campaign.manage','Manage campaigns','Create and manage campaigns'),
 ('users.manage','Manage users','Invite and manage organization users'),
 ('roles.manage','Manage roles','Manage organization roles and grants'),
 ('billing.view','View billing','View subscription and invoice information'),
 ('billing.manage','Manage billing','Manage subscriptions and payment workflows'),
 ('api.manage','Manage API keys','Create, rotate and revoke API keys'),
 ('audit.view','View audit logs','View organization audit history'),
 ('organization.view','View organization','View organization profile and settings'),
 ('organization.manage','Manage organization','Change organization profile and settings'),
 ('branches.view','View branches','View branches'),
 ('branches.manage','Manage branches','Create and change branches'),
 ('users.view','View users','View organization users'),
 ('campaign.view','View campaigns','View campaigns'),
 ('template.view','View templates','View design templates'),
 ('template.manage','Manage templates','Create and change design templates'),
 ('bulk.manage','Bulk generation','Validate and run bulk QR generation')
ON CONFLICT (permission_code) DO NOTHING;

INSERT INTO subscription_plans
    (plan_code,plan_name,description,monthly_price,annual_price,currency_code)
VALUES
 ('FREE','Free','Static QR generation and basic design tools',0,0,'INR'),
 ('STARTER','Starter','Entry-level dynamic QR management',199,1990,'INR'),
 ('BUSINESS','Business','SMB QR management, campaigns and analytics',499,4990,'INR'),
 ('PROFESSIONAL','Professional','Bulk generation, teams and API access',999,9990,'INR'),
 ('ENTERPRISE','Enterprise','Custom enterprise controls and integrations',0,0,'INR')
ON CONFLICT (plan_code) DO NOTHING;

-- Illustrative entitlements; validate limits and pricing before launch.
INSERT INTO plan_entitlements(plan_id,feature_code,limit_value,is_enabled)
SELECT p.record_id, v.feature_code, v.limit_value, v.is_enabled
FROM subscription_plans p
JOIN (VALUES
 ('FREE','static_qr_limit',NULL::BIGINT,TRUE),
 ('FREE','dynamic_qr_limit',0::BIGINT,FALSE),
 ('STARTER','analytics',NULL::BIGINT,TRUE),
 ('BUSINESS','analytics',NULL::BIGINT,TRUE),
 ('PROFESSIONAL','analytics',NULL::BIGINT,TRUE),
 ('ENTERPRISE','analytics',NULL::BIGINT,TRUE),
 ('BUSINESS','campaigns',NULL::BIGINT,TRUE),
 ('PROFESSIONAL','campaigns',NULL::BIGINT,TRUE),
 ('ENTERPRISE','campaigns',NULL::BIGINT,TRUE),
 ('BUSINESS','branches',NULL::BIGINT,TRUE),
 ('PROFESSIONAL','branches',NULL::BIGINT,TRUE),
 ('ENTERPRISE','branches',NULL::BIGINT,TRUE),
 ('PROFESSIONAL','team_members',NULL::BIGINT,TRUE),
 ('ENTERPRISE','team_members',NULL::BIGINT,TRUE),
 ('PROFESSIONAL','bulk_generation',NULL::BIGINT,TRUE),
 ('ENTERPRISE','bulk_generation',NULL::BIGINT,TRUE),
 ('ENTERPRISE','api_access',NULL::BIGINT,TRUE),
 ('STARTER','dynamic_qr_limit',10::BIGINT,TRUE),
 ('STARTER','monthly_scan_limit',1000::BIGINT,TRUE),
 ('BUSINESS','dynamic_qr_limit',100::BIGINT,TRUE),
 ('BUSINESS','monthly_scan_limit',25000::BIGINT,TRUE),
 ('PROFESSIONAL','dynamic_qr_limit',1000::BIGINT,TRUE),
 ('PROFESSIONAL','api_access',NULL::BIGINT,TRUE),
 ('ENTERPRISE','dynamic_qr_limit',NULL::BIGINT,TRUE),
 ('ENTERPRISE','custom_domain',NULL::BIGINT,TRUE)
) AS v(plan_code,feature_code,limit_value,is_enabled)
ON p.plan_code = v.plan_code
ON CONFLICT (plan_id,feature_code) DO NOTHING;
