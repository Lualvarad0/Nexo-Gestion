using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ServiceOrderNotices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "order_notices",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    due = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    outcome = table.Column<string>(type: "text", nullable: true),
                    claim = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_order_notices", x => x.id);
                    table.ForeignKey(
                        name: "fk_order_notices_service_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "service_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_order_notices_due",
                table: "order_notices",
                column: "due",
                filter: "completed IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_order_notices_order_id_version_kind",
                table: "order_notices",
                columns: new[] { "order_id", "version", "kind" },
                unique: true);
            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON order_notices TO nexo_app;
                ALTER TABLE order_notices ENABLE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON order_notices USING
                    (company_id = nullif(current_setting('app.company_id', true), '')::uuid)
                    WITH CHECK (company_id = nullif(current_setting('app.company_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "order_notices");
        }
    }
}
