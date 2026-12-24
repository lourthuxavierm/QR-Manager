-- Two-step verification and sign-in with an outside provider (ADR-0008).
-- People are global, not owned by an organization, so these tables have no org_id. Like users and refresh_tokens they
-- are read only by the sign-in and account services, always for one person or one token hash.
SET search_path = antony_qr, public;

ALTER TABLE organizations ADD COLUMN require_two_step BOOLEAN NOT NULL DEFAULT FALSE;

-- The authenticator app of a person. users.mfa_enabled says whether it is in use.
CREATE TABLE user_authenticators (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    user_id         BIGINT NOT NULL REFERENCES users(record_id) ON DELETE CASCADE,
    secret_protected TEXT,
    last_used_step  BIGINT,
    confirmed_at    TIMESTAMPTZ,
    pending_secret_protected TEXT,
    pending_expires_at TIMESTAMPTZ,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    CONSTRAINT uq_user_authenticators_user UNIQUE (user_id),
    CONSTRAINT ck_user_authenticators_confirmed CHECK ((secret_protected IS NULL) = (confirmed_at IS NULL)),
    CONSTRAINT ck_user_authenticators_pending CHECK ((pending_secret_protected IS NULL) = (pending_expires_at IS NULL))
);

CREATE TABLE user_recovery_codes (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    user_id         BIGINT NOT NULL REFERENCES users(record_id) ON DELETE CASCADE,
    code_hash       TEXT NOT NULL,
    used_at         TIMESTAMPTZ,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    CONSTRAINT uq_user_recovery_codes_hash UNIQUE (user_id, code_hash)
);

CREATE TABLE user_external_logins (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    user_id         BIGINT NOT NULL REFERENCES users(record_id) ON DELETE CASCADE,
    provider        VARCHAR(40) NOT NULL,
    subject         VARCHAR(255) NOT NULL,
    email           VARCHAR(254),
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    CONSTRAINT uq_user_external_logins_subject UNIQUE (provider, subject),
    CONSTRAINT uq_user_external_logins_user UNIQUE (user_id, provider)
);

-- One visit to the provider: started, answered by the provider, then finished once. The browser holds the token in a cookie.
CREATE TABLE external_sign_ins (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    token_hash      TEXT NOT NULL UNIQUE,
    provider        VARCHAR(40) NOT NULL,
    purpose         VARCHAR(20) NOT NULL,
    user_id         BIGINT REFERENCES users(record_id) ON DELETE CASCADE,
    invitation_id   BIGINT REFERENCES organization_invitations(record_id) ON DELETE CASCADE,
    next_path       VARCHAR(500) NOT NULL DEFAULT '/',
    subject         VARCHAR(255),
    email           VARCHAR(254),
    email_verified  BOOLEAN NOT NULL DEFAULT FALSE,
    display_name    VARCHAR(200),
    expires_at      TIMESTAMPTZ NOT NULL,
    used_at         TIMESTAMPTZ,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    CONSTRAINT ck_external_sign_ins_purpose CHECK (purpose IN ('SIGN_IN','LINK')),
    CONSTRAINT ck_external_sign_ins_link_user CHECK (purpose <> 'LINK' OR user_id IS NOT NULL)
);
CREATE INDEX ix_external_sign_ins_expires ON external_sign_ins(expires_at);

-- A correct password (or provider answer) that still needs the second step. Not a session.
CREATE TABLE sign_in_challenges (
    record_id       BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    token_hash      TEXT NOT NULL UNIQUE,
    user_id         BIGINT NOT NULL REFERENCES users(record_id) ON DELETE CASCADE,
    target_organization_id BIGINT NOT NULL REFERENCES organizations(record_id) ON DELETE CASCADE,
    external_sign_in_id BIGINT REFERENCES external_sign_ins(record_id) ON DELETE SET NULL,
    failed_attempts INTEGER NOT NULL DEFAULT 0,
    expires_at      TIMESTAMPTZ NOT NULL,
    used_at         TIMESTAMPTZ,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now()
);
CREATE INDEX ix_sign_in_challenges_user ON sign_in_challenges(user_id);
CREATE INDEX ix_sign_in_challenges_expires ON sign_in_challenges(expires_at);
