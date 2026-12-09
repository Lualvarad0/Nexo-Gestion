using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Teams : Migration
    {
        private static readonly string[] Tables = ["work_teams", "work_team_members"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "supervisor_user_id",
                table: "company_memberships",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "work_teams",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supervisor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("pk_work_teams", x => x.id);
                    table.ForeignKey(
                        name: "fk_work_teams_branches_branch_id",
                        column: x => x.branch_id,
                        principalTable: "branches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "work_team_members",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_team_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_team_members", x => x.id);
                    table.ForeignKey(
                        name: "fk_work_team_members_work_teams_work_team_id",
                        column: x => x.work_team_id,
                        principalTable: "work_teams",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_work_team_members_work_team_id_user_id",
                table: "work_team_members",
                columns: new[] { "work_team_id", "user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_work_teams_branch_id",
                table: "work_teams",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_teams_company_id_name",
                table: "work_teams",
                columns: new[] { "company_id", "name" },
                unique: true,
                filter: "is_deleted = false");

            foreach (var table in Tables) TenantRls.Enable(migrationBuilder, table);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in Tables) TenantRls.Disable(migrationBuilder, table);

            migrationBuilder.DropTable(
                name: "work_team_members");

            migrationBuilder.DropTable(
                name: "work_teams");

            migrationBuilder.DropColumn(
                name: "supervisor_user_id",
                table: "company_memberships");
        }
    }
}
