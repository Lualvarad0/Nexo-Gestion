using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EmailTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "email_deliveries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    invitation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    delivered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    clicked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_email_deliveries", x => x.id);
                    table.ForeignKey(
                        name: "fk_email_deliveries_invitations_invitation_id",
                        column: x => x.invitation_id,
                        principalTable: "invitations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "email_template_versions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    sender_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    reply_to = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    subject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    preview = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    body = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    button = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    details = table.Column<string[]>(type: "text[]", nullable: false),
                    lifetime_days = table.Column<int>(type: "integer", nullable: true),
                    remind_after_three_days = table.Column<bool>(type: "boolean", nullable: false),
                    remind_before_expiry = table.Column<bool>(type: "boolean", nullable: false),
                    notify_expiry = table.Column<bool>(type: "boolean", nullable: false),
                    footer = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                    author_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    summary = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_email_template_versions", x => x.id);
                    table.ForeignKey(
                        name: "fk_email_template_versions_asp_net_users_author_id",
                        column: x => x.author_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.InsertData(
                table: "email_template_versions",
                columns: new[] { "id", "author_id", "author_name", "body", "button", "created_at", "details", "footer", "key", "lifetime_days", "notify_expiry", "preview", "remind_after_three_days", "remind_before_expiry", "reply_to", "sender_name", "subject", "summary", "title", "version" },
                values: new object[,]
                {
                    { new Guid("e3a11000-0000-4000-8000-000000000001"), null, "Nexo Gestión", "{{invita}} creó tu cuenta de {{rol}} en Nexo Gestión, donde vas a llevar clientes, ventas, servicio técnico e inventario en un solo lugar.\n\nActiva tu cuenta para elegir tu contraseña. Te toma unos 3 minutos.", "Activar mi cuenta", new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), new[] { "empresa", "correo", "plan", "vence" }, "Si no esperabas este correo, ignóralo: nadie podrá entrar sin el enlace.\nNexo Gestión · Desarrollado por Cornerstone Develop · Guayaquil, Ecuador", "invitation", 7, true, "Activa tu cuenta y elige tu contraseña en 3 minutos", true, true, "soporte@nexogestion.app", "Nexo Gestión", "Te invitaron a {{empresa}} en Nexo Gestión", "Texto original", "Hola {{nombre}}, tu espacio de {{empresa}} está listo", 1 },
                    { new Guid("e3a11000-0000-4000-8000-000000000002"), null, "Nexo Gestión", "Hola {{nombre}}, te recordamos que tu espacio de {{empresa}} ya está listo. Actívalo antes del {{vence}}.", "Activar ahora", new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), new[] { "empresa", "correo", "plan", "vence" }, "Si no esperabas este correo, ignóralo: nadie podrá entrar sin el enlace.\nNexo Gestión · Desarrollado por Cornerstone Develop · Guayaquil, Ecuador", "reminder", null, false, "El enlace vence el {{vence}}", false, false, "soporte@nexogestion.app", "Nexo Gestión", "{{nombre}}, tu cuenta de {{empresa}} te espera", "Texto original", "Aún no activas tu cuenta", 1 },
                    { new Guid("e3a11000-0000-4000-8000-000000000003"), null, "Nexo Gestión", "Hola {{nombre}}, {{invita}} te dio acceso como {{rol}}. Crea tu contraseña para empezar.", "Unirme al equipo", new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), new[] { "empresa", "correo", "vence" }, "Si no esperabas este correo, ignóralo: nadie podrá entrar sin el enlace.\nNexo Gestión · Desarrollado por Cornerstone Develop · Guayaquil, Ecuador", "member", 7, false, "Únete al equipo en Nexo Gestión", true, true, "soporte@nexogestion.app", "Nexo Gestión", "{{invita}} te invitó a {{empresa}}", "Texto original", "Te sumaron al equipo de {{empresa}}", 1 },
                    { new Guid("e3a11000-0000-4000-8000-000000000004"), null, "Nexo Gestión", "Te dejamos una lista de primeros pasos en tu inicio: invita a tu equipo, revisa tus documentos y registra tu primera orden.", "Ir a mi inicio", new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), new[] { "empresa", "correo", "plan" }, "Recibes este correo porque activaste tu cuenta. Si no fuiste tú, respóndenos.\nNexo Gestión · Desarrollado por Cornerstone Develop · Guayaquil, Ecuador", "welcome", null, false, "Tus primeros pasos para dejar todo a punto", false, false, "soporte@nexogestion.app", "Nexo Gestión", "¡Bienvenido a Nexo Gestión, {{nombre}}!", "Texto original", "Ya estás dentro de {{empresa}}", 1 },
                    { new Guid("e3a11000-0000-4000-8000-000000000005"), null, "Nexo Gestión", "Hola {{nombre}}, recibimos una solicitud para restablecer tu contraseña. Si no fuiste tú, ignora este correo.", "Elegir nueva contraseña", new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), new[] { "correo", "vence" }, "Si no esperabas este correo, ignóralo: nadie podrá entrar sin el enlace.\nNexo Gestión · Desarrollado por Cornerstone Develop · Guayaquil, Ecuador", "password", null, false, "El enlace es válido por 1 hora", false, false, "soporte@nexogestion.app", "Nexo Gestión", "Restablece tu contraseña de Nexo Gestión", "Texto original", "¿Olvidaste tu contraseña?", 1 },
                    { new Guid("e3a11000-0000-4000-8000-000000000006"), null, "Nexo Gestión", "{{nombre}} quiere recibir aquí los avisos de {{empresa}}. Confirma para activarlos.", "Confirmar correo", new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), new[] { "empresa", "vence" }, "Si no conoces a esta persona, ignóralo: no enviaremos nada más a esta dirección.\nNexo Gestión · Desarrollado por Cornerstone Develop · Guayaquil, Ecuador", "alert-email", null, false, "Un clic y listo", false, false, "soporte@nexogestion.app", "Nexo Gestión", "Confirma tu correo para recibir avisos", "Texto original", "Confirma este correo", 1 },
                    { new Guid("e3a11000-0000-4000-8000-000000000007"), null, "Nexo Gestión", "Hola {{nombre}}, {{invita}} entró a {{empresa}} en modo {{acceso}} para atender tu solicitud.", "Ver detalle", new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), new[] { "empresa" }, "Si no pediste ayuda a soporte, responde a este correo.\nNexo Gestión · Desarrollado por Cornerstone Develop · Guayaquil, Ecuador", "support", null, false, "Motivo y duración del acceso", false, false, "soporte@nexogestion.app", "Nexo Gestión", "Soporte entró a {{empresa}}", "Texto original", "Soporte revisó tu cuenta", 1 },
                    { new Guid("e3a11000-0000-4000-8000-000000000008"), null, "Nexo Gestión", "Hola {{nombre}}, tu espacio de {{empresa}} está suspendido. Tus datos se conservan. Escríbenos para reactivarlo.", "Hablar con soporte", new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), new[] { "empresa", "plan" }, "Si crees que es un error, responde a este correo.\nNexo Gestión · Desarrollado por Cornerstone Develop · Guayaquil, Ecuador", "suspended", null, false, "Cómo reactivarlo", false, false, "soporte@nexogestion.app", "Nexo Gestión", "Tu espacio de {{empresa}} está suspendido", "Texto original", "Suspendimos tu espacio", 1 },
                    { new Guid("e3a11000-0000-4000-8000-000000000009"), null, "Nexo Gestión", "Hola {{nombre}}, reactivamos {{empresa}}. Todo quedó como lo dejaste.", "Entrar", new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), new[] { "empresa", "plan" }, "Si tienes dudas, responde a este correo.\nNexo Gestión · Desarrollado por Cornerstone Develop · Guayaquil, Ecuador", "reactivated", null, false, "Todo quedó como lo dejaste", false, false, "soporte@nexogestion.app", "Nexo Gestión", "{{empresa}} ya está activa otra vez", "Texto original", "¡Bienvenido de vuelta!", 1 },
                    { new Guid("e3a11000-0000-4000-8000-000000000010"), null, "Nexo Gestión", "Hola {{nombre}}, este es tu resumen del día.", "Ver el detalle", new DateTimeOffset(new DateTime(2026, 12, 23, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), new string[0], "Para dejar de recibirlo, cámbialo en Mi perfil → Notificaciones.\nNexo Gestión · Desarrollado por Cornerstone Develop · Guayaquil, Ecuador", "digest", null, false, "Ventas, órdenes y pendientes", false, false, "soporte@nexogestion.app", "Nexo Gestión", "Así le fue hoy a {{empresa}}", "Texto original", "Tu día en {{empresa}}", 1 }
                });

            migrationBuilder.CreateIndex(
                name: "ix_email_deliveries_invitation_id",
                table: "email_deliveries",
                column: "invitation_id");

            migrationBuilder.CreateIndex(
                name: "ix_email_deliveries_key_sent_at",
                table: "email_deliveries",
                columns: new[] { "key", "sent_at" });

            migrationBuilder.CreateIndex(
                name: "ix_email_template_versions_author_id",
                table: "email_template_versions",
                column: "author_id");

            migrationBuilder.CreateIndex(
                name: "ix_email_template_versions_key_version",
                table: "email_template_versions",
                columns: new[] { "key", "version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "email_deliveries");

            migrationBuilder.DropTable(
                name: "email_template_versions");
        }
    }
}
