using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Nexo.Infrastructure.Persistence;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations;

[DbContext(typeof(NexoDbContext))]
[Migration("20261210070000_GrantServerErrorAccess")]
public sealed class GrantServerErrorAccess : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("GRANT SELECT, INSERT ON TABLE server_errors TO nexo_app;");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("REVOKE SELECT, INSERT ON TABLE server_errors FROM nexo_app;");
    }
}
