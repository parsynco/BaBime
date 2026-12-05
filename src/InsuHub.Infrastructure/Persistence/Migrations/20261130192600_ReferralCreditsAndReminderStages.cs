using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReferralCreditsAndReminderStages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "reminder_stage",
                table: "tenant_subscriptions",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "tenant_referrals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    referrer_tenant_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    referred_tenant_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    credited_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_referrals", x => x.id);
                    table.ForeignKey(
                        name: "FK_tenant_referrals_tenants_referred_tenant_code",
                        column: x => x.referred_tenant_code,
                        principalTable: "tenants",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_tenant_referrals_tenants_referrer_tenant_code",
                        column: x => x.referrer_tenant_code,
                        principalTable: "tenants",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_tenant_referrals_referred_tenant_code",
                table: "tenant_referrals",
                column: "referred_tenant_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tenant_referrals_referrer_tenant_code",
                table: "tenant_referrals",
                column: "referrer_tenant_code");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tenant_referrals");

            migrationBuilder.DropColumn(
                name: "reminder_stage",
                table: "tenant_subscriptions");
        }
    }
}
