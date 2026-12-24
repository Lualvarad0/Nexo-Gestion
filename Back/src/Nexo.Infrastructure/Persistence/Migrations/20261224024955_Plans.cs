using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Plans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "plan",
                table: "companies",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(40)",
                oldMaxLength: 40);

            migrationBuilder.CreateTable(
                name: "plans",
                columns: table => new
                {
                    key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    tagline = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    color = table.Column<string>(type: "character varying(9)", maxLength: 9, nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    monthly_price = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    yearly_price = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    max_users = table.Column<int>(type: "integer", nullable: true),
                    max_branches = table.Column<int>(type: "integer", nullable: true),
                    storage_gb = table.Column<int>(type: "integer", nullable: true),
                    orders_per_month = table.Column<int>(type: "integer", nullable: true),
                    support_hours = table.Column<int>(type: "integer", nullable: false),
                    modules = table.Column<string[]>(type: "text[]", nullable: false),
                    next_monthly_price = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    next_yearly_price = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    next_price_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_plans", x => x.key);
                });

            migrationBuilder.InsertData(
                table: "plans",
                columns: new[] { "key", "color", "max_branches", "max_users", "modules", "monthly_price", "name", "next_monthly_price", "next_price_at", "next_yearly_price", "orders_per_month", "position", "storage_gb", "support_hours", "tagline", "yearly_price" },
                values: new object[,]
                {
                    { "Basic", "#257de0", 1, 4, new[] { "Sales", "Service", "Inventory", "Reminders" }, 19m, "Básico", null, null, null, null, 1, 5, 24, "Para empezar a ordenarse", 190m },
                    { "Enterprise", "#00b894", null, null, new[] { "Sales", "Service", "Inventory", "Tools", "Visits", "WhatsApp", "Reminders", "BranchPermissions", "FullExport" }, 89m, "Empresarial", null, null, null, null, 3, 100, 4, "Varias sucursales", 890m },
                    { "Professional", "#7c3aed", 3, 12, new[] { "Sales", "Service", "Inventory", "Tools", "Visits", "WhatsApp", "Reminders" }, 39m, "Profesional", null, null, null, null, 2, 20, 8, "Equipos que crecen", 390m }
                });

            migrationBuilder.CreateIndex(
                name: "ix_companies_plan",
                table: "companies",
                column: "plan");

            migrationBuilder.CreateIndex(
                name: "ix_plans_name",
                table: "plans",
                column: "name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_companies_plans_plan",
                table: "companies",
                column: "plan",
                principalTable: "plans",
                principalColumn: "key",
                onDelete: ReferentialAction.Restrict);

            // La empresa lee su plan; solo el superadministrador lo cambia.
            migrationBuilder.Sql("GRANT SELECT ON plans TO nexo_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_companies_plans_plan",
                table: "companies");

            // La versión anterior solo conoce los tres planes de fábrica y exige uno.
            migrationBuilder.Sql("UPDATE companies SET plan = 'Basic' WHERE plan IS NULL OR plan NOT IN ('Basic', 'Professional', 'Enterprise');");

            migrationBuilder.DropTable(
                name: "plans");

            migrationBuilder.DropIndex(
                name: "ix_companies_plan",
                table: "companies");

            migrationBuilder.AlterColumn<string>(
                name: "plan",
                table: "companies",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(40)",
                oldMaxLength: 40,
                oldNullable: true);
        }
    }
}
