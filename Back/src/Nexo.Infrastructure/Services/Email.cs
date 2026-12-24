using System.Text.Encodings.Web;
using System.Text.Unicode;
using System.Text;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;

using MimeKit;
using Nexo.Application.Common;
using Nexo.Application.Platform;

namespace Nexo.Infrastructure.Services;

public enum EmailMode { Log, Smtp }

public sealed class EmailOptions
{
    public const string Section = "Email";

    /// <summary>Log: escribe el correo en el registro (sin enviar). Smtp: lo envía por el servidor configurado.</summary>
    public EmailMode Mode { get; set; } = EmailMode.Log;
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 1025;
    /// <summary>None (servidor local de pruebas), StartTls (587) o SslOnConnect (465).</summary>
    public string Security { get; set; } = "None";
    public string? UserName { get; set; }
    /// <summary>Solo en user-secrets o variables de entorno (Email__Password).</summary>
    public string? Password { get; set; }
    public string FromAddress { get; set; } = "no-responder@nexogestion.app";
    public string FromName { get; set; } = "Nexo Gestión";
}

/// <summary>Plantilla de correo de Nexo Gestión: HTML compatible con clientes de correo (tablas y estilos en línea) y texto plano.</summary>
public static class EmailTemplate
{
    private const string Navy = "#14204A";
    private const string Ink = "#17202A";
    private const string Muted = "#667085";
    private const string Line = "#E6E9EF";
    private const string Page = "#F4F6FA";

    // Conserva tildes y eñes legibles en el HTML; solo escapa lo necesario.
    private static readonly HtmlEncoder Encoder = HtmlEncoder.Create(UnicodeRanges.All);

    internal static string Encode(string? value) => Encoder.Encode(value ?? "");

    /// <summary>Cuadro con el logo de la plataforma: la imagen (<c>cid:</c> en el correo, <c>data:</c> en la vista previa) o la inicial.</summary>
    internal static string Mark(PlatformBrand brand, string? logoSource) => logoSource is null ? Encode(brand.Name[..1].ToUpperInvariant())
        : $"""<img src="{Encode(logoSource)}" alt="" width="34" height="34" style="display:block;width:34px;height:34px;border-radius:9px">""";

    public static string DataUri(PlatformBrand brand) => "data:image/png;base64," + Convert.ToBase64String(brand.Logo!);

