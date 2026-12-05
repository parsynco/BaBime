using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace InsuHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialTenants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tenants",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    branding_display_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    branding_primary_color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    branding_secondary_color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    branding_logo_url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    branding_support_phone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    custom_domain = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenants", x => x.code);
                    table.CheckConstraint("ck_tenants_status", "status IN ('trial', 'active', 'suspended')");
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
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tenants");
        }
    }
}
