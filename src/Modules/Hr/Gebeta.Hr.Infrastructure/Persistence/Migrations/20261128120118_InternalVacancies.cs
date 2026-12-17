using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Hr.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InternalVacancies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "internal_vacancy",
                schema: "hr",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    designation = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    department = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    location = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    grade_id = table.Column<Guid>(type: "uuid", nullable: true),
                    grade_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    grade_rank = table.Column<int>(type: "integer", nullable: false),
                    positions = table.Column<int>(type: "integer", nullable: false),
                    closing_date = table.Column<DateOnly>(type: "date", nullable: false),
                    pass_mark = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: false),
                    requirements = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    promotion_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    promotion_id = table.Column<Guid>(type: "uuid", nullable: true),
                    applicants = table.Column<string>(type: "jsonb", nullable: false),
                    criteria = table.Column<string>(type: "jsonb", nullable: false),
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
                    table.PrimaryKey("pk_internal_vacancy", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_internal_vacancy_company_id_name",
                schema: "hr",
                table: "internal_vacancy",
                columns: new[] { "company_id", "name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "internal_vacancy",
                schema: "hr");
        }
    }
}
