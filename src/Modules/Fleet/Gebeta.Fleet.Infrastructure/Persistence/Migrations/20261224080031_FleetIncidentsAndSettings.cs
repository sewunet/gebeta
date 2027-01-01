using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Fleet.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FleetIncidentsAndSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "monthly_fuel_litres",
                schema: "fleet",
                table: "vehicle",
                type: "numeric(9,1)",
                precision: 9,
                scale: 1,
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "filled_at",
                schema: "fleet",
                table: "fuel_entry",
                type: "time without time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "incident",
                schema: "fleet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    vehicle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vehicle_plate = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    driver_id = table.Column<Guid>(type: "uuid", nullable: true),
                    driver_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    occurred_on = table.Column<DateOnly>(type: "date", nullable: false),
                    occurred_at = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    place = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    police_reference = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    third_party = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    injuries = table.Column<bool>(type: "boolean", nullable: false),
                    fine_amount = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: true),
                    repair_cost = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: true),
                    insurer = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    claim_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    claim_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    claimed_amount = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: true),
                    settled_amount = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: true),
                    recover_from_driver = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: true),
                    is_closed = table.Column<bool>(type: "boolean", nullable: false),
                    closed_on = table.Column<DateOnly>(type: "date", nullable: true),
                    remark = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_incident", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "settings",
                schema: "fleet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_start = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    work_end = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    saturday_working = table.Column<bool>(type: "boolean", nullable: false),
                    minimum_km = table.Column<decimal>(type: "numeric(6,1)", precision: 6, scale: 1, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_settings", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_incident_company_id_number",
                schema: "fleet",
                table: "incident",
                columns: new[] { "company_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_incident_company_id_occurred_on",
                schema: "fleet",
                table: "incident",
                columns: new[] { "company_id", "occurred_on" });

            migrationBuilder.CreateIndex(
                name: "ix_incident_vehicle_id",
                schema: "fleet",
                table: "incident",
                column: "vehicle_id");

            migrationBuilder.CreateIndex(
                name: "ix_settings_company_id",
                schema: "fleet",
                table: "settings",
                column: "company_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "incident",
                schema: "fleet");

            migrationBuilder.DropTable(
                name: "settings",
                schema: "fleet");

            migrationBuilder.DropColumn(
                name: "monthly_fuel_litres",
                schema: "fleet",
                table: "vehicle");

            migrationBuilder.DropColumn(
                name: "filled_at",
                schema: "fleet",
                table: "fuel_entry");
        }
    }
}
