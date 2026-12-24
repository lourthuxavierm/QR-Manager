-- Permissions and plan features for code rules, webhooks, custom domains, white-label and the extended audit log.
-- Which plan includes what is a pricing decision: check it before launch.
SET search_path = antony_qr, public;

INSERT INTO permissions(permission_code,permission_name,description) VALUES
 ('webhooks.manage','Manage webhooks','Create webhooks and see their deliveries'),
 ('branding.manage','Manage domains and branding','Connect custom domains and change the branding of public pages')
ON CONFLICT (permission_code) DO NOTHING;

INSERT INTO plan_entitlements(plan_id,feature_code,limit_value,is_enabled)
SELECT p.record_id, v.feature_code, NULL, TRUE
FROM subscription_plans p
JOIN (VALUES
 ('BUSINESS','code_rules'),('PROFESSIONAL','code_rules'),('ENTERPRISE','code_rules'),
 ('PROFESSIONAL','webhooks'),('ENTERPRISE','webhooks'),
 ('ENTERPRISE','custom_domain'),('ENTERPRISE','white_label'),('ENTERPRISE','advanced_audit')
) AS v(plan_code,feature_code) ON v.plan_code = p.plan_code
ON CONFLICT (plan_id,feature_code) DO NOTHING;
