using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Assets.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AssetMovements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "on_loan_id",
                schema: "assets",
                table: "asset",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "asset_loan",
                schema: "assets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    asset_description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    borrower_company_id = table.Column<Guid>(type: "uuid", nullable: true),
                    borrower_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    expected_return_date = table.Column<DateOnly>(type: "date", nullable: true),
                    returned_on = table.Column<DateOnly>(type: "date", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    close_remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asset_loan", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "asset_transfer",
                schema: "assets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    from_location = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    to_location = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    from_custodian = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    to_custodian = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asset_transfer", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_asset_loan_borrower_company_id",
                schema: "assets",
                table: "asset_loan",
                column: "borrower_company_id",
                filter: "borrower_company_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_asset_loan_company_id_number",
                schema: "assets",
                table: "asset_loan",
                columns: new[] { "company_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_asset_loan_one_open_per_asset",
                schema: "assets",
                table: "asset_loan",
                column: "asset_id",
                unique: true,
                filter: "status = 'OnLoan'");

            migrationBuilder.CreateIndex(
                name: "ix_asset_transfer_asset_id",
                schema: "assets",
                table: "asset_transfer",
                column: "asset_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "asset_loan",
                schema: "assets");

            migrationBuilder.DropTable(
                name: "asset_transfer",
                schema: "assets");

            migrationBuilder.DropColumn(
                name: "on_loan_id",
                schema: "assets",
                table: "asset");
        }
    }
}
