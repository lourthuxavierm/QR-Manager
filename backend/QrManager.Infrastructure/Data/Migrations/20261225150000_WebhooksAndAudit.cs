using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace QrManager.Infrastructure.Data.Migrations;

/// <summary>Runs <c>0008_webhooks_and_audit.sql</c>: webhook deliveries, the source of audit rows and security events.</summary>
[DbContext(typeof(QrManagerDbContext))]
[Migration("20261225150000_WebhooksAndAudit")]
public sealed class WebhooksAndAudit : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(SchemaScript.Read("0008_webhooks_and_audit.sql"));

    /// <summary>Removes every webhook: the encrypted secrets can't be turned back into the old hashes.</summary>
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        SET search_path = antony_qr, public;
        DROP POLICY tenant_isolation ON security_events;
        ALTER TABLE security_events NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE security_events DISABLE ROW LEVEL SECURITY;
        DROP INDEX ix_security_events_occurred;
        ALTER TABLE security_events DROP COLUMN reason, DROP COLUMN user_agent, DROP COLUMN api_key_id;
        DROP INDEX ix_audit_logs_org_actor;
        DROP INDEX ix_audit_logs_org_entity;
        ALTER TABLE audit_logs DROP CONSTRAINT ck_audit_logs_address, DROP COLUMN actor_type, DROP COLUMN actor_api_key_id;
        DELETE FROM webhook_endpoints;
        DROP INDEX ix_webhook_deliveries_due;
        DROP INDEX ix_webhook_deliveries_endpoint;
        DROP INDEX ix_webhook_deliveries_created;
        ALTER TABLE webhook_deliveries
            DROP CONSTRAINT ck_webhook_deliveries_attempts, DROP CONSTRAINT ck_webhook_deliveries_pending, DROP CONSTRAINT ck_webhook_deliveries_delivered,
            DROP CONSTRAINT uq_webhook_deliveries_event, DROP COLUMN event_type, DROP COLUMN status, DROP COLUMN locked_until, DROP COLUMN locked_by,
            DROP COLUMN last_attempt_at, DROP COLUMN error_message, ALTER COLUMN payload TYPE JSONB USING payload::JSONB, ALTER COLUMN attempt_number SET DEFAULT 1,
            ADD CONSTRAINT ck_webhook_attempt CHECK (attempt_number > 0);
        CREATE INDEX ix_webhook_deliveries_pending ON webhook_deliveries(next_attempt_at) WHERE delivered_at IS NULL;
        ALTER TABLE webhook_endpoints
            DROP CONSTRAINT ck_webhook_endpoints_events, DROP CONSTRAINT ck_webhook_endpoints_old_secret, DROP COLUMN subscribed_events, DROP COLUMN description,
            DROP COLUMN secret_protected, DROP COLUMN previous_secret_protected, DROP COLUMN previous_secret_expires_at, DROP COLUMN failing_since, DROP COLUMN turned_off_at,
            ADD COLUMN secret_hash TEXT NOT NULL, ADD COLUMN subscribed_events TEXT[] NOT NULL DEFAULT '{}';
        """);
}
