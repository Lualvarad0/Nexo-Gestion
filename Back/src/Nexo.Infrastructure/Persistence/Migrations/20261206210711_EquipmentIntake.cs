using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EquipmentIntake : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "state_since",
                table: "service_orders",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<DateOnly>(
                name: "warranty_until",
                table: "service_orders",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "service_equipment_secrets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_key = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    ciphertext = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    erased_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_equipment_secrets", x => x.id);
                    table.ForeignKey(
                        name: "fk_service_equipment_secrets_service_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "service_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "service_equipment_types",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: true),
                    code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    icon = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    sort = table.Column<int>(type: "integer", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    brands_json = table.Column<string>(type: "jsonb", nullable: false),
                    accessories_json = table.Column<string>(type: "jsonb", nullable: false),
                    damage_json = table.Column<string>(type: "jsonb", nullable: false),
                    problems_json = table.Column<string>(type: "jsonb", nullable: false),
                    model_placeholder = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_equipment_types", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "service_equipment_values",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_key = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    value = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_equipment_values", x => x.id);
                    table.ForeignKey(
                        name: "fk_service_equipment_values_service_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "service_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "service_intake_images",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    label = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    sort = table.Column<int>(type: "integer", nullable: false),
                    is_signature = table.Column<bool>(type: "boolean", nullable: false),
                    bytes = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    mime = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_intake_images", x => x.id);
                    table.ForeignKey(
                        name: "fk_service_intake_images_service_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "service_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "service_equipment_fields",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    equipment_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    label = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    format = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    options_json = table.Column<string>(type: "jsonb", nullable: false),
                    placeholder = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    help = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: true),
                    required = table.Column<bool>(type: "boolean", nullable: false),
                    sort = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_equipment_fields", x => x.id);
                    table.ForeignKey(
                        name: "fk_service_equipment_fields_equipment_types_equipment_type_id",
                        column: x => x.equipment_type_id,
                        principalTable: "service_equipment_types",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "service_intakes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    equipment_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    submission_id = table.Column<Guid>(type: "uuid", nullable: false),
                    power = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    priority = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    estimated_delivery = table.Column<DateOnly>(type: "date", nullable: false),
                    paid_in_full = table.Column<bool>(type: "boolean", nullable: false),
                    accessories_json = table.Column<string>(type: "jsonb", nullable: false),
                    damage_json = table.Column<string>(type: "jsonb", nullable: false),
                    tracking_token = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    terms = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_intakes", x => x.id);
                    table.ForeignKey(
                        name: "fk_service_intakes_service_equipment_types_equipment_type_id",
                        column: x => x.equipment_type_id,
                        principalTable: "service_equipment_types",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_service_intakes_service_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "service_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "service_equipment_types",
                columns: new[] { "id", "accessories_json", "active", "brands_json", "code", "company_id", "damage_json", "icon", "model_placeholder", "name", "problems_json", "sort" },
                values: new object[,]
                {
                    { new Guid("e0000000-0000-4000-8000-000000000001"), "[\"Cargador\",\"Bater\\u00EDa\",\"Funda o malet\\u00EDn\",\"Mouse\"]", true, "[\"HP\",\"Dell\",\"Lenovo\",\"Asus\",\"Acer\",\"Apple\"]", "laptop", null, "[\"Pantalla rota\",\"Rayones\",\"Golpes\",\"Teclas faltantes\",\"Bisagra da\\u00F1ada\",\"Tornillos faltantes\",\"Sello de garant\\u00EDa roto\"]", "laptop", "Ej. ThinkPad T14", "Laptop", "[\"No enciende\",\"Lento\",\"Pantalla azul\",\"No carga\",\"Se calienta\",\"Teclado no responde\",\"Mantenimiento\",\"Formateo\"]", 1 },
                    { new Guid("e0000000-0000-4000-8000-000000000002"), "[\"Cable de poder\",\"Teclado\",\"Mouse\",\"Monitor\",\"Cable de video\"]", true, "[\"Dell\",\"HP\",\"Lenovo\",\"Ensamblado\"]", "escritorio", null, "[\"Golpes\",\"Rayones\",\"Puertos da\\u00F1ados\",\"Tapa faltante\",\"Sello de garant\\u00EDa roto\"]", "monitor", "Ej. OptiPlex 7090", "Escritorio", "[\"No enciende\",\"Lento\",\"Se reinicia\",\"Sin video\",\"Ruido\",\"Mantenimiento\",\"Formateo\"]", 2 },
                    { new Guid("e0000000-0000-4000-8000-000000000003"), "[\"Cable de poder\",\"Cable USB\",\"Cartuchos / t\\u00F3ner\",\"Bandeja\"]", true, "[\"Epson\",\"HP\",\"Canon\",\"Brother\"]", "impresora", null, "[\"Golpes\",\"Tapa rota\",\"Bandeja rota\",\"Derrame de tinta\"]", "printer", "Ej. EcoTank L3250", "Impresora", "[\"No imprime\",\"Atasco de papel\",\"Manchas\",\"No toma papel\",\"Error en pantalla\",\"Mantenimiento\",\"Recarga de tinta\"]", 3 },
                    { new Guid("e0000000-0000-4000-8000-000000000004"), "[\"Fuente de poder\",\"Cable de red\",\"Antenas\",\"Cable de fibra / patch cord\",\"Base o soporte\"]", true, "[\"TP-Link\",\"Huawei\",\"ZTE\",\"Mikrotik\",\"Ubiquiti\",\"Cisco\",\"Tenda\"]", "router_red", null, "[\"Antena rota\",\"Puerto da\\u00F1ado\",\"Carcasa rota\",\"Quemado\",\"Sello de garant\\u00EDa roto\"]", "router", "Ej. Archer AX23", "Router / red", "[\"Sin internet\",\"WiFi d\\u00E9bil\",\"Se reinicia solo\",\"Luces apagadas\",\"No da IP\",\"Olvid\\u00F3 contrase\\u00F1a\",\"Configuraci\\u00F3n\",\"Actualizar firmware\"]", 4 },
                    { new Guid("e0000000-0000-4000-8000-000000000005"), "[\"Cable de poder\",\"Cable USB / datos\",\"Software\"]", true, "[\"Forza\",\"APC\",\"CDP\",\"Tripp Lite\"]", "ups", null, "[\"Golpes\",\"Carcasa rota\",\"Quemado\",\"Bater\\u00EDa hinchada\"]", "battery", "Ej. NT-1011", "UPS", "[\"No enciende\",\"No retiene carga\",\"Pita constantemente\",\"Cambio de bater\\u00EDa\"]", 5 },
                    { new Guid("e0000000-0000-4000-8000-000000000006"), "[\"Cargador\",\"Cable\",\"Funda\",\"Chip / SIM\",\"Memoria microSD\",\"L\\u00E1piz\"]", true, "[\"Samsung\",\"Apple\",\"Xiaomi\",\"Motorola\",\"Huawei\"]", "celular", null, "[\"Pantalla rota\",\"Tapa rota\",\"C\\u00E1mara rota\",\"Mojado\",\"Botones da\\u00F1ados\"]", "smartphone", "Ej. Galaxy A55", "Celular / tablet", "[\"Pantalla rota\",\"No carga\",\"Bater\\u00EDa dura poco\",\"Mojado\",\"No enciende\",\"Liberaci\\u00F3n\",\"Software\"]", 6 },
                    { new Guid("e0000000-0000-4000-8000-000000000007"), "[\"Cable de poder\",\"Control remoto\",\"Estuche\"]", true, "[]", "otro", null, "[\"Golpes\",\"Rayones\",\"Piezas faltantes\"]", "box", "Modelo o referencia", "Otro", "[\"No enciende\",\"Mantenimiento\",\"Revisi\\u00F3n general\"]", 7 }
                });

            migrationBuilder.InsertData(
                table: "service_equipment_fields",
                columns: new[] { "id", "equipment_type_id", "format", "help", "key", "kind", "label", "options_json", "placeholder", "required", "sort" },
                values: new object[,]
                {
                    { new Guid("f0000000-0000-4000-8000-000000000101"), new Guid("e0000000-0000-4000-8000-000000000001"), null, null, "inicio", "Secreto", "Contraseña o PIN de inicio", "[]", null, false, 1 },
                    { new Guid("f0000000-0000-4000-8000-000000000102"), new Guid("e0000000-0000-4000-8000-000000000001"), null, null, "respaldo", "Seleccion", "Respaldo de información", "[\"No\",\"S\\u00ED, todo\",\"S\\u00ED, solo documentos y fotos\"]", null, false, 2 },
                    { new Guid("f0000000-0000-4000-8000-000000000103"), new Guid("e0000000-0000-4000-8000-000000000001"), null, null, "sistema", "Texto", "Sistema operativo", "[]", null, false, 3 },
                    { new Guid("f0000000-0000-4000-8000-000000000201"), new Guid("e0000000-0000-4000-8000-000000000002"), null, null, "inicio", "Secreto", "Contraseña de inicio", "[]", null, false, 1 },
                    { new Guid("f0000000-0000-4000-8000-000000000202"), new Guid("e0000000-0000-4000-8000-000000000002"), null, null, "respaldo", "Seleccion", "Respaldo de información", "[\"No\",\"S\\u00ED, todo\",\"S\\u00ED, solo documentos y fotos\"]", null, false, 2 },
                    { new Guid("f0000000-0000-4000-8000-000000000203"), new Guid("e0000000-0000-4000-8000-000000000002"), null, null, "procesador", "Texto", "Procesador / RAM", "[]", null, false, 3 },
                    { new Guid("f0000000-0000-4000-8000-000000000301"), new Guid("e0000000-0000-4000-8000-000000000003"), null, null, "paginas", "Numero", "Contador de páginas", "[]", null, false, 1 },
                    { new Guid("f0000000-0000-4000-8000-000000000302"), new Guid("e0000000-0000-4000-8000-000000000003"), null, null, "tinta", "Seleccion", "Sistema de tinta", "[\"Cartucho\",\"Tanque de tinta (EcoTank)\",\"T\\u00F3ner l\\u00E1ser\"]", null, false, 2 },
                    { new Guid("f0000000-0000-4000-8000-000000000303"), new Guid("e0000000-0000-4000-8000-000000000003"), null, null, "niveles", "Texto", "Niveles de tinta al recibir", "[]", null, false, 3 },
                    { new Guid("f0000000-0000-4000-8000-000000000401"), new Guid("e0000000-0000-4000-8000-000000000004"), null, null, "subtipo", "Seleccion", "Tipo de equipo de red", "[\"Router WiFi\",\"M\\u00F3dem u ONT del proveedor\",\"Switch\",\"Access point\",\"Repetidor o extensor\",\"Mesh\"]", null, false, 1 },
                    { new Guid("f0000000-0000-4000-8000-000000000402"), new Guid("e0000000-0000-4000-8000-000000000004"), null, null, "isp", "Seleccion", "Proveedor de internet", "[\"No aplica o propio\",\"CNT\",\"Netlife\",\"Claro\",\"Xtrim\",\"Puntonet\",\"Otro\"]", null, false, 2 },
                    { new Guid("f0000000-0000-4000-8000-000000000403"), new Guid("e0000000-0000-4000-8000-000000000004"), null, null, "conexion", "Seleccion", "Tipo de conexión", "[\"Fibra \\u00F3ptica\",\"Cable coaxial\",\"ADSL\",\"Antena o inal\\u00E1mbrico\",\"Solo red local\"]", null, false, 3 },
                    { new Guid("f0000000-0000-4000-8000-000000000404"), new Guid("e0000000-0000-4000-8000-000000000004"), "Mac", null, "mac", "Texto", "Dirección MAC", "[]", "AA:BB:CC:DD:EE:FF", false, 4 },
                    { new Guid("f0000000-0000-4000-8000-000000000405"), new Guid("e0000000-0000-4000-8000-000000000004"), "Ipv4", null, "ipv4", "Texto", "IP de administración", "[]", "192.168.1.1", false, 5 },
                    { new Guid("f0000000-0000-4000-8000-000000000406"), new Guid("e0000000-0000-4000-8000-000000000004"), null, null, "admin", "Secreto", "Usuario y clave de administración", "[]", null, false, 6 },
                    { new Guid("f0000000-0000-4000-8000-000000000407"), new Guid("e0000000-0000-4000-8000-000000000004"), null, null, "ssid", "Texto", "Nombre de la red WiFi / SSID", "[]", null, false, 7 },
                    { new Guid("f0000000-0000-4000-8000-000000000408"), new Guid("e0000000-0000-4000-8000-000000000004"), null, null, "wifi", "Secreto", "Clave del WiFi", "[]", null, false, 8 },
                    { new Guid("f0000000-0000-4000-8000-000000000409"), new Guid("e0000000-0000-4000-8000-000000000004"), null, null, "luces", "Seleccion", "Luces al recibirlo", "[\"No se prob\\u00F3\",\"Todas apagadas\",\"Solo luz de encendido\",\"Encendido \\u002B WAN o Internet\",\"Todas normales\",\"Parpadeo anormal o luz roja\"]", null, false, 9 },
                    { new Guid("f0000000-0000-4000-8000-000000000410"), new Guid("e0000000-0000-4000-8000-000000000004"), null, null, "conservar", "Seleccion", "¿Conservar la configuración actual?", "[\"S\\u00ED, no borrar nada\",\"Se puede restablecer de f\\u00E1brica\"]", null, false, 10 },
                    { new Guid("f0000000-0000-4000-8000-000000000501"), new Guid("e0000000-0000-4000-8000-000000000005"), null, null, "va", "Texto", "Capacidad en VA", "[]", null, false, 1 },
                    { new Guid("f0000000-0000-4000-8000-000000000502"), new Guid("e0000000-0000-4000-8000-000000000005"), null, null, "bateria", "Seleccion", "Batería", "[\"Original\",\"Reemplazada antes\",\"No se sabe\"]", null, false, 2 },
                    { new Guid("f0000000-0000-4000-8000-000000000601"), new Guid("e0000000-0000-4000-8000-000000000006"), "Imei", "Marca *#06# para verlo", "imei", "Texto", "IMEI", "[]", null, false, 1 },
                    { new Guid("f0000000-0000-4000-8000-000000000602"), new Guid("e0000000-0000-4000-8000-000000000006"), null, null, "pin", "Secreto", "PIN o patrón de desbloqueo", "[]", null, false, 2 },
                    { new Guid("f0000000-0000-4000-8000-000000000603"), new Guid("e0000000-0000-4000-8000-000000000006"), null, null, "cuenta", "Seleccion", "Cuenta Google / iCloud", "[\"No s\\u00E9\",\"S\\u00ED, el cliente conoce la clave\",\"Bloqueada u olvidada\"]", null, false, 3 },
                    { new Guid("f0000000-0000-4000-8000-000000000701"), new Guid("e0000000-0000-4000-8000-000000000007"), null, null, "descripcion", "Texto", "Describe el equipo", "[]", null, false, 1 }
                });

            migrationBuilder.CreateIndex(
                name: "ix_service_equipment_fields_equipment_type_id_key",
                table: "service_equipment_fields",
                columns: new[] { "equipment_type_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_service_equipment_secrets_order_id_field_key",
                table: "service_equipment_secrets",
                columns: new[] { "order_id", "field_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_service_equipment_types_code",
                table: "service_equipment_types",
                column: "code",
                unique: true,
                filter: "company_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_service_equipment_types_company_id_code",
                table: "service_equipment_types",
                columns: new[] { "company_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_service_equipment_values_order_id_field_key",
                table: "service_equipment_values",
                columns: new[] { "order_id", "field_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_service_intake_images_order_id_sort",
                table: "service_intake_images",
                columns: new[] { "order_id", "sort" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_service_intakes_company_id_submission_id",
                table: "service_intakes",
                columns: new[] { "company_id", "submission_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_service_intakes_equipment_type_id",
                table: "service_intakes",
                column: "equipment_type_id");

            migrationBuilder.CreateIndex(
                name: "ix_service_intakes_order_id",
                table: "service_intakes",
                column: "order_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_service_intakes_tracking_token",
                table: "service_intakes",
                column: "tracking_token",
                unique: true);

            migrationBuilder.Sql("""
                UPDATE service_orders AS o SET state_since = COALESCE(
                    (SELECT MAX(c.at) FROM service_order_status_changes c WHERE c.service_order_id = o.id),
                    o.delivered_at, o.ready_at, o.received_at);

                GRANT SELECT, INSERT, UPDATE ON service_equipment_types TO nexo_app;
                ALTER TABLE service_equipment_types ENABLE ROW LEVEL SECURITY;
                ALTER TABLE service_equipment_types FORCE ROW LEVEL SECURITY;
                CREATE POLICY equipment_scope ON service_equipment_types FOR SELECT USING
                    (company_id IS NULL OR company_id = nullif(current_setting('app.company_id', true), '')::uuid);
                CREATE POLICY equipment_write ON service_equipment_types FOR ALL USING
                    (company_id = nullif(current_setting('app.company_id', true), '')::uuid) WITH CHECK
                    (company_id = nullif(current_setting('app.company_id', true), '')::uuid);

                GRANT SELECT, INSERT, UPDATE ON service_equipment_fields TO nexo_app;
                ALTER TABLE service_equipment_fields ENABLE ROW LEVEL SECURITY;
                ALTER TABLE service_equipment_fields FORCE ROW LEVEL SECURITY;
                CREATE POLICY equipment_field_scope ON service_equipment_fields FOR SELECT USING
                    (EXISTS (SELECT 1 FROM service_equipment_types t WHERE t.id = equipment_type_id));
                CREATE POLICY equipment_field_write ON service_equipment_fields FOR ALL USING
                    (EXISTS (SELECT 1 FROM service_equipment_types t WHERE t.id = equipment_type_id AND
                        t.company_id = nullif(current_setting('app.company_id', true), '')::uuid)) WITH CHECK
                    (EXISTS (SELECT 1 FROM service_equipment_types t WHERE t.id = equipment_type_id AND
                        t.company_id = nullif(current_setting('app.company_id', true), '')::uuid));
                """);
            TenantRls.Enable(migrationBuilder, "service_intakes");
            TenantRls.Enable(migrationBuilder, "service_equipment_values");
            TenantRls.Enable(migrationBuilder, "service_equipment_secrets");
            TenantRls.Enable(migrationBuilder, "service_intake_images");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "service_equipment_fields");

            migrationBuilder.DropTable(
                name: "service_equipment_secrets");

            migrationBuilder.DropTable(
                name: "service_equipment_values");

            migrationBuilder.DropTable(
                name: "service_intake_images");

            migrationBuilder.DropTable(
                name: "service_intakes");

            migrationBuilder.DropTable(
                name: "service_equipment_types");

            migrationBuilder.DropColumn(
                name: "state_since",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "warranty_until",
                table: "service_orders");
        }
    }
}
