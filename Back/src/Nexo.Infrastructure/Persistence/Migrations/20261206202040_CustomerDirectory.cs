using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CustomerDirectory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.AddColumn<string>(
                name: "directory_notes",
                table: "customers",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "directory_name",
                table: "customers",
                type: "text",
                nullable: true,
                computedColumnSql: "translate(lower(normalize(name)), 'áàâäãåéèêëíìîïóòôöõúùûüñç', 'aaaaaaeeeeiiiiooooouuuunc')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "directory_phone",
                table: "customers",
                type: "text",
                nullable: true,
                computedColumnSql: "regexp_replace(coalesce(phone, ''), '[^0-9]', '', 'g')",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "ix_service_orders_company_id_customer_id_received_at",
                table: "service_orders",
                columns: new[] { "company_id", "customer_id", "received_at" });

            migrationBuilder.CreateIndex(
                name: "ix_service_orders_company_id_customer_id_status",
                table: "service_orders",
                columns: new[] { "company_id", "customer_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_customers_directory_name",
                table: "customers",
                column: "directory_name")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_customers_directory_phone",
                table: "customers",
                column: "directory_phone")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_customers_id_number",
                table: "customers",
                column: "id_number")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_service_orders_company_id_customer_id_received_at",
                table: "service_orders");

            migrationBuilder.DropIndex(
                name: "ix_service_orders_company_id_customer_id_status",
                table: "service_orders");

            migrationBuilder.DropIndex(
                name: "ix_customers_directory_name",
                table: "customers");

            migrationBuilder.DropIndex(
                name: "ix_customers_directory_phone",
                table: "customers");

            migrationBuilder.DropIndex(
                name: "ix_customers_id_number",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "directory_name",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "directory_phone",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "directory_notes",
                table: "customers");

            migrationBuilder.AlterDatabase()
                .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,");
        }
    }
}
