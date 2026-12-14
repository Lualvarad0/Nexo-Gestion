using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MessageReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "external_id",
                table: "service_order_notes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "body",
                table: "order_notices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "delivered",
                table: "order_notices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "destination",
                table: "order_notices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "failed",
                table: "order_notices",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "fallback",
                table: "order_notices",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "provider_id",
                table: "order_notices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "read",
                table: "order_notices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_service_order_notes_company_id_external_id",
                table: "service_order_notes",
                columns: new[] { "company_id", "external_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_order_notices_company_id_provider_id",
                table: "order_notices",
                columns: new[] { "company_id", "provider_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_service_order_notes_company_id_external_id",
                table: "service_order_notes");

            migrationBuilder.DropIndex(
                name: "ix_order_notices_company_id_provider_id",
                table: "order_notices");

            migrationBuilder.DropColumn(
                name: "external_id",
                table: "service_order_notes");

            migrationBuilder.DropColumn(
                name: "body",
                table: "order_notices");

            migrationBuilder.DropColumn(
                name: "delivered",
                table: "order_notices");

            migrationBuilder.DropColumn(
                name: "destination",
                table: "order_notices");

            migrationBuilder.DropColumn(
                name: "failed",
                table: "order_notices");

            migrationBuilder.DropColumn(
                name: "fallback",
                table: "order_notices");

            migrationBuilder.DropColumn(
                name: "provider_id",
                table: "order_notices");

            migrationBuilder.DropColumn(
                name: "read",
                table: "order_notices");
        }
    }
}
