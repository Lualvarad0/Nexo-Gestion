using Nexo.Domain.Platform;

namespace Nexo.Application.Emails;

/// <summary>Lo fijo de una plantilla: qué datos admite y qué opciones tienen efecto en ella.</summary>
/// <param name="Variables">Únicos datos que se pueden usar con <c>{{dato}}</c>.</param>
/// <param name="InUse">Falso mientras Nexo no tenga la función que envía este correo.</param>
/// <param name="Clicks">Falso si el botón no abre una página de Nexo y no se puede contar el clic.</param>
public sealed record EmailTemplateDefinition(string Key, string Group, string Name, string When, string[] Variables, EmailTemplateContent Original)
{
    /// <summary>Número fijo de su versión original. Sin él vale la posición en la lista.</summary>
    public int? SeedId { get; init; }
    public bool InUse { get; init; } = true;
    public bool Clicks { get; init; } = true;
    public bool Invites { get; init; }
    public bool HasLifetime { get; init; }
    public bool HasExpiryNotice { get; init; }

    /// <summary>Casillas del cuadro de datos que tienen sentido en este correo.</summary>
    public string[] Box => [.. EmailTemplates.Box.Select(b => b.Variable).Where(v => Variables.Contains(v) && (Invites || v != "invita"))];
}

/// <summary>Las plantillas que existen, con el texto original de Nexo Gestión.</summary>
public static class EmailTemplates
{
    public const string Invitation = "invitation";
    public const string Reminder = "reminder";
    public const string Member = "member";
    public const string Welcome = "welcome";
    public const string Password = "password";
    public const string AlertEmail = "alert-email";
    public const string Support = "support";
    public const string Suspended = "suspended";
    public const string Reactivated = "reactivated";
    public const string Digest = "digest";
    public const string SupportEnded = "support-ended";
    public const string PlanChanged = "plan-changed";
    public const string PlanPrice = "plan-price";

    public const string SenderName = "Nexo Gestión";
    public const string ReplyTo = "soporte@nexogestion.app";
    private const string Signature = "Nexo Gestión · Desarrollado por Cornerstone Develop · Guayaquil, Ecuador";
    private const string InviteFooter = "Si no esperabas este correo, ignóralo: nadie podrá entrar sin el enlace.\n" + Signature;

    /// <summary>Casillas del cuadro de datos: el dato que muestran y su etiqueta en el correo, en el orden en que salen.</summary>
    public static readonly (string Variable, string Option, string Label)[] Box =
    [
        ("empresa", "Empresa", "Empresa"), ("correo", "Usuario", "Tu usuario"), ("plan", "Plan", "Plan"),
        ("vence", "Vencimiento", "El enlace vence"), ("invita", "Quién invita", "Te invitó"),
    ];

