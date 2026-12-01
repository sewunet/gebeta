using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Stock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SupplyPlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "supply_plan",
                schema: "stock",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    department = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    department_key = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    fiscal_year = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    year_start = table.Column<DateOnly>(type: "date", nullable: false),
                    year_end = table.Column<DateOnly>(type: "date", nullable: false),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    lines = table.Column<string>(type: "jsonb", nullable: false),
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
                    table.PrimaryKey("pk_supply_plan", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_supply_plan_company_id_department_key_year_start",
                schema: "stock",
                table: "supply_plan",
                columns: new[] { "company_id", "department_key", "year_start" },
                unique: true,
                filter: "doc_status <> 'Cancelled'");

            migrationBuilder.CreateIndex(
                name: "ix_supply_plan_company_id_name",
                schema: "stock",
                table: "supply_plan",
                columns: new[] { "company_id", "name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "supply_plan",
                schema: "stock");
        }
    }
}
