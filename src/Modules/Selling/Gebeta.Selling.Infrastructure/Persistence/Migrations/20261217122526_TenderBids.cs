using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Selling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TenderBids : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "approval",
                schema: "selling",
                table: "sales_quotation",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "NotRequired");

            migrationBuilder.AddColumn<string>(
                name: "approval_requested_by",
                schema: "selling",
                table: "sales_quotation",
                type: "character varying(140)",
                maxLength: 140,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "approvals",
                schema: "selling",
                table: "sales_quotation",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "approved_at",
                schema: "selling",
                table: "sales_quotation",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "approved_by",
                schema: "selling",
                table: "sales_quotation",
                type: "character varying(140)",
                maxLength: 140,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "bid_bond_required",
                schema: "selling",
                table: "sales_quotation",
                type: "numeric(21,6)",
                precision: 21,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "product_line",
                schema: "selling",
                table: "sales_quotation",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "revision",
                schema: "selling",
                table: "sales_quotation",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "sales_owner",
                schema: "selling",
                table: "sales_quotation",
                type: "character varying(140)",
                maxLength: 140,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "tender_closing_date",
                schema: "selling",
                table: "sales_quotation",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tender_reference",
                schema: "selling",
                table: "sales_quotation",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "margin_policy",
                schema: "selling",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    default_min_percent = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: true),
                    rules = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_margin_policy", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sales_guarantee",
                schema: "selling",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    form = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    quotation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quotation_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    beneficiary = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(21,6)", precision: 21, scale: 6, nullable: false),
                    issuer = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    reference = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    expiry_date = table.Column<DateOnly>(type: "date", nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    settled_on = table.Column<DateOnly>(type: "date", nullable: true),
                    remark = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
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
                    table.PrimaryKey("pk_sales_guarantee", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_sales_quotation_company_id_approval",
                schema: "selling",
                table: "sales_quotation",
                columns: new[] { "company_id", "approval" });

            migrationBuilder.CreateIndex(
                name: "ix_margin_policy_company_id",
                schema: "selling",
                table: "margin_policy",
                column: "company_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sales_guarantee_company_id_name",
                schema: "selling",
                table: "sales_guarantee",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sales_guarantee_company_id_state_expiry_date",
                schema: "selling",
                table: "sales_guarantee",
                columns: new[] { "company_id", "state", "expiry_date" });

            migrationBuilder.CreateIndex(
                name: "ix_sales_guarantee_quotation_id",
                schema: "selling",
                table: "sales_guarantee",
                column: "quotation_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "margin_policy",
                schema: "selling");

            migrationBuilder.DropTable(
                name: "sales_guarantee",
                schema: "selling");

            migrationBuilder.DropIndex(
                name: "ix_sales_quotation_company_id_approval",
                schema: "selling",
                table: "sales_quotation");

            migrationBuilder.DropColumn(
                name: "approval",
                schema: "selling",
                table: "sales_quotation");

            migrationBuilder.DropColumn(
                name: "approval_requested_by",
                schema: "selling",
                table: "sales_quotation");

            migrationBuilder.DropColumn(
                name: "approvals",
                schema: "selling",
                table: "sales_quotation");

            migrationBuilder.DropColumn(
                name: "approved_at",
                schema: "selling",
                table: "sales_quotation");

            migrationBuilder.DropColumn(
                name: "approved_by",
                schema: "selling",
                table: "sales_quotation");

            migrationBuilder.DropColumn(
                name: "bid_bond_required",
                schema: "selling",
                table: "sales_quotation");

            migrationBuilder.DropColumn(
                name: "product_line",
                schema: "selling",
                table: "sales_quotation");

            migrationBuilder.DropColumn(
                name: "revision",
                schema: "selling",
                table: "sales_quotation");

            migrationBuilder.DropColumn(
                name: "sales_owner",
                schema: "selling",
                table: "sales_quotation");

            migrationBuilder.DropColumn(
                name: "tender_closing_date",
                schema: "selling",
                table: "sales_quotation");

            migrationBuilder.DropColumn(
                name: "tender_reference",
                schema: "selling",
                table: "sales_quotation");
        }
    }
}
