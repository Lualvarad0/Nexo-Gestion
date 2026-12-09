using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ActivateExistingLocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Las columnas is_active se agregaron con valor falso: las sucursales y ubicaciones existentes estaban activas.
            migrationBuilder.Sql("UPDATE branches SET is_active = true;");
            migrationBuilder.Sql("UPDATE locations SET is_active = true;");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
