using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlanPriceTemplate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "email_template_versions",
                columns: new[] { "id", "author_id", "author_name", "body", "button", "created_at", "details", "footer", "key", "lifetime_days", "notify_expiry", "preview", "remind_after_three_days", "remind_before_expiry", "reply_to", "sender_name", "subject", "summary", "title", "version" },
                values: new object[] { new Guid("e3a11000-0000-4000-8000-000000000102"), null, "Nexo Gestión", "Hola {{nombre}}, el plan {{plan}} de {{empresa}} tendrá un precio nuevo. Hasta entonces nada cambia.", "Ver mi plan", new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), new[] { "empresa", "plan" }, "Si tienes dudas sobre el cambio, responde a este correo.\nNexo Gestión · Desarrollado por Cornerstone Develop · Guayaquil, Ecuador", "plan-price", null, false, "Te avisamos con 30 días", false, false, "soporte@nexogestion.app", "Nexo Gestión", "El precio del plan {{plan}} va a cambiar", "Texto original", "El precio de tu plan va a cambiar", 1 });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "email_template_versions",
                keyColumn: "id",
                keyValue: new Guid("e3a11000-0000-4000-8000-000000000102"));
        }
    }
}
