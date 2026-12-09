using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SettingsAndServiceTicket : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "birth_date",
                table: "users",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "advance_method",
                table: "service_orders",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "advance_paid",
                table: "service_orders",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "estimated_cost",
                table: "service_orders",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observations",
                table: "service_orders",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "address",
                table: "companies",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "customer_source",
                table: "companies",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<List<string>>(
                name: "disabled_modules",
                table: "companies",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);

            migrationBuilder.AddColumn<DateOnly>(
                name: "founded_on",
                table: "companies",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "logo_content_type",
                table: "companies",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "logo_image",
                table: "companies",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "product_source",
                table: "companies",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "service_ticket_copies",
                table: "companies",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "service_ticket_footer",
                table: "companies",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "service_ticket_important_notes",
                table: "companies",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "service_ticket_show_logo",
                table: "companies",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "service_ticket_show_prices",
                table: "companies",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "service_ticket_show_signatures",
                table: "companies",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "service_ticket_title",
                table: "companies",
                type: "character varying(120)",
                maxLength: 120,
                nullable: false,
                defaultValue: "");

            // Valores iniciales para las empresas que ya existen.
            migrationBuilder.Sql("""
                UPDATE companies SET customer_source = 'Manual', product_source = 'Manual', service_ticket_copies = 2,
                    service_ticket_show_logo = true, service_ticket_show_prices = true, service_ticket_show_signatures = true,
                    service_ticket_title = 'Orden de servicio técnico',
                    service_ticket_important_notes = 'El cliente declara que el equipo se entrega en las condiciones descritas. La empresa no se responsabiliza por la información almacenada; respalde sus datos antes de entregar el equipo. Los equipos no retirados en 90 días después de notificados se considerarán abandonados.'
                WHERE service_ticket_title = '';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "birth_date",
                table: "users");

            migrationBuilder.DropColumn(
                name: "advance_method",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "advance_paid",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "estimated_cost",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "observations",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "address",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "customer_source",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "disabled_modules",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "founded_on",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "logo_content_type",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "logo_image",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "product_source",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "service_ticket_copies",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "service_ticket_footer",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "service_ticket_important_notes",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "service_ticket_show_logo",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "service_ticket_show_prices",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "service_ticket_show_signatures",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "service_ticket_title",
                table: "companies");
        }
    }
}
