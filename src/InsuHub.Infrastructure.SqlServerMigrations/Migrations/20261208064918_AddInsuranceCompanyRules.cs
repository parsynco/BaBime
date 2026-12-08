using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuHub.Infrastructure.Persistence.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class AddInsuranceCompanyRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "insurance_company_rules",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    company_code = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    insurance_type_code = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    rule_code = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    version = table.Column<int>(type: "int", nullable: false),
                    formula_code = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    parameters_json = table.Column<string>(type: "nvarchar(max)", maxLength: 8000, nullable: false),
                    coefficient_vector_json = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    premium_base = table.Column<long>(type: "bigint", nullable: true),
                    max_discount_percent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    commission_percent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    default_levies_amount = table.Column<long>(type: "bigint", nullable: true),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: true),
                    effective_to = table.Column<DateOnly>(type: "date", nullable: true),
                    is_active = table.Column<bool>(type: "bit", nullable: false),
                    is_deleted = table.Column<bool>(type: "bit", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_insurance_company_rules", x => x.id);
                    table.ForeignKey(
                        name: "FK_insurance_company_rules_insurance_companies_company_code",
                        column: x => x.company_code,
                        principalTable: "insurance_companies",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_insurance_company_rules_insurance_types_insurance_type_code",
                        column: x => x.insurance_type_code,
                        principalTable: "insurance_types",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_insurance_company_rules_active",
                table: "insurance_company_rules",
                columns: new[] { "company_code", "insurance_type_code", "is_active" });

            migrationBuilder.CreateIndex(
                name: "IX_insurance_company_rules_insurance_type_code",
                table: "insurance_company_rules",
                column: "insurance_type_code");

            migrationBuilder.CreateIndex(
                name: "ux_insurance_company_rules_key",
                table: "insurance_company_rules",
                columns: new[] { "company_code", "insurance_type_code", "rule_code", "version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "insurance_company_rules");
        }
    }
}
