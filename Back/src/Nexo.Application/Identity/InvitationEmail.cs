using System.Globalization;
using Nexo.Application.Common;
using Nexo.Application.Emails;
using Nexo.Application.Platform;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;

namespace Nexo.Application.Identity;

/// <summary>Datos de los correos de invitación. El texto lo pone la plantilla que edita el superadministrador.</summary>
public static class InvitationEmail
{
    /// <summary>Quien figura como remitente de la invitación del propietario.</summary>
    public const string Developer = "Cornerstone Develop";

    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-EC");

    public static TemplateMail Owner(Company company, Invitation invitation, string token, IAppLinks links) =>
        Build(EmailTemplates.Invitation, company, invitation, token, links, Developer, []);

    public static TemplateMail Member(Company company, Invitation invitation, string token, IAppLinks links, string invitedBy, IReadOnlyList<string> branches)
    {
        List<EmailDetail> details = [new("Rol", RoleNames.Spanish(invitation.Role))];
        if (branches.Count > 0) details.Add(new(branches.Count == 1 ? "Sucursal" : "Sucursales", string.Join(", ", branches)));
        return Build(EmailTemplates.Member, company, invitation, token, links, invitedBy, details);
    }

    /// <summary>Fecha y hora de Ecuador: «30 de diciembre, 16:20».</summary>
    public static string When(DateTimeOffset at) => at.ToOffset(TimeSpan.FromHours(-5)).ToString("d 'de' MMMM, HH:mm", Spanish);

    /// <summary>«Profesional · 12 usuarios».</summary>
    public static string Plan(Company company) => $"{PlatformShared.Plan(company.Plan)} · {PlatformShared.UserLimit(company).ToLower(Spanish)}";

    private static TemplateMail Build(string key, Company company, Invitation invitation, string token, IAppLinks links, string invitedBy,
        IReadOnlyList<EmailDetail> details) =>
        new(key, invitation.Email, new Dictionary<string, string?>
        {
            ["nombre"] = Name(invitation), ["empresa"] = company.Name, ["correo"] = invitation.Email,
            ["rol"] = invitation.Role == CompanyRole.CompanyOwner ? "Propietario" : RoleNames.Spanish(invitation.Role),
            ["plan"] = Plan(company), ["vence"] = When(invitation.ExpiresAt), ["invita"] = invitedBy,
        }, links.Invitation(token)) { Details = details, Note = invitation.Message, InvitationId = invitation.Id };

    // Cuando se invita solo con el correo, el nombre guardado es la parte anterior a la arroba: no sirve para saludar.
    private static string? Name(Invitation invitation) =>
        string.Equals(invitation.FullName, invitation.Email.Split('@')[0], StringComparison.OrdinalIgnoreCase) ? null : invitation.FullName.Split(' ', 2)[0];
}
