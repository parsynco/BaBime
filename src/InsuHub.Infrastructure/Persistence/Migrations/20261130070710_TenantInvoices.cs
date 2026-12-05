using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TenantInvoices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tenant_invoices",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: false),
                    tenant_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    plan_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    plan_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    billing_period = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    period_start = table.Column<DateOnly>(type: "date", nullable: false),
                    period_end = table.Column<DateOnly>(type: "date", nullable: false),
                    vat_percent = table.Column<int>(type: "integer", nullable: false),
                    subscription_amount = table.Column<long>(type: "bigint", nullable: false),
                    period_discount = table.Column<long>(type: "bigint", nullable: false),
                    consumption_amount = table.Column<long>(type: "bigint", nullable: false),
                    add_on_amount = table.Column<long>(type: "bigint", nullable: false),
                    vat_amount = table.Column<long>(type: "bigint", nullable: false),
                    total_amount = table.Column<long>(type: "bigint", nullable: false),
                    issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_invoices", x => x.id);
                    table.ForeignKey(
                        name: "FK_tenant_invoices_tenants_tenant_code",
                        column: x => x.tenant_code,
                        principalTable: "tenants",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_tenant_invoices_tenant_code",
                table: "tenant_invoices",
                column: "tenant_code");

            migrationBuilder.CreateIndex(
                name: "ux_tenant_invoices_number",
                table: "tenant_invoices",
                column: "number",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tenant_invoices");
        }
    }
}
