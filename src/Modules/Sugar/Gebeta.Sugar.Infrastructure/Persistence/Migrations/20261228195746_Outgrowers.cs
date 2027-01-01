using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Sugar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Outgrowers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "factory_cut",
                schema: "sugar",
                table: "weighbridge_ticket",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "factory_hauled",
                schema: "sugar",
                table: "weighbridge_ticket",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "grower_id",
                schema: "sugar",
                table: "weighbridge_ticket",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "payment_run_id",
                schema: "sugar",
                table: "weighbridge_ticket",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "pol",
                schema: "sugar",
                table: "weighbridge_ticket",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                schema: "sugar",
                table: "weighbridge_ticket",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<string>(
                name: "cane_account_code",
                schema: "sugar",
                table: "settings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "grower_advances_account_code",
                schema: "sugar",
                table: "settings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "grower_payable_account_code",
                schema: "sugar",
                table: "settings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "levy_payable_account_code",
                schema: "sugar",
                table: "settings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "services_income_account_code",
                schema: "sugar",
                table: "settings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "withholding_account_code",
                schema: "sugar",
                table: "settings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "charge_to_grower",
                schema: "sugar",
                table: "field_job_card",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "grower_id",
                schema: "sugar",
                table: "field_job_card",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "payment_run_id",
                schema: "sugar",
                table: "field_job_card",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                schema: "sugar",
                table: "field_job_card",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<Guid>(
                name: "grower_id",
                schema: "sugar",
                table: "field",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "grower_name",
                schema: "sugar",
                table: "field",
                type: "character varying(140)",
                maxLength: 140,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "grower_id",
                schema: "sugar",
                table: "crop",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "cane_payment_run",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    campaign_id = table.Column<Guid>(type: "uuid", nullable: false),
                    campaign_name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    period_to = table.Column<DateOnly>(type: "date", nullable: false),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    paid_on = table.Column<DateOnly>(type: "date", nullable: true),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    paid_from_account = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    payment_reference = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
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
                    table.PrimaryKey("pk_cane_payment_run", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "cane_price",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    campaign_id = table.Column<Guid>(type: "uuid", nullable: false),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    price_per_tonne = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    base_pol = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    premium_per_point = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    deduction_per_point = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    cutting_per_tonne = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    haulage_per_tonne = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cane_price", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "grower",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    tin = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    is_subject_to_withholding = table.Column<bool>(type: "boolean", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    cooperative_id = table.Column<Guid>(type: "uuid", nullable: true),
                    levy_per_tonne = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    pay_to_cooperative = table.Column<bool>(type: "boolean", nullable: false),
                    contract_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    contract_date = table.Column<DateOnly>(type: "date", nullable: true),
                    land_ha = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    village = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    bank_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    bank_account = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_grower", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "grower_advance",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    grower_id = table.Column<Guid>(type: "uuid", nullable: false),
                    grower_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    grower_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    paid_from_account = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    recovered = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    from_run_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("pk_grower_advance", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_weighbridge_ticket_grower_id_payment_run_id",
                schema: "sugar",
                table: "weighbridge_ticket",
                columns: new[] { "grower_id", "payment_run_id" },
                filter: "grower_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_field_job_card_grower_id_payment_run_id",
                schema: "sugar",
                table: "field_job_card",
                columns: new[] { "grower_id", "payment_run_id" },
                filter: "grower_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_field_grower_id",
                schema: "sugar",
                table: "field",
                column: "grower_id",
                filter: "grower_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_cane_payment_run_amended_from_id",
                schema: "sugar",
                table: "cane_payment_run",
                column: "amended_from_id",
                filter: "amended_from_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_cane_payment_run_campaign_id",
                schema: "sugar",
                table: "cane_payment_run",
                column: "campaign_id");

            migrationBuilder.CreateIndex(
                name: "ix_cane_payment_run_company_id_name",
                schema: "sugar",
                table: "cane_payment_run",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cane_payment_run_company_id_posting_date",
                schema: "sugar",
                table: "cane_payment_run",
                columns: new[] { "company_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_cane_price_campaign_id_effective_from",
                schema: "sugar",
                table: "cane_price",
                columns: new[] { "campaign_id", "effective_from" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cane_price_company_id",
                schema: "sugar",
                table: "cane_price",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_grower_company_id_code",
                schema: "sugar",
                table: "grower",
                columns: new[] { "company_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_grower_company_id_party_id",
                schema: "sugar",
                table: "grower",
                columns: new[] { "company_id", "party_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_grower_cooperative_id",
                schema: "sugar",
                table: "grower",
                column: "cooperative_id",
                filter: "cooperative_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_grower_advance_amended_from_id",
                schema: "sugar",
                table: "grower_advance",
                column: "amended_from_id",
                filter: "amended_from_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_grower_advance_company_id_name",
                schema: "sugar",
                table: "grower_advance",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_grower_advance_company_id_posting_date",
                schema: "sugar",
                table: "grower_advance",
                columns: new[] { "company_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_grower_advance_from_run_id",
                schema: "sugar",
                table: "grower_advance",
                column: "from_run_id",
                filter: "from_run_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_grower_advance_grower_id",
                schema: "sugar",
                table: "grower_advance",
                column: "grower_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cane_payment_run",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "cane_price",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "grower",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "grower_advance",
                schema: "sugar");

            migrationBuilder.DropIndex(
                name: "ix_weighbridge_ticket_grower_id_payment_run_id",
                schema: "sugar",
                table: "weighbridge_ticket");

            migrationBuilder.DropIndex(
                name: "ix_field_job_card_grower_id_payment_run_id",
                schema: "sugar",
                table: "field_job_card");

            migrationBuilder.DropIndex(
                name: "ix_field_grower_id",
                schema: "sugar",
                table: "field");

            migrationBuilder.DropColumn(
                name: "factory_cut",
                schema: "sugar",
                table: "weighbridge_ticket");

            migrationBuilder.DropColumn(
                name: "factory_hauled",
                schema: "sugar",
                table: "weighbridge_ticket");

            migrationBuilder.DropColumn(
                name: "grower_id",
                schema: "sugar",
                table: "weighbridge_ticket");

            migrationBuilder.DropColumn(
                name: "payment_run_id",
                schema: "sugar",
                table: "weighbridge_ticket");

            migrationBuilder.DropColumn(
                name: "pol",
                schema: "sugar",
                table: "weighbridge_ticket");

            migrationBuilder.DropColumn(
                name: "xmin",
                schema: "sugar",
                table: "weighbridge_ticket");

            migrationBuilder.DropColumn(
                name: "cane_account_code",
                schema: "sugar",
                table: "settings");

            migrationBuilder.DropColumn(
                name: "grower_advances_account_code",
                schema: "sugar",
                table: "settings");

            migrationBuilder.DropColumn(
                name: "grower_payable_account_code",
                schema: "sugar",
                table: "settings");

            migrationBuilder.DropColumn(
                name: "levy_payable_account_code",
                schema: "sugar",
                table: "settings");

            migrationBuilder.DropColumn(
                name: "services_income_account_code",
                schema: "sugar",
                table: "settings");

            migrationBuilder.DropColumn(
                name: "withholding_account_code",
                schema: "sugar",
                table: "settings");

            migrationBuilder.DropColumn(
                name: "charge_to_grower",
                schema: "sugar",
                table: "field_job_card");

            migrationBuilder.DropColumn(
                name: "grower_id",
                schema: "sugar",
                table: "field_job_card");

            migrationBuilder.DropColumn(
                name: "payment_run_id",
                schema: "sugar",
                table: "field_job_card");

            migrationBuilder.DropColumn(
                name: "xmin",
                schema: "sugar",
                table: "field_job_card");

            migrationBuilder.DropColumn(
                name: "grower_id",
                schema: "sugar",
                table: "field");

            migrationBuilder.DropColumn(
                name: "grower_name",
                schema: "sugar",
                table: "field");

            migrationBuilder.DropColumn(
                name: "grower_id",
                schema: "sugar",
                table: "crop");
        }
    }
}
