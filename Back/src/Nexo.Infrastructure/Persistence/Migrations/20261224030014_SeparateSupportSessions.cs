using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SeparateSupportSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_support_access_grants_platform_user_id",
                table: "support_access_grants");

            migrationBuilder.AddColumn<int>(
                name: "extended_minutes",
                table: "support_access_grants",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "reads",
                table: "support_access_grants",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.InsertData(
                table: "email_template_versions",
                columns: new[] { "id", "author_id", "author_name", "body", "button", "created_at", "details", "footer", "key", "lifetime_days", "notify_expiry", "preview", "remind_after_three_days", "remind_before_expiry", "reply_to", "sender_name", "subject", "summary", "title", "version" },
                values: new object[] { new Guid("e3a11000-0000-4000-8000-000000000011"), null, "Nexo Gestión", "Hola {{nombre}}, terminó el acceso de {{invita}} a {{empresa}}. Fue en modo {{acceso}} y quedó registrado en la auditoría.", "Ver detalle", new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), new[] { "empresa" }, "Si no pediste ayuda a soporte, responde a este correo.\nNexo Gestión · Desarrollado por Cornerstone Develop · Guayaquil, Ecuador", "support-ended", null, false, "Cuánto duró el acceso", false, false, "soporte@nexogestion.app", "Nexo Gestión", "Soporte salió de {{empresa}}", "Texto original", "Soporte salió de tu espacio", 1 });

            // Los accesos anteriores vencían sin cerrarse. El índice único solo admite uno abierto por superadministrador.
            migrationBuilder.Sql("UPDATE support_access_grants SET ended_at = LEAST(expires_at, now()) WHERE ended_at IS NULL;");

            migrationBuilder.CreateIndex(
                name: "ix_support_access_grants_platform_user_id",
                table: "support_access_grants",
                column: "platform_user_id",
                unique: true,
                filter: "ended_at IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_support_access_grants_platform_user_id",
                table: "support_access_grants");

            migrationBuilder.DeleteData(
                table: "email_template_versions",
                keyColumn: "id",
                keyValue: new Guid("e3a11000-0000-4000-8000-000000000011"));

            migrationBuilder.DropColumn(
                name: "extended_minutes",
                table: "support_access_grants");

            migrationBuilder.DropColumn(
                name: "reads",
                table: "support_access_grants");

            migrationBuilder.CreateIndex(
                name: "ix_support_access_grants_platform_user_id",
                table: "support_access_grants",
                column: "platform_user_id");
        }
    }
}
