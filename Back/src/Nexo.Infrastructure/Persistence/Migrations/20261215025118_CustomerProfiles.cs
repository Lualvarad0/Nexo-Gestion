using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CustomerProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_customers_company_id_id_number",
                table: "customers");

            migrationBuilder.AlterColumn<string>(
                name: "id_number",
                table: "customers",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(13)",
                oldMaxLength: 13);

            migrationBuilder.AddColumn<bool>(
                name: "accepts_whats_app",
                table: "customers",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "billing_email",
                table: "customers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "birth_date",
                table: "customers",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "credit_days",
                table: "customers",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "first_names",
                table: "customers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "identification_type",
                table: "customers",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "Cedula");

            migrationBuilder.AddColumn<string>(
                name: "landline",
                table: "customers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "last_names",
                table: "customers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "legal_name",
                table: "customers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "mobile",
                table: "customers",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "original_name",
                table: "customers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "prefers_call",
                table: "customers",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "price_list",
                table: "customers",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "General");

            migrationBuilder.AddColumn<Guid>(
                name: "salesperson_id",
                table: "customers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "source",
                table: "customers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string[]>(
                name: "tags",
                table: "customers",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);

            migrationBuilder.AddColumn<string>(
                name: "taxpayer_type",
                table: "customers",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "terms",
                table: "customers",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "Contado");

            migrationBuilder.AddColumn<string>(
                name: "trade_name",
                table: "customers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "whats_app_consent_at",
                table: "customers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "whats_app_consent_by",
                table: "customers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "address",
                table: "customer_addresses",
                type: "character varying(250)",
                maxLength: 250,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200);

            migrationBuilder.AddColumn<string>(
                name: "city",
                table: "customer_addresses",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "customer_contacts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    role = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    mobile = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_contacts", x => x.id);
                    table.ForeignKey(
                        name: "fk_customer_contacts_customers_customer_id",
                        column: x => x.customer_id,
                        principalTable: "customers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_customers_company_id_id_number",
                table: "customers",
                columns: new[] { "company_id", "id_number" },
                unique: true,
                filter: "is_deleted = false AND id_number NOT IN ('', '9999999999999')");

            migrationBuilder.CreateIndex(
                name: "ix_customers_company_id_mobile",
                table: "customers",
                columns: new[] { "company_id", "mobile" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_contacts_company_id_customer_id",
                table: "customer_contacts",
                columns: new[] { "company_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_contacts_customer_id",
                table: "customer_contacts",
                column: "customer_id");
            migrationBuilder.Sql("""
                WITH legacy AS (
                    SELECT id, regexp_split_to_array(trim(name), '[[:space:]]+') AS parts,
                        regexp_replace(phone, '[^0-9]', '', 'g') AS digits,
                        id_number <> '9999999999999' AND id_number ~ '^[0-9]{2}[69][0-9]{10}$' AS business
                    FROM customers
                ), normalized AS (
                    SELECT *, CASE WHEN cardinality(parts) >= 4 THEN cardinality(parts)-2 ELSE 1 END AS boundary,
                        CASE WHEN digits ~ '^09[0-9]{8}$' THEN '+593' || substr(digits,2)
                             WHEN digits ~ '^9[0-9]{8}$' THEN '+593' || digits
                             WHEN digits ~ '^5939[0-9]{8}$' THEN '+' || digits END AS cell
                    FROM legacy
                )
                UPDATE customers c SET
                    original_name = c.name,
                    person_type = CASE WHEN n.business THEN 'Legal' ELSE 'Natural' END,
                    identification_type = CASE WHEN c.id_number = '9999999999999' THEN 'ConsumidorFinal'
                        WHEN n.business THEN 'Ruc' WHEN length(c.id_number) = 13 THEN 'RucNatural'
                        WHEN length(c.id_number) = 10 THEN 'Cedula' ELSE 'Pasaporte' END,
                    legal_name = CASE WHEN n.business THEN c.name END,
                    taxpayer_type = CASE WHEN n.business THEN
                        CASE WHEN substr(c.id_number,3,1) = '6' THEN 'EntidadPublica' ELSE 'Sociedad' END END,
                    first_names = CASE WHEN NOT n.business THEN nullif(array_to_string(n.parts[1:n.boundary],' '),'') END,
                    last_names = CASE WHEN NOT n.business THEN nullif(array_to_string(n.parts[n.boundary+1:],' '),'') END,
                    mobile = n.cell, landline = CASE WHEN n.cell IS NULL THEN c.phone END
                FROM normalized n WHERE n.id = c.id;

                -- Conservar el contacto y las coordenadas de las ubicaciones ya guardadas en Visitas.
                UPDATE customer_addresses a SET city = c.city, address = c.address
                FROM customers c WHERE c.id = a.customer_id AND c.company_id = a.company_id AND a."primary"
                    AND (a.address = c.address OR a.address = left(c.address, 200));

                INSERT INTO customer_addresses (id, company_id, customer_id, alias, address, city, contact_name, contact_phone, "primary")
                SELECT gen_random_uuid(), c.company_id, c.id, 'Principal', c.address, c.city, c.contact_name, c.phone, true
                FROM customers c WHERE trim(c.address) NOT IN ('', '—')
                    AND NOT EXISTS (SELECT 1 FROM customer_addresses a WHERE a.customer_id = c.id AND a."primary");
                """);
            TenantRls.Enable(migrationBuilder, "customer_contacts");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "customer_contacts");

            migrationBuilder.DropIndex(
                name: "ix_customers_company_id_id_number",
                table: "customers");

            migrationBuilder.DropIndex(
                name: "ix_customers_company_id_mobile",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "accepts_whats_app",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "billing_email",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "birth_date",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "credit_days",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "first_names",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "identification_type",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "landline",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "last_names",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "legal_name",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "mobile",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "original_name",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "prefers_call",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "price_list",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "salesperson_id",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "source",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "tags",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "taxpayer_type",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "terms",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "trade_name",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "whats_app_consent_at",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "whats_app_consent_by",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "city",
                table: "customer_addresses");

            migrationBuilder.AlterColumn<string>(
                name: "id_number",
                table: "customers",
                type: "character varying(13)",
                maxLength: 13,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(40)",
                oldMaxLength: 40);

            migrationBuilder.AlterColumn<string>(
                name: "address",
                table: "customer_addresses",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(250)",
                oldMaxLength: 250);

            migrationBuilder.CreateIndex(
                name: "ix_customers_company_id_id_number",
                table: "customers",
                columns: new[] { "company_id", "id_number" },
                unique: true,
                filter: "is_deleted = false");
        }
    }
}
