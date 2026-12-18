using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AttachmentContentMoved : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // FileMove empties the table into the files database first. Run any other way, this stops instead of losing files.
            migrationBuilder.Sql("""
                LOCK TABLE core.attachment_content IN ACCESS EXCLUSIVE MODE;
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM core.attachment_content) THEN
                        RAISE EXCEPTION 'core.attachment_content still holds files. Stop the older servers and run Gebeta with --migrate, which moves them to the files database first.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "attachment_content",
                schema: "core");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "attachment_content",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    data = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_attachment_content", x => x.id);
                    table.ForeignKey(
                        name: "fk_attachment_content_attachment_id",
                        column: x => x.id,
                        principalSchema: "core",
                        principalTable: "attachment",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
        }
    }
}
