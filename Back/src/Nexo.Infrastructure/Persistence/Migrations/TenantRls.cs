using Microsoft.EntityFrameworkCore.Migrations;

namespace Nexo.Infrastructure.Persistence.Migrations;

/// <summary>Activa el aislamiento por empresa (RLS forzada) en tablas nuevas y da acceso al rol de la aplicación.</summary>
internal static class TenantRls
{
    private const string Predicate = "company_id = nullif(current_setting('app.company_id', true), '')::uuid";

    public static void Enable(MigrationBuilder migrationBuilder, string table, string privileges = "SELECT, INSERT, UPDATE, DELETE")
    {
        migrationBuilder.Sql($"GRANT {privileges} ON {table} TO nexo_app;");
        migrationBuilder.Sql($"ALTER TABLE {table} ENABLE ROW LEVEL SECURITY;");
        migrationBuilder.Sql($"ALTER TABLE {table} FORCE ROW LEVEL SECURITY;");
        migrationBuilder.Sql($"CREATE POLICY tenant_isolation ON {table} USING ({Predicate}) WITH CHECK ({Predicate});");
    }

    public static void Disable(MigrationBuilder migrationBuilder, string table)
    {
        migrationBuilder.Sql($"DROP POLICY IF EXISTS tenant_isolation ON {table};");
        migrationBuilder.Sql($"REVOKE ALL ON {table} FROM nexo_app;");
    }
}
