using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Sugar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SugarSales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "cost_of_sales_account_code",
                schema: "sugar",
                table: "settings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "sales_account_code",
                schema: "sugar",
                table: "settings",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "gate_pass",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    loading_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    loading_order_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    buyer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    buyer_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    product_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    unit_kg = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: true),
                    qty = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    truck_plate = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    trailer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    driver = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    driver_licence = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    checked_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    stock_entry_id = table.Column<Guid>(type: "uuid", nullable: true),
                    stock_entry_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    posting_date = table.Column<DateOnly>(type: "date", nullable: false),
                    doc_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    amended_from_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gate_pass", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "loading_order",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    allocation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    allocation_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    allocation_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    buyer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    buyer_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    buyer_tin = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    region = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    product_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    unit_kg = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: true),
                    qty = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    vat_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    withholding_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    truck_plate = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    driver = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    loaded = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    credit_note_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    amount_paid = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    payment_bank = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    deposit_account = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    payment_method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    paid_on = table.Column<DateOnly>(type: "date", nullable: true),
                    payment_reference = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    withheld = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    withholding_receipt = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    posting_date = table.Column<DateOnly>(type: "date", nullable: false),
                    doc_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    amended_from_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_loading_order", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sugar_allocation",
                schema: "sugar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_to = table.Column<DateOnly>(type: "date", nullable: false),
                    title = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    remark = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    lines = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    posting_date = table.Column<DateOnly>(type: "date", nullable: false),
                    doc_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    amended_from_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sugar_allocation", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_gate_pass_amended_from_id",
                schema: "sugar",
                table: "gate_pass",
                column: "amended_from_id",
                filter: "amended_from_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_gate_pass_company_id_name",
                schema: "sugar",
                table: "gate_pass",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_gate_pass_company_id_posting_date",
                schema: "sugar",
                table: "gate_pass",
                columns: new[] { "company_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_gate_pass_loading_order_id",
                schema: "sugar",
                table: "gate_pass",
                column: "loading_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_loading_order_allocation_id_allocation_line_id",
                schema: "sugar",
                table: "loading_order",
                columns: new[] { "allocation_id", "allocation_line_id" });

            migrationBuilder.CreateIndex(
                name: "ix_loading_order_amended_from_id",
                schema: "sugar",
                table: "loading_order",
                column: "amended_from_id",
                filter: "amended_from_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_loading_order_company_id_name",
                schema: "sugar",
                table: "loading_order",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_loading_order_company_id_posting_date",
                schema: "sugar",
                table: "loading_order",
                columns: new[] { "company_id", "posting_date" });

            migrationBuilder.CreateIndex(
                name: "ix_sugar_allocation_amended_from_id",
                schema: "sugar",
                table: "sugar_allocation",
                column: "amended_from_id",
                filter: "amended_from_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_sugar_allocation_company_id_name",
                schema: "sugar",
                table: "sugar_allocation",
                columns: new[] { "company_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sugar_allocation_company_id_posting_date",
                schema: "sugar",
                table: "sugar_allocation",
                columns: new[] { "company_id", "posting_date" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "gate_pass",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "loading_order",
                schema: "sugar");

            migrationBuilder.DropTable(
                name: "sugar_allocation",
                schema: "sugar");

            migrationBuilder.DropColumn(
                name: "cost_of_sales_account_code",
                schema: "sugar",
                table: "settings");

            migrationBuilder.DropColumn(
                name: "sales_account_code",
                schema: "sugar",
                table: "settings");
        }
    }
}
