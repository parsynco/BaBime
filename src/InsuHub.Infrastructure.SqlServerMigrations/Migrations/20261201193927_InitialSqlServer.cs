using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace InsuHub.Infrastructure.Persistence.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class InitialSqlServer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "audit_logs",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    tenant_code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    actor_id = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    actor_email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: true),
                    action = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    entity_type = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    entity_id = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    summary = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ip_address = table.Column<string>(type: "nvarchar(45)", maxLength: 45, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_logs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "background_jobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    JobType = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Payload = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LastError = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    DedupeKey = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_background_jobs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "business_counters",
                columns: table => new
                {
                    TenantCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Value = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_business_counters", x => new { x.TenantCode, x.Name });
                });

            migrationBuilder.CreateTable(
                name: "business_records",
                columns: table => new
                {
                    TenantCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    RecordType = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    RecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ParentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    Scope = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    NaturalKey = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    LookupKey = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Payload = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_business_records", x => new { x.TenantCode, x.RecordType, x.RecordId });
                });

            migrationBuilder.CreateTable(
                name: "insurance_companies",
                columns: table => new
                {
                    code = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    products = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    logo_url = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    is_active = table.Column<bool>(type: "bit", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_insurance_companies", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Recipient = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: false),
                    Subject = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Body = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LastError = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outbox_messages", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ruleset_versions",
                columns: table => new
                {
                    code = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    version = table.Column<int>(type: "int", nullable: false),
                    rounding_unit = table.Column<long>(type: "bigint", nullable: false),
                    max_discount_percent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    default_levies_amount = table.Column<long>(type: "bigint", nullable: false),
                    is_active = table.Column<bool>(type: "bit", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ruleset_versions", x => new { x.code, x.version });
                });

            migrationBuilder.CreateTable(
                name: "subscription_plans",
                columns: table => new
                {
                    code = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    monthly_price = table.Column<long>(type: "bigint", nullable: false),
                    annual_price = table.Column<long>(type: "bigint", nullable: false),
                    max_users = table.Column<int>(type: "int", nullable: true),
                    max_cases_per_month = table.Column<int>(type: "int", nullable: true),
                    ocr_quota = table.Column<int>(type: "int", nullable: true),
                    sms_quota = table.Column<int>(type: "int", nullable: true),
                    modules = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    quarterly_discount_percent = table.Column<int>(type: "int", nullable: false, defaultValue: 5),
                    yearly_discount_percent = table.Column<int>(type: "int", nullable: false, defaultValue: 15),
                    SetupFee = table.Column<long>(type: "bigint", nullable: false),
                    is_active = table.Column<bool>(type: "bit", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_subscription_plans", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "tenant_onboardings",
                columns: table => new
                {
                    tenant_code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    legal_name = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    national_id = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    t1_completed_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    t2_completed_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    t3_completed_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    selected_company_codes = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    selected_ruleset_code = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    t4_completed_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    plan_code = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    billing_period = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    t5_completed_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    invited_admin_email = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    t6_completed_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    t7_completed_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    sandbox_test_note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    t8_completed_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_onboardings", x => x.tenant_code);
                });

            migrationBuilder.CreateTable(
                name: "tenants",
                columns: table => new
                {
                    code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    branding_display_name = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    branding_primary_color = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false),
                    branding_secondary_color = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false),
                    branding_logo_url = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    branding_support_phone = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    custom_domain = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenants", x => x.code);
                    table.CheckConstraint("ck_tenants_status", "status IN ('trial', 'active', 'suspended')");
                });

            migrationBuilder.CreateTable(
                name: "tariffs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    company_code = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    product_code = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    year = table.Column<int>(type: "int", nullable: false),
                    version = table.Column<int>(type: "int", nullable: false),
                    premium_base = table.Column<long>(type: "bigint", nullable: false),
                    max_discount_percent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    commission_percent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    is_active = table.Column<bool>(type: "bit", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tariffs", x => x.id);
                    table.ForeignKey(
                        name: "FK_tariffs_insurance_companies_company_code",
                        column: x => x.company_code,
                        principalTable: "insurance_companies",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tenant_consumption",
                columns: table => new
                {
                    tenant_code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    kind = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    period = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false),
                    count = table.Column<int>(type: "int", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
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

            migrationBuilder.CreateTable(
                name: "tenant_invoices",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: false),
                    tenant_code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    plan_code = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    plan_name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    billing_period = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    period_start = table.Column<DateOnly>(type: "date", nullable: false),
                    period_end = table.Column<DateOnly>(type: "date", nullable: false),
                    vat_percent = table.Column<int>(type: "int", nullable: false),
                    subscription_amount = table.Column<long>(type: "bigint", nullable: false),
                    period_discount = table.Column<long>(type: "bigint", nullable: false),
                    contract_discount = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    consumption_amount = table.Column<long>(type: "bigint", nullable: false),
                    add_on_amount = table.Column<long>(type: "bigint", nullable: false),
                    SetupFeeAmount = table.Column<long>(type: "bigint", nullable: false),
                    vat_amount = table.Column<long>(type: "bigint", nullable: false),
                    total_amount = table.Column<long>(type: "bigint", nullable: false),
                    issued_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    due_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    paid_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    failed_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    failure_reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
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

            migrationBuilder.CreateTable(
                name: "tenant_referrals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    referrer_tenant_code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    referred_tenant_code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    status = table.Column<int>(type: "int", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    credited_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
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

            migrationBuilder.CreateTable(
                name: "tenant_subscriptions",
                columns: table => new
                {
                    tenant_code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    plan_code = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    billing_period = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    contract_discount_percent = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    trial_ends_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    auto_renew = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    current_period_end = table.Column<DateOnly>(type: "date", nullable: true),
                    failed_invoice_count = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    suspended_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    last_reminder_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    reminder_stage = table.Column<int>(type: "int", nullable: true)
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

            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    tenant_code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                    display_name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    password_hash = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                    role = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    last_login_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    totp_secret = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false, defaultValue: ""),
                    totp_enabled_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    totp_recovery_code_hashes = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: false, defaultValue: ""),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_users", x => x.id);
                    table.CheckConstraint("ck_users_status", "status IN ('invited', 'active', 'suspended')");
                    table.ForeignKey(
                        name: "FK_users_tenants_tenant_code",
                        column: x => x.tenant_code,
                        principalTable: "tenants",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "staff_invitations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    user_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    tenant_code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    token_hash = table.Column<string>(type: "nchar(64)", fixedLength: true, maxLength: 64, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_staff_invitations", x => x.id);
                    table.ForeignKey(
                        name: "FK_staff_invitations_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "tenants",
                columns: new[] { "code", "custom_domain", "status", "branding_display_name", "branding_logo_url", "branding_primary_color", "branding_secondary_color", "branding_support_phone" },
                values: new object[,]
                {
                    { "alborz", null, "active", "کارگزاری البرز", null, "#1D4ED8", "#F59E0B", "۰۲۱-۰۰۰۰۰۰۰۱" },
                    { "demo-broker", null, "active", "کارگزاری نمونه InsuHub", null, "#0F6F5C", "#F2B544", "۰۲۱-۰۰۰۰۰۰۰۰" },
                    { "suspended-broker", null, "suspended", "کارگزاری غیرفعال", null, "#6B7280", "#9CA3AF", "۰۲۱-۰۰۰۰۰۰۰۲" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_logs_created",
                table: "audit_logs",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_audit_logs_entity",
                table: "audit_logs",
                columns: new[] { "entity_type", "entity_id" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_logs_tenant_created",
                table: "audit_logs",
                columns: new[] { "tenant_code", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_background_jobs_due",
                table: "background_jobs",
                columns: new[] { "Status", "NextAttemptAt" });

            migrationBuilder.CreateIndex(
                name: "ux_background_jobs_dedupe",
                table: "background_jobs",
                column: "DedupeKey",
                unique: true,
                filter: "[DedupeKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_business_records_lookup",
                table: "business_records",
                columns: new[] { "TenantCode", "RecordType", "LookupKey" });

            migrationBuilder.CreateIndex(
                name: "ix_business_records_owner",
                table: "business_records",
                columns: new[] { "TenantCode", "RecordType", "OwnerId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "ix_business_records_parent",
                table: "business_records",
                columns: new[] { "TenantCode", "RecordType", "ParentId" });

            migrationBuilder.CreateIndex(
                name: "ix_business_records_status",
                table: "business_records",
                columns: new[] { "TenantCode", "RecordType", "Status", "UpdatedAt" });

            migrationBuilder.CreateIndex(
                name: "ux_business_records_natural_key",
                table: "business_records",
                columns: new[] { "TenantCode", "RecordType", "Scope", "NaturalKey" },
                unique: true,
                filter: "[Scope] IS NOT NULL AND [NaturalKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_due",
                table: "outbox_messages",
                columns: new[] { "Status", "NextAttemptAt" });

            migrationBuilder.CreateIndex(
                name: "ix_ruleset_versions_active",
                table: "ruleset_versions",
                columns: new[] { "code", "is_active" });

            migrationBuilder.CreateIndex(
                name: "ux_staff_invitations_token_hash",
                table: "staff_invitations",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_staff_invitations_user_id",
                table: "staff_invitations",
                column: "user_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_tariffs_active",
                table: "tariffs",
                columns: new[] { "company_code", "product_code", "year", "is_active" });

            migrationBuilder.CreateIndex(
                name: "ux_tariffs_company_product_year_version",
                table: "tariffs",
                columns: new[] { "company_code", "product_code", "year", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_tenant_invoices_tenant_code",
                table: "tenant_invoices",
                column: "tenant_code");

            migrationBuilder.CreateIndex(
                name: "ux_tenant_invoices_number",
                table: "tenant_invoices",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tenant_referrals_referred_tenant_code",
                table: "tenant_referrals",
                column: "referred_tenant_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tenant_referrals_referrer_tenant_code",
                table: "tenant_referrals",
                column: "referrer_tenant_code");

            migrationBuilder.CreateIndex(
                name: "IX_tenant_subscriptions_plan_code",
                table: "tenant_subscriptions",
                column: "plan_code");

            migrationBuilder.CreateIndex(
                name: "ix_users_tenant_code",
                table: "users",
                column: "tenant_code");

            migrationBuilder.CreateIndex(
                name: "ux_users_email",
                table: "users",
                column: "email",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit_logs");

            migrationBuilder.DropTable(
                name: "background_jobs");

            migrationBuilder.DropTable(
                name: "business_counters");

            migrationBuilder.DropTable(
                name: "business_records");

            migrationBuilder.DropTable(
                name: "outbox_messages");

            migrationBuilder.DropTable(
                name: "ruleset_versions");

            migrationBuilder.DropTable(
                name: "staff_invitations");

            migrationBuilder.DropTable(
                name: "tariffs");

            migrationBuilder.DropTable(
                name: "tenant_consumption");

            migrationBuilder.DropTable(
                name: "tenant_invoices");

            migrationBuilder.DropTable(
                name: "tenant_onboardings");

            migrationBuilder.DropTable(
                name: "tenant_referrals");

            migrationBuilder.DropTable(
                name: "tenant_subscriptions");

            migrationBuilder.DropTable(
                name: "users");

            migrationBuilder.DropTable(
                name: "insurance_companies");

            migrationBuilder.DropTable(
                name: "subscription_plans");

            migrationBuilder.DropTable(
                name: "tenants");
        }
    }
}
