using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Sugar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CrushingSeason : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "crushing_season",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    campaign_id = table.Column<Guid>(type: "uuid", nullable: false),
                    started_on = table.Column<DateOnly>(type: "date", nullable: true),
                    ended_on = table.Column<DateOnly>(type: "date", nullable: true),
                    plan_cane_tonnes = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    plan_sugar_tonnes = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    plan_days = table.Column<int>(type: "integer", nullable: false),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_crushing_season", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "daily_mill_report",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    season_id = table.Column<Guid>(type: "uuid", nullable: false),
                    campaign_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cane_received = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    opening_yard = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    cane_crushed = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    closing_yard = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    hours_crushed = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    pol_percent_cane = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    purity = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    fibre_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    stock_entry_id = table.Column<Guid>(type: "uuid", nullable: true),
                    stock_entry_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    outputs = table.Column<string>(type: "jsonb", nullable: false),
                    stoppages = table.Column<string>(type: "jsonb", nullable: false),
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
                    table.PrimaryKey("pk_daily_mill_report", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "mill_product",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    unit_kg = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    standard_cost = table.Column<decimal>(type: "numeric(21,4)", precision: 21, scale: 4, nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    item_code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mill_product", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_crushing_season_campaign_id",
                schema: "sugar",
                table: "crushing_season",
                column: "campaign_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_crushing_season_company_id",
                schema: "sugar",
                table: "crushing_season",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_daily_mill_report_amended_from_id",
                schema: "sugar",
                table: "daily_mill_report",
                column: "amended_from_id",
                filter: "amended_from_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_daily_mill_report_company_id_name",
                schema: "sugar",
                table: "daily_mill_report",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_daily_mill_report_company_id_posting_date",
                schema: "sugar",
                table: "daily_mill_report",
                columns: new[] { "company_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_daily_mill_report_season_id_posting_date",
                schema: "sugar",
                table: "daily_mill_report",
                columns: new[] { "season_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_mill_product_company_id_code",
                schema: "sugar",
                table: "mill_product",
                columns: new[] { "company_id", "code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "crushing_season",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "daily_mill_report",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "mill_product",
                schema: "sugar");
        }
    }
}
