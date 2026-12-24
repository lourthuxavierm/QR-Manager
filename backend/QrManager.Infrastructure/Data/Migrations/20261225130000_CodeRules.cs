using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace QrManager.Infrastructure.Data.Migrations;

/// <summary>Runs <c>0006_code_rules.sql</c>: rule flags on the code, the schedule's fallback link and the rule indexes.</summary>
[DbContext(typeof(QrManagerDbContext))]
[Migration("20261225130000_CodeRules")]
public sealed class CodeRules : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(SchemaScript.Read("0006_code_rules.sql"));

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP INDEX antony_qr.uq_qr_rule_conditions_type, antony_qr.uq_qr_rule_destinations_rule, antony_qr.uq_qr_schedules_qr;
        ALTER TABLE antony_qr.qr_rule_conditions DROP CONSTRAINT ck_qr_rule_conditions_type, DROP CONSTRAINT ck_qr_rule_conditions_operator;
        ALTER TABLE antony_qr.qr_schedules DROP COLUMN fallback_url;
        ALTER TABLE antony_qr.qr_codes DROP CONSTRAINT ck_qr_codes_rules_dynamic, DROP COLUMN has_schedule, DROP COLUMN has_password, DROP COLUMN has_visitor_rules;
        """);
}
