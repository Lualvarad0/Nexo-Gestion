using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InventoryRedesign : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_stock_levels_quantity",
                table: "stock_levels");

            migrationBuilder.AddColumn<DateOnly>(
                name: "next_maintenance_on",
                table: "tools",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "retired_reason",
                table: "tools",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "unit_cost",
                table: "stock_movements",
                type: "numeric(14,4)",
                precision: 14,
                scale: 4,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,2)",
                oldPrecision: 14,
                oldScale: 2,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "quantity",
                table: "stock_movements",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddColumn<Guid>(
                name: "service_order_id",
                table: "stock_movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "visit_id",
                table: "stock_movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "quantity",
                table: "stock_levels",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddColumn<decimal>(
                name: "reserved",
                table: "stock_levels",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "materials_charged",
                table: "service_orders",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "service_type",
                table: "service_orders",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "waiting_for_parts",
                table: "service_orders",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "waiting_for_parts_note",
                table: "service_orders",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "min_stock",
                table: "products",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AlterColumn<decimal>(
                name: "cost",
                table: "products",
                type: "numeric(14,4)",
                precision: 14,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,2)",
                oldPrecision: 14,
                oldScale: 2);

            migrationBuilder.AddColumn<bool>(
                name: "allows_decimals",
                table: "products",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "charged_per_unit",
                table: "products",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "icon",
                table: "products",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_active",
                table: "products",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "kind",
                table: "products",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "SaleProduct");

            migrationBuilder.AddColumn<string>(
                name: "unit",
                table: "products",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "Unit");

            migrationBuilder.AddColumn<Guid>(
                name: "responsible_user_id",
                table: "locations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "vehicle",
                table: "locations",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "expected",
                table: "inventory_count_lines",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AlterColumn<decimal>(
                name: "counted",
                table: "inventory_count_lines",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.CreateTable(
                name: "inventory_settings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    allow_negative_stock = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inventory_settings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "kit_replenishment_requests",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    lines = table.Column<string>(type: "jsonb", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kit_replenishment_requests", x => x.id);
                    table.ForeignKey(
                        name: "fk_kit_replenishment_requests_locations_location_id",
                        column: x => x.location_id,
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "kit_targets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ideal_quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kit_targets", x => x.id);
                    table.ForeignKey(
                        name: "fk_kit_targets_locations_location_id",
                        column: x => x.location_id,
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_kit_targets_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_materials",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    visit_id = table.Column<Guid>(type: "uuid", nullable: true),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                    charged = table.Column<bool>(type: "boolean", nullable: false),
                    suggested = table.Column<bool>(type: "boolean", nullable: false),
                    confirmed = table.Column<bool>(type: "boolean", nullable: false),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    confirmed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_order_materials", x => x.id);
                    table.CheckConstraint("ck_order_materials_owner", "service_order_id IS NOT NULL OR visit_id IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_order_materials_locations_location_id",
                        column: x => x.location_id,
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_order_materials_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_order_materials_service_orders_service_order_id",
                        column: x => x.service_order_id,
                        principalTable: "service_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_order_materials_visits_visit_id",
                        column: x => x.visit_id,
                        principalTable: "visits",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "service_recipes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_type = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_recipes", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "stock_reservations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_reservations", x => x.id);
                    table.ForeignKey(
                        name: "fk_stock_reservations_locations_location_id",
                        column: x => x.location_id,
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_reservations_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_reservations_service_orders_service_order_id",
                        column: x => x.service_order_id,
                        principalTable: "service_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tool_loans",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    destination = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    from = table.Column<DateOnly>(type: "date", nullable: false),
                    due_on = table.Column<DateOnly>(type: "date", nullable: true),
                    returned_on = table.Column<DateOnly>(type: "date", nullable: true),
                    return_condition = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    lent_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tool_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tool_loans", x => x.id);
                    table.ForeignKey(
                        name: "fk_tool_loans_tools_tool_id",
                        column: x => x.tool_id,
                        principalTable: "tools",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "service_recipe_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    service_recipe_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_recipe_lines", x => x.id);
                    table.ForeignKey(
                        name: "fk_service_recipe_lines_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_service_recipe_lines_service_recipes_service_recipe_id",
                        column: x => x.service_recipe_id,
                        principalTable: "service_recipes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_company_id_service_order_id",
                table: "stock_movements",
                columns: new[] { "company_id", "service_order_id" });

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_company_id_visit_id",
                table: "stock_movements",
                columns: new[] { "company_id", "visit_id" });

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_service_order_id",
                table: "stock_movements",
                column: "service_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_visit_id",
                table: "stock_movements",
                column: "visit_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_stock_levels_reserved",
                table: "stock_levels",
                sql: "reserved >= 0");

            migrationBuilder.CreateIndex(
                name: "ix_products_company_id_kind",
                table: "products",
                columns: new[] { "company_id", "kind" });

            migrationBuilder.CreateIndex(
                name: "ix_locations_company_id_responsible_user_id",
                table: "locations",
                columns: new[] { "company_id", "responsible_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_inventory_settings_company_id",
                table: "inventory_settings",
                column: "company_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_kit_replenishment_requests_company_id_status",
                table: "kit_replenishment_requests",
                columns: new[] { "company_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_kit_replenishment_requests_location_id",
                table: "kit_replenishment_requests",
                column: "location_id");

            migrationBuilder.CreateIndex(
                name: "ix_kit_targets_company_id_location_id_product_id",
                table: "kit_targets",
                columns: new[] { "company_id", "location_id", "product_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_kit_targets_location_id",
                table: "kit_targets",
                column: "location_id");

            migrationBuilder.CreateIndex(
                name: "ix_kit_targets_product_id",
                table: "kit_targets",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_materials_company_id_service_order_id",
                table: "order_materials",
                columns: new[] { "company_id", "service_order_id" });

            migrationBuilder.CreateIndex(
                name: "ix_order_materials_company_id_visit_id",
                table: "order_materials",
                columns: new[] { "company_id", "visit_id" });

            migrationBuilder.CreateIndex(
                name: "ix_order_materials_location_id",
                table: "order_materials",
                column: "location_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_materials_product_id",
                table: "order_materials",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_materials_service_order_id",
                table: "order_materials",
                column: "service_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_materials_visit_id",
                table: "order_materials",
                column: "visit_id");

            migrationBuilder.CreateIndex(
                name: "ix_service_recipe_lines_product_id",
                table: "service_recipe_lines",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_service_recipe_lines_service_recipe_id",
                table: "service_recipe_lines",
                column: "service_recipe_id");

            migrationBuilder.CreateIndex(
                name: "ix_service_recipes_company_id_service_type",
                table: "service_recipes",
                columns: new[] { "company_id", "service_type" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_stock_reservations_company_id_product_id_status",
                table: "stock_reservations",
                columns: new[] { "company_id", "product_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_stock_reservations_company_id_service_order_id_status",
                table: "stock_reservations",
                columns: new[] { "company_id", "service_order_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_stock_reservations_location_id",
                table: "stock_reservations",
                column: "location_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_reservations_product_id",
                table: "stock_reservations",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_reservations_service_order_id",
                table: "stock_reservations",
                column: "service_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_tool_loans_company_id_user_id",
                table: "tool_loans",
                columns: new[] { "company_id", "user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_tool_loans_tool_id",
                table: "tool_loans",
                column: "tool_id");

            migrationBuilder.AddForeignKey(
                name: "fk_stock_movements_service_orders_service_order_id",
                table: "stock_movements",
                column: "service_order_id",
                principalTable: "service_orders",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_stock_movements_visits_visit_id",
                table: "stock_movements",
                column: "visit_id",
                principalTable: "visits",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            foreach (var table in NewTenantTables) TenantRls.Enable(migrationBuilder, table);

            // Datos existentes: los productos de las categorías de reparación pasan a ser repuestos (el resto queda como
            // producto de venta). Reversible: el Down elimina la columna «kind».
            migrationBuilder.Sql("""
                UPDATE products SET kind = 'SparePart'
                WHERE lower(category) IN ('repuestos', 'refrigerantes') AND kind = 'SaleProduct';
                """);
        }

        private static readonly string[] NewTenantTables =
        [
            "inventory_settings", "kit_replenishment_requests", "kit_targets", "order_materials", "service_recipes",
            "service_recipe_lines", "stock_reservations", "tool_loans",
        ];

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in NewTenantTables) TenantRls.Disable(migrationBuilder, table);
            // El check «quantity >= 0» vuelve en el Down: si una empresa permitió stock negativo, se deja en cero antes.
            migrationBuilder.Sql("UPDATE stock_levels SET quantity = 0 WHERE quantity < 0;");

            migrationBuilder.DropForeignKey(
                name: "fk_stock_movements_service_orders_service_order_id",
                table: "stock_movements");

            migrationBuilder.DropForeignKey(
                name: "fk_stock_movements_visits_visit_id",
                table: "stock_movements");

            migrationBuilder.DropTable(
                name: "inventory_settings");

            migrationBuilder.DropTable(
                name: "kit_replenishment_requests");

            migrationBuilder.DropTable(
                name: "kit_targets");

            migrationBuilder.DropTable(
                name: "order_materials");

            migrationBuilder.DropTable(
                name: "service_recipe_lines");

            migrationBuilder.DropTable(
                name: "stock_reservations");

            migrationBuilder.DropTable(
                name: "tool_loans");

            migrationBuilder.DropTable(
                name: "service_recipes");

            migrationBuilder.DropIndex(
                name: "ix_stock_movements_company_id_service_order_id",
                table: "stock_movements");

            migrationBuilder.DropIndex(
                name: "ix_stock_movements_company_id_visit_id",
                table: "stock_movements");

            migrationBuilder.DropIndex(
                name: "ix_stock_movements_service_order_id",
                table: "stock_movements");

            migrationBuilder.DropIndex(
                name: "ix_stock_movements_visit_id",
                table: "stock_movements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_stock_levels_reserved",
                table: "stock_levels");

            migrationBuilder.DropIndex(
                name: "ix_products_company_id_kind",
                table: "products");

            migrationBuilder.DropIndex(
                name: "ix_locations_company_id_responsible_user_id",
                table: "locations");

            migrationBuilder.DropColumn(
                name: "next_maintenance_on",
                table: "tools");

            migrationBuilder.DropColumn(
                name: "retired_reason",
                table: "tools");

            migrationBuilder.DropColumn(
                name: "service_order_id",
                table: "stock_movements");

            migrationBuilder.DropColumn(
                name: "visit_id",
                table: "stock_movements");

            migrationBuilder.DropColumn(
                name: "reserved",
                table: "stock_levels");

            migrationBuilder.DropColumn(
                name: "materials_charged",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "service_type",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "waiting_for_parts",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "waiting_for_parts_note",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "allows_decimals",
                table: "products");

            migrationBuilder.DropColumn(
                name: "charged_per_unit",
                table: "products");

            migrationBuilder.DropColumn(
                name: "icon",
                table: "products");

            migrationBuilder.DropColumn(
                name: "is_active",
                table: "products");

            migrationBuilder.DropColumn(
                name: "kind",
                table: "products");

            migrationBuilder.DropColumn(
                name: "unit",
                table: "products");

            migrationBuilder.DropColumn(
                name: "responsible_user_id",
                table: "locations");

            migrationBuilder.DropColumn(
                name: "vehicle",
                table: "locations");

            migrationBuilder.AlterColumn<decimal>(
                name: "unit_cost",
                table: "stock_movements",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,4)",
                oldPrecision: 14,
                oldScale: 4,
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "quantity",
                table: "stock_movements",
                type: "integer",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,3)",
                oldPrecision: 18,
                oldScale: 3);

            migrationBuilder.AlterColumn<int>(
                name: "quantity",
                table: "stock_levels",
                type: "integer",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,3)",
                oldPrecision: 18,
                oldScale: 3);

            migrationBuilder.AlterColumn<int>(
                name: "min_stock",
                table: "products",
                type: "integer",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,3)",
                oldPrecision: 18,
                oldScale: 3);

            migrationBuilder.AlterColumn<decimal>(
                name: "cost",
                table: "products",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,4)",
                oldPrecision: 14,
                oldScale: 4);

            migrationBuilder.AlterColumn<int>(
                name: "expected",
                table: "inventory_count_lines",
                type: "integer",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,3)",
                oldPrecision: 18,
                oldScale: 3);

            migrationBuilder.AlterColumn<int>(
                name: "counted",
                table: "inventory_count_lines",
                type: "integer",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,3)",
                oldPrecision: 18,
                oldScale: 3,
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_stock_levels_quantity",
                table: "stock_levels",
                sql: "quantity >= 0");
        }
    }
}
