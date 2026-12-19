using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuHub.Infrastructure.Persistence.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class PhaseDefaultSellerId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "source_accounts");

            migrationBuilder.InsertData(
                table: "config_key_schemas",
                columns: new[] { "key", "constraints_json", "default_value_json", "value_type" },
                values: new object[] { "default_seller_id", null, "null", "string" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "config_key_schemas",
                keyColumn: "key",
                keyValue: "default_seller_id");

            migrationBuilder.CreateTable(
                name: "source_accounts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    account_number = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    bank_name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    is_active = table.Column<bool>(type: "bit", nullable: false),
                    owner_id = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    owner_type = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    sheba = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    tenant_code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_source_accounts", x => x.id);
                    table.ForeignKey(
                        name: "FK_source_accounts_tenants_tenant_code",
                        column: x => x.tenant_code,
                        principalTable: "tenants",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_source_accounts_tenant_code_owner_type_owner_id",
                table: "source_accounts",
                columns: new[] { "tenant_code", "owner_type", "owner_id" });
        }
    }
}
