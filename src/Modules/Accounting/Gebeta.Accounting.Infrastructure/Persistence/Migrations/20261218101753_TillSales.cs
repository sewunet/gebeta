using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Accounting.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TillSales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "paid_at_till",
                schema: "accounting",
                table: "invoice",
                type: "numeric(21,2)",
                precision: 21,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "till_receipts",
                schema: "accounting",
                table: "invoice",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'");

            migrationBuilder.AddColumn<string>(
                name: "till_shift",
                schema: "accounting",
                table: "invoice",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_invoice_company_id_till_shift",
                schema: "accounting",
                table: "invoice",
                columns: new[] { "company_id", "till_shift" },
                filter: "till_shift IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_invoice_company_id_till_shift",
                schema: "accounting",
                table: "invoice");

            migrationBuilder.DropColumn(
                name: "paid_at_till",
                schema: "accounting",
                table: "invoice");

            migrationBuilder.DropColumn(
                name: "till_receipts",
                schema: "accounting",
                table: "invoice");

            migrationBuilder.DropColumn(
                name: "till_shift",
                schema: "accounting",
                table: "invoice");
        }
    }
}
