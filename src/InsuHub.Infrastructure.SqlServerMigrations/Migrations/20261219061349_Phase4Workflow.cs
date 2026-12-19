using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuHub.Infrastructure.Persistence.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class Phase4Workflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "order_status_definitions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    tenant_code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    code = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    label = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    is_terminal = table.Column<bool>(type: "bit", nullable: false),
                    sort_order = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_order_status_definitions", x => x.id);
                    table.ForeignKey(
                        name: "FK_order_status_definitions_tenants_tenant_code",
                        column: x => x.tenant_code,
                        principalTable: "tenants",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "order_transition_definitions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    tenant_code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    from_code = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    to_code = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    allowed_roles = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    requires_reason = table.Column<bool>(type: "bit", nullable: false),
                    requires_comment = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_order_transition_definitions", x => x.id);
                    table.ForeignKey(
                        name: "FK_order_transition_definitions_tenants_tenant_code",
                        column: x => x.tenant_code,
                        principalTable: "tenants",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "order_transitions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    order_id = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    tenant_code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    from_status = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    to_status = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    by_user_id = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    by_role = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    type = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    reason_code = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    comment = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    from_issuer_id = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    to_issuer_id = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_order_transitions", x => x.id);
                    table.ForeignKey(
                        name: "FK_order_transitions_tenants_tenant_code",
                        column: x => x.tenant_code,
                        principalTable: "tenants",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_order_status_definitions_tenant_code_code",
                table: "order_status_definitions",
                columns: new[] { "tenant_code", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_order_transition_definitions_tenant_code_from_code_to_code",
                table: "order_transition_definitions",
                columns: new[] { "tenant_code", "from_code", "to_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_order_transitions_tenant_code_order_id_at",
                table: "order_transitions",
                columns: new[] { "tenant_code", "order_id", "at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "order_status_definitions");

            migrationBuilder.DropTable(
                name: "order_transition_definitions");

            migrationBuilder.DropTable(
                name: "order_transitions");
        }
    }
}
