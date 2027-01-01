using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Microfinance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialMicrofinance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "microfinance");

            migrationBuilder.CreateTable(
                name: "audit_change",
                schema: "microfinance",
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
                name: "inbox_message",
                schema: "microfinance",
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
                name: "interest_run",
                schema: "microfinance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    from = table.Column<DateOnly>(type: "date", nullable: false),
                    annual_rate = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    accounts = table.Column<int>(type: "integer", nullable: false),
                    gross = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    tax = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    previous_to = table.Column<DateOnly>(type: "date", nullable: true),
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
                    table.PrimaryKey("pk_interest_run", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "loan",
                schema: "microfinance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    member_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    loan_officer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    loan_officer_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    principal = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    annual_rate = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    term_months = table.Column<int>(type: "integer", nullable: false),
                    purpose = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    service_fee = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    portfolio_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    interest_income_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fee_income_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    approved_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    disbursed_on = table.Column<DateOnly>(type: "date", nullable: true),
                    first_repayment_on = table.Column<DateOnly>(type: "date", nullable: true),
                    disbursed_from_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    principal_repaid = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    interest_repaid = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    closed_on = table.Column<DateOnly>(type: "date", nullable: true),
                    written_off_on = table.Column<DateOnly>(type: "date", nullable: true),
                    written_off_amount = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: true),
                    write_off_reference = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    write_off_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("pk_loan", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "loan_guarantor",
                schema: "microfinance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    loan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    member_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_loan_guarantor", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "loan_installment",
                schema: "microfinance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    loan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    due_on = table.Column<DateOnly>(type: "date", nullable: false),
                    principal = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    interest = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    principal_paid = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    interest_paid = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    interest_waived = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_loan_installment", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "loan_product",
                schema: "microfinance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    annual_rate = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    min_amount = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    max_amount = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: true),
                    max_term_months = table.Column<int>(type: "integer", nullable: false),
                    service_fee_rate = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    required_savings_rate = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    guarantors_required = table.Column<int>(type: "integer", nullable: false),
                    portfolio_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    interest_income_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fee_income_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_loan_product", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "loan_repayment",
                schema: "microfinance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    loan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    loan_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    member_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    principal = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    interest = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    cash_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reference = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    allocation = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: false),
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
                    table.PrimaryKey("pk_loan_repayment", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "member",
                schema: "microfinance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    first_name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    father_name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    grandfather_name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    gender = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    date_of_birth = table.Column<DateOnly>(type: "date", nullable: true),
                    phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    national_id = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    address = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    joined_on = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    exited_on = table.Column<DateOnly>(type: "date", nullable: true),
                    employer = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    group_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    remark = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_member", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "microfinance_settings",
                schema: "microfinance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    special_mention_days = table.Column<int>(type: "integer", nullable: false),
                    substandard_days = table.Column<int>(type: "integer", nullable: false),
                    doubtful_days = table.Column<int>(type: "integer", nullable: false),
                    loss_days = table.Column<int>(type: "integer", nullable: false),
                    pass_rate = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    special_mention_rate = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    substandard_rate = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    doubtful_rate = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    loss_rate = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    provision_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    provision_expense_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_microfinance_settings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "naming_series_counter",
                schema: "microfinance",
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
                schema: "microfinance",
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
                name: "provision_run",
                schema: "microfinance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    portfolio = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    required = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    booked_before = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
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
                    table.PrimaryKey("pk_provision_run", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "savings_account",
                schema: "microfinance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    member_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    opened_on = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    closed_on = table.Column<DateOnly>(type: "date", nullable: true),
                    balance = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    interest_posted_to = table.Column<DateOnly>(type: "date", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_savings_account", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "savings_product",
                schema: "microfinance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    annual_rate = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    minimum_balance = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    interest_tax_rate = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    interest_expense_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    tax_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_savings_product", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "savings_transaction",
                schema: "microfinance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    member_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    gross_interest = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: true),
                    tax = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: true),
                    cash_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    reference = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    interest_run_id = table.Column<Guid>(type: "uuid", nullable: true),
                    closes = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_savings_transaction", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_change_entity",
                schema: "microfinance",
                table: "audit_change",
                columns: new[] { "entity_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_interest_run_amended_from_id",
                schema: "microfinance",
                table: "interest_run",
                column: "amended_from_id",
                filter: "amended_from_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_interest_run_company_id_name",
                schema: "microfinance",
                table: "interest_run",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_interest_run_company_id_posting_date",
                schema: "microfinance",
                table: "interest_run",
                columns: new[] { "company_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_interest_run_product_id_posting_date",
                schema: "microfinance",
                table: "interest_run",
                columns: new[] { "product_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_loan_amended_from_id",
                schema: "microfinance",
                table: "loan",
                column: "amended_from_id",
                filter: "amended_from_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_loan_company_id_name",
                schema: "microfinance",
                table: "loan",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_loan_company_id_posting_date",
                schema: "microfinance",
                table: "loan",
                columns: new[] { "company_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_loan_company_id_status",
                schema: "microfinance",
                table: "loan",
                columns: new[] { "company_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_loan_member_id",
                schema: "microfinance",
                table: "loan",
                column: "member_id");

            migrationBuilder.CreateIndex(
                name: "ix_loan_guarantor_loan_id_member_id",
                schema: "microfinance",
                table: "loan_guarantor",
                columns: new[] { "loan_id", "member_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_loan_guarantor_member_id",
                schema: "microfinance",
                table: "loan_guarantor",
                column: "member_id");

            migrationBuilder.CreateIndex(
                name: "ix_loan_installment_due_on",
                schema: "microfinance",
                table: "loan_installment",
                column: "due_on");

            migrationBuilder.CreateIndex(
                name: "ix_loan_installment_loan_id_number",
                schema: "microfinance",
                table: "loan_installment",
                columns: new[] { "loan_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_loan_product_company_id_code",
                schema: "microfinance",
                table: "loan_product",
                columns: new[] { "company_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_loan_repayment_amended_from_id",
                schema: "microfinance",
                table: "loan_repayment",
                column: "amended_from_id",
                filter: "amended_from_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_loan_repayment_company_id_name",
                schema: "microfinance",
                table: "loan_repayment",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_loan_repayment_company_id_posting_date",
                schema: "microfinance",
                table: "loan_repayment",
                columns: new[] { "company_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_loan_repayment_loan_id_posting_date",
                schema: "microfinance",
                table: "loan_repayment",
                columns: new[] { "loan_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_member_company_id_branch_id",
                schema: "microfinance",
                table: "member",
                columns: new[] { "company_id", "branch_id" });

            migrationBuilder.CreateIndex(
                name: "ix_member_company_id_national_id",
                schema: "microfinance",
                table: "member",
                columns: new[] { "company_id", "national_id" },
                unique: true,
                filter: "national_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_member_company_id_number",
                schema: "microfinance",
                table: "member",
                columns: new[] { "company_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_microfinance_settings_company_id",
                schema: "microfinance",
                table: "microfinance_settings",
                column: "company_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outbox_message_pending",
                schema: "microfinance",
                table: "outbox_message",
                column: "occurred_at",
                filter: "processed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_provision_run_amended_from_id",
                schema: "microfinance",
                table: "provision_run",
                column: "amended_from_id",
                filter: "amended_from_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_provision_run_company_id_name",
                schema: "microfinance",
                table: "provision_run",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_provision_run_company_id_posting_date",
                schema: "microfinance",
                table: "provision_run",
                columns: new[] { "company_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_savings_account_company_id_number",
                schema: "microfinance",
                table: "savings_account",
                columns: new[] { "company_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_savings_account_member_id_product_id",
                schema: "microfinance",
                table: "savings_account",
                columns: new[] { "member_id", "product_id" },
                unique: true,
                filter: "status = 'Open'");

            migrationBuilder.CreateIndex(
                name: "ix_savings_account_product_id",
                schema: "microfinance",
                table: "savings_account",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_savings_product_company_id_code",
                schema: "microfinance",
                table: "savings_product",
                columns: new[] { "company_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_savings_transaction_account_id_posting_date",
                schema: "microfinance",
                table: "savings_transaction",
                columns: new[] { "account_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_savings_transaction_amended_from_id",
                schema: "microfinance",
                table: "savings_transaction",
                column: "amended_from_id",
                filter: "amended_from_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_savings_transaction_company_id_name",
                schema: "microfinance",
                table: "savings_transaction",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_savings_transaction_company_id_posting_date",
                schema: "microfinance",
                table: "savings_transaction",
                columns: new[] { "company_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_savings_transaction_interest_run_id",
                schema: "microfinance",
                table: "savings_transaction",
                column: "interest_run_id",
                filter: "interest_run_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit_change",
                schema: "microfinance");

            migrationBuilder.DropTable(
                name: "inbox_message",
                schema: "microfinance");

            migrationBuilder.DropTable(
                name: "interest_run",
                schema: "microfinance");

            migrationBuilder.DropTable(
                name: "loan",
                schema: "microfinance");

            migrationBuilder.DropTable(
                name: "loan_guarantor",
                schema: "microfinance");

            migrationBuilder.DropTable(
                name: "loan_installment",
                schema: "microfinance");

            migrationBuilder.DropTable(
                name: "loan_product",
                schema: "microfinance");

            migrationBuilder.DropTable(
                name: "loan_repayment",
                schema: "microfinance");

            migrationBuilder.DropTable(
                name: "member",
                schema: "microfinance");

            migrationBuilder.DropTable(
                name: "microfinance_settings",
                schema: "microfinance");

            migrationBuilder.DropTable(
                name: "naming_series_counter",
                schema: "microfinance");

            migrationBuilder.DropTable(
                name: "outbox_message",
                schema: "microfinance");

            migrationBuilder.DropTable(
                name: "provision_run",
                schema: "microfinance");

            migrationBuilder.DropTable(
                name: "savings_account",
                schema: "microfinance");

            migrationBuilder.DropTable(
                name: "savings_product",
                schema: "microfinance");

            migrationBuilder.DropTable(
                name: "savings_transaction",
                schema: "microfinance");
        }
    }
}
