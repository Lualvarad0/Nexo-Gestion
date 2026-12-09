using System.Text.RegularExpressions;
using FluentValidation;
using Nexo.Domain.Common;

namespace Nexo.Application.Common;

/// <summary>Resultado de comprobar si el dominio de un correo puede recibir mensajes.</summary>
public enum EmailDomainStatus
{
    /// <summary>El dominio publica servidores de correo (registros MX).</summary>
    Valid,
    /// <summary>El correo no tiene un formato válido.</summary>
    Malformed,
    /// <summary>El dominio no existe.</summary>
    DomainNotFound,
    /// <summary>El dominio existe pero no recibe correo (sin MX o con MX nulo).</summary>
    NoMailServer,
    /// <summary>No se pudo consultar el DNS (sin red o tiempo agotado).</summary>
    Unverifiable,
}

/// <summary>Comprueba en DNS que el dominio de un correo exista y reciba mensajes.</summary>
public interface IEmailDomainVerifier
{
    Task<EmailDomainStatus> CheckAsync(string email, CancellationToken cancellationToken);
}

public sealed record EmailCheckQuery(string Email);

public sealed record EmailCheck(string Email, bool Valid, string Status, string? Message);

public static partial class EmailRules
{
    // Formato estricto (subconjunto práctico de RFC 5321/5322): parte local sin espacios ni puntos dobles,
    // dominio con etiquetas válidas y un TLD de letras.
    [GeneratedRegex(
        @"^[A-Za-z0-9!#$%&'*+/=?^_`{|}~-]+(\.[A-Za-z0-9!#$%&'*+/=?^_`{|}~-]+)*@([A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?\.)+[A-Za-z]{2,63}$")]
    private static partial Regex Pattern();

    public static string Normalize(string? email) => (email ?? "").Trim();

    public static bool IsWellFormed(string? email)
    {
        var value = Normalize(email);
        if (value.Length is 0 or > 254) return false;
        var at = value.IndexOf('@');
        return at is > 0 and <= 64 && Pattern().IsMatch(value);
    }

    public static string Domain(string email)
    {
        var value = Normalize(email);
        return value[(value.LastIndexOf('@') + 1)..].ToLowerInvariant();
    }

    public static string? Message(EmailDomainStatus status, string email) => status switch
    {
        EmailDomainStatus.Valid => null,
        EmailDomainStatus.Malformed => "El correo no tiene un formato válido.",
        EmailDomainStatus.DomainNotFound => $"El dominio «{Domain(email)}» no existe. Revisa que esté bien escrito.",
        EmailDomainStatus.NoMailServer => $"El dominio «{Domain(email)}» no recibe correos. Usa otra dirección.",
        _ => "No pudimos verificar el dominio del correo. Intenta de nuevo en unos segundos.",
    };

    /// <summary>
    /// Correo real: formato estricto y dominio que recibe correo (consulta MX). La propiedad de la dirección
    /// se confirma después, cuando la persona abre el enlace de invitación que llega a ese buzón.
    /// </summary>
    public static IRuleBuilderOptionsConditions<T, string> RealEmail<T>(this IRuleBuilder<T, string> rule, IEmailDomainVerifier verifier) =>
        rule.CustomAsync(async (email, context, ct) =>
        {
            if (!IsWellFormed(email))
            {
                context.AddFailure(Message(EmailDomainStatus.Malformed, email ?? "")!);
                return;
            }
            var status = await verifier.CheckAsync(Normalize(email), ct);
            if (status != EmailDomainStatus.Valid) context.AddFailure(Message(status, email)!);
        });
}

internal sealed class EmailCheckHandler(IEmailDomainVerifier verifier) : IHandler<EmailCheckQuery, EmailCheck>
{
    public async Task<Result<EmailCheck>> Handle(EmailCheckQuery q, CancellationToken ct)
    {
        var email = EmailRules.Normalize(q.Email);
        var status = EmailRules.IsWellFormed(email) ? await verifier.CheckAsync(email, ct) : EmailDomainStatus.Malformed;
        return new EmailCheck(email, status == EmailDomainStatus.Valid, status.ToString(), EmailRules.Message(status, email));
    }
}
