using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Documents.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SignaturesAndStamps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "check_code",
                schema: "documents",
                table: "outgoing_letter",
                type: "character varying(22)",
                maxLength: 22,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "pdf_file_id",
                schema: "documents",
                table: "outgoing_letter",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pdf_sha256",
                schema: "documents",
                table: "outgoing_letter",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "signature_file_id",
                schema: "documents",
                table: "outgoing_letter",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "signed_at",
                schema: "documents",
                table: "outgoing_letter",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "stamp_id",
                schema: "documents",
                table: "outgoing_letter",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "stamp_name",
                schema: "documents",
                table: "outgoing_letter",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "signature",
                schema: "documents",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_signature", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "stamp",
                schema: "documents",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stamp", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_outgoing_letter_check_code",
                schema: "documents",
                table: "outgoing_letter",
                column: "check_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outgoing_letter_signature_file_id",
                schema: "documents",
                table: "outgoing_letter",
                column: "signature_file_id");

            migrationBuilder.CreateIndex(
                name: "ix_outgoing_letter_stamp_id",
                schema: "documents",
                table: "outgoing_letter",
                column: "stamp_id");

            migrationBuilder.CreateIndex(
                name: "ix_signature_user_id",
                schema: "documents",
                table: "signature",
                column: "user_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_stamp_company_id",
                schema: "documents",
                table: "stamp",
                column: "company_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "signature",
                schema: "documents");

            migrationBuilder.DropTable(
                name: "stamp",
                schema: "documents");

            migrationBuilder.DropIndex(
                name: "ix_outgoing_letter_check_code",
                schema: "documents",
                table: "outgoing_letter");

            migrationBuilder.DropIndex(
                name: "ix_outgoing_letter_signature_file_id",
                schema: "documents",
                table: "outgoing_letter");

            migrationBuilder.DropIndex(
                name: "ix_outgoing_letter_stamp_id",
                schema: "documents",
                table: "outgoing_letter");

            migrationBuilder.DropColumn(
                name: "check_code",
                schema: "documents",
                table: "outgoing_letter");

            migrationBuilder.DropColumn(
                name: "pdf_file_id",
                schema: "documents",
                table: "outgoing_letter");

            migrationBuilder.DropColumn(
                name: "pdf_sha256",
                schema: "documents",
                table: "outgoing_letter");

            migrationBuilder.DropColumn(
                name: "signature_file_id",
                schema: "documents",
                table: "outgoing_letter");

            migrationBuilder.DropColumn(
                name: "signed_at",
                schema: "documents",
                table: "outgoing_letter");

            migrationBuilder.DropColumn(
                name: "stamp_id",
                schema: "documents",
                table: "outgoing_letter");

            migrationBuilder.DropColumn(
                name: "stamp_name",
                schema: "documents",
                table: "outgoing_letter");
        }
    }
}
