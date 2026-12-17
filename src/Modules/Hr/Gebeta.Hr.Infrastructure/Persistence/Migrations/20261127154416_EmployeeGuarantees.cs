using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Hr.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EmployeeGuarantees : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "collateral_type",
                schema: "hr",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_collateral_type", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "employee_guarantee",
                schema: "hr",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    beneficiary = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    beneficiary_address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    guaranteed_person = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    guarantor_full_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    guarantor_date_of_birth = table.Column<DateOnly>(type: "date", nullable: true),
                    guarantor_sub_city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    guarantor_woreda = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    guarantor_kebele = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    guarantor_house_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    guarantor_phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    guarantor_place_of_work = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    guarantor_monthly_income = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    collateral_type_id = table.Column<Guid>(type: "uuid", nullable: true),
                    collateral_type_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    collateral_value = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    collateral_description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    remark = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    released_on = table.Column<DateOnly>(type: "date", nullable: true),
                    release_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    released_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    witnesses = table.Column<string>(type: "jsonb", nullable: false),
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
                    table.PrimaryKey("pk_employee_guarantee", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_collateral_type_company_id_name",
                schema: "hr",
                table: "collateral_type",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_employee_guarantee_company_id_name",
                schema: "hr",
                table: "employee_guarantee",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_employee_guarantee_employee_id",
                schema: "hr",
                table: "employee_guarantee",
                column: "employee_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "collateral_type",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "employee_guarantee",
                schema: "hr");
        }
    }
}
