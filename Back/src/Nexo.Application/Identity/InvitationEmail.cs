using System.Globalization;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;

namespace Nexo.Application.Identity;

/// <summary>Correo de invitación (propietario o colaborador). Es el único lugar donde se redacta, para que todos los envíos se vean igual.</summary>
public static class InvitationEmail
{
    /// <summary>Quien figura como remitente de la invitación del propietario.</summary>
    public const string Developer = "Cornerstone Develop";

    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-EC");

    public static EmailMessage Owner(Company company, Invitation invitation, string token, IAppLinks links)
    {
        var role = Emphasis(invitation.Role == CompanyRole.CompanyOwner ? "Propietario" : RoleNames.Spanish(invitation.Role));
        return Build(company, invitation, token, links, $"Te invitaron a {company.Name} en Nexo Gestión",
            $"{Hello(invitation)}, tu espacio de {company.Name} está listo",
            [$"{Developer} creó tu cuenta de {role} en Nexo Gestión, donde vas a llevar clientes, ventas, servicio técnico e inventario en un solo lugar.",
             "Activa tu cuenta para elegir tu contraseña. Te toma unos 3 minutos."],
            [new EmailDetail("Plan", $"{PlatformShared.Plan(company.Plan)} · {PlatformShared.UserLimit(company).ToLower(Spanish)}")]);
    }

    public static EmailMessage Member(Company company, Invitation invitation, string token, IAppLinks links, string invitedBy, IReadOnlyList<string> branches)
    {
        var role = RoleNames.Spanish(invitation.Role);
        List<EmailDetail> details = [new("Rol", role)];
        if (branches.Count > 0) details.Add(new(branches.Count == 1 ? "Sucursal" : "Sucursales", string.Join(", ", branches)));
        return Build(company, invitation, token, links, $"{invitedBy} te invitó a {company.Name} en Nexo Gestión",
            $"{Hello(invitation)}, únete al equipo de {company.Name}",
            [$"{Emphasis(invitedBy)} te invitó a trabajar en {company.Name} como {Emphasis(role)}.",
             "Activa tu cuenta para elegir tu contraseña. Si ya usas Nexo Gestión con este correo, entra con la contraseña que tienes."],
            details);
    }

    /// <summary>El mismo correo con un encabezado que dice por qué se vuelve a escribir.</summary>
    public static EmailMessage Reminder(EmailMessage message, Company company, Invitation invitation, InvitationReminder reminder)
    {
        var last = reminder == InvitationReminder.ExpiresSoon;
        return message with
        {
            Subject = last ? $"Tu enlace para entrar a {company.Name} vence pronto" : $"Tu cuenta de {company.Name} te está esperando",
            Heading = last ? $"{Hello(invitation)}, tu enlace vence el {When(invitation.ExpiresAt)}" : $"{Hello(invitation)}, todavía puedes activar tu cuenta",
            Paragraphs = [last ? "Después de esa hora tendrás que pedir uno nuevo." : "Te invitamos hace unos días y tu cuenta sigue sin activar.", .. message.Paragraphs],
        };
    }

    /// <summary>Fecha y hora de Ecuador: «30 de diciembre, 16:20».</summary>
    public static string When(DateTimeOffset at) => at.ToOffset(TimeSpan.FromHours(-5)).ToString("d 'de' MMMM, HH:mm", Spanish);

    private static EmailMessage Build(Company company, Invitation invitation, string token, IAppLinks links, string subject, string heading,
        IReadOnlyList<string> paragraphs, IReadOnlyList<EmailDetail> details) =>
        new(invitation.Email, subject, heading, paragraphs)
        {
            Layout = EmailLayout.Invitation,
            ReplyTo = links.SupportEmail,
            Preheader = $"Activa tu cuenta antes del {When(invitation.ExpiresAt)}.",
            ActionText = "Activar mi cuenta",
            ActionUrl = links.Invitation(token),
            Details = [new("Empresa", company.Name), new("Tu usuario", invitation.Email), .. details,
                new("El enlace vence", $"{When(invitation.ExpiresAt)} (hora de Ecuador)")],
            Note = invitation.Message,
            Footnote = $"Si no esperabas este correo, ignóralo: nadie podrá entrar sin el enlace. ¿Dudas? Responde a {links.SupportEmail}",
        };

    // Cuando se invita solo con el correo, el nombre guardado es la parte anterior a la arroba: no sirve para saludar.
    private static string Hello(Invitation invitation)
    {
        var known = !string.Equals(invitation.FullName, invitation.Email.Split('@')[0], StringComparison.OrdinalIgnoreCase);
        return known ? $"Hola {invitation.FullName.Split(' ', 2)[0]}" : "Hola";
    }

    private static string Emphasis(string value) => $"**{value.Replace("*", "", StringComparison.Ordinal)}**";
}
