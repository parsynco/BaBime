using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuHub.Infrastructure.Persistence.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class Phase6SupportPools : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "support_pools",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    tenant_code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    is_default = table.Column<bool>(type: "bit", nullable: false),
                    rules_json = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    priority = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_support_pools", x => x.id);
                    table.ForeignKey(
                        name: "FK_support_pools_tenants_tenant_code",
                        column: x => x.tenant_code,
                        principalTable: "tenants",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "pool_members",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    pool_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    support_user_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pool_members", x => x.id);
                    table.ForeignKey(
                        name: "FK_pool_members_support_pools_pool_id",
                        column: x => x.pool_id,
                        principalTable: "support_pools",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_pool_members_pool_id_support_user_id",
                table: "pool_members",
                columns: new[] { "pool_id", "support_user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_support_pools_tenant_code_name",
                table: "support_pools",
                columns: new[] { "tenant_code", "name" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "pool_members");

            migrationBuilder.DropTable(
                name: "support_pools");
        }
    }
}
