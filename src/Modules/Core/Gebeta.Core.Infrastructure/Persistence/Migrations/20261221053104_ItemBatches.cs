using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ItemBatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "shelf_life_days",
                schema: "core",
                table: "item",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "tracks_batches",
                schema: "core",
                table: "item",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "shelf_life_days",
                schema: "core",
                table: "item");

            migrationBuilder.DropColumn(
                name: "tracks_batches",
                schema: "core",
                table: "item");
        }
    }
}
