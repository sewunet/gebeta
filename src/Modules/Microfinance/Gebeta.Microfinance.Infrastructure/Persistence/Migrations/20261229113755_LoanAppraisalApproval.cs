using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Microfinance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LoanAppraisalApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "allow_self_approval",
                schema: "microfinance",
                table: "microfinance_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "committee_threshold",
                schema: "microfinance",
                table: "microfinance_settings",
                type: "numeric(21,2)",
                precision: 21,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "require_appraisal",
                schema: "microfinance",
                table: "microfinance_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "require_signed_agreement",
                schema: "microfinance",
                table: "microfinance_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<decimal>(
                name: "max_debt_service_ratio",
                schema: "microfinance",
                table: "loan_product",
                type: "numeric(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "agreement_recorded_by",
                schema: "microfinance",
                table: "loan",
                type: "character varying(140)",
                maxLength: 140,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "agreement_reference",
                schema: "microfinance",
                table: "loan",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "agreement_signed_on",
                schema: "microfinance",
                table: "loan",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "appraisal_notes",
                schema: "microfinance",
                table: "loan",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "appraised_by",
                schema: "microfinance",
                table: "loan",
                type: "character varying(140)",
                maxLength: 140,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "appraised_on",
                schema: "microfinance",
                table: "loan",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "approval_note",
                schema: "microfinance",
                table: "loan",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "approved_on",
                schema: "microfinance",
                table: "loan",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "committee_reference",
                schema: "microfinance",
                table: "loan",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "debt_service_ratio",
                schema: "microfinance",
                table: "loan",
                type: "numeric(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "existing_instalments",
                schema: "microfinance",
                table: "loan",
                type: "numeric(21,2)",
                precision: 21,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "max_eligible_amount",
                schema: "microfinance",
                table: "loan",
                type: "numeric(21,2)",
                precision: 21,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "monthly_income",
                schema: "microfinance",
                table: "loan",
                type: "numeric(21,2)",
                precision: 21,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "other_obligations",
                schema: "microfinance",
                table: "loan",
                type: "numeric(21,2)",
                precision: 21,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "recommended_amount",
                schema: "microfinance",
                table: "loan",
                type: "numeric(21,2)",
                precision: 21,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "rejected_by",
                schema: "microfinance",
                table: "loan",
                type: "character varying(140)",
                maxLength: 140,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "rejected_on",
                schema: "microfinance",
                table: "loan",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "rejection_reason",
                schema: "microfinance",
                table: "loan",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "requested_amount",
                schema: "microfinance",
                table: "loan",
                type: "numeric(21,2)",
                precision: 21,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            // Loans made before the appraisal step were approved for what was asked.
            migrationBuilder.Sql("UPDATE microfinance.loan SET requested_amount = principal;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "allow_self_approval",
                schema: "microfinance",
                table: "microfinance_settings");

            migrationBuilder.DropColumn(
                name: "committee_threshold",
                schema: "microfinance",
                table: "microfinance_settings");

            migrationBuilder.DropColumn(
                name: "require_appraisal",
                schema: "microfinance",
                table: "microfinance_settings");

            migrationBuilder.DropColumn(
                name: "require_signed_agreement",
                schema: "microfinance",
                table: "microfinance_settings");

            migrationBuilder.DropColumn(
                name: "max_debt_service_ratio",
                schema: "microfinance",
                table: "loan_product");

            migrationBuilder.DropColumn(
                name: "agreement_recorded_by",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "agreement_reference",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "agreement_signed_on",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "appraisal_notes",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "appraised_by",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "appraised_on",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "approval_note",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "approved_on",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "committee_reference",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "debt_service_ratio",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "existing_instalments",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "max_eligible_amount",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "monthly_income",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "other_obligations",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "recommended_amount",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "rejected_by",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "rejected_on",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "rejection_reason",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "requested_amount",
                schema: "microfinance",
                table: "loan");
        }
    }
}
