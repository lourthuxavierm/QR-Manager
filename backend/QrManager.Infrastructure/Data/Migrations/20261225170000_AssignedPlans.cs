using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace QrManager.Infrastructure.Data.Migrations;

/// <summary>Runs <c>0009_assigned_plans.sql</c>: plans at an agreed price until an agreed day.</summary>
[DbContext(typeof(QrManagerDbContext))]
[Migration("20261225170000_AssignedPlans")]
public sealed class AssignedPlans : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(SchemaScript.Read("0009_assigned_plans.sql"));

    /// <summary>Assigned plans keep their end date and become yearly.</summary>
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        SET search_path = antony_qr, public;
        ALTER TABLE invoices
            DROP CONSTRAINT ck_invoices_access, DROP CONSTRAINT ck_invoices_agreed_period, DROP CONSTRAINT ck_invoices_cycle,
            DROP COLUMN access_until, DROP COLUMN access_from;
        UPDATE invoices SET billing_cycle = 'YEARLY' WHERE billing_cycle = 'CUSTOM';
        UPDATE subscriptions SET billing_cycle = 'YEARLY' WHERE billing_cycle = 'CUSTOM';
        ALTER TABLE subscriptions
            DROP CONSTRAINT ck_subscriptions_custom_end, DROP CONSTRAINT ck_subscriptions_cycle,
            ADD CONSTRAINT ck_subscriptions_cycle CHECK (billing_cycle IN ('MONTHLY','YEARLY'));
        """);
}
