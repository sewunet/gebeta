using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Buying.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class QuotationsApprovals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "approval",
                schema: "buying",
                table: "purchase_order",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "NotRequired");

            migrationBuilder.AddColumn<string>(
                name: "approval_requested_by",
                schema: "buying",
                table: "purchase_order",
                type: "character varying(140)",
                maxLength: 140,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "approved_at",
                schema: "buying",
                table: "purchase_order",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "approved_by",
                schema: "buying",
                table: "purchase_order",
                type: "character varying(140)",
                maxLength: 140,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reject_reason",
                schema: "buying",
                table: "purchase_order",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "rfq_number",
                schema: "buying",
                table: "purchase_order",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "purchase_approval_policy",
                schema: "buying",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    threshold = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_approval_policy", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "request_for_quotation",
                schema: "buying",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    closing_date = table.Column<DateOnly>(type: "date", nullable: false),
                    required_by = table.Column<DateOnly>(type: "date", nullable: false),
                    material_request_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    terms = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    awards = table.Column<string>(type: "jsonb", nullable: false),
                    invited = table.Column<string>(type: "jsonb", nullable: false),
                    lines = table.Column<string>(type: "jsonb", nullable: false),
                    orders = table.Column<string>(type: "jsonb", nullable: false),
                    quotations = table.Column<string>(type: "jsonb", nullable: false),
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
                    table.PrimaryKey("pk_request_for_quotation", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_purchase_approval_policy_company_id",
                schema: "buying",
                table: "purchase_approval_policy",
                column: "company_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_request_for_quotation_company_id_name",
                schema: "buying",
                table: "request_for_quotation",
                columns: new[] { "company_id", "name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "purchase_approval_policy",
                schema: "buying");

            migrationBuilder.DropTable(
                name: "request_for_quotation",
                schema: "buying");

            migrationBuilder.DropColumn(
                name: "approval",
                schema: "buying",
                table: "purchase_order");

            migrationBuilder.DropColumn(
                name: "approval_requested_by",
                schema: "buying",
                table: "purchase_order");

            migrationBuilder.DropColumn(
                name: "approved_at",
                schema: "buying",
                table: "purchase_order");

            migrationBuilder.DropColumn(
                name: "approved_by",
                schema: "buying",
                table: "purchase_order");

            migrationBuilder.DropColumn(
                name: "reject_reason",
                schema: "buying",
                table: "purchase_order");

            migrationBuilder.DropColumn(
                name: "rfq_number",
                schema: "buying",
                table: "purchase_order");
        }
    }
}
