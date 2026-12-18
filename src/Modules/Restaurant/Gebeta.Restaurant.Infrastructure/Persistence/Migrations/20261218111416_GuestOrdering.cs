using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Restaurant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GuestOrdering : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "guest_ordering",
                schema: "restaurant",
                table: "outlet",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "guest_request",
                schema: "restaurant",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    outlet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    table_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    guests = table.Column<int>(type: "integer", nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    handled_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    handled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    dishes = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "text", nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_guest_request", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "table_code",
                schema: "restaurant",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    outlet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    table_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(22)", maxLength: 22, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "text", nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_table_code", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_guest_request_outlet_id_table_id_at",
                schema: "restaurant",
                table: "guest_request",
                columns: new[] { "outlet_id", "table_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_guest_request_waiting",
                schema: "restaurant",
                table: "guest_request",
                column: "outlet_id",
                filter: "status = 'Waiting'");

            migrationBuilder.CreateIndex(
                name: "ix_table_code_code",
                schema: "restaurant",
                table: "table_code",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_table_code_outlet_id_table_id",
                schema: "restaurant",
                table: "table_code",
                columns: new[] { "outlet_id", "table_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "guest_request",
                schema: "restaurant");

            migrationBuilder.DropTable(
                name: "table_code",
                schema: "restaurant");

            migrationBuilder.DropColumn(
                name: "guest_ordering",
                schema: "restaurant",
                table: "outlet");
        }
    }
}
