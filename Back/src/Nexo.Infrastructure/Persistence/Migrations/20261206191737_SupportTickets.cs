using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SupportTickets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence(
                name: "support_ticket_number");

            migrationBuilder.CreateTable(
                name: "support_tickets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('support_ticket_number')"),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    modulo = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    prioridad = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    estado = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    asunto = table.Column<string>(type: "character varying(180)", maxLength: 180, nullable: false),
                    asignado_a_id = table.Column<Guid>(type: "uuid", nullable: true),
                    datos_tecnicos = table.Column<string>(type: "jsonb", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    primera_respuesta_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    resuelto_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cerrado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    calificacion = table.Column<int>(type: "integer", nullable: true),
                    comentario_calificacion = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ultimo_usuario_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ultimo_soporte_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    usuario_leido_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    soporte_leido_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revision = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_support_tickets", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "support_events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    valor_anterior = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    valor_nuevo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    autor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_support_events", x => x.id);
                    table.ForeignKey(
                        name: "fk_support_events_support_tickets_ticket_id",
                        column: x => x.ticket_id,
                        principalTable: "support_tickets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "support_messages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                    autor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    es_soporte = table.Column<bool>(type: "boolean", nullable: false),
                    es_nota_interna = table.Column<bool>(type: "boolean", nullable: false),
                    contenido = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    leido_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_support_messages", x => x.id);
                    table.ForeignKey(
                        name: "fk_support_messages_support_tickets_ticket_id",
                        column: x => x.ticket_id,
                        principalTable: "support_tickets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "support_attachments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mensaje_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre_archivo = table.Column<string>(type: "character varying(180)", maxLength: 180, nullable: false),
                    tipo_mime = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    tamano_bytes = table.Column<int>(type: "integer", nullable: false),
                    contenido = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_support_attachments", x => x.id);
                    table.ForeignKey(
                        name: "fk_support_attachments_ticket_mensajes_mensaje_id",
                        column: x => x.mensaje_id,
                        principalTable: "support_messages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_support_attachments_mensaje_id",
                table: "support_attachments",
                column: "mensaje_id");

            migrationBuilder.CreateIndex(
                name: "ix_support_events_company_id_ticket_id_creado_en_id",
                table: "support_events",
                columns: new[] { "company_id", "ticket_id", "creado_en", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_support_events_ticket_id",
                table: "support_events",
                column: "ticket_id");

            migrationBuilder.CreateIndex(
                name: "ix_support_messages_company_id_ticket_id_creado_en_id",
                table: "support_messages",
                columns: new[] { "company_id", "ticket_id", "creado_en", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_support_messages_ticket_id",
                table: "support_messages",
                column: "ticket_id");

            migrationBuilder.CreateIndex(
                name: "ix_support_tickets_company_id_usuario_id_actualizado_en",
                table: "support_tickets",
                columns: new[] { "company_id", "usuario_id", "actualizado_en" });

            migrationBuilder.CreateIndex(
                name: "ix_support_tickets_estado_resuelto_en",
                table: "support_tickets",
                columns: new[] { "estado", "resuelto_en" });

            migrationBuilder.CreateIndex(
                name: "ix_support_tickets_numero",
                table: "support_tickets",
                column: "numero",
                unique: true);
            TenantRls.Enable(migrationBuilder, "support_tickets");
            TenantRls.Enable(migrationBuilder, "support_messages");
            TenantRls.Enable(migrationBuilder, "support_attachments");
            TenantRls.Enable(migrationBuilder, "support_events");
            migrationBuilder.Sql("GRANT USAGE ON SEQUENCE support_ticket_number TO nexo_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "support_attachments");

            migrationBuilder.DropTable(
                name: "support_events");

            migrationBuilder.DropTable(
                name: "support_messages");

            migrationBuilder.DropTable(
                name: "support_tickets");

            migrationBuilder.DropSequence(
                name: "support_ticket_number");
        }
    }
}
