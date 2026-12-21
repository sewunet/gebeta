using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Stock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Batches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "batch_from_reference",
                schema: "stock",
                table: "stock_entry",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "is_write_off",
                schema: "stock",
                table: "stock_entry",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "batch",
                schema: "stock",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    expiry_date = table.Column<DateOnly>(type: "date", nullable: true),
                    made_on = table.Column<DateOnly>(type: "date", nullable: true),
                    received_on = table.Column<DateOnly>(type: "date", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: true),
                    party_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_batch", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "batch_movement",
                schema: "stock",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    batch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    voucher_id = table.Column<Guid>(type: "uuid", nullable: true),
                    line_index = table.Column<int>(type: "integer", nullable: false),
                    posting_date = table.Column<DateOnly>(type: "date", nullable: false),
                    qty = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    is_cancelled = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_batch_movement", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_batch_company_id_expiry_date",
                schema: "stock",
                table: "batch",
                columns: new[] { "company_id", "expiry_date" });

            migrationBuilder.CreateIndex(
                name: "ix_batch_company_id_item_id_number",
                schema: "stock",
                table: "batch",
                columns: new[] { "company_id", "item_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_batch_movement_batch_id",
                schema: "stock",
                table: "batch_movement",
                column: "batch_id");

            migrationBuilder.CreateIndex(
                name: "ix_batch_movement_company_id_item_id_warehouse_id",
                schema: "stock",
                table: "batch_movement",
                columns: new[] { "company_id", "item_id", "warehouse_id" });

            migrationBuilder.CreateIndex(
                name: "ix_batch_movement_voucher_id",
                schema: "stock",
                table: "batch_movement",
                column: "voucher_id",
                filter: "voucher_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "batch",
                schema: "stock");

            migrationBuilder.DropTable(
                name: "batch_movement",
                schema: "stock");

            migrationBuilder.DropColumn(
                name: "batch_from_reference",
                schema: "stock",
                table: "stock_entry");

            migrationBuilder.DropColumn(
                name: "is_write_off",
                schema: "stock",
                table: "stock_entry");
        }
    }
}
