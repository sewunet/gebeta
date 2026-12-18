using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Documents.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OutgoingLetters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "outgoing_letter",
                schema: "documents",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    language = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    letter_date = table.Column<DateOnly>(type: "date", nullable: true),
                    from_department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    from_department_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    to_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    to_address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    outside_copies = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    subject = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    body = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    urgency = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    confidential = table.Column<bool>(type: "boolean", nullable: false),
                    enclosures = table.Column<int>(type: "integer", nullable: false),
                    in_reply_to_id = table.Column<Guid>(type: "uuid", nullable: true),
                    in_reply_to_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    written_by = table.Column<Guid>(type: "uuid", nullable: false),
                    written_by_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    signer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    signer_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    signer_title = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    waiting_for_id = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    sent_on = table.Column<DateOnly>(type: "date", nullable: true),
                    delivered_on = table.Column<DateOnly>(type: "date", nullable: true),
                    received_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    copies = table.Column<string>(type: "jsonb", nullable: false),
                    movements = table.Column<string>(type: "jsonb", nullable: false),
                    reviewers = table.Column<string>(type: "jsonb", nullable: false),
                    sent_to_departments = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    sent_to_users = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    shown_to = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    sent_to = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outgoing_letter", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_outgoing_letter_company_id_created_at",
                schema: "documents",
                table: "outgoing_letter",
                columns: new[] { "company_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_outgoing_letter_company_id_number",
                schema: "documents",
                table: "outgoing_letter",
                columns: new[] { "company_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outgoing_letter_in_reply_to_id",
                schema: "documents",
                table: "outgoing_letter",
                column: "in_reply_to_id");

            migrationBuilder.CreateIndex(
                name: "ix_outgoing_letter_waiting_for_id",
                schema: "documents",
                table: "outgoing_letter",
                column: "waiting_for_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "outgoing_letter",
                schema: "documents");
        }
    }
}
