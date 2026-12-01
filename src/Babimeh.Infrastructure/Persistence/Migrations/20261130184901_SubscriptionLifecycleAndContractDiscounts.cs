using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Babimeh.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SubscriptionLifecycleAndContractDiscounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "auto_renew",
                table: "tenant_subscriptions",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "contract_discount_percent",
                table: "tenant_subscriptions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateOnly>(
                name: "current_period_end",
                table: "tenant_subscriptions",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "failed_invoice_count",
                table: "tenant_subscriptions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_reminder_at",
                table: "tenant_subscriptions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "suspended_at",
                table: "tenant_subscriptions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "trial_ends_at",
                table: "tenant_subscriptions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "contract_discount",
                table: "tenant_invoices",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "due_at",
                table: "tenant_invoices",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "failed_at",
                table: "tenant_invoices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "failure_reason",
                table: "tenant_invoices",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "paid_at",
                table: "tenant_invoices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "tenant_invoices",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "auto_renew",
                table: "tenant_subscriptions");

            migrationBuilder.DropColumn(
                name: "contract_discount_percent",
                table: "tenant_subscriptions");

            migrationBuilder.DropColumn(
                name: "current_period_end",
                table: "tenant_subscriptions");

            migrationBuilder.DropColumn(
                name: "failed_invoice_count",
                table: "tenant_subscriptions");

            migrationBuilder.DropColumn(
                name: "last_reminder_at",
                table: "tenant_subscriptions");

            migrationBuilder.DropColumn(
                name: "suspended_at",
                table: "tenant_subscriptions");

            migrationBuilder.DropColumn(
                name: "trial_ends_at",
                table: "tenant_subscriptions");

            migrationBuilder.DropColumn(
                name: "contract_discount",
                table: "tenant_invoices");

            migrationBuilder.DropColumn(
                name: "due_at",
                table: "tenant_invoices");

            migrationBuilder.DropColumn(
                name: "failed_at",
                table: "tenant_invoices");

            migrationBuilder.DropColumn(
                name: "failure_reason",
                table: "tenant_invoices");

            migrationBuilder.DropColumn(
                name: "paid_at",
                table: "tenant_invoices");

            migrationBuilder.DropColumn(
                name: "status",
                table: "tenant_invoices");
        }
    }
}
