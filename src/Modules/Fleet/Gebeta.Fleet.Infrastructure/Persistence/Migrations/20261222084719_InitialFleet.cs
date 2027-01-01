using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Fleet.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialFleet : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "fleet");

            migrationBuilder.CreateTable(
                name: "audit_change",
                schema: "fleet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entity_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: true),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    changed_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    action = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    field = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    old_value = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    new_value = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_change", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "driver",
                schema: "fleet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: true),
                    name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    licence_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    licence_grade = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    licence_expires_on = table.Column<DateOnly>(type: "date", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_driver", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "fuel_entry",
                schema: "fleet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    driver_id = table.Column<Guid>(type: "uuid", nullable: true),
                    driver_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    fuel_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    litres = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    odometer_km = table.Column<int>(type: "integer", nullable: false),
                    full_tank = table.Column<bool>(type: "boolean", nullable: false),
                    station = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    posting_date = table.Column<DateOnly>(type: "date", nullable: false),
                    doc_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    amended_from_id = table.Column<Guid>(type: "uuid", nullable: true),
                    vehicle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vehicle_plate = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    payment = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    paid_from_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    expense_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    receipt_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fuel_entry", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "inbox_message",
                schema: "fleet",
                columns: table => new
                {
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    handler = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inbox_message", x => new { x.message_id, x.handler });
                });

            migrationBuilder.CreateTable(
                name: "naming_series_counter",
                schema: "fleet",
                columns: table => new
                {
                    key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    current = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_naming_series_counter", x => x.key);
                });

            migrationBuilder.CreateTable(
                name: "outbox_message",
                schema: "fleet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    routing_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    clr_type = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_message", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "service_record",
                schema: "fleet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    garage = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    odometer_km = table.Column<int>(type: "integer", nullable: true),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    parts_cost = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    labour_cost = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    next_service_km = table.Column<int>(type: "integer", nullable: true),
                    next_service_date = table.Column<DateOnly>(type: "date", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    posting_date = table.Column<DateOnly>(type: "date", nullable: false),
                    doc_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    amended_from_id = table.Column<Guid>(type: "uuid", nullable: true),
                    vehicle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vehicle_plate = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    payment = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    paid_from_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    expense_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    receipt_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_record", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "trip",
                schema: "fleet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    vehicle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vehicle_plate = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    driver_id = table.Column<Guid>(type: "uuid", nullable: false),
                    driver_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    requested_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    purpose = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    origin = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    destination = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    expected_return = table.Column<DateOnly>(type: "date", nullable: true),
                    passengers = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    returned_on = table.Column<DateOnly>(type: "date", nullable: true),
                    odometer_out = table.Column<int>(type: "integer", nullable: true),
                    odometer_in = table.Column<int>(type: "integer", nullable: true),
                    return_remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    approved_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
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
                    table.PrimaryKey("pk_trip", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "vehicle",
                schema: "fleet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plate_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    make = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    model = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    year = table.Column<int>(type: "integer", nullable: true),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fuel_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    tank_capacity_litres = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    chassis_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    engine_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    libre_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    asset_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    department = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    default_driver_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    odometer_km = table.Column<int>(type: "integer", nullable: false),
                    odometer_read_on = table.Column<DateOnly>(type: "date", nullable: true),
                    next_service_km = table.Column<int>(type: "integer", nullable: true),
                    next_service_date = table.Column<DateOnly>(type: "date", nullable: true),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    tracker_device_id = table.Column<long>(type: "bigint", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vehicle", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "vehicle_document",
                schema: "fleet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vehicle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    reference = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    issuer = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    issued_on = table.Column<DateOnly>(type: "date", nullable: true),
                    expires_on = table.Column<DateOnly>(type: "date", nullable: false),
                    cost = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: true),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vehicle_document", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_change_entity",
                schema: "fleet",
                table: "audit_change",
                columns: new[] { "entity_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_driver_company_id_employee_id",
                schema: "fleet",
                table: "driver",
                columns: new[] { "company_id", "employee_id" },
                unique: true,
                filter: "employee_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_driver_company_id_licence_number",
                schema: "fleet",
                table: "driver",
                columns: new[] { "company_id", "licence_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_fuel_entry_amended_from_id",
                schema: "fleet",
                table: "fuel_entry",
                column: "amended_from_id",
                filter: "amended_from_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_fuel_entry_company_id_name",
                schema: "fleet",
                table: "fuel_entry",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_fuel_entry_company_id_posting_date",
                schema: "fleet",
                table: "fuel_entry",
                columns: new[] { "company_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_fuel_entry_vehicle_id_posting_date",
                schema: "fleet",
                table: "fuel_entry",
                columns: new[] { "vehicle_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_outbox_message_pending",
                schema: "fleet",
                table: "outbox_message",
                column: "occurred_at",
                filter: "processed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_service_record_amended_from_id",
                schema: "fleet",
                table: "service_record",
                column: "amended_from_id",
                filter: "amended_from_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_service_record_company_id_name",
                schema: "fleet",
                table: "service_record",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_service_record_company_id_posting_date",
                schema: "fleet",
                table: "service_record",
                columns: new[] { "company_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_service_record_vehicle_id_posting_date",
                schema: "fleet",
                table: "service_record",
                columns: new[] { "vehicle_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_trip_amended_from_id",
                schema: "fleet",
                table: "trip",
                column: "amended_from_id",
                filter: "amended_from_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_trip_company_id_name",
                schema: "fleet",
                table: "trip",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_trip_company_id_posting_date",
                schema: "fleet",
                table: "trip",
                columns: new[] { "company_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_trip_one_open_per_vehicle",
                schema: "fleet",
                table: "trip",
                column: "vehicle_id",
                unique: true,
                filter: "doc_status = 'Submitted' AND returned_on IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_vehicle_company_id_plate_number",
                schema: "fleet",
                table: "vehicle",
                columns: new[] { "company_id", "plate_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_vehicle_tracker_device_id",
                schema: "fleet",
                table: "vehicle",
                column: "tracker_device_id",
                unique: true,
                filter: "tracker_device_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_vehicle_document_company_id_vehicle_id",
                schema: "fleet",
                table: "vehicle_document",
                columns: new[] { "company_id", "vehicle_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit_change",
                schema: "fleet");

            migrationBuilder.DropTable(
                name: "driver",
                schema: "fleet");

            migrationBuilder.DropTable(
                name: "fuel_entry",
                schema: "fleet");

            migrationBuilder.DropTable(
                name: "inbox_message",
                schema: "fleet");

            migrationBuilder.DropTable(
                name: "naming_series_counter",
                schema: "fleet");

            migrationBuilder.DropTable(
                name: "outbox_message",
                schema: "fleet");

            migrationBuilder.DropTable(
                name: "service_record",
                schema: "fleet");

            migrationBuilder.DropTable(
                name: "trip",
                schema: "fleet");

            migrationBuilder.DropTable(
                name: "vehicle",
                schema: "fleet");

            migrationBuilder.DropTable(
                name: "vehicle_document",
                schema: "fleet");
        }
    }
}
