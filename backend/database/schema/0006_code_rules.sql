-- Schedules, passwords and visitor rules of dynamic codes. The tables exist since 0001; nothing has written to them before.
SET search_path = antony_qr, public;

-- Kept by the API in the same transaction as the rows they describe. The redirect reads them with the code, so a code
-- without rules needs no extra query, and a protected code stays closed when its settings can't be read.
ALTER TABLE qr_codes
    ADD COLUMN has_schedule      BOOLEAN NOT NULL DEFAULT FALSE,
    ADD COLUMN has_password      BOOLEAN NOT NULL DEFAULT FALSE,
    ADD COLUMN has_visitor_rules BOOLEAN NOT NULL DEFAULT FALSE,
    ADD CONSTRAINT ck_qr_codes_rules_dynamic CHECK (qr_mode = 'DYNAMIC' OR NOT (has_schedule OR has_password OR has_visitor_rules));

-- Where scans go before the start and after the end. NULL shows a page instead.
ALTER TABLE qr_schedules
    ADD COLUMN fallback_url TEXT CONSTRAINT ck_qr_schedules_fallback_url CHECK (fallback_url ~* '^https?://');

-- One window per code and one destination per rule. The redirect looks rows up by these columns.
CREATE UNIQUE INDEX uq_qr_schedules_qr ON qr_schedules(org_id,qr_code_id);
CREATE UNIQUE INDEX uq_qr_rule_destinations_rule ON qr_rule_destinations(org_id,rule_id);

-- One condition of each type per rule.
ALTER TABLE qr_rule_conditions
    ADD CONSTRAINT ck_qr_rule_conditions_type CHECK (condition_type IN ('DEVICE','OPERATING_SYSTEM','COUNTRY','LANGUAGE','WEEKDAY','TIME')),
    ADD CONSTRAINT ck_qr_rule_conditions_operator CHECK (operator IN ('IN','BETWEEN'));
CREATE UNIQUE INDEX uq_qr_rule_conditions_type ON qr_rule_conditions(org_id,rule_id,condition_type);
