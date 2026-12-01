using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PartyTransactionType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "transaction_type",
                schema: "core",
                table: "party",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "B2B");

            // Existing parties: a business with a TIN, a consumer without (withholding applies to B2B and B2G only); change any that are wrong.
            migrationBuilder.Sql("UPDATE core.party SET transaction_type = CASE WHEN tin IS NULL THEN 'B2C' ELSE 'B2B' END;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "transaction_type",
                schema: "core",
                table: "party");
        }
    }
}
