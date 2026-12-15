using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuHub.Infrastructure.Persistence.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class P2BillingLoyaltyAndProRata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "SetupFeeAmount",
                table: "tenant_invoices",
                newName: "setup_fee_amount");

            migrationBuilder.AddColumn<long>(
                name: "pending_prorata_credit",
                table: "tenant_subscriptions",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AlterColumn<long>(
                name: "setup_fee_amount",
                table: "tenant_invoices",
                type: "bigint",
                nullable: false,
                defaultValue: 0L,
                oldClrType: typeof(long),
                oldType: "bigint");

            migrationBuilder.AddColumn<long>(
                name: "loyalty_discount",
                table: "tenant_invoices",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "prorata_credit",
                table: "tenant_invoices",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "landing_content_blocks",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    key = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    body = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    is_published = table.Column<bool>(type: "bit", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_landing_content_blocks", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "landing_leads",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    type = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    company = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    email = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    phone = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    message = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_landing_leads", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_landing_content_blocks_key",
                table: "landing_content_blocks",
                column: "key",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "landing_content_blocks");

            migrationBuilder.DropTable(
                name: "landing_leads");

            migrationBuilder.DropColumn(
                name: "pending_prorata_credit",
                table: "tenant_subscriptions");

            migrationBuilder.DropColumn(
                name: "loyalty_discount",
                table: "tenant_invoices");

            migrationBuilder.DropColumn(
                name: "prorata_credit",
                table: "tenant_invoices");

            migrationBuilder.RenameColumn(
                name: "setup_fee_amount",
                table: "tenant_invoices",
                newName: "SetupFeeAmount");

            migrationBuilder.AlterColumn<long>(
                name: "SetupFeeAmount",
                table: "tenant_invoices",
                type: "bigint",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldDefaultValue: 0L);
        }
    }
}
