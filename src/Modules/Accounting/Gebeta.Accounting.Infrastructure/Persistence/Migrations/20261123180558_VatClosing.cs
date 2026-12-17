using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Accounting.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VatClosing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "vat_closing",
                schema: "accounting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    label = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    start = table.Column<DateOnly>(type: "date", nullable: false),
                    end = table.Column<DateOnly>(type: "date", nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    output_vat = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    input_vat = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    credit_brought_forward = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    offset = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    payable = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    credit_carried_forward = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    invoice_output_vat = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    invoice_input_vat = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    journal_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    paid_on = table.Column<DateOnly>(type: "date", nullable: true),
                    bank_account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    payment_reference = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    payment_journal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    payment_journal_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vat_closing", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_vat_closing_company_id_end",
                schema: "accounting",
                table: "vat_closing",
                columns: new[] { "company_id", "end" });

            migrationBuilder.CreateIndex(
                name: "ix_vat_closing_company_id_start",
                schema: "accounting",
                table: "vat_closing",
                columns: new[] { "company_id", "start" },
                unique: true,
                filter: "status <> 'Cancelled'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "vat_closing",
                schema: "accounting");
        }
    }
}
