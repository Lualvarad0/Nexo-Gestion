using System.Collections.Concurrent;
using DnsClient;
using DnsClient.Protocol;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexo.Application.Common;

namespace Nexo.Infrastructure.Services;

public sealed class EmailVerificationOptions
{
    public const string Section = "EmailVerification";

    /// <summary>Consulta los registros MX del dominio. Desactívalo solo en entornos sin DNS.</summary>
    public bool CheckDomain { get; set; } = true;

    /// <summary>
    /// Dominios aceptados sin consultar DNS, separados por coma (p. ej. «ejemplo.test» para las pruebas e2e contra Mailpit).
    /// Déjalo vacío en producción.
    /// </summary>
    public string TrustedDomains { get; set; } = "";
}

/// <summary>
/// Comprueba en DNS que el dominio del correo tenga servidores de correo (MX). Un dominio sin MX, o con el MX nulo
/// «.» (RFC 7505), no recibe mensajes. Los resultados se guardan unos minutos para no repetir la consulta.
/// </summary>
internal sealed class DnsEmailDomainVerifier(IOptions<EmailVerificationOptions> options, ILogger<DnsEmailDomainVerifier> logger)
    : IEmailDomainVerifier
{
    private static readonly LookupClient Dns = new(new LookupClientOptions
    {
        Timeout = TimeSpan.FromSeconds(3),
        Retries = 1,
        UseCache = true,
        ThrowDnsErrors = false,
        ContinueOnDnsError = true,
    });

    private static readonly ConcurrentDictionary<string, (EmailDomainStatus Status, DateTimeOffset Until)> Cache = new();

    public async Task<EmailDomainStatus> CheckAsync(string email, CancellationToken cancellationToken)
    {
        if (!EmailRules.IsWellFormed(email)) return EmailDomainStatus.Malformed;
        var domain = EmailRules.Domain(email);
        var settings = options.Value;
        if (!settings.CheckDomain || Trusted(settings.TrustedDomains, domain)) return EmailDomainStatus.Valid;

        if (Cache.TryGetValue(domain, out var hit) && hit.Until > DateTimeOffset.UtcNow) return hit.Status;

        var status = await LookupAsync(domain, cancellationToken);
        if (status != EmailDomainStatus.Unverifiable)
            Cache[domain] = (status, DateTimeOffset.UtcNow.AddMinutes(status == EmailDomainStatus.Valid ? 30 : 5));
        return status;
    }

    private async Task<EmailDomainStatus> LookupAsync(string domain, CancellationToken cancellationToken)
    {
        try
        {
            var response = await Dns.QueryAsync(domain, QueryType.MX, cancellationToken: cancellationToken);
            if (response.Header.ResponseCode == DnsHeaderResponseCode.NotExistentDomain) return EmailDomainStatus.DomainNotFound;
            if (response.HasError)
            {
                logger.LogWarning("No se pudo consultar el MX de {Domain}: {Error}", domain, response.ErrorMessage);
                return EmailDomainStatus.Unverifiable;
            }

            var exchanges = response.Answers.OfType<MxRecord>().Select(m => m.Exchange.Value.TrimEnd('.')).ToList();
            return exchanges.Any(e => e.Length > 0) ? EmailDomainStatus.Valid : EmailDomainStatus.NoMailServer;
        }
        catch (Exception ex) when (ex is DnsResponseException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "No se pudo consultar el MX de {Domain}", domain);
            return EmailDomainStatus.Unverifiable;
        }
    }

    private static bool Trusted(string list, string domain) =>
        list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(d => domain.Equals(d, StringComparison.OrdinalIgnoreCase) || domain.EndsWith("." + d, StringComparison.OrdinalIgnoreCase));
}
