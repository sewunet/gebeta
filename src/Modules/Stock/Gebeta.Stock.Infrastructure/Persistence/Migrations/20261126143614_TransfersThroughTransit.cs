using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Stock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TransfersThroughTransit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_transit",
                schema: "stock",
                table: "warehouse",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "transfer_receipt_id",
                schema: "stock",
                table: "stock_entry",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "via_transit",
                schema: "stock",
                table: "stock_entry",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "transfer_receipt",
                schema: "stock",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    dispatch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dispatch_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    rejects_warehouse_id = table.Column<Guid>(type: "uuid", nullable: true),
                    write_off_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    transfer_entry_id = table.Column<Guid>(type: "uuid", nullable: true),
                    write_off_entry_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    lines = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    posting_date = table.Column<DateOnly>(type: "date", nullable: false),
                    doc_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    amended_from_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_transfer_receipt", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_stock_entry_company_id_via_transit",
                schema: "stock",
                table: "stock_entry",
                columns: new[] { "company_id", "via_transit" },
                filter: "via_transit");

            migrationBuilder.CreateIndex(
                name: "ix_stock_entry_transfer_receipt_id",
                schema: "stock",
                table: "stock_entry",
                column: "transfer_receipt_id",
                filter: "transfer_receipt_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_transfer_receipt_company_id_name",
                schema: "stock",
                table: "transfer_receipt",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_transfer_receipt_company_id_posting_date",
                schema: "stock",
                table: "transfer_receipt",
                columns: new[] { "company_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_transfer_receipt_dispatch_id",
                schema: "stock",
                table: "transfer_receipt",
                column: "dispatch_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "transfer_receipt",
                schema: "stock");

            migrationBuilder.DropIndex(
                name: "ix_stock_entry_company_id_via_transit",
                schema: "stock",
                table: "stock_entry");

            migrationBuilder.DropIndex(
                name: "ix_stock_entry_transfer_receipt_id",
                schema: "stock",
                table: "stock_entry");

            migrationBuilder.DropColumn(
                name: "is_transit",
                schema: "stock",
                table: "warehouse");

            migrationBuilder.DropColumn(
                name: "transfer_receipt_id",
                schema: "stock",
                table: "stock_entry");

            migrationBuilder.DropColumn(
                name: "via_transit",
                schema: "stock",
                table: "stock_entry");
        }
    }
}
