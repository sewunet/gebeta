using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Assets.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialAssets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "assets");

            migrationBuilder.CreateTable(
                name: "asset",
                schema: "assets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tag_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    location = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    custodian = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    parent_asset_id = table.Column<Guid>(type: "uuid", nullable: true),
                    purchase_reference = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    cost = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    residual_value = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    method = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    useful_life_months = table.Column<int>(type: "integer", nullable: false),
                    declining_rate_percent = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: true),
                    depreciation_start = table.Column<DateOnly>(type: "date", nullable: false),
                    opening_accumulated_depreciation = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    accumulated_depreciation = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    depreciated_up_to = table.Column<DateOnly>(type: "date", nullable: true),
                    disposed_on = table.Column<DateOnly>(type: "date", nullable: true),
                    disposal_method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    disposal_proceeds = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: true),
                    proceeds_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    disposal_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    disposal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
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
                    table.PrimaryKey("pk_asset", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "asset_category",
                schema: "assets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    asset_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    accumulated_depreciation_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    depreciation_expense_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    method = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    useful_life_months = table.Column<int>(type: "integer", nullable: false),
                    declining_rate_percent = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: true),
                    tax_class = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asset_category", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "audit_change",
                schema: "assets",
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
                name: "depreciation_run",
                schema: "assets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    label = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    start = table.Column<DateOnly>(type: "date", nullable: false),
                    end = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    cancel_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    lines = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_depreciation_run", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "inbox_message",
                schema: "assets",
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
                schema: "assets",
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
                schema: "assets",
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

            migrationBuilder.CreateIndex(
                name: "ix_asset_category_id",
                schema: "assets",
                table: "asset",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_asset_company_id_name",
                schema: "assets",
                table: "asset",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_asset_parent_asset_id",
                schema: "assets",
                table: "asset",
                column: "parent_asset_id",
                filter: "parent_asset_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_asset_category_company_id_code",
                schema: "assets",
                table: "asset_category",
                columns: new[] { "company_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_audit_change_entity",
                schema: "assets",
                table: "audit_change",
                columns: new[] { "entity_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_depreciation_run_company_id_start",
                schema: "assets",
                table: "depreciation_run",
                columns: new[] { "company_id", "start" },
                unique: true,
                filter: "status = 'Posted'");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_message_pending",
                schema: "assets",
                table: "outbox_message",
                column: "occurred_at",
                filter: "processed_at IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "asset",
                schema: "assets");

            migrationBuilder.DropTable(
                name: "asset_category",
                schema: "assets");

            migrationBuilder.DropTable(
                name: "audit_change",
                schema: "assets");

            migrationBuilder.DropTable(
                name: "depreciation_run",
                schema: "assets");

            migrationBuilder.DropTable(
                name: "inbox_message",
                schema: "assets");

            migrationBuilder.DropTable(
                name: "naming_series_counter",
                schema: "assets");

            migrationBuilder.DropTable(
                name: "outbox_message",
                schema: "assets");
        }
    }
}
