using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Buying.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TenderBidTypeAndDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "bid_document_price",
                schema: "buying",
                table: "tender",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "bid_type",
                schema: "buying",
                table: "tender",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "TechnicalAndCommercial"); // tenders made before bid types weighed both

            migrationBuilder.AddColumn<string>(
                name: "document_sales",
                schema: "buying",
                table: "tender",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]"); // no bid documents recorded for earlier tenders
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "bid_document_price",
                schema: "buying",
                table: "tender");

            migrationBuilder.DropColumn(
                name: "bid_type",
                schema: "buying",
                table: "tender");

            migrationBuilder.DropColumn(
                name: "document_sales",
                schema: "buying",
                table: "tender");
        }
    }
}
