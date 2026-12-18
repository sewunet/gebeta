using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Restaurant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KitchenTickets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "has_open_tickets",
                schema: "restaurant",
                table: "guest_order",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "tickets",
                schema: "restaurant",
                table: "guest_order",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.CreateIndex(
                name: "ix_guest_order_kitchen",
                schema: "restaurant",
                table: "guest_order",
                column: "outlet_id",
                filter: "has_open_tickets");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_guest_order_kitchen",
                schema: "restaurant",
                table: "guest_order");

            migrationBuilder.DropColumn(
                name: "has_open_tickets",
                schema: "restaurant",
                table: "guest_order");

            migrationBuilder.DropColumn(
                name: "tickets",
                schema: "restaurant",
                table: "guest_order");
        }
    }
}
