using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Buying.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PurchaseOrderMaterialRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "material_request_number",
                schema: "buying",
                table: "purchase_order",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_purchase_order_company_id_material_request_number",
                schema: "buying",
                table: "purchase_order",
                columns: new[] { "company_id", "material_request_number" },
                filter: "material_request_number IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_purchase_order_company_id_material_request_number",
                schema: "buying",
                table: "purchase_order");

            migrationBuilder.DropColumn(
                name: "material_request_number",
                schema: "buying",
                table: "purchase_order");
        }
    }
}
