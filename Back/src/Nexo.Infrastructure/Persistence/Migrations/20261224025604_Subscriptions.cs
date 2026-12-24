using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Subscriptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "subscription_assigned_at",
                table: "companies",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "subscription_at_end",
                table: "companies",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "subscription_grace_started_at",
                table: "companies",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "subscription_payment",
                table: "companies",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "subscription_reason",
                table: "companies",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "subscription_since",
                table: "companies",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "subscription_until",
                table: "companies",
                type: "date",
                nullable: true);

            // Las empresas que ya tenían plan quedan como «Pagado» desde el día en que se les asignó.
            migrationBuilder.Sql("""
                UPDATE companies SET
                    subscription_payment = 'Paid',
                    subscription_reason = 'Plan anterior al registro de condiciones',
                    subscription_assigned_at = coalesce((technical_preferences_json::jsonb ->> 'PlanAssignedAt')::timestamptz, created_at),
                    subscription_since = (coalesce((technical_preferences_json::jsonb ->> 'PlanAssignedAt')::timestamptz, created_at) AT TIME ZONE 'America/Guayaquil')::date
                WHERE plan IS NOT NULL;
                """);

            migrationBuilder.InsertData(
                table: "email_template_versions",
                columns: new[] { "id", "author_id", "author_name", "body", "button", "created_at", "details", "footer", "key", "lifetime_days", "notify_expiry", "preview", "remind_after_three_days", "remind_before_expiry", "reply_to", "sender_name", "subject", "summary", "title", "version" },
                values: new object[] { new Guid("e3a11000-0000-4000-8000-000000000101"), null, "Nexo Gestión", "Hola {{nombre}}, actualizamos el plan de {{empresa}}. En tu Configuración ves qué incluye y cuánto estás usando.", "Ver mi plan", new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), new[] { "empresa", "plan" }, "Si tienes dudas sobre tu plan, responde a este correo.\nNexo Gestión · Desarrollado por Cornerstone Develop · Guayaquil, Ecuador", "plan-changed", null, false, "Qué incluye y hasta cuándo", false, false, "soporte@nexogestion.app", "Nexo Gestión", "El plan de {{empresa}} cambió", "Texto original", "Tu plan ahora es {{plan}}", 1 });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Incluye las versiones editadas después: la versión anterior no conoce esta plantilla.
            migrationBuilder.Sql("DELETE FROM email_template_versions WHERE key = 'plan-changed';");

            migrationBuilder.DropColumn(
                name: "subscription_assigned_at",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "subscription_at_end",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "subscription_grace_started_at",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "subscription_payment",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "subscription_reason",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "subscription_since",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "subscription_until",
                table: "companies");
        }
    }
}
