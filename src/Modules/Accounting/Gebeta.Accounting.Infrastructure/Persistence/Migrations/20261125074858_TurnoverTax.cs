using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Accounting.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TurnoverTax : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "tot_amount",
                schema: "accounting",
                table: "invoice",
                type: "numeric(21,2)",
                precision: 21,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "tot_goods_rate_percent",
                schema: "accounting",
                table: "invoice",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "tot_services_rate_percent",
                schema: "accounting",
                table: "invoice",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "tot_amount",
                schema: "accounting",
                table: "invoice");

            migrationBuilder.DropColumn(
                name: "tot_goods_rate_percent",
                schema: "accounting",
                table: "invoice");

            migrationBuilder.DropColumn(
                name: "tot_services_rate_percent",
                schema: "accounting",
                table: "invoice");
        }
    }
}
