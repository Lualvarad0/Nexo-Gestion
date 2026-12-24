using System.Net.Sockets;
using DnsClient;
using DnsClient.Protocol;
using Microsoft.EntityFrameworkCore;
using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Domain.Common;
using Nexo.Infrastructure.Services;

namespace Nexo.Api.Modules.PlatformSettings;

public sealed record DomainRecord(string Name, string State, string Detail);

/// <summary>Pruebas del correo saliente. Usan los datos del formulario, así se puede comprobar antes de guardar.</summary>
internal static class MailEndpoints
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);
    private static readonly LookupClient Dns = new(new LookupClientOptions { Timeout = TimeSpan.FromSeconds(4), Retries = 1, UseCache = false, ThrowDnsErrors = false, ContinueOnDnsError = true });

    internal sealed record TestInput(MailSettings? Data, string? Secret);

    public static void Map(RouteGroupBuilder settings)
    {
        var g = settings.MapGroup("/mail");
        g.MapGet("", async (NexoSystem system, MailServer server, IHostEnvironment env, CancellationToken ct) =>
        {
            var current = server.Current;
            var id = system.User.UserId;
            return Results.Ok(new
            {
                Source = server.IsFromSettings ? "nexo" : "server", MailRules.Presets, Production = env.IsProduction(), Test = MailRules.TestServer(current.Host) || current.Mode == EmailMode.Log,
                Warnings = MailRules.Warnings(current.Host, current.Port, current.Security, env.IsProduction()), ServerHost = server.Environment.Host,
                MyEmail = await system.Db.Users.Where(u => u.Id == id).Select(u => u.Email).FirstOrDefaultAsync(ct),
            });
        });
        g.MapPost("/connection", async (TestInput input, HttpContext http, NexoSystem system, MailServer server, CancellationToken ct) =>
        {
            if (Read(input, http, system, server, out var options) is { } invalid) return invalid;
            try
            {
                await ConnectAsync(options!, null, ct);
                return Results.Ok(new { Text = $"{options!.Host} respondió por el puerto {options.Port}" + (string.IsNullOrWhiteSpace(options.UserName) ? "." : " y aceptó el usuario y la clave.") });
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { return Failure(ex, options!); }
        });
        g.MapPost("/test", async (TestInput input, HttpContext http, NexoSystem system, MailServer server, IPlatformSettings settings, CancellationToken ct) =>
        {
            if (Read(input, http, system, server, out var options) is { } invalid) return invalid;
            var id = system.User.UserId;
            var to = await system.Db.Users.Where(u => u.Id == id).Select(u => u.Email).FirstAsync(ct);
            var message = new EmailMessage(to!, "Prueba del correo de Nexo", "El correo de Nexo funciona",
                ["Si lees esto en tu bandeja de entrada, tus clientes también recibirán sus correos.", "Revisa que no haya llegado a spam."])
            {
                Preheader = "Prueba del correo saliente", Greeting = $"Hola, {system.User.Name}:",
                Details = [new("Servidor", $"{options!.Host}:{options.Port}"), new("Remitente", options.FromAddress)],
            };
            try { await ConnectAsync(options, EmailTemplate.ToMime(message, options, PlatformBrand.From(settings), input.Data!.ReplyTo is { Length: > 0 } reply ? reply : null), ct); }
            catch (Exception ex) when (!ct.IsCancellationRequested) { return Failure(ex, options); }
            system.Db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, AuditCategory.Administrative, null, system.Clock.GetUtcNow(), system.User.UserId, system.User.Name,
                "mail.tested", $"Envió un correo de prueba por {options.Host}.", "PlatformSection", MailSettings.Section, detail: new AuditDetail { Object = options.Host }));
            await system.Db.SaveChangesAsync(ct);
            return Results.Ok(new { Text = $"Enviado a {to}. " + (MailRules.TestServer(options.Host) ? "Mailpit lo guarda, no lo entrega." : "Revisa tu bandeja y la carpeta de spam.") });
        });
        g.MapPost("/domain", async (TestInput input, HttpContext http, NexoSystem system, MailServer server, CancellationToken ct) =>
        {
            if (input.Data is null || !EmailRules.IsWellFormed(input.Data.FromAddress ?? "")) return Error.Validation("settings.invalid", "Escribe primero el correo del remitente.").ToProblem();
            var domain = EmailRules.Domain(input.Data.FromAddress!.Trim().ToLowerInvariant());
            var preset = MailRules.Find(input.Data.Provider ?? "");
            var selector = (input.Data.DkimSelector ?? "").Trim().ToLowerInvariant();
            var selectors = selector.Length > 0 && selector.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') ? [selector] : preset.DkimSelectors;
            var spf = TextsAsync(domain, ct);
            var dkim = Task.WhenAll(selectors.Select(async s => (Selector: s, Found: await HasKeyAsync($"{s}._domainkey.{domain}", ct))));
            // Un subdominio sin DMARC propio usa el del dominio principal.
            var parent = domain.Split('.') is { Length: > 2 } parts ? string.Join('.', parts[1..]) : null;
            var dmarc = TextsAsync("_dmarc." + domain, ct);
            var inherited = parent is null ? Task.FromResult<IReadOnlyList<string>?>([]) : TextsAsync("_dmarc." + parent, ct);
            await Task.WhenAll(spf, dkim, dmarc, inherited);
            return Results.Ok(new { Domain = domain, Records = DomainCheck.Evaluate(preset, await spf, selectors, (await dkim).Where(k => k.Found == true).Select(k => k.Selector).ToList(),
                (await dkim).Any(k => k.Found is null), (await dmarc) is { Count: > 0 } own && own.Any(DomainCheck.IsDmarc) ? own : (await dmarc) is null ? null : await inherited) });
        });
    }

    private static IResult? Read(TestInput input, HttpContext http, NexoSystem system, MailServer server, out EmailOptions? options)
    {
        options = null;
        if (input.Data is null) return Error.Validation("settings.invalid", "Completa los datos del servidor.").ToProblem();
        var rules = SettingsEndpoints.Find(MailSettings.Section)!;
        var errors = new Dictionary<string, string[]>();
        var data = (MailSettings)rules.Check(input.Data, input.Data, new(DateRules.Today(system.Clock), http.Connection.RemoteIpAddress, system.Links), errors);
        var current = server.Current;
        var secret = data.UserName.Length == 0 ? null : !string.IsNullOrWhiteSpace(input.Secret) ? input.Secret.Trim()
            : data.Host == current.Host && data.UserName == (current.UserName ?? "") ? current.Password : null;
        if (data.UserName.Length > 0 && string.IsNullOrEmpty(secret)) errors.TryAdd("secret", ["Escribe la clave para probar este servidor."]);
        if (errors.Count > 0) return (Error.Validation("settings.invalid", errors.Values.First()[0]) with { Details = errors }).ToProblem();
        options = MailServer.From(data, secret);
        return null;
    }

    private static async Task ConnectAsync(EmailOptions options, MimeKit.MimeMessage? message, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Limit);
        using var client = new MailKit.Net.Smtp.SmtpClient();
        await SmtpSession.OpenAsync(client, options, timeout.Token);
        if (message is null) await client.NoOpAsync(timeout.Token);
        else await client.SendAsync(new MailKit.SendRequest(message), timeout.Token);
        await client.DisconnectAsync(true, timeout.Token);
    }

    /// <summary>Dice qué revisar. La respuesta del servidor no se muestra: puede traer datos de la cuenta.</summary>
    private static IResult Failure(Exception ex, EmailOptions o) => Error.Conflict("mail.failed", ex switch
    {
        MailKit.Security.AuthenticationException => "El servidor no aceptó el usuario o la clave.",
        MailKit.Security.SslHandshakeException => o.Security == "SslOnConnect" ? "Falló el cifrado. Con SSL/TLS el puerto suele ser 465." : "Falló el cifrado. Con el puerto 587 usa STARTTLS.",
        NotSupportedException => "El servidor no admite ese cifrado. Prueba con otra opción.",
        MailKit.Net.Smtp.SmtpCommandException { ErrorCode: MailKit.Net.Smtp.SmtpErrorCode.SenderNotAccepted } => "El servidor no acepta ese remitente. Verifica el dominio en tu proveedor.",
        MailKit.Net.Smtp.SmtpCommandException { ErrorCode: MailKit.Net.Smtp.SmtpErrorCode.RecipientNotAccepted } => "El servidor no aceptó tu correo como destino. Si es una cuenta de pruebas, pide salir de ese modo en tu proveedor.",
        MailKit.Net.Smtp.SmtpCommandException => "El servidor rechazó el envío. Revisa el remitente y los permisos de la cuenta.",
        SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain } => $"No existe el servidor {o.Host}. Revisa cómo está escrito.",
        OperationCanceledException or TimeoutException => o.Port == 25 ? "El puerto 25 no respondió: AWS lo bloquea. Usa 587 con STARTTLS." : $"{o.Host} no respondió por el puerto {o.Port} en 15 segundos.",
        _ => $"No se pudo conectar con {o.Host} por el puerto {o.Port}.",
    }).ToProblem();

    /// <summary>Nulo si el DNS no respondió: no es lo mismo que no tener el registro.</summary>
    private static async Task<IReadOnlyList<string>?> TextsAsync(string name, CancellationToken ct)
    {
        try
        {
            var response = await Dns.QueryAsync(name, QueryType.TXT, cancellationToken: ct);
            if (response.Header.ResponseCode == DnsHeaderResponseCode.NotExistentDomain) return [];
            return response.HasError ? null : [.. response.Answers.OfType<TxtRecord>().Select(t => string.Concat(t.Text))];
        }
        catch (DnsResponseException) { return null; }
    }

    private static async Task<bool?> HasKeyAsync(string name, CancellationToken ct) =>
        await TextsAsync(name, ct) is { } texts ? texts.Any(t => t.Contains("p=", StringComparison.OrdinalIgnoreCase)) : null;
}

