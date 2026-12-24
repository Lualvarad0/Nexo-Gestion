using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AuditDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "automatic",
                table: "audit_logs",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "device",
                table: "audit_logs",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "group_id",
                table: "audit_logs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ip_address",
                table: "audit_logs",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "object_name",
                table: "audit_logs",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reason",
                table: "audit_logs",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "result",
                table: "audit_logs",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "Correcto");

            migrationBuilder.AddColumn<bool>(
                name: "sensitive",
                table: "audit_logs",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Completa los registros que ya existían. Es la última vez que se modifican: la migración siguiente los sella.
            migrationBuilder.Sql("""
                UPDATE audit_logs a SET
                    category = CASE
                        WHEN a.action IN ('company.plan_changed', 'company.updated', 'company.modules_changed', 'company.invitation_quota_changed',
                            'member.platform_assignment_changed') THEN 'DataChange'
                        WHEN a.action IN ('member.platform_invited', 'invitation.revoked') THEN 'Administrative'
                        WHEN a.action IN ('health.trigger', 'company.test_space.purged') THEN 'System'
                        WHEN a.action = 'company.archived' THEN 'Suspension'
                        WHEN a.action = 'company.archive_restored' THEN 'Reactivation'
                        ELSE a.category END,
                    sensitive = a.action IN ('admin.bootstrapped', 'company.archive_restored', 'company.archived', 'company.modules_changed',
                        'company.plan_changed', 'company.reactivated', 'company.suspended', 'login.failed', 'member.deactivated',
                        'member.operational_role_changed', 'member.permission_exceptions_changed', 'member.platform_access_changed',
                        'member.platform_password_reset', 'member.reactivated', 'member.role_changed', 'session.refresh_reuse',
                        'support.ended', 'support.started'),
                    automatic = a.user_id IS NULL AND a.user_name = 'Sistema',
                    reason = left(substring(a.description from 'Motivo: (.+)$'), 500),
                    object_name = CASE WHEN a.scope = 'Platform' AND (a.action LIKE 'company.%' OR a.action LIKE 'support.%') THEN (SELECT left(c.name, 200) FROM companies c WHERE c.id = a.company_id) END;
                """);

            migrationBuilder.CreateIndex(
                name: "ix_audit_logs_action_ip_address_occurred_at",
                table: "audit_logs",
                columns: new[] { "action", "ip_address", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_logs_group_id",
                table: "audit_logs",
                column: "group_id",
                filter: "group_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_audit_logs_action_ip_address_occurred_at",
                table: "audit_logs");

            migrationBuilder.DropIndex(
                name: "ix_audit_logs_group_id",
                table: "audit_logs");

            migrationBuilder.DropColumn(
                name: "automatic",
                table: "audit_logs");

            migrationBuilder.DropColumn(
                name: "device",
                table: "audit_logs");

            migrationBuilder.DropColumn(
                name: "group_id",
                table: "audit_logs");

            migrationBuilder.DropColumn(
                name: "ip_address",
                table: "audit_logs");

            migrationBuilder.DropColumn(
                name: "object_name",
                table: "audit_logs");

            migrationBuilder.DropColumn(
                name: "reason",
                table: "audit_logs");

            migrationBuilder.DropColumn(
                name: "result",
                table: "audit_logs");

            migrationBuilder.DropColumn(
                name: "sensitive",
                table: "audit_logs");
        }
    }
}
