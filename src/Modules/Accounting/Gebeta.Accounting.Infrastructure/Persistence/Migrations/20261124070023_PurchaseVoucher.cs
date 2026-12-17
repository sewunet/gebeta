using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Accounting.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PurchaseVoucher : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "purchase_voucher_number",
                schema: "accounting",
                table: "invoice",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "seller_address",
                schema: "accounting",
                table: "invoice",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "seller_id_number",
                schema: "accounting",
                table: "invoice",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "seller_name",
                schema: "accounting",
                table: "invoice",
                type: "character varying(140)",
                maxLength: 140,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "seller_phone",
                schema: "accounting",
                table: "invoice",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "purchase_voucher_number",
                schema: "accounting",
                table: "invoice");

            migrationBuilder.DropColumn(
                name: "seller_address",
                schema: "accounting",
                table: "invoice");

            migrationBuilder.DropColumn(
                name: "seller_id_number",
                schema: "accounting",
                table: "invoice");

            migrationBuilder.DropColumn(
                name: "seller_name",
                schema: "accounting",
                table: "invoice");

            migrationBuilder.DropColumn(
                name: "seller_phone",
                schema: "accounting",
                table: "invoice");
        }
    }
}
