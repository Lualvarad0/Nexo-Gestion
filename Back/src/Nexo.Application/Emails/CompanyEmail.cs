using Nexo.Application.Common;
using Nexo.Application.Identity;
using Nexo.Domain.Platform;

namespace Nexo.Application.Emails;

/// <summary>Datos comunes de los correos de plantilla que se envían a alguien de una empresa.</summary>
public static class CompanyEmail
{
    public static TemplateMail Create(string key, Company company, string to, string fullName, string url,
        IReadOnlyList<EmailDetail>? details = null, params (string Name, string? Value)[] values)
    {
        var all = new Dictionary<string, string?>
        {
            ["nombre"] = fullName.Trim().Split(' ', 2)[0], ["empresa"] = company.Name, ["correo"] = to, ["plan"] = InvitationEmail.Plan(company),
        };
        foreach (var (name, value) in values) all[name] = value;
        return new(key, to, all, url) { Details = details ?? [] };
    }
}
