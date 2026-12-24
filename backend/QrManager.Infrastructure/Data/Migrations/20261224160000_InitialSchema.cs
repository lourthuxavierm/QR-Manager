using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace QrManager.Infrastructure.Data.Migrations;

/// <summary>
/// Runs <c>backend/database/schema/0001_initial_schema.sql</c>. The schema uses partitions, row-level security, partial
/// indexes and functions that the EF model can't describe, so migrations carry reviewed SQL (ADR-0003). Never edit it after it was applied.
/// </summary>
[DbContext(typeof(QrManagerDbContext))]
[Migration("20261224160000_InitialSchema")]
public sealed class InitialSchema : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(SchemaScript.Read("0001_initial_schema.sql"));

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("DROP SCHEMA antony_qr CASCADE;");
}
