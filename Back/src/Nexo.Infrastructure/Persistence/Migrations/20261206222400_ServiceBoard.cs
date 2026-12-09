using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ServiceBoard : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "board_payment_method",
                table: "service_orders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "board_warranty_days",
                table: "service_orders",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "quote_answered_at",
                table: "service_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "quote_detail",
                table: "service_orders",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "quote_sent_at",
                table: "service_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "quote_state",
                table: "service_orders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "board_before",
                table: "service_order_status_changes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "previous_status",
                table: "service_order_status_changes",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "reverts_event_id",
                table: "service_order_status_changes",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql("""
                -- Ejecutar como el rol de migraciones. La relación por empresa conserva el aislamiento.
                UPDATE service_orders AS order_row
                SET state_since = COALESCE(
                    (SELECT MAX(event_row.at)
                     FROM service_order_status_changes AS event_row
                     WHERE event_row.service_order_id = order_row.id AND event_row.company_id = order_row.company_id),
                    order_row.received_at
                )
                WHERE order_row.state_since IS DISTINCT FROM COALESCE(
                    (SELECT MAX(event_row.at)
                     FROM service_order_status_changes AS event_row
                     WHERE event_row.service_order_id = order_row.id AND event_row.company_id = order_row.company_id),
                    order_row.received_at
                );
                """);

            migrationBuilder.CreateIndex(
                name: "ix_service_orders_company_id_status_state_since",
                table: "service_orders",
                columns: new[] { "company_id", "status", "state_since" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_service_orders_company_id_status_state_since",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "board_payment_method",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "board_warranty_days",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "quote_answered_at",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "quote_detail",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "quote_sent_at",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "quote_state",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "board_before",
                table: "service_order_status_changes");

            migrationBuilder.DropColumn(
                name: "previous_status",
                table: "service_order_status_changes");

            migrationBuilder.DropColumn(
                name: "reverts_event_id",
                table: "service_order_status_changes");
        }
    }
}
