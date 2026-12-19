using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuHub.Infrastructure.Persistence.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class Phase2RolesMembership : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "national_code",
                table: "users",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "issuer_memberships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    user_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    tenant_code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_issuer_memberships", x => x.id);
                    table.ForeignKey(
                        name: "FK_issuer_memberships_tenants_tenant_code",
                        column: x => x.tenant_code,
                        principalTable: "tenants",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_issuer_memberships_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_issuer_memberships_tenant_code",
                table: "issuer_memberships",
                column: "tenant_code");

            migrationBuilder.CreateIndex(
                name: "IX_issuer_memberships_user_id_tenant_code",
                table: "issuer_memberships",
                columns: new[] { "user_id", "tenant_code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "issuer_memberships");

            migrationBuilder.DropColumn(
                name: "national_code",
                table: "users");
        }
    }
}