    public static string Html(EmailMessage m, string? logoContentId = null, PlatformBrand? platform = null, string? platformLogo = null)
    {
        var nexo = platform ?? PlatformBrand.Default;
        if (nexo.Logo is not null) platformLogo ??= DataUri(nexo);
        if (m.Layout == EmailLayout.Template) return TemplateLayout.Html(m, nexo, platformLogo);
        static string E(string? value) => Encode(value);
        var Brand = nexo.Color;
        var sb = new StringBuilder();
        sb.Append($$"""
            <!doctype html>
            <html lang="es"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
            <meta name="color-scheme" content="light"><title>{{E(m.Subject)}}</title></head>
            <body style="margin:0;padding:0;background:{{Page}};font-family:Inter,'Segoe UI',Roboto,Helvetica,Arial,sans-serif;color:{{Ink}}">
            <div style="display:none;max-height:0;overflow:hidden;opacity:0">{{E(m.Preheader)}}</div>
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background:{{Page}};padding:24px 12px">
            <tr><td align="center">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:560px">
            <tr><td style="padding:0 4px 16px">
              <table role="presentation" cellpadding="0" cellspacing="0"><tr>
                <td style="width:34px;height:34px;background:{{Brand}};border-radius:9px;color:#fff;font-weight:700;font-size:15px;text-align:center;vertical-align:middle">{{Mark(nexo, platformLogo)}}</td>
                <td style="padding-left:10px;font-weight:700;font-size:17px;color:{{Navy}}">{{E(nexo.Name)}}</td>
              </tr></table>
            </td></tr>
            <tr><td style="background:#fff;border:1px solid {{Line}};border-radius:14px;overflow:hidden">
              <table role="presentation" width="100%" cellpadding="0" cellspacing="0">
              <tr><td style="height:6px;background:{{Brand}};line-height:6px;font-size:0">&nbsp;</td></tr>
              <tr><td style="padding:28px 28px 8px">
            """);
        if (m.Brand is { } b)
        {
            var mark = logoContentId is null ? E(b.Initials)
                : $"""<img src="cid:{E(logoContentId)}" alt="" width="48" height="48" style="display:block;object-fit:contain;border-radius:6px;background:#fff">""";
            sb.Append($$"""
                <table role="presentation" cellpadding="0" cellspacing="0" style="margin-bottom:16px"><tr>
                  <td style="width:40px;height:40px;background:{{E(b.Background)}};border-radius:10px;color:#fff;font-weight:700;font-size:14px;text-align:center;vertical-align:middle">{{mark}}</td>
                  <td style="padding-left:10px;font-weight:600;font-size:15px">{{E(b.CompanyName)}}</td>
                </tr></table>
                """);
        }
        sb.Append($"""<h1 style="margin:0 0 16px;font-size:22px;line-height:1.3;color:{Navy}">{E(m.Heading)}</h1>""");
        if (m.Greeting is not null) sb.Append($"""<p style="margin:0 0 12px;font-size:15px;line-height:1.6">{E(m.Greeting)}</p>""");
        foreach (var p in m.Paragraphs) sb.Append($"""<p style="margin:0 0 12px;font-size:15px;line-height:1.6">{E(p)}</p>""");
        if (m.Note is not null)
            sb.Append($"""<p style="margin:16px 0;padding:12px 14px;background:#EFF4FF;border-radius:10px;font-size:14px;line-height:1.5;color:{Ink}">{E(m.Note)}</p>""");
        if (m.ActionUrl is not null)
        {
            sb.Append($$"""
                <table role="presentation" cellpadding="0" cellspacing="0" style="margin:22px 0 8px"><tr>
                  <td style="background:{{Brand}};border-radius:10px"><a href="{{E(m.ActionUrl)}}" style="display:inline-block;padding:13px 22px;color:#fff;font-weight:600;font-size:15px;text-decoration:none">{{E(m.ActionText ?? "Abrir")}}</a></td>
                </tr></table>
                <p style="margin:0 0 8px;font-size:12.5px;line-height:1.5;color:{{Muted}}">Si el botón no funciona, copia este enlace en tu navegador:<br><a href="{{E(m.ActionUrl)}}" style="color:{{Brand}};word-break:break-all">{{E(m.ActionUrl)}}</a></p>
                """);
        }
        if (m.Details.Count > 0)
        {
            sb.Append($"""<table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="margin:18px 0 6px;border-top:1px solid {Line}">""");
            foreach (var d in m.Details)
                sb.Append($"""<tr><td style="padding:9px 0;border-bottom:1px solid {Line};font-size:13px;color:{Muted};width:40%">{E(d.Label)}</td><td style="padding:9px 0;border-bottom:1px solid {Line};font-size:14px;font-weight:600">{E(d.Value)}</td></tr>""");
            sb.Append("</table>");
        }
        sb.Append("</td></tr>");
        if (m.Footnote is not null)
            sb.Append($"""<tr><td style="padding:8px 28px 26px;font-size:12.5px;line-height:1.5;color:{Muted}">{E(m.Footnote)}</td></tr>""");
        sb.Append($$"""
              </table>
            </td></tr>
            <tr><td style="padding:16px 4px;font-size:12px;line-height:1.5;color:{{Muted}};text-align:center">
              {{E(nexo.Footer ?? $"{nexo.Name} · Inventario, ventas, servicio técnico y equipo en un solo lugar.")}}<br>Este es un correo automático.
            </td></tr>
            </table></td></tr></table></body></html>
            """);
        return sb.ToString();
    }

