using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Microfinance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LoanEligibility : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "max_days_in_arrears",
                schema: "microfinance",
                table: "microfinance_settings",
                type: "integer",
                nullable: true);

            // As for a new institution: no new loan while another has an instalment past due.
            migrationBuilder.Sql("UPDATE microfinance.microfinance_settings SET max_days_in_arrears = 0;");

            migrationBuilder.AddColumn<int>(
                name: "max_open_loans",
                schema: "microfinance",
                table: "microfinance_settings",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "require_kyc",
                schema: "microfinance",
                table: "microfinance_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "require_minimum_shares",
                schema: "microfinance",
                table: "microfinance_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "min_membership_months",
                schema: "microfinance",
                table: "loan_product",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "max_days_in_arrears",
                schema: "microfinance",
                table: "microfinance_settings");

            migrationBuilder.DropColumn(
                name: "max_open_loans",
                schema: "microfinance",
                table: "microfinance_settings");

            migrationBuilder.DropColumn(
                name: "require_kyc",
                schema: "microfinance",
                table: "microfinance_settings");

            migrationBuilder.DropColumn(
                name: "require_minimum_shares",
                schema: "microfinance",
                table: "microfinance_settings");

            migrationBuilder.DropColumn(
                name: "min_membership_months",
                schema: "microfinance",
                table: "loan_product");
        }
    }
}