    public static readonly IReadOnlyList<EmailTemplateDefinition> All =
    [
        new(Invitation, "Invitaciones", "Invitación a empresa nueva", "Al crear un espacio", ["nombre", "empresa", "correo", "rol", "plan", "vence", "invita", "enlace"],
            Text("Te invitaron a {{empresa}} en Nexo Gestión", "Activa tu cuenta y elige tu contraseña en 3 minutos",
                "Hola {{nombre}}, tu espacio de {{empresa}} está listo",
                "{{invita}} creó tu cuenta de {{rol}} en Nexo Gestión, donde vas a llevar clientes, ventas, servicio técnico e inventario en un solo lugar.\n\nActiva tu cuenta para elegir tu contraseña. Te toma unos 3 minutos.",
                "Activar mi cuenta", InviteFooter, "empresa", "correo", "plan", "vence") with
                { LifetimeDays = 7, RemindAfterThreeDays = true, RemindBeforeExpiry = true, NotifyExpiry = true })
            { Invites = true, HasLifetime = true, HasExpiryNotice = true },
        new(Reminder, "Invitaciones", "Recordatorio de invitación", "A los 3 días sin activar y antes de vencer", ["nombre", "empresa", "correo", "rol", "plan", "vence", "invita", "enlace"],
            Text("{{nombre}}, tu cuenta de {{empresa}} te espera", "El enlace vence el {{vence}}", "Aún no activas tu cuenta",
                "Hola {{nombre}}, te recordamos que tu espacio de {{empresa}} ya está listo. Actívalo antes del {{vence}}.",
                "Activar ahora", InviteFooter, "empresa", "correo", "plan", "vence")) { Invites = true },
        new(Member, "Invitaciones", "Invitación a un colaborador", "El propietario invita a su equipo", ["nombre", "empresa", "correo", "rol", "vence", "invita", "enlace"],
            Text("{{invita}} te invitó a {{empresa}}", "Únete al equipo en Nexo Gestión", "Te sumaron al equipo de {{empresa}}",
                "Hola {{nombre}}, {{invita}} te dio acceso como {{rol}}. Crea tu contraseña para empezar.",
                "Unirme al equipo", InviteFooter, "empresa", "correo", "vence") with { LifetimeDays = 7, RemindAfterThreeDays = true, RemindBeforeExpiry = true })
            { Invites = true, HasLifetime = true },
        new(Welcome, "Cuenta", "Bienvenida", "Al terminar la activación", ["nombre", "empresa", "correo", "rol", "plan", "enlace"],
            Text("¡Bienvenido a Nexo Gestión, {{nombre}}!", "Tus primeros pasos para dejar todo a punto", "Ya estás dentro de {{empresa}}",
                "Te dejamos una lista de primeros pasos en tu inicio: invita a tu equipo, revisa tus documentos y registra tu primera orden.",
                "Ir a mi inicio", Footer("Recibes este correo porque activaste tu cuenta. Si no fuiste tú, respóndenos."), "empresa", "correo", "plan")),
        new(Password, "Cuenta", "Restablecer contraseña", "Cuando alguien la olvida", ["nombre", "correo", "vence", "enlace"],
            Text("Restablece tu contraseña de Nexo Gestión", "El enlace es válido por 1 hora", "¿Olvidaste tu contraseña?",
                "Hola {{nombre}}, recibimos una solicitud para restablecer tu contraseña. Si no fuiste tú, ignora este correo.",
                "Elegir nueva contraseña", InviteFooter, "correo", "vence")) { InUse = false },
        new(AlertEmail, "Cuenta", "Confirmar correo de avisos", "Al cambiar el correo de alertas", ["nombre", "empresa", "correo", "vence", "enlace"],
            Text("Confirma tu correo para recibir avisos", "Un clic y listo", "Confirma este correo",
                "{{nombre}} quiere recibir aquí los avisos de {{empresa}}. Confirma para activarlos.", "Confirmar correo",
                Footer("Si no conoces a esta persona, ignóralo: no enviaremos nada más a esta dirección."), "empresa", "vence")),
        new(Support, "Plataforma", "Aviso de acceso de soporte", "Al propietario, cuando soporte entra", ["nombre", "empresa", "correo", "invita", "acceso", "motivo", "enlace"],
            Text("Soporte entró a {{empresa}}", "Motivo y duración del acceso", "Soporte revisó tu cuenta",
                "Hola {{nombre}}, {{invita}} entró a {{empresa}} en modo {{acceso}} para atender tu solicitud.", "Ver detalle",
                Footer("Si no pediste ayuda a soporte, responde a este correo."), "empresa")),
        new(Suspended, "Plataforma", "Cuenta suspendida", "Al suspender por pago u otro motivo", ["nombre", "empresa", "correo", "plan", "motivo", "enlace"],
            Text("Tu espacio de {{empresa}} está suspendido", "Cómo reactivarlo", "Suspendimos tu espacio",
                "Hola {{nombre}}, tu espacio de {{empresa}} está suspendido. Tus datos se conservan. Escríbenos para reactivarlo.", "Hablar con soporte",
                Footer("Si crees que es un error, responde a este correo."), "empresa", "plan")) { Clicks = false },
        new(Reactivated, "Plataforma", "Cuenta reactivada", "Al reactivar", ["nombre", "empresa", "correo", "plan", "enlace"],
            Text("{{empresa}} ya está activa otra vez", "Todo quedó como lo dejaste", "¡Bienvenido de vuelta!",
                "Hola {{nombre}}, reactivamos {{empresa}}. Todo quedó como lo dejaste.", "Entrar",
                Footer("Si tienes dudas, responde a este correo."), "empresa", "plan")),
        new(Digest, "Resúmenes", "Resumen del día", "Cada tarde a las 18:00", ["nombre", "empresa", "correo", "fecha", "pendientes", "vencidos", "enlace"],
            Text("Así le fue hoy a {{empresa}}", "Ventas, órdenes y pendientes", "Tu día en {{empresa}}",
                "Hola {{nombre}}, este es tu resumen del día.", "Ver el detalle",
                Footer("Para dejar de recibirlo, cámbialo en Mi perfil → Notificaciones."))),
        // Va al final: el identificador de la versión original depende de la posición.
        new(SupportEnded, "Plataforma", "Aviso de salida de soporte", "Al propietario, cuando soporte sale o vence su acceso", ["nombre", "empresa", "correo", "invita", "acceso", "motivo", "enlace"],
            Text("Soporte salió de {{empresa}}", "Cuánto duró el acceso", "Soporte salió de tu espacio",
                "Hola {{nombre}}, terminó el acceso de {{invita}} a {{empresa}}. Fue en modo {{acceso}} y quedó registrado en la auditoría.", "Ver detalle",
                Footer("Si no pediste ayuda a soporte, responde a este correo."), "empresa")),
        new(PlanChanged, "Plataforma", "Cambio de plan", "Al asignar o cambiar el plan de una empresa", ["nombre", "empresa", "correo", "plan", "enlace"],
            Text("El plan de {{empresa}} cambió", "Qué incluye y hasta cuándo", "Tu plan ahora es {{plan}}",
                "Hola {{nombre}}, actualizamos el plan de {{empresa}}. En tu Configuración ves qué incluye y cuánto estás usando.", "Ver mi plan",
                Footer("Si tienes dudas sobre tu plan, responde a este correo."), "empresa", "plan")) { SeedId = 101 },
        new(PlanPrice, "Plataforma", "Cambio de precio", "30 días antes de que cambie el precio de su plan", ["nombre", "empresa", "correo", "plan", "enlace"],
            Text("El precio del plan {{plan}} va a cambiar", "Te avisamos con 30 días", "El precio de tu plan va a cambiar",
                "Hola {{nombre}}, el plan {{plan}} de {{empresa}} tendrá un precio nuevo. Hasta entonces nada cambia.", "Ver mi plan",
                Footer("Si tienes dudas sobre el cambio, responde a este correo."), "empresa", "plan")) { SeedId = 102 },
    ];

    public static EmailTemplateDefinition? Find(string key) => All.FirstOrDefault(t => t.Key == key);

    private static string Footer(string sentence) => sentence + "\n" + Signature;

    private static EmailTemplateContent Text(string subject, string preview, string title, string body, string button, string footer, params string[] details) =>
        new(SenderName, ReplyTo, subject, preview, title, body, button, details, null, false, false, false, footer);
}
