using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProfileAndHolidays : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "city",
                table: "users",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "email_notifications",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "id_number",
                table: "users",
                type: "character varying(13)",
                maxLength: 13,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "job_title",
                table: "users",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            // Los feriados nacionales ahora se calculan por año: se quita el festivo de ejemplo que se cargó con los datos de prueba.
            migrationBuilder.Sql("DELETE FROM calendar_events WHERE title = 'Festivo local (fecha de ejemplo)';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "city",
                table: "users");

            migrationBuilder.DropColumn(
                name: "email_notifications",
                table: "users");

            migrationBuilder.DropColumn(
                name: "id_number",
                table: "users");

            migrationBuilder.DropColumn(
                name: "job_title",
                table: "users");
        }
    }
}
