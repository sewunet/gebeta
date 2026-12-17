using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Accounting.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PaymentFromEmployeeAdvance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "employee_advance_id",
                schema: "accounting",
                table: "payment",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_payment_employee_advance_id",
                schema: "accounting",
                table: "payment",
                column: "employee_advance_id",
                filter: "employee_advance_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_payment_employee_advance_id",
                schema: "accounting",
                table: "payment");

            migrationBuilder.DropColumn(
                name: "employee_advance_id",
                schema: "accounting",
                table: "payment");
        }
    }
}
