using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UnifiedOrderLines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "product_id",
                table: "order_materials",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<Guid>(
                name: "location_id",
                table: "order_materials",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "description",
                table: "order_materials",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "imported_part",
                table: "order_materials",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "labor",
                table: "order_materials",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("""
                INSERT INTO order_materials
                    (id,company_id,service_order_id,product_id,quantity,unit_cost,unit_price,charged,suggested,confirmed,confirmed_at,confirmed_by_user_id,imported_part)
                SELECT id,company_id,service_order_id,product_id,quantity,0,0,false,false,true,at,by_user_id,true
                FROM service_order_parts;

                INSERT INTO order_materials
                    (id,company_id,service_order_id,description,labor,quantity,unit_cost,unit_price,charged,suggested,confirmed)
                SELECT gen_random_uuid(),company_id,id,'Mano de obra',true,1,0,
                    CASE WHEN quote_state IS NULL THEN service_cost ELSE GREATEST(0,service_cost -
                       COALESCE((SELECT SUM(round(quantity*unit_price,2)) FROM order_materials
                         WHERE service_order_id=o.id AND charged AND NOT confirmed),0)) END,
                    true,false,false
                FROM service_orders o WHERE service_cost>0;
                """);
            migrationBuilder.DropTable(name: "service_order_parts");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "service_order_parts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_order_parts", x => x.id);
                    table.ForeignKey(
                        name: "fk_service_order_parts_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_service_order_parts_service_orders_service_order_id",
                        column: x => x.service_order_id,
                        principalTable: "service_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_service_order_parts_product_id",
                table: "service_order_parts",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_service_order_parts_service_order_id",
                table: "service_order_parts",
                column: "service_order_id");
            migrationBuilder.Sql("""
                INSERT INTO service_order_parts (id,company_id,service_order_id,product_id,quantity,at,by_user_id)
                SELECT id,company_id,service_order_id,product_id,quantity,confirmed_at,confirmed_by_user_id
                FROM order_materials WHERE imported_part;
                DELETE FROM order_materials WHERE imported_part OR (labor AND description='Mano de obra' AND quantity=1);
                """);
            migrationBuilder.DropColumn(
                name: "description",
                table: "order_materials");

            migrationBuilder.DropColumn(
                name: "imported_part",
                table: "order_materials");

            migrationBuilder.DropColumn(
                name: "labor",
                table: "order_materials");

            migrationBuilder.AlterColumn<Guid>(
                name: "product_id",
                table: "order_materials",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "location_id",
                table: "order_materials",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);


        }
    }
}
