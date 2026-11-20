using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Manufacturing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WorkOrderStock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "absorbed_operating_cost",
                schema: "manufacturing",
                table: "work_order",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "issued_value",
                schema: "manufacturing",
                table: "work_order",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "movements",
                schema: "manufacturing",
                table: "work_order",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "outputs",
                schema: "manufacturing",
                table: "work_order",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<decimal>(
                name: "received_value",
                schema: "manufacturing",
                table: "work_order",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "variance_value",
                schema: "manufacturing",
                table: "work_order",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "absorbed_operating_cost",
                schema: "manufacturing",
                table: "work_order");

            migrationBuilder.DropColumn(
                name: "issued_value",
                schema: "manufacturing",
                table: "work_order");

            migrationBuilder.DropColumn(
                name: "movements",
                schema: "manufacturing",
                table: "work_order");

            migrationBuilder.DropColumn(
                name: "outputs",
                schema: "manufacturing",
                table: "work_order");

            migrationBuilder.DropColumn(
                name: "received_value",
                schema: "manufacturing",
                table: "work_order");

            migrationBuilder.DropColumn(
                name: "variance_value",
                schema: "manufacturing",
                table: "work_order");
        }
    }
}
