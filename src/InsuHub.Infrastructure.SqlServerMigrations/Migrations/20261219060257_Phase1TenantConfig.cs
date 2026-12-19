using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace InsuHub.Infrastructure.Persistence.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class Phase1TenantConfig : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "config_key_schemas",
                columns: table => new
                {
                    key = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    value_type = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    constraints_json = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    default_value_json = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_config_key_schemas", x => x.key);
                });

            migrationBuilder.CreateTable(
                name: "payment_link_reasons",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    tenant_code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    code = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    label = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    active = table.Column<bool>(type: "bit", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payment_link_reasons", x => x.id);
                    table.ForeignKey(
                        name: "FK_payment_link_reasons_tenants_tenant_code",
                        column: x => x.tenant_code,
                        principalTable: "tenants",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "tenant_configs",
                columns: table => new
                {
                    tenant_code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    key = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    value_json = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    updated_by = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_configs", x => new { x.tenant_code, x.key });
                    table.ForeignKey(
                        name: "FK_tenant_configs_tenants_tenant_code",
                        column: x => x.tenant_code,
                        principalTable: "tenants",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "config_key_schemas",
                columns: new[] { "key", "constraints_json", "default_value_json", "value_type" },
                values: new object[,]
                {
                    { "accountant.seller_info_mode", "{\"allowed\":[\"snapshot\",\"full\"]}", "\"snapshot\"", "string" },
                    { "payment_link.expiry_seconds", "{\"min\":60,\"max\":86400}", "3600", "int" },
                    { "payment_link.max_resend", "{\"min\":0,\"max\":100}", "3", "int" },
                    { "payment.leg1_source_account_required", null, "false", "bool" },
                    { "reassign_issuer.allowed_statuses", null, "[]", "json" },
                    { "support_payment_link.reason_types", null, "[]", "json" },
                    { "support_pool.default_rule", null, "{}", "json" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_payment_link_reasons_tenant_code_code",
                table: "payment_link_reasons",
                columns: new[] { "tenant_code", "code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "config_key_schemas");

            migrationBuilder.DropTable(
                name: "payment_link_reasons");

            migrationBuilder.DropTable(
                name: "tenant_configs");
        }
    }
}
