using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace QrManager.Infrastructure.Data.Migrations;

/// <summary>Runs <c>0004_two_step_and_google.sql</c>: two-step verification and sign-in with Google.</summary>
[DbContext(typeof(QrManagerDbContext))]
[Migration("20261225110000_TwoStepAndGoogle")]
public sealed class TwoStepAndGoogle : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(SchemaScript.Read("0004_two_step_and_google.sql"));

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE antony_qr.sign_in_challenges, antony_qr.external_sign_ins, antony_qr.user_external_logins,
            antony_qr.user_recovery_codes, antony_qr.user_authenticators;
        ALTER TABLE antony_qr.organizations DROP COLUMN require_two_step;
        UPDATE antony_qr.users SET mfa_enabled = FALSE;
        """);
}
