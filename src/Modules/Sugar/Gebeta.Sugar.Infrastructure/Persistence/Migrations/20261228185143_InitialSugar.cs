using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Sugar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialSugar : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "sugar");

            migrationBuilder.CreateTable(
                name: "audit_change",
                schema: "sugar",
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
                name: "campaign",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    starts_on = table.Column<DateOnly>(type: "date", nullable: false),
                    ends_on = table.Column<DateOnly>(type: "date", nullable: false),
                    is_current = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "farm_section",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    supervisor = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_farm_section", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "field",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    section_id = table.Column<Guid>(type: "uuid", nullable: false),
                    gross_ha = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: false),
                    net_ha = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: false),
                    soil_type = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    irrigation = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    canal = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    village = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    latitude = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: true),
                    longitude = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: true),
                    supervisor = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_field", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "field_job_card",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    crop_id = table.Column<Guid>(type: "uuid", nullable: true),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    operation_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    stage = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(21,3)", precision: 21, scale: 3, nullable: false),
                    machine_id = table.Column<Guid>(type: "uuid", nullable: true),
                    machine_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    meter_start = table.Column<decimal>(type: "numeric(12,1)", precision: 12, scale: 1, nullable: true),
                    meter_end = table.Column<decimal>(type: "numeric(12,1)", precision: 12, scale: 1, nullable: true),
                    machine_rate = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    fuel_litres = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    fuel_price_per_litre = table.Column<decimal>(type: "numeric(21,4)", precision: 21, scale: 4, nullable: false),
                    supervisor = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    stock_entry_id = table.Column<Guid>(type: "uuid", nullable: true),
                    stock_entry_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    labour = table.Column<string>(type: "jsonb", nullable: false),
                    materials = table.Column<string>(type: "jsonb", nullable: false),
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
                    table.PrimaryKey("pk_field_job_card", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "field_operation",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    stage = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_machine_work = table.Column<bool>(type: "boolean", nullable: false),
                    standard_rate = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_field_operation", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "inbox_message",
                schema: "sugar",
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
                name: "machine",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    plate_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    asset_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    rate_per_hour = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    fuel_litres_per_hour = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_machine", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "naming_series_counter",
                schema: "sugar",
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
                schema: "sugar",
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
                name: "settings",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fuel_price_per_litre = table.Column<decimal>(type: "numeric(21,4)", precision: 21, scale: 4, nullable: false),
                    stale_after_hours = table.Column<int>(type: "integer", nullable: false),
                    materials_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_settings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "variety",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_variety", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "weighbridge_ticket",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    crop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    weighed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    burnt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    haulage_machine_id = table.Column<Guid>(type: "uuid", nullable: true),
                    haulage = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    trailer = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    driver = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    gross_kg = table.Column<decimal>(type: "numeric(12,0)", precision: 12, scale: 0, nullable: false),
                    tare_kg = table.Column<decimal>(type: "numeric(12,0)", precision: 12, scale: 0, nullable: false),
                    stale_after_hours = table.Column<int>(type: "integer", nullable: false),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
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
                    table.PrimaryKey("pk_weighbridge_ticket", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "crop",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cycle = table.Column<int>(type: "integer", nullable: false),
                    variety_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variety_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    started_on = table.Column<DateOnly>(type: "date", nullable: false),
                    area_ha = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: false),
                    estimated_tch = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    harvest_started_on = table.Column<DateOnly>(type: "date", nullable: true),
                    harvest_ended_on = table.Column<DateOnly>(type: "date", nullable: true),
                    abandoned_on = table.Column<DateOnly>(type: "date", nullable: true),
                    abandon_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    tonnes = table.Column<decimal>(type: "numeric(21,3)", precision: 21, scale: 3, nullable: false),
                    loads = table.Column<int>(type: "integer", nullable: false),
                    machine_cost = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    fuel_cost = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    labour_cost = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    material_cost = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_crop", x => x.id);
                    table.ForeignKey(
                        name: "fk_crop_field_field_id",
                        column: x => x.field_id,
                        principalSchema: "sugar",
                        principalTable: "field",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_change_entity",
                schema: "sugar",
                table: "audit_change",
                columns: new[] { "entity_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_campaign_company_id_name",
                schema: "sugar",
                table: "campaign",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_campaign_one_current",
                schema: "sugar",
                table: "campaign",
                column: "company_id",
                unique: true,
                filter: "is_current");

            migrationBuilder.CreateIndex(
                name: "ix_crop_field_id_cycle_started_on",
                schema: "sugar",
                table: "crop",
                columns: new[] { "field_id", "cycle", "started_on" });

            migrationBuilder.CreateIndex(
                name: "ix_crop_one_current_per_field",
                schema: "sugar",
                table: "crop",
                column: "field_id",
                unique: true,
                filter: "status IN ('Growing', 'Harvesting')");

            migrationBuilder.CreateIndex(
                name: "ix_farm_section_company_id_code",
                schema: "sugar",
                table: "farm_section",
                columns: new[] { "company_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_field_company_id_number",
                schema: "sugar",
                table: "field",
                columns: new[] { "company_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_field_section_id",
                schema: "sugar",
                table: "field",
                column: "section_id");

            migrationBuilder.CreateIndex(
                name: "ix_field_job_card_amended_from_id",
                schema: "sugar",
                table: "field_job_card",
                column: "amended_from_id",
                filter: "amended_from_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_field_job_card_company_id_name",
                schema: "sugar",
                table: "field_job_card",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_field_job_card_company_id_posting_date",
                schema: "sugar",
                table: "field_job_card",
                columns: new[] { "company_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_field_job_card_crop_id",
                schema: "sugar",
                table: "field_job_card",
                column: "crop_id");

            migrationBuilder.CreateIndex(
                name: "ix_field_job_card_field_id_posting_date",
                schema: "sugar",
                table: "field_job_card",
                columns: new[] { "field_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_field_job_card_machine_id",
                schema: "sugar",
                table: "field_job_card",
                column: "machine_id",
                filter: "machine_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_field_operation_company_id_code",
                schema: "sugar",
                table: "field_operation",
                columns: new[] { "company_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_machine_company_id_code",
                schema: "sugar",
                table: "machine",
                columns: new[] { "company_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outbox_message_pending",
                schema: "sugar",
                table: "outbox_message",
                column: "occurred_at",
                filter: "processed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_settings_company_id",
                schema: "sugar",
                table: "settings",
                column: "company_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_variety_company_id_code",
                schema: "sugar",
                table: "variety",
                columns: new[] { "company_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_weighbridge_ticket_amended_from_id",
                schema: "sugar",
                table: "weighbridge_ticket",
                column: "amended_from_id",
                filter: "amended_from_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_weighbridge_ticket_company_id_name",
                schema: "sugar",
                table: "weighbridge_ticket",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_weighbridge_ticket_company_id_posting_date",
                schema: "sugar",
                table: "weighbridge_ticket",
                columns: new[] { "company_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_weighbridge_ticket_crop_id",
                schema: "sugar",
                table: "weighbridge_ticket",
                column: "crop_id");

            migrationBuilder.CreateIndex(
                name: "ix_weighbridge_ticket_field_id_posting_date",
                schema: "sugar",
                table: "weighbridge_ticket",
                columns: new[] { "field_id", "posting_date" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit_change",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "campaign",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "crop",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "farm_section",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "field_job_card",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "field_operation",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "inbox_message",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "machine",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "naming_series_counter",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "outbox_message",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "settings",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "variety",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "weighbridge_ticket",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "field",
                schema: "sugar");
        }
    }
}
