using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Payroll.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SalaryScale : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "grade_code",
                schema: "payroll",
                table: "salary_structure_assignment",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "grade_id",
                schema: "payroll",
                table: "salary_structure_assignment",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "step",
                schema: "payroll",
                table: "salary_structure_assignment",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "salary_grade",
                schema: "payroll",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    rank = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    steps = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_salary_grade", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_salary_grade_company_id_code",
                schema: "payroll",
                table: "salary_grade",
                columns: new[] { "company_id", "code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "salary_grade",
                schema: "payroll");

            migrationBuilder.DropColumn(
                name: "grade_code",
                schema: "payroll",
                table: "salary_structure_assignment");

            migrationBuilder.DropColumn(
                name: "grade_id",
                schema: "payroll",
                table: "salary_structure_assignment");

            migrationBuilder.DropColumn(
                name: "step",
                schema: "payroll",
                table: "salary_structure_assignment");
        }
    }
}
