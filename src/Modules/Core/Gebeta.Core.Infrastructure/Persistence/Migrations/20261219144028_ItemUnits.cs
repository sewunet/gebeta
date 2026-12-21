using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ItemUnits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "buying_unit",
                schema: "core",
                table: "item",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "selling_unit",
                schema: "core",
                table: "item",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "units",
                schema: "core",
                table: "item",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "buying_unit",
                schema: "core",
                table: "item");

            migrationBuilder.DropColumn(
                name: "selling_unit",
                schema: "core",
                table: "item");

            migrationBuilder.DropColumn(
                name: "units",
                schema: "core",
                table: "item");
        }
    }
}
