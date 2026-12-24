using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlatformSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "platform_settings",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    billing_active = table.Column<bool>(type: "boolean", nullable: false),
                    billing_changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    grace_users = table.Column<int>(type: "integer", nullable: false),
                    grace_days = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_platform_settings", x => x.id);
                    table.CheckConstraint("ck_platform_settings_single", "id = 1");
                });

            migrationBuilder.InsertData(
                table: "platform_settings",
                columns: new[] { "id", "billing_active", "billing_changed_at", "grace_days", "grace_users" },
                values: new object[] { 1, false, null, 15, 2 });

            // La empresa consulta los cobros y la gracia; solo el superadministrador los cambia.
            migrationBuilder.Sql("GRANT SELECT ON platform_settings TO nexo_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "platform_settings");
        }
    }
}
