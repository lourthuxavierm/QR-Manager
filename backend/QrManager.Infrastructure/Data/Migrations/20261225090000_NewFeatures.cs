using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace QrManager.Infrastructure.Data.Migrations;

/// <summary>Runs <c>0002_new_features.sql</c>: permissions and plan features.</summary>
[DbContext(typeof(QrManagerDbContext))]
[Migration("20261225090000_NewFeatures")]
public sealed class NewFeatures : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(SchemaScript.Read("0002_new_features.sql"));

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DELETE FROM antony_qr.plan_entitlements WHERE feature_code IN ('code_rules','webhooks','white_label','advanced_audit');
        DELETE FROM antony_qr.role_permissions WHERE permission_id IN (SELECT record_id FROM antony_qr.permissions WHERE permission_code IN ('webhooks.manage','branding.manage'));
        DELETE FROM antony_qr.permissions WHERE permission_code IN ('webhooks.manage','branding.manage');
        """);
}
