using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Restaurant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ShiftsAndOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "guest_order",
                schema: "restaurant",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    outlet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    business_day = table.Column<DateOnly>(type: "date", nullable: false),
                    service = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    room_id = table.Column<Guid>(type: "uuid", nullable: true),
                    waiter_id = table.Column<Guid>(type: "uuid", nullable: true),
                    waiter_name = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                    guests = table.Column<int>(type: "integer", nullable: false),
                    guest_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    merged_into_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    lines = table.Column<string>(type: "jsonb", nullable: false),
                    rounds = table.Column<string>(type: "jsonb", nullable: false),
                    table_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    charges_prices_include_charges = table.Column<bool>(type: "boolean", nullable: false),
                    charges_service_charge_percent = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    charges_tax_name = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    charges_tax_percent = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_guest_order", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "shift",
                schema: "restaurant",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    outlet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    cashier = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    business_day = table.Column<DateOnly>(type: "date", nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    opening_float = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    counted_cash = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_shift", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_guest_order_company_id_number",
                schema: "restaurant",
                table: "guest_order",
                columns: new[] { "company_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_guest_order_open",
                schema: "restaurant",
                table: "guest_order",
                column: "outlet_id",
                filter: "status = 'Open'");

            migrationBuilder.CreateIndex(
                name: "ix_guest_order_outlet_id_business_day",
                schema: "restaurant",
                table: "guest_order",
                columns: new[] { "outlet_id", "business_day" });

            migrationBuilder.CreateIndex(
                name: "ix_shift_company_id_number",
                schema: "restaurant",
                table: "shift",
                columns: new[] { "company_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_shift_outlet_id_cashier",
                schema: "restaurant",
                table: "shift",
                columns: new[] { "outlet_id", "cashier" },
                unique: true,
                filter: "closed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_shift_outlet_id_opened_at",
                schema: "restaurant",
                table: "shift",
                columns: new[] { "outlet_id", "opened_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "guest_order",
                schema: "restaurant");

            migrationBuilder.DropTable(
                name: "shift",
                schema: "restaurant");
        }
    }
}
