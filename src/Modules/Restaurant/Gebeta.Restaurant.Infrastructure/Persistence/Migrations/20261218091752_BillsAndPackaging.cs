using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Restaurant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BillsAndPackaging : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "bill_printed_at",
                schema: "restaurant",
                table: "guest_order",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "bill",
                schema: "restaurant",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    outlet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shift_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    business_day = table.Column<DateOnly>(type: "date", nullable: false),
                    discount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount_reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    net = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    packaging = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    service_charge = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_name = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    tax_percent = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    buyer_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    buyer_tin = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    fiscal_receipt_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    lines = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bill", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "bill_payment",
                schema: "restaurant",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shift_id = table.Column<Guid>(type: "uuid", nullable: false),
                    method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    transaction_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    tendered = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    bill_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bill_payment", x => x.id);
                    table.ForeignKey(
                        name: "fk_bill_payment_bill_bill_id",
                        column: x => x.bill_id,
                        principalSchema: "restaurant",
                        principalTable: "bill",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_bill_company_id_number",
                schema: "restaurant",
                table: "bill",
                columns: new[] { "company_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_bill_order_id",
                schema: "restaurant",
                table: "bill",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_bill_outlet_id_business_day",
                schema: "restaurant",
                table: "bill",
                columns: new[] { "outlet_id", "business_day" });

            migrationBuilder.CreateIndex(
                name: "ix_bill_shift_id",
                schema: "restaurant",
                table: "bill",
                column: "shift_id");

            migrationBuilder.CreateIndex(
                name: "ix_bill_payment_bill_id",
                schema: "restaurant",
                table: "bill_payment",
                column: "bill_id");

            migrationBuilder.CreateIndex(
                name: "ix_bill_payment_shift_id",
                schema: "restaurant",
                table: "bill_payment",
                column: "shift_id");

            migrationBuilder.CreateIndex(
                name: "ix_bill_payment_transaction",
                schema: "restaurant",
                table: "bill_payment",
                columns: new[] { "company_id", "method", "transaction_number" },
                unique: true,
                filter: "amount > 0 AND transaction_number IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bill_payment",
                schema: "restaurant");

            migrationBuilder.DropTable(
                name: "bill",
                schema: "restaurant");

            migrationBuilder.DropColumn(
                name: "bill_printed_at",
                schema: "restaurant",
                table: "guest_order");
        }
    }
}
