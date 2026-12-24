using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace QrManager.Infrastructure.Data.Migrations;

/// <summary>Runs <c>0007_domains_and_branding.sql</c>: custom short-link domains and white-label branding.</summary>
[DbContext(typeof(QrManagerDbContext))]
[Migration("20261225140000_DomainsAndBranding")]
public sealed class DomainsAndBranding : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(SchemaScript.Read("0007_domains_and_branding.sql"));

    /// <summary>Drops which domain each code was printed with: codes still work on the platform's own domain, but are drawn with it again.</summary>
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE antony_qr.organization_branding;
        ALTER TABLE antony_qr.qr_codes DROP COLUMN short_domain_id;
        DROP INDEX antony_qr.uq_domain_verified_owner, antony_qr.uq_domain_default;
        ALTER TABLE antony_qr.domain_verifications
            DROP CONSTRAINT uq_domain_verification_org_record, DROP CONSTRAINT ck_domain_verification_name,
            DROP CONSTRAINT ck_domain_verification_verified, DROP CONSTRAINT ck_domain_verification_default,
            DROP COLUMN is_default, DROP COLUMN retired_at, DROP COLUMN last_checked_at, DROP COLUMN txt_found, DROP COLUMN cname_found,
            DROP COLUMN failing_since, DROP COLUMN warned_at, DROP COLUMN created_by, DROP COLUMN updated_at, DROP COLUMN updated_by;
        ALTER TABLE antony_qr.domain_verifications RENAME COLUMN verification_token TO verification_token_hash;
        """);
}
