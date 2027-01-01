using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Stock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SerialNumbers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "serial_movement",
                schema: "stock",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    serial_id = table.Column<Guid>(type: "uuid", nullable: false),
                    voucher_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_index = table.Column<int>(type: "integer", nullable: false),
                    posting_date = table.Column<DateOnly>(type: "date", nullable: false),
                    from_warehouse_id = table.Column<Guid>(type: "uuid", nullable: true),
                    to_warehouse_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_new = table.Column<bool>(type: "boolean", nullable: false),
                    state_before = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    party_id_before = table.Column<Guid>(type: "uuid", nullable: true),
                    party_name_before = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    delivered_on_before = table.Column<DateOnly>(type: "date", nullable: true),
                    warranty_until_before = table.Column<DateOnly>(type: "date", nullable: true),
                    state_after = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_cancelled = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_serial_movement", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "serial_no",
                schema: "stock",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: true),
                    party_id = table.Column<Guid>(type: "uuid", nullable: true),
                    party_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    received_on = table.Column<DateOnly>(type: "date", nullable: false),
                    delivered_on = table.Column<DateOnly>(type: "date", nullable: true),
                    warranty_until = table.Column<DateOnly>(type: "date", nullable: true),
                    source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_serial_no", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_serial_movement_serial_id",
                schema: "stock",
                table: "serial_movement",
                column: "serial_id");

            migrationBuilder.CreateIndex(
                name: "ix_serial_movement_voucher_id",
                schema: "stock",
                table: "serial_movement",
                column: "voucher_id");

            migrationBuilder.CreateIndex(
                name: "ix_serial_no_company_id_item_id_number",
                schema: "stock",
                table: "serial_no",
                columns: new[] { "company_id", "item_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_serial_no_company_id_item_id_warehouse_id",
                schema: "stock",
                table: "serial_no",
                columns: new[] { "company_id", "item_id", "warehouse_id" },
                filter: "warehouse_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_serial_no_company_id_number",
                schema: "stock",
                table: "serial_no",
                columns: new[] { "company_id", "number" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "serial_movement",
                schema: "stock");

            migrationBuilder.DropTable(
                name: "serial_no",
                schema: "stock");
        }
    }
}