/// <summary>Traduce los registros DNS a lo que hay que hacer.</summary>
public static class DomainCheck
{
    public const string Ok = "ok", Warning = "warn", Missing = "missing", Unknown = "unknown";

    public static bool IsDmarc(string text) => text.TrimStart().StartsWith("v=DMARC1", StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<DomainRecord> Evaluate(MailRules.Preset provider, IReadOnlyList<string>? texts, IReadOnlyList<string> selectors, IReadOnlyList<string> keys, bool keysUnknown, IReadOnlyList<string>? dmarc)
    {
        const string noDns = "El DNS no respondió. Inténtalo de nuevo.";
        var spf = texts?.Where(t => t.StartsWith("v=spf1", StringComparison.OrdinalIgnoreCase)).ToList();
        var policy = dmarc?.FirstOrDefault(IsDmarc);
        return
        [
            new("SPF", spf is null ? Unknown : spf.Count == 0 ? Missing : spf.Count > 1 || !Includes(provider, spf[0]) ? Warning : Ok, spf switch
            {
                null => noDns,
                { Count: 0 } => provider.SpfHost is null ? "Falta el registro TXT que empieza con v=spf1." : $"Falta el registro TXT: v=spf1 include:{provider.SpfHost} ~all",
                { Count: > 1 } => "Hay más de un registro SPF. Deja uno solo que los una.",
                _ when Includes(provider, spf[0]) => "Autoriza a tu proveedor.",
                // Amazon SES firma con su propio dominio de rebote, así que su include es recomendable y no obligatorio.
                _ => $"Existe, pero no incluye a tu proveedor. Agrega include:{provider.SpfHost}",
            }),
            new("DKIM", keys.Count > 0 ? Ok : selectors.Count == 0 ? Unknown : keysUnknown ? Unknown : Missing,
                keys.Count > 0 ? $"Firma publicada en {keys[0]}._domainkey."
                : selectors.Count == 0 ? "Escribe abajo el nombre del registro DKIM que te dio el proveedor."
                : keysUnknown ? noDns : $"No encontramos {string.Join(" ni ", selectors)}._domainkey. Copia el registro desde tu proveedor o escribe su nombre."),
            new("DMARC", dmarc is null ? Unknown : policy is null ? Missing : Ok,
                dmarc is null ? noDns : policy is null ? "Falta el registro TXT en _dmarc: v=DMARC1; p=none" : policy.Contains("p=none", StringComparison.OrdinalIgnoreCase) ? "Publicado en modo de observación (p=none)." : "Publicado y activo."),
        ];
    }

    private static bool Includes(MailRules.Preset provider, string spf) => provider.SpfHost is null || spf.Contains(provider.SpfHost, StringComparison.OrdinalIgnoreCase);
}
