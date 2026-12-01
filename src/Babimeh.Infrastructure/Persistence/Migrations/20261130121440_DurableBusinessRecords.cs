using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Babimeh.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DurableBusinessRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "background_jobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    JobType = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Payload = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastError = table.Column<string>(type: "text", nullable: true),
                    DedupeKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_background_jobs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "business_counters",
                columns: table => new
                {
                    TenantCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Value = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_business_counters", x => new { x.TenantCode, x.Name });
                });

            migrationBuilder.CreateTable(
                name: "business_records",
                columns: table => new
                {
                    TenantCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    RecordType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: true),
                    ParentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Scope = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    NaturalKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    LookupKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Payload = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_business_records", x => new { x.TenantCode, x.RecordType, x.RecordId });
                });

            migrationBuilder.CreateIndex(
                name: "ix_background_jobs_due",
                table: "background_jobs",
                columns: new[] { "Status", "NextAttemptAt" });

            migrationBuilder.CreateIndex(
                name: "ux_background_jobs_dedupe",
                table: "background_jobs",
                column: "DedupeKey",
                unique: true);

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
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "background_jobs");

            migrationBuilder.DropTable(
                name: "business_counters");

            migrationBuilder.DropTable(
                name: "business_records");
        }
    }
}
