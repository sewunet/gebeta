using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Buying.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TransportOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "route_distance",
                schema: "buying",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    to_warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    distance_km = table.Column<decimal>(type: "numeric(8,1)", precision: 8, scale: 1, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_route_distance", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "transport_order",
                schema: "buying",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    transporter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    transporter_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    plate_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    driver_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    driver_phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    purchase_order_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    dispatch_reference = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    from_warehouse_id = table.Column<Guid>(type: "uuid", nullable: true),
                    from_place = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    to_warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    distance_km = table.Column<decimal>(type: "numeric(8,1)", precision: 8, scale: 1, nullable: false),
                    rate_per_quintal_km = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: false),
                    quintals = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    delivered_on = table.Column<DateOnly>(type: "date", nullable: true),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: true),
                    invoice_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    destination_changes = table.Column<string>(type: "jsonb", nullable: false),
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
                    table.PrimaryKey("pk_transport_order", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_route_distance_company_id_from_warehouse_id_to_warehouse_id",
                schema: "buying",
                table: "route_distance",
                columns: new[] { "company_id", "from_warehouse_id", "to_warehouse_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_transport_order_company_id_name",
                schema: "buying",
                table: "transport_order",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_transport_order_company_id_posting_date",
                schema: "buying",
                table: "transport_order",
                columns: new[] { "company_id", "posting_date" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "route_distance",
                schema: "buying");

            migrationBuilder.DropTable(
                name: "transport_order",
                schema: "buying");
        }
    }
}
