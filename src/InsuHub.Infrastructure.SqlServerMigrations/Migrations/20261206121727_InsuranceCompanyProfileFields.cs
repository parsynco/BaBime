using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuHub.Infrastructure.Persistence.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class InsuranceCompanyProfileFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "branch_count",
                table: "insurance_companies",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "founded_year",
                table: "insurance_companies",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "image_logo_url",
                table: "insurance_companies",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "user_stars",
                table: "insurance_companies",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "branch_count",
                table: "insurance_companies");

            migrationBuilder.DropColumn(
                name: "founded_year",
                table: "insurance_companies");

            migrationBuilder.DropColumn(
                name: "image_logo_url",
                table: "insurance_companies");

            migrationBuilder.DropColumn(
                name: "user_stars",
                table: "insurance_companies");
        }
    }
}
