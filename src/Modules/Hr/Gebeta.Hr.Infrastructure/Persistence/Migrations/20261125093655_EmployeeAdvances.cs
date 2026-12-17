using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Hr.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EmployeeAdvances : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "advance_id",
                schema: "hr",
                table: "per_diem_claim",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "advance_number",
                schema: "hr",
                table: "per_diem_claim",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "from_advance",
                schema: "hr",
                table: "per_diem_claim",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "employee_advance",
                schema: "hr",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    purpose = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    settle_by = table.Column<DateOnly>(type: "date", nullable: false),
                    approval = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    approved_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reject_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    paid_on = table.Column<DateOnly>(type: "date", nullable: true),
                    paid_from_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    payment_reference = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    settlements = table.Column<string>(type: "jsonb", nullable: false),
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
                    table.PrimaryKey("pk_employee_advance", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_per_diem_claim_advance_id",
                schema: "hr",
                table: "per_diem_claim",
                column: "advance_id",
                filter: "advance_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_employee_advance_company_id_name",
                schema: "hr",
                table: "employee_advance",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_employee_advance_employee_id",
                schema: "hr",
                table: "employee_advance",
                column: "employee_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "employee_advance",
                schema: "hr");

            migrationBuilder.DropIndex(
                name: "ix_per_diem_claim_advance_id",
                schema: "hr",
                table: "per_diem_claim");

            migrationBuilder.DropColumn(
                name: "advance_id",
                schema: "hr",
                table: "per_diem_claim");

            migrationBuilder.DropColumn(
                name: "advance_number",
                schema: "hr",
                table: "per_diem_claim");

            migrationBuilder.DropColumn(
                name: "from_advance",
                schema: "hr",
                table: "per_diem_claim");
        }
    }
}
