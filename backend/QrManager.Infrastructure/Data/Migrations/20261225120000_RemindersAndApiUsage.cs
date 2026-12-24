using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace QrManager.Infrastructure.Data.Migrations;

/// <summary>Runs <c>0005_reminders_and_api_usage.sql</c>: reminder emails and the API usage log.</summary>
[DbContext(typeof(QrManagerDbContext))]
[Migration("20261225120000_RemindersAndApiUsage")]
public sealed class RemindersAndApiUsage : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(SchemaScript.Read("0005_reminders_and_api_usage.sql"));

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE antony_qr.reminder_deliveries, antony_qr.reminder_settings;
        DROP INDEX antony_qr.ix_api_usage_org_date, antony_qr.ix_api_usage_key_time, antony_qr.ix_api_usage_time;
        ALTER TABLE antony_qr.api_usage_logs DROP COLUMN usage_date, ALTER COLUMN api_key_id DROP NOT NULL,
            ALTER COLUMN response_status DROP NOT NULL, ALTER COLUMN duration_ms DROP NOT NULL;
        """);
}
