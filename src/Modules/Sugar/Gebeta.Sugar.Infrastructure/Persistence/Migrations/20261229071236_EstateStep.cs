using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Sugar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EstateStep : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "dry_off_days",
                schema: "sugar",
                table: "settings",
                type: "integer",
                nullable: false,
                defaultValue: 42);

            migrationBuilder.AddColumn<int>(
                name: "machine_hours_per_day",
                schema: "sugar",
                table: "settings",
                type: "integer",
                nullable: false,
                defaultValue: 16);

            migrationBuilder.AddColumn<int>(
                name: "plant_cane_months",
                schema: "sugar",
                table: "settings",
                type: "integer",
                nullable: false,
                defaultValue: 18);

            migrationBuilder.AddColumn<int>(
                name: "ratoon_months",
                schema: "sugar",
                table: "settings",
                type: "integer",
                nullable: false,
                defaultValue: 12);

            migrationBuilder.AddColumn<decimal>(
                name: "expected_hours",
                schema: "sugar",
                table: "field_job_card",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "implement_code",
                schema: "sugar",
                table: "field_job_card",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "implement_id",
                schema: "sugar",
                table: "field_job_card",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "machine_rate_id",
                schema: "sugar",
                table: "field_job_card",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "canal_id",
                schema: "sugar",
                table: "field",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "plan",
                schema: "sugar",
                table: "crop",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "procedure_code",
                schema: "sugar",
                table: "crop",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "procedure_id",
                schema: "sugar",
                table: "crop",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "canal",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    level = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    bank = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    length_km = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    command_area_ha = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_canal", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "field_observation",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    field_id = table.Column<Guid>(type: "uuid", nullable: true),
                    field_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    crop_id = table.Column<Guid>(type: "uuid", nullable: true),
                    station_id = table.Column<Guid>(type: "uuid", nullable: true),
                    station_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    observed_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    row_spacing_m = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    sample_length_m = table.Column<decimal>(type: "numeric(7,2)", precision: 7, scale: 2, nullable: true),
                    sample_rows = table.Column<int>(type: "integer", nullable: true),
                    stalk_count = table.Column<int>(type: "integer", nullable: true),
                    stalk_weight_kg = table.Column<decimal>(type: "numeric(7,3)", precision: 7, scale: 3, nullable: true),
                    standard_height_cm = table.Column<decimal>(type: "numeric(7,1)", precision: 7, scale: 1, nullable: true),
                    rainfall_mm = table.Column<decimal>(type: "numeric(7,1)", precision: 7, scale: 1, nullable: true),
                    temp_max_c = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: true),
                    temp_min_c = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: true),
                    humidity_percent = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: true),
                    evaporation_mm = table.Column<decimal>(type: "numeric(7,1)", precision: 7, scale: 1, nullable: true),
                    wind_kmh = table.Column<decimal>(type: "numeric(6,1)", precision: 6, scale: 1, nullable: true),
                    depth_cm = table.Column<decimal>(type: "numeric(6,1)", precision: 6, scale: 1, nullable: true),
                    moisture = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    moisture_percent = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: true),
                    area_inspected_ha = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    stools_uprooted = table.Column<int>(type: "integer", nullable: true),
                    whips_uprooted = table.Column<int>(type: "integer", nullable: true),
                    labourers = table.Column<int>(type: "integer", nullable: true),
                    pickets = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_field_observation", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "irrigation_record",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    section_id = table.Column<Guid>(type: "uuid", nullable: false),
                    canal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    crop_id = table.Column<Guid>(type: "uuid", nullable: true),
                    method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    irrigator = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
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
                    table.PrimaryKey("pk_irrigation_record", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "machine_downtime",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    machine_id = table.Column<Guid>(type: "uuid", nullable: false),
                    machine_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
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
                    table.PrimaryKey("pk_machine_downtime", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "machine_rate",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    machine_id = table.Column<Guid>(type: "uuid", nullable: false),
                    machine_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    implement_id = table.Column<Guid>(type: "uuid", nullable: true),
                    implement_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    machine_part = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    consumable_part = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    maintenance_part = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    ha_per_hour = table.Column<decimal>(type: "numeric(9,3)", precision: 9, scale: 3, nullable: true),
                    fuel_litres_per_hour = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_machine_rate", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "operation_procedure",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    for_crop = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    lines = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_operation_procedure", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "weather_station",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    field_id = table.Column<Guid>(type: "uuid", nullable: true),
                    latitude = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: true),
                    longitude = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_weather_station", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_field_canal_id",
                schema: "sugar",
                table: "field",
                column: "canal_id",
                filter: "canal_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_canal_company_id_code",
                schema: "sugar",
                table: "canal",
                columns: new[] { "company_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_canal_parent_id",
                schema: "sugar",
                table: "canal",
                column: "parent_id",
                filter: "parent_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_field_observation_company_id_kind_date",
                schema: "sugar",
                table: "field_observation",
                columns: new[] { "company_id", "kind", "date" });

            migrationBuilder.CreateIndex(
                name: "ix_field_observation_field_id_date",
                schema: "sugar",
                table: "field_observation",
                columns: new[] { "field_id", "date" },
                filter: "field_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_irrigation_record_amended_from_id",
                schema: "sugar",
                table: "irrigation_record",
                column: "amended_from_id",
                filter: "amended_from_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_irrigation_record_company_id_name",
                schema: "sugar",
                table: "irrigation_record",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_irrigation_record_company_id_posting_date",
                schema: "sugar",
                table: "irrigation_record",
                columns: new[] { "company_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_irrigation_record_crop_id",
                schema: "sugar",
                table: "irrigation_record",
                column: "crop_id",
                filter: "crop_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_irrigation_record_field_id_posting_date",
                schema: "sugar",
                table: "irrigation_record",
                columns: new[] { "field_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_machine_downtime_amended_from_id",
                schema: "sugar",
                table: "machine_downtime",
                column: "amended_from_id",
                filter: "amended_from_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_machine_downtime_company_id_name",
                schema: "sugar",
                table: "machine_downtime",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_machine_downtime_company_id_posting_date",
                schema: "sugar",
                table: "machine_downtime",
                columns: new[] { "company_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_machine_downtime_machine_id_posting_date",
                schema: "sugar",
                table: "machine_downtime",
                columns: new[] { "machine_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_machine_rate_company_id_machine_id_operation_id_implement_id",
                schema: "sugar",
                table: "machine_rate",
                columns: new[] { "company_id", "machine_id", "operation_id", "implement_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_operation_procedure_company_id_code",
                schema: "sugar",
                table: "operation_procedure",
                columns: new[] { "company_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_weather_station_company_id_code",
                schema: "sugar",
                table: "weather_station",
                columns: new[] { "company_id", "code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "canal",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "field_observation",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "irrigation_record",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "machine_downtime",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "machine_rate",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "operation_procedure",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "weather_station",
                schema: "sugar");

            migrationBuilder.DropIndex(
                name: "ix_field_canal_id",
                schema: "sugar",
                table: "field");

            migrationBuilder.DropColumn(
                name: "dry_off_days",
                schema: "sugar",
                table: "settings");

            migrationBuilder.DropColumn(
                name: "machine_hours_per_day",
                schema: "sugar",
                table: "settings");

            migrationBuilder.DropColumn(
                name: "plant_cane_months",
                schema: "sugar",
                table: "settings");

            migrationBuilder.DropColumn(
                name: "ratoon_months",
                schema: "sugar",
                table: "settings");

            migrationBuilder.DropColumn(
                name: "expected_hours",
                schema: "sugar",
                table: "field_job_card");

            migrationBuilder.DropColumn(
                name: "implement_code",
                schema: "sugar",
                table: "field_job_card");

            migrationBuilder.DropColumn(
                name: "implement_id",
                schema: "sugar",
                table: "field_job_card");

            migrationBuilder.DropColumn(
                name: "machine_rate_id",
                schema: "sugar",
                table: "field_job_card");

            migrationBuilder.DropColumn(
                name: "canal_id",
                schema: "sugar",
                table: "field");

            migrationBuilder.DropColumn(
                name: "plan",
                schema: "sugar",
                table: "crop");

            migrationBuilder.DropColumn(
                name: "procedure_code",
                schema: "sugar",
                table: "crop");

            migrationBuilder.DropColumn(
                name: "procedure_id",
                schema: "sugar",
                table: "crop");
        }
    }
}
