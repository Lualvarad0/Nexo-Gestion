using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ServiceQuoteVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "quote_history_json",
                table: "service_orders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "quote_revision",
                table: "service_orders",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "quote_token",
                table: "service_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_service_orders_quote_token",
                table: "service_orders",
                column: "quote_token",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_service_orders_quote_token",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "quote_history_json",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "quote_revision",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "quote_token",
                table: "service_orders");
        }
    }
}
