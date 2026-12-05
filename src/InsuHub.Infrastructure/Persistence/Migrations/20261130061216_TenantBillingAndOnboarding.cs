using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TenantBillingAndOnboarding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "subscription_plans",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    monthly_price = table.Column<long>(type: "bigint", nullable: false),
                    annual_price = table.Column<long>(type: "bigint", nullable: false),
                    max_users = table.Column<int>(type: "integer", nullable: true),
                    max_cases_per_month = table.Column<int>(type: "integer", nullable: true),
                    ocr_quota = table.Column<int>(type: "integer", nullable: true),
                    sms_quota = table.Column<int>(type: "integer", nullable: true),
                    modules = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_subscription_plans", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "tenant_onboardings",
                columns: table => new
                {
                    tenant_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    legal_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    national_id = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    t1_completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    t2_completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    t3_completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    selected_company_codes = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    selected_ruleset_code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    t4_completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    plan_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    billing_period = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    t5_completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    invited_admin_email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    t6_completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    t7_completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    sandbox_test_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    t8_completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_onboardings", x => x.tenant_code);
                });

            migrationBuilder.CreateTable(
                name: "tenant_subscriptions",
                columns: table => new
                {
                    tenant_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    plan_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    billing_period = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_subscriptions", x => x.tenant_code);
                    table.CheckConstraint("ck_tenant_subscriptions_period", "billing_period IN ('monthly', 'quarterly', 'yearly')");
                    table.ForeignKey(
                        name: "FK_tenant_subscriptions_subscription_plans_plan_code",
                        column: x => x.plan_code,
                        principalTable: "subscription_plans",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_tenant_subscriptions_tenants_tenant_code",
                        column: x => x.tenant_code,
                        principalTable: "tenants",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_tenant_subscriptions_plan_code",
                table: "tenant_subscriptions",
                column: "plan_code");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tenant_onboardings");

            migrationBuilder.DropTable(
                name: "tenant_subscriptions");

            migrationBuilder.DropTable(
                name: "subscription_plans");
        }
    }
}
