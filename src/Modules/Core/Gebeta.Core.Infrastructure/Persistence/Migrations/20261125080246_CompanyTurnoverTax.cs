using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CompanyTurnoverTax : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "turnover_tax",
                schema: "core",
                table: "company",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "NotCharged");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "turnover_tax",
                schema: "core",
                table: "company");
        }
    }
}
