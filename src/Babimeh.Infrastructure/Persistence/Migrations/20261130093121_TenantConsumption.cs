using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Babimeh.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TenantConsumption : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tenant_consumption",
                columns: table => new
                {
                    tenant_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    period = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    count = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_consumption", x => new { x.tenant_code, x.kind, x.period });
                    table.CheckConstraint("ck_tenant_consumption_kind", "kind IN ('ocr', 'sms')");
                    table.ForeignKey(
                        name: "FK_tenant_consumption_tenants_tenant_code",
                        column: x => x.tenant_code,
                        principalTable: "tenants",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Cascade);
                });

            // FR-MT-005/FR-BIZ-003: tenant Platform admin.
            // Writes are open for public paths (customer OTP); tenant restriction is enforced in service layer.
            migrationBuilder.Sql(
                """
                ALTER TABLE tenant_consumption ENABLE ROW LEVEL SECURITY;
                ALTER TABLE tenant_consumption FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_consumption_select ON tenant_consumption
                    FOR SELECT
                    USING (
                        current_setting('app.is_platform_admin', true) = 'true'
                        OR tenant_code = current_setting('app.tenant_code', true)
                    );
                CREATE POLICY tenant_consumption_insert ON tenant_consumption
                    FOR INSERT
                    WITH CHECK (true);
                CREATE POLICY tenant_consumption_update ON tenant_consumption
                    FOR UPDATE
                    USING (true)
                    WITH CHECK (true);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tenant_consumption");
        }
    }
}
