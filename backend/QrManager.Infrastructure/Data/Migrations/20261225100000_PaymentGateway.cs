using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace QrManager.Infrastructure.Data.Migrations;

/// <summary>Runs <c>0003_payment_gateway.sql</c>: refunds, payment reviews and handled gateway events.</summary>
[DbContext(typeof(QrManagerDbContext))]
[Migration("20261225100000_PaymentGateway")]
public sealed class PaymentGateway : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(SchemaScript.Read("0003_payment_gateway.sql"));

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE antony_qr.payment_gateway_events;
        DROP INDEX antony_qr.uq_payments_gateway_order, antony_qr.uq_payments_gateway_payment, antony_qr.ix_payments_org_invoice, antony_qr.ix_payments_in_review;
        ALTER TABLE antony_qr.payment_transactions DROP COLUMN refunded_amount, DROP COLUMN review_reason, DROP COLUMN reviewed_at;
        """);
}
