using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FieldVisits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "arrived_at",
                table: "visits",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "collect_balance",
                table: "visits",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "contact_name",
                table: "visits",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "contact_phone",
                table: "visits",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "departed_at",
                table: "visits",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "duration_minutes",
                table: "visits",
                type: "integer",
                nullable: false,
                defaultValue: 60);

            migrationBuilder.AddColumn<string>(
                name: "field_report_json",
                table: "visits",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "latitude",
                table: "visits",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "longitude",
                table: "visits",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reference",
                table: "visits",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "service_order_id",
                table: "visits",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "content",
                table: "visit_attachments",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_signature",
                table: "visit_attachments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "mime",
                table: "visit_attachments",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "visit_events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    previous_status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    current_status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    comment = table.Column<string>(type: "text", nullable: true),
                    visit_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_visit_events", x => x.id);
                    table.ForeignKey(
                        name: "fk_visit_events_visits_visit_id",
                        column: x => x.visit_id,
                        principalTable: "visits",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_visits_service_order_id",
                table: "visits",
                column: "service_order_id");

            TenantRls.Enable(migrationBuilder, "visit_events");

            migrationBuilder.CreateIndex(
                name: "ix_visit_events_visit_id",
                table: "visit_events",
                column: "visit_id");

            migrationBuilder.AddForeignKey(
                name: "fk_visits_service_orders_service_order_id",
                table: "visits",
                column: "service_order_id",
                principalTable: "service_orders",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_visits_service_orders_service_order_id",
                table: "visits");

            migrationBuilder.DropTable(
                name: "visit_events");

            migrationBuilder.DropIndex(
                name: "ix_visits_service_order_id",
                table: "visits");

            migrationBuilder.DropColumn(
                name: "arrived_at",
                table: "visits");

            migrationBuilder.DropColumn(
                name: "collect_balance",
                table: "visits");

            migrationBuilder.DropColumn(
                name: "contact_name",
                table: "visits");

            migrationBuilder.DropColumn(
                name: "contact_phone",
                table: "visits");

            migrationBuilder.DropColumn(
                name: "departed_at",
                table: "visits");

            migrationBuilder.DropColumn(
                name: "duration_minutes",
                table: "visits");

            migrationBuilder.DropColumn(
                name: "field_report_json",
                table: "visits");

            migrationBuilder.DropColumn(
                name: "latitude",
                table: "visits");

            migrationBuilder.DropColumn(
                name: "longitude",
                table: "visits");

            migrationBuilder.DropColumn(
                name: "reference",
                table: "visits");

            migrationBuilder.DropColumn(
                name: "service_order_id",
                table: "visits");

            migrationBuilder.DropColumn(
                name: "content",
                table: "visit_attachments");

            migrationBuilder.DropColumn(
                name: "is_signature",
                table: "visit_attachments");

            migrationBuilder.DropColumn(
                name: "mime",
                table: "visit_attachments");
        }
    }
}
