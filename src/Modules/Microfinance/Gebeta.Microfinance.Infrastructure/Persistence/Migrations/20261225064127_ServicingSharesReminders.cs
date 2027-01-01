using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Microfinance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ServicingSharesReminders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "dividend_run_id",
                schema: "microfinance",
                table: "savings_transaction",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "taken_on",
                schema: "microfinance",
                table: "savings_transaction",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "transfer_id",
                schema: "microfinance",
                table: "savings_transaction",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "early_rate",
                schema: "microfinance",
                table: "savings_product",
                type: "numeric(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "term_months",
                schema: "microfinance",
                table: "savings_product",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "deposited_on",
                schema: "microfinance",
                table: "savings_account",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "early_rate",
                schema: "microfinance",
                table: "savings_account",
                type: "numeric(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "fixed_rate",
                schema: "microfinance",
                table: "savings_account",
                type: "numeric(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "matures_on",
                schema: "microfinance",
                table: "savings_account",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "take_on_id",
                schema: "microfinance",
                table: "savings_account",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "term_months",
                schema: "microfinance",
                table: "savings_account",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "dividend_source_account_code",
                schema: "microfinance",
                table: "microfinance_settings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "3200");

            migrationBuilder.AddColumn<string>(
                name: "dividend_tax_account_code",
                schema: "microfinance",
                table: "microfinance_settings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "2400");

            migrationBuilder.AddColumn<decimal>(
                name: "dividend_tax_rate",
                schema: "microfinance",
                table: "microfinance_settings",
                type: "numeric(9,6)",
                precision: 9,
                scale: 6,
                nullable: false,
                defaultValue: 0.10m);

            migrationBuilder.AddColumn<int>(
                name: "minimum_shares",
                schema: "microfinance",
                table: "microfinance_settings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "recovery_income_account_code",
                schema: "microfinance",
                table: "microfinance_settings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "4340");

            migrationBuilder.AddColumn<int>(
                name: "reminder_days_before",
                schema: "microfinance",
                table: "microfinance_settings",
                type: "integer",
                nullable: false,
                defaultValue: 2);

            migrationBuilder.AddColumn<bool>(
                name: "reminders_enabled",
                schema: "microfinance",
                table: "microfinance_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "share_capital_account_code",
                schema: "microfinance",
                table: "microfinance_settings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "3150");

            migrationBuilder.AddColumn<decimal>(
                name: "share_value",
                schema: "microfinance",
                table: "microfinance_settings",
                type: "numeric(21,2)",
                precision: 21,
                scale: 2,
                nullable: false,
                defaultValue: 100m);

            migrationBuilder.AddColumn<string>(
                name: "sms_signature",
                schema: "microfinance",
                table: "microfinance_settings",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "take_on_account_code",
                schema: "microfinance",
                table: "microfinance_settings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "3900");

            migrationBuilder.AddColumn<string>(
                name: "language",
                schema: "microfinance",
                table: "member",
                type: "character varying(2)",
                maxLength: 2,
                nullable: false,
                defaultValue: "am");

            migrationBuilder.AddColumn<int>(
                name: "shares",
                schema: "microfinance",
                table: "member",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "penalty",
                schema: "microfinance",
                table: "loan_repayment",
                type: "numeric(21,2)",
                precision: 21,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "schedule_version",
                schema: "microfinance",
                table: "loan_repayment",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "taken_on",
                schema: "microfinance",
                table: "loan_repayment",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "frequency",
                schema: "microfinance",
                table: "loan_product",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Monthly");

            migrationBuilder.AddColumn<int>(
                name: "penalty_grace_days",
                schema: "microfinance",
                table: "loan_product",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "penalty_income_account_code",
                schema: "microfinance",
                table: "loan_product",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "4350");

            migrationBuilder.AddColumn<decimal>(
                name: "penalty_rate",
                schema: "microfinance",
                table: "loan_product",
                type: "numeric(9,6)",
                precision: 9,
                scale: 6,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "penalty_paid",
                schema: "microfinance",
                table: "loan_installment",
                type: "numeric(21,2)",
                precision: 21,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "capitalised_interest",
                schema: "microfinance",
                table: "loan",
                type: "numeric(21,2)",
                precision: 21,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "frequency",
                schema: "microfinance",
                table: "loan",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Monthly");

            migrationBuilder.AddColumn<int>(
                name: "penalty_grace_days",
                schema: "microfinance",
                table: "loan",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "penalty_income_account_code",
                schema: "microfinance",
                table: "loan",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "4350");

            migrationBuilder.AddColumn<decimal>(
                name: "penalty_rate",
                schema: "microfinance",
                table: "loan",
                type: "numeric(9,6)",
                precision: 9,
                scale: 6,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "penalty_repaid",
                schema: "microfinance",
                table: "loan",
                type: "numeric(21,2)",
                precision: 21,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "recovered_amount",
                schema: "microfinance",
                table: "loan",
                type: "numeric(21,2)",
                precision: 21,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "reschedule_id",
                schema: "microfinance",
                table: "loan",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reschedule_reason",
                schema: "microfinance",
                table: "loan",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "rescheduled_on",
                schema: "microfinance",
                table: "loan",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "reschedules",
                schema: "microfinance",
                table: "loan",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "take_on_reference",
                schema: "microfinance",
                table: "loan",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "taken_on",
                schema: "microfinance",
                table: "loan",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateOnly>(
                name: "taken_on_on",
                schema: "microfinance",
                table: "loan",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "dividend_run",
                schema: "microfinance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    from = table.Column<DateOnly>(type: "date", nullable: false),
                    to = table.Column<DateOnly>(type: "date", nullable: false),
                    declared = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    gross = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    tax = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    tax_rate = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    members = table.Column<int>(type: "integer", nullable: false),
                    reference = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    savings_product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    savings_product_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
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
                    table.PrimaryKey("pk_dividend_run", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "loan_recovery",
                schema: "microfinance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    loan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    loan_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    member_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    cash_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    income_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reference = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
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
                    table.PrimaryKey("pk_loan_recovery", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "share_transaction",
                schema: "microfinance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    member_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    shares = table.Column<int>(type: "integer", nullable: false),
                    share_value = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    cash_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    share_capital_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reference = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    taken_on = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_share_transaction", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sms_message",
                schema: "microfinance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    loan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    loan_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    installment_number = table.Column<int>(type: "integer", nullable: false),
                    due_on = table.Column<DateOnly>(type: "date", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    language = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    text = table.Column<string>(type: "character varying(480)", maxLength: 480, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    error = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sms_message", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_savings_transaction_dividend_run_id",
                schema: "microfinance",
                table: "savings_transaction",
                column: "dividend_run_id",
                filter: "dividend_run_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_savings_account_matures_on",
                schema: "microfinance",
                table: "savings_account",
                column: "matures_on",
                filter: "matures_on IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_dividend_run_amended_from_id",
                schema: "microfinance",
                table: "dividend_run",
                column: "amended_from_id",
                filter: "amended_from_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_dividend_run_company_id_name",
                schema: "microfinance",
                table: "dividend_run",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_dividend_run_company_id_posting_date",
                schema: "microfinance",
                table: "dividend_run",
                columns: new[] { "company_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_loan_recovery_amended_from_id",
                schema: "microfinance",
                table: "loan_recovery",
                column: "amended_from_id",
                filter: "amended_from_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_loan_recovery_company_id_name",
                schema: "microfinance",
                table: "loan_recovery",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_loan_recovery_company_id_posting_date",
                schema: "microfinance",
                table: "loan_recovery",
                columns: new[] { "company_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_loan_recovery_loan_id_posting_date",
                schema: "microfinance",
                table: "loan_recovery",
                columns: new[] { "loan_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_share_transaction_amended_from_id",
                schema: "microfinance",
                table: "share_transaction",
                column: "amended_from_id",
                filter: "amended_from_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_share_transaction_company_id_member_id_posting_date",
                schema: "microfinance",
                table: "share_transaction",
                columns: new[] { "company_id", "member_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_share_transaction_company_id_name",
                schema: "microfinance",
                table: "share_transaction",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_share_transaction_company_id_posting_date",
                schema: "microfinance",
                table: "share_transaction",
                columns: new[] { "company_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_sms_message_company_id_created_at",
                schema: "microfinance",
                table: "sms_message",
                columns: new[] { "company_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_sms_message_loan_id_installment_number_kind",
                schema: "microfinance",
                table: "sms_message",
                columns: new[] { "loan_id", "installment_number", "kind" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dividend_run",
                schema: "microfinance");

            migrationBuilder.DropTable(
                name: "loan_recovery",
                schema: "microfinance");

            migrationBuilder.DropTable(
                name: "share_transaction",
                schema: "microfinance");

            migrationBuilder.DropTable(
                name: "sms_message",
                schema: "microfinance");

            migrationBuilder.DropIndex(
                name: "ix_savings_transaction_dividend_run_id",
                schema: "microfinance",
                table: "savings_transaction");

            migrationBuilder.DropIndex(
                name: "ix_savings_account_matures_on",
                schema: "microfinance",
                table: "savings_account");

            migrationBuilder.DropColumn(
                name: "dividend_run_id",
                schema: "microfinance",
                table: "savings_transaction");

            migrationBuilder.DropColumn(
                name: "taken_on",
                schema: "microfinance",
                table: "savings_transaction");

            migrationBuilder.DropColumn(
                name: "transfer_id",
                schema: "microfinance",
                table: "savings_transaction");

            migrationBuilder.DropColumn(
                name: "early_rate",
                schema: "microfinance",
                table: "savings_product");

            migrationBuilder.DropColumn(
                name: "term_months",
                schema: "microfinance",
                table: "savings_product");

            migrationBuilder.DropColumn(
                name: "deposited_on",
                schema: "microfinance",
                table: "savings_account");

            migrationBuilder.DropColumn(
                name: "early_rate",
                schema: "microfinance",
                table: "savings_account");

            migrationBuilder.DropColumn(
                name: "fixed_rate",
                schema: "microfinance",
                table: "savings_account");

            migrationBuilder.DropColumn(
                name: "matures_on",
                schema: "microfinance",
                table: "savings_account");

            migrationBuilder.DropColumn(
                name: "take_on_id",
                schema: "microfinance",
                table: "savings_account");

            migrationBuilder.DropColumn(
                name: "term_months",
                schema: "microfinance",
                table: "savings_account");

            migrationBuilder.DropColumn(
                name: "dividend_source_account_code",
                schema: "microfinance",
                table: "microfinance_settings");

            migrationBuilder.DropColumn(
                name: "dividend_tax_account_code",
                schema: "microfinance",
                table: "microfinance_settings");

            migrationBuilder.DropColumn(
                name: "dividend_tax_rate",
                schema: "microfinance",
                table: "microfinance_settings");

            migrationBuilder.DropColumn(
                name: "minimum_shares",
                schema: "microfinance",
                table: "microfinance_settings");

            migrationBuilder.DropColumn(
                name: "recovery_income_account_code",
                schema: "microfinance",
                table: "microfinance_settings");

            migrationBuilder.DropColumn(
                name: "reminder_days_before",
                schema: "microfinance",
                table: "microfinance_settings");

            migrationBuilder.DropColumn(
                name: "reminders_enabled",
                schema: "microfinance",
                table: "microfinance_settings");

            migrationBuilder.DropColumn(
                name: "share_capital_account_code",
                schema: "microfinance",
                table: "microfinance_settings");

            migrationBuilder.DropColumn(
                name: "share_value",
                schema: "microfinance",
                table: "microfinance_settings");

            migrationBuilder.DropColumn(
                name: "sms_signature",
                schema: "microfinance",
                table: "microfinance_settings");

            migrationBuilder.DropColumn(
                name: "take_on_account_code",
                schema: "microfinance",
                table: "microfinance_settings");

            migrationBuilder.DropColumn(
                name: "language",
                schema: "microfinance",
                table: "member");

            migrationBuilder.DropColumn(
                name: "shares",
                schema: "microfinance",
                table: "member");

            migrationBuilder.DropColumn(
                name: "penalty",
                schema: "microfinance",
                table: "loan_repayment");

            migrationBuilder.DropColumn(
                name: "schedule_version",
                schema: "microfinance",
                table: "loan_repayment");

            migrationBuilder.DropColumn(
                name: "taken_on",
                schema: "microfinance",
                table: "loan_repayment");

            migrationBuilder.DropColumn(
                name: "frequency",
                schema: "microfinance",
                table: "loan_product");

            migrationBuilder.DropColumn(
                name: "penalty_grace_days",
                schema: "microfinance",
                table: "loan_product");

            migrationBuilder.DropColumn(
                name: "penalty_income_account_code",
                schema: "microfinance",
                table: "loan_product");

            migrationBuilder.DropColumn(
                name: "penalty_rate",
                schema: "microfinance",
                table: "loan_product");

            migrationBuilder.DropColumn(
                name: "penalty_paid",
                schema: "microfinance",
                table: "loan_installment");

            migrationBuilder.DropColumn(
                name: "capitalised_interest",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "frequency",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "penalty_grace_days",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "penalty_income_account_code",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "penalty_rate",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "penalty_repaid",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "recovered_amount",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "reschedule_id",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "reschedule_reason",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "rescheduled_on",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "reschedules",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "take_on_reference",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "taken_on",
                schema: "microfinance",
                table: "loan");

            migrationBuilder.DropColumn(
                name: "taken_on_on",
                schema: "microfinance",
                table: "loan");
        }
    }
}
