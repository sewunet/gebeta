using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Manufacturing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MaintenancePlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "completed_at",
                schema: "manufacturing",
                table: "maintenance_request",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "plan_id",
                schema: "manufacturing",
                table: "maintenance_request",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "maintenance_plan",
                schema: "manufacturing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    workstation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    equipment = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    priority = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    work = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    every_days = table.Column<int>(type: "integer", nullable: true),
                    every_running_hours = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    last_done_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    open_request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    open_request_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_maintenance_plan", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_maintenance_plan_company_id",
                schema: "manufacturing",
                table: "maintenance_plan",
                column: "company_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "maintenance_plan",
                schema: "manufacturing");

            migrationBuilder.DropColumn(
                name: "completed_at",
                schema: "manufacturing",
                table: "maintenance_request");

            migrationBuilder.DropColumn(
                name: "plan_id",
                schema: "manufacturing",
                table: "maintenance_request");
        }
    }
}
