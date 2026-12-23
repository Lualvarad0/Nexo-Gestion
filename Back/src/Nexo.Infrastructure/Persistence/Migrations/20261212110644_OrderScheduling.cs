using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OrderScheduling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "cancellation_reason",
                table: "service_orders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "legacy_priority",
                table: "service_orders",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "Normal");

            migrationBuilder.AddColumn<DateOnly>(
                name: "legacy_promise",
                table: "service_orders",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "cancellation_reason",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "legacy_priority",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "legacy_promise",
                table: "service_orders");
        }
    }
}
