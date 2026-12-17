using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Hr.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PerDiemComponentsAndCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "basis",
                schema: "hr",
                table: "per_diem_grade",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "FixedRate");

            migrationBuilder.AddColumn<string>(
                name: "category_limits",
                schema: "hr",
                table: "per_diem_grade",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "components",
                schema: "hr",
                table: "per_diem_grade",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<TimeOnly>(
                name: "departure_after",
                schema: "hr",
                table: "per_diem_grade",
                type: "time without time zone",
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "return_before",
                schema: "hr",
                table: "per_diem_grade",
                type: "time without time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "salary_percent",
                schema: "hr",
                table: "per_diem_grade",
                type: "numeric(7,2)",
                precision: 7,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "basis",
                schema: "hr",
                table: "per_diem_claim",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "FixedRate");

            migrationBuilder.AddColumn<Guid>(
                name: "category_id",
                schema: "hr",
                table: "per_diem_claim",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "category_limit",
                schema: "hr",
                table: "per_diem_claim",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "category_name",
                schema: "hr",
                table: "per_diem_claim",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "departure_time",
                schema: "hr",
                table: "per_diem_claim",
                type: "time without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "lines",
                schema: "hr",
                table: "per_diem_claim",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<bool>(
                name: "paid_with_salary",
                schema: "hr",
                table: "per_diem_claim",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "return_time",
                schema: "hr",
                table: "per_diem_claim",
                type: "time without time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "salary_base",
                schema: "hr",
                table: "per_diem_claim",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "salary_percent",
                schema: "hr",
                table: "per_diem_claim",
                type: "numeric(7,2)",
                precision: 7,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "expense_category",
                schema: "hr",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_expense_category", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_expense_category_company_id_name",
                schema: "hr",
                table: "expense_category",
                columns: new[] { "company_id", "name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "expense_category",
                schema: "hr");

            migrationBuilder.DropColumn(
                name: "basis",
                schema: "hr",
                table: "per_diem_grade");

            migrationBuilder.DropColumn(
                name: "category_limits",
                schema: "hr",
                table: "per_diem_grade");

            migrationBuilder.DropColumn(
                name: "components",
                schema: "hr",
                table: "per_diem_grade");

            migrationBuilder.DropColumn(
                name: "departure_after",
                schema: "hr",
                table: "per_diem_grade");

            migrationBuilder.DropColumn(
                name: "return_before",
                schema: "hr",
                table: "per_diem_grade");

            migrationBuilder.DropColumn(
                name: "salary_percent",
                schema: "hr",
                table: "per_diem_grade");

            migrationBuilder.DropColumn(
                name: "basis",
                schema: "hr",
                table: "per_diem_claim");

            migrationBuilder.DropColumn(
                name: "category_id",
                schema: "hr",
                table: "per_diem_claim");

            migrationBuilder.DropColumn(
                name: "category_limit",
                schema: "hr",
                table: "per_diem_claim");

            migrationBuilder.DropColumn(
                name: "category_name",
                schema: "hr",
                table: "per_diem_claim");

            migrationBuilder.DropColumn(
                name: "departure_time",
                schema: "hr",
                table: "per_diem_claim");

            migrationBuilder.DropColumn(
                name: "lines",
                schema: "hr",
                table: "per_diem_claim");

            migrationBuilder.DropColumn(
                name: "paid_with_salary",
                schema: "hr",
                table: "per_diem_claim");

            migrationBuilder.DropColumn(
                name: "return_time",
                schema: "hr",
                table: "per_diem_claim");

            migrationBuilder.DropColumn(
                name: "salary_base",
                schema: "hr",
                table: "per_diem_claim");

            migrationBuilder.DropColumn(
                name: "salary_percent",
                schema: "hr",
                table: "per_diem_claim");
        }
    }
}