    public static string Text(EmailMessage m, PlatformBrand? platform = null)
    {
        if (m.Layout == EmailLayout.Template) return TemplateLayout.Text(m, platform ?? PlatformBrand.Default);
        var sb = new StringBuilder();
        if (m.Brand is { } b) sb.AppendLine(b.CompanyName).AppendLine();
        sb.AppendLine(m.Heading).AppendLine();
        if (m.Greeting is not null) sb.AppendLine(m.Greeting).AppendLine();
        foreach (var p in m.Paragraphs) sb.AppendLine(p).AppendLine();
        if (m.Note is not null) sb.AppendLine(m.Note).AppendLine();
        if (m.ActionUrl is not null) sb.AppendLine($"{m.ActionText ?? "Abrir"}: {m.ActionUrl}").AppendLine();
        foreach (var d in m.Details) sb.AppendLine($"{d.Label}: {d.Value}");
        if (m.Details.Count > 0) sb.AppendLine();
        if (m.Footnote is not null) sb.AppendLine(m.Footnote).AppendLine();
        sb.AppendLine($"— {(platform ?? PlatformBrand.Default).Name}");
        return sb.ToString();
    }

    public static MimeMessage ToMime(EmailMessage m, EmailOptions options, PlatformBrand? platform = null, string? replyTo = null)
    {
        var nexo = platform ?? PlatformBrand.Default;
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(m.FromName ?? options.FromName, options.FromAddress));
        message.To.Add(MailboxAddress.Parse(m.To));
        if ((m.ReplyTo ?? replyTo) is { } reply) message.ReplyTo.Add(MailboxAddress.Parse(reply));
        message.Subject = m.Subject;
        var builder = new BodyBuilder { TextBody = Text(m, nexo) };
        string? logoContentId = null;
        string? platformLogo = null;
        if (nexo.Logo is { } mark)
        {
            var image = builder.LinkedResources.Add("nexo.png", mark, ContentType.Parse("image/png"));
            image.ContentId = MimeKit.Utils.MimeUtils.GenerateMessageId();
            platformLogo = "cid:" + image.ContentId;
        }
        if (m.Brand is { Logo.Length: > 0, LogoContentType: "image/png" or "image/jpeg" or "image/webp" } brand)
        {
            var logo = builder.LinkedResources.Add("logo", brand.Logo, ContentType.Parse(brand.LogoContentType));
            logoContentId = logo.ContentId = MimeKit.Utils.MimeUtils.GenerateMessageId();
        }
        builder.HtmlBody = Html(m, logoContentId, nexo, platformLogo);
        message.Body = builder.ToMessageBody();
        return message;
    }
}

internal sealed partial class EmailSender(MailServer server, IPlatformSettings settings, ILogger<EmailSender> logger) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var o = server.Current;
        if (o.Mode == EmailMode.Log)
        {
            LogEmail(message.To, message.Subject, EmailTemplate.Text(message, PlatformBrand.From(settings)));
            return;
        }

        // Un fallo de correo no debe deshacer la operación ya guardada: se registra y la invitación se puede reenviar.
        try
        {
            using var client = new SmtpClient();
            await SmtpSession.OpenAsync(client, o, cancellationToken);
            await client.SendAsync(new SendRequest(EmailTemplate.ToMime(message, o, PlatformBrand.From(settings), server.ReplyTo)), cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
            LogSent(message.To, message.Subject);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFailed(ex, message.To, message.Subject);
            if (message.PropagateFailure) throw;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Correo (modo registro) para {To} · {Subject}\n{Body}")]
    private partial void LogEmail(string to, string subject, string body);

    [LoggerMessage(Level = LogLevel.Information, Message = "Correo enviado a {To} · {Subject}")]
    private partial void LogSent(string to, string subject);

    [LoggerMessage(Level = LogLevel.Error, Message = "No se pudo enviar el correo a {To} · {Subject}")]
    private partial void LogFailed(Exception ex, string to, string subject);
}
