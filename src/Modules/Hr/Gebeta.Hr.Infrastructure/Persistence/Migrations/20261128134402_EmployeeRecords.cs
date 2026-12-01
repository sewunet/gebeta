using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Hr.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EmployeeRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "employee_record",
                schema: "hr",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    date_of_birth = table.Column<DateOnly>(type: "date", nullable: true),
                    birth_region = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    birth_sub_city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    birth_woreda = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    birth_kebele = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    birth_house_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    birth_town = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    nationality = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    marital_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    mother_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    spouse_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    fayda_number = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    pension_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    phone = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    personal_email = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    address_region = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    address_sub_city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    address_woreda = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    address_kebele = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    address_house_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    address_town = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    emergency_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    emergency_relationship = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    emergency_phone = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    children = table.Column<string>(type: "jsonb", nullable: false),
                    education = table.Column<string>(type: "jsonb", nullable: false),
                    experience = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_employee_record", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_employee_record_company_id",
                schema: "hr",
                table: "employee_record",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_employee_record_employee_id",
                schema: "hr",
                table: "employee_record",
                column: "employee_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "employee_record",
                schema: "hr");
        }
    }
}
