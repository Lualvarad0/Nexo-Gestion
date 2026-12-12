using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ServiceNoteVisibility : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "channel",
                table: "service_order_notes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "visible_to_customer",
                table: "service_order_notes",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "channel",
                table: "service_order_notes");

            migrationBuilder.DropColumn(
                name: "visible_to_customer",
                table: "service_order_notes");
        }
    }
}
