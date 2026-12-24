using Nexo.Domain.Common;

namespace Nexo.Infrastructure.Services;

/// <summary>Convierte la clave de una acción en el verbo de la frase que se lee en el historial.</summary>
internal static class AuditPhrases
{
    private static readonly Dictionary<string, string> Verbs = new(StringComparer.Ordinal)
    {
        ["login.succeeded"] = "inició sesión",
        ["device.new"] = "entró desde un dispositivo nuevo:",
        ["admin.bootstrapped"] = "creó el superadministrador",
        ["session.refresh_reuse"] = "cerró una sesión porque se repitió su credencial",
        ["company.created"] = "creó el espacio",
        ["company.updated"] = "editó los datos de",
        ["company.settings_updated"] = "cambió la configuración de",
        ["company.plan_changed"] = "cambió el plan de",
        ["platform.billing_changed"] = "cambió los cobros de",
        ["platform.grace_changed"] = "cambió la gracia de",
        ["plan.created"] = "creó el plan",
        ["plan.updated"] = "editó el plan",
        ["company.modules_changed"] = "cambió los módulos de",
        ["company.invitation_quota_changed"] = "cambió el cupo de usuarios de",
        ["company.suspended"] = "suspendió a",
        ["company.reactivated"] = "reactivó a",
        ["company.activated"] = "activó manualmente a",
        ["company.archived"] = "archivó a",
        ["company.archive_restored"] = "restauró a",
        ["company.notice_sent"] = "envió un aviso a",
        ["company.notice_failed"] = "no pudo enviar un aviso a",
        ["company.test_space.purged"] = "eliminó el espacio de prueba",
        ["invitation.sent"] = "invitó a",
        ["invitation.resent"] = "reenvió la invitación a",
        ["invitation.link_created"] = "generó un enlace de invitación para",
        ["invitation.revoked"] = "revocó la invitación de",
        ["invitation.opened"] = "abrió el enlace de invitación de",
        ["invitation.link_requested"] = "pidió un enlace nuevo para activar su cuenta de",
        ["invitation.reminded"] = "recordó activar su cuenta a",
        ["invitation.accepted"] = "aceptó la invitación de",
        ["member.invited"] = "invitó a",
        ["member.platform_invited"] = "invitó a",
        ["member.role_changed"] = "cambió el rol de",
        ["member.operational_role_changed"] = "cambió el rol de",
        ["member.platform_access_changed"] = "cambió el acceso de",
        ["member.platform_password_reset"] = "restableció la contraseña de",
        ["member.platform_assignment_changed"] = "cambió el cargo o las sucursales de",
        ["member.permission_exceptions_changed"] = "cambió los permisos de",
        ["member.reactivated"] = "reactivó a",
        ["member.deactivated"] = "desactivó a",
        ["support.started"] = "entró como soporte en",
        ["support.extended"] = "amplió el acceso de soporte a",
        ["support.ended"] = "cerró el acceso de soporte a",
        ["support.expired"] = "dejó vencer el acceso de soporte a",
        ["health.trigger"] = "ejecutó la tarea",
        ["system.deployed"] = "aplicó el despliegue de la",
        ["backup.created"] = "hizo la",
        ["backup.failed"] = "no pudo hacer la",
        ["backup.downloaded"] = "descargó a su PC el",
        ["audit.verified"] = "verificó la",
        ["audit.exported"] = "exportó",
        ["settings.saved"] = "cambió la configuración de la plataforma en",
        ["settings.reset"] = "volvió a los valores del servidor en",
        ["mail.tested"] = "probó el correo saliente con",
        ["password.rejected"] = "escribió una contraseña incorrecta en",
        ["email_template.saved"] = "editó la plantilla",
        ["email_template.restored"] = "restauró la plantilla",
        ["email_template.tested"] = "se envió una prueba de",
    };

    private static readonly HashSet<string> WithoutObject = ["login.succeeded", "session.refresh_reuse"];

    public static (string Person, string Verb, string? Object) Of(AuditLog a, string? company, int attempts)
    {
        if (a.Action == "login.failed")
            return (attempts > 1 ? $"{attempts} intentos fallidos" : "Un intento fallido", "de inicio de sesión para", a.ObjectName ?? "un correo no válido");
        if (a.Action == "login.blocked")
            return (a.UserName, a.EntityType == "IpAddress" ? "bloqueó" : "bloqueó la cuenta", a.ObjectName);
        // En los registros antiguos sin objeto, solo las acciones sobre la empresa pueden completarse con su nombre.
        var target = a.ObjectName ?? (a.Action.StartsWith("company.", StringComparison.Ordinal) ? company : null);
        if (Verbs.TryGetValue(a.Action, out var verb) && (target is not null || WithoutObject.Contains(a.Action)))
            return (a.UserName, verb, WithoutObject.Contains(a.Action) ? null : target);
        var text = a.Description.TrimEnd('.');
        return (a.UserName, text.Length == 0 ? a.Action : char.ToLowerInvariant(text[0]) + text[1..], null);
    }
}
