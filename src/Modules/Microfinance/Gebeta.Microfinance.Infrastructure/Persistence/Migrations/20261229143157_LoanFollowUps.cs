using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Microfinance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LoanFollowUps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "loan_follow_up",
                schema: "microfinance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    loan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    loan_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    outcome = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    contact = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    promised_amount = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: true),
                    promised_on = table.Column<DateOnly>(type: "date", nullable: true),
                    next_action_on = table.Column<DateOnly>(type: "date", nullable: true),
                    days_late_then = table.Column<int>(type: "integer", nullable: false),
                    overdue_then = table.Column<decimal>(type: "numeric(21,2)", precision: 21, scale: 2, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_loan_follow_up", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_loan_follow_up_company_id_date",
                schema: "microfinance",
                table: "loan_follow_up",
                columns: new[] { "company_id", "date" });

            migrationBuilder.CreateIndex(
                name: "ix_loan_follow_up_loan_id_date",
                schema: "microfinance",
                table: "loan_follow_up",
                columns: new[] { "loan_id", "date" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "loan_follow_up",
                schema: "microfinance");
        }
    }
}
