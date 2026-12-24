using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FilesInS3 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "bytes",
                table: "visit_attachments",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "storage_key",
                table: "visit_attachments",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "profile_photo_key",
                table: "users",
                type: "text",
                nullable: true);

            migrationBuilder.AlterColumn<byte[]>(
                name: "contenido",
                table: "support_attachments",
                type: "bytea",
                nullable: true,
                oldClrType: typeof(byte[]),
                oldType: "bytea");

            migrationBuilder.AddColumn<string>(
                name: "storage_key",
                table: "support_attachments",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AlterColumn<byte[]>(
                name: "content",
                table: "service_intake_images",
                type: "bytea",
                nullable: true,
                oldClrType: typeof(byte[]),
                oldType: "bytea");

            migrationBuilder.AddColumn<string>(
                name: "storage_key",
                table: "service_intake_images",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "photo_key",
                table: "products",
                type: "text",
                nullable: true);

            migrationBuilder.Sql("UPDATE visit_attachments SET bytes = octet_length(content) WHERE content IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Las columnas que se quitan dicen dónde está cada foto en S3: sin ellas quedarían perdidas.
            migrationBuilder.Sql("""
                DO $ BEGIN
                  IF EXISTS (SELECT 1 FROM service_intake_images WHERE storage_key IS NOT NULL)
                    OR EXISTS (SELECT 1 FROM visit_attachments WHERE storage_key IS NOT NULL)
                    OR EXISTS (SELECT 1 FROM support_attachments WHERE storage_key IS NOT NULL)
                    OR EXISTS (SELECT 1 FROM products WHERE photo_key IS NOT NULL)
                    OR EXISTS (SELECT 1 FROM users WHERE profile_photo_key IS NOT NULL)
                  THEN RAISE EXCEPTION 'Hay fotos en S3: no se puede volver a la versión anterior sin traerlas antes a la base.'; END IF;
                END $;
                """);

            migrationBuilder.DropColumn(
                name: "bytes",
                table: "visit_attachments");

            migrationBuilder.DropColumn(
                name: "storage_key",
                table: "visit_attachments");

            migrationBuilder.DropColumn(
                name: "profile_photo_key",
                table: "users");

            migrationBuilder.DropColumn(
                name: "storage_key",
                table: "support_attachments");

            migrationBuilder.DropColumn(
                name: "storage_key",
                table: "service_intake_images");

            migrationBuilder.DropColumn(
                name: "photo_key",
                table: "products");

            migrationBuilder.AlterColumn<byte[]>(
                name: "contenido",
                table: "support_attachments",
                type: "bytea",
                nullable: false,
                defaultValue: new byte[0],
                oldClrType: typeof(byte[]),
                oldType: "bytea",
                oldNullable: true);

            migrationBuilder.AlterColumn<byte[]>(
                name: "content",
                table: "service_intake_images",
                type: "bytea",
                nullable: false,
                defaultValue: new byte[0],
                oldClrType: typeof(byte[]),
                oldType: "bytea",
                oldNullable: true);
        }
    }
}
