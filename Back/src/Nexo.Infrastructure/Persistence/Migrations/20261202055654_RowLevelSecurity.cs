using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Aislamiento por empresa en PostgreSQL. Crea el rol sin privilegios <c>nexo_app</c> (la contraseña la fija el arranque),
    /// le da acceso solo a las tablas de datos de empresa y activa RLS forzado: cada fila se ve únicamente si su
    /// <c>company_id</c> coincide con <c>app.company_id</c> de la conexión. Las cuentas, sesiones y accesos de soporte
    /// quedan fuera del alcance de ese rol.
    /// </summary>
    public partial class RowLevelSecurity : Migration
    {
        private const string Predicate = "company_id = nullif(current_setting('app.company_id', true), '')::uuid";

        private static readonly string[] TenantTables =
        [
            "branches", "locations", "company_memberships", "invitations", "products", "customers", "service_orders",
            "service_order_notes", "service_order_status_changes", "service_order_parts", "service_order_attachments",
            "service_order_checks", "delivery_requirements", "tools", "tool_history",
        ];

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'nexo_app') THEN
                    CREATE ROLE nexo_app NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
                  END IF;
                END $$;
                """);
            migrationBuilder.Sql("GRANT USAGE ON SCHEMA public TO nexo_app;");

            foreach (var table in TenantTables)
            {
                migrationBuilder.Sql($"GRANT SELECT, INSERT, UPDATE, DELETE ON {table} TO nexo_app;");
                EnableRls(migrationBuilder, table, Predicate);
            }

            // La empresa activa puede leer y actualizar su propia ficha (configuración), nunca la de otra.
            migrationBuilder.Sql("GRANT SELECT, UPDATE ON companies TO nexo_app;");
            EnableRls(migrationBuilder, "companies", "id = nullif(current_setting('app.company_id', true), '')::uuid");

            // Auditoría: solo lectura e inserción (inmutable) y solo de la propia empresa.
            migrationBuilder.Sql("GRANT SELECT, INSERT ON audit_logs TO nexo_app;");
            EnableRls(migrationBuilder, "audit_logs", Predicate);
        }

        private static void EnableRls(MigrationBuilder migrationBuilder, string table, string predicate)
        {
            migrationBuilder.Sql($"ALTER TABLE {table} ENABLE ROW LEVEL SECURITY;");
            migrationBuilder.Sql($"ALTER TABLE {table} FORCE ROW LEVEL SECURITY;");
            migrationBuilder.Sql($"CREATE POLICY tenant_isolation ON {table} USING ({predicate}) WITH CHECK ({predicate});");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in TenantTables.Append("companies").Append("audit_logs"))
            {
                migrationBuilder.Sql($"DROP POLICY IF EXISTS tenant_isolation ON {table};");
                migrationBuilder.Sql($"ALTER TABLE {table} NO FORCE ROW LEVEL SECURITY;");
                migrationBuilder.Sql($"ALTER TABLE {table} DISABLE ROW LEVEL SECURITY;");
                migrationBuilder.Sql($"REVOKE ALL ON {table} FROM nexo_app;");
            }
            migrationBuilder.Sql("REVOKE USAGE ON SCHEMA public FROM nexo_app;");
        }
    }
}
