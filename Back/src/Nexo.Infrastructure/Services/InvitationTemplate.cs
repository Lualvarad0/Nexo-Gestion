using System.Text;
using System.Text.RegularExpressions;
using Nexo.Application.Common;

namespace Nexo.Infrastructure.Services;

/// <summary>
/// Diseño del correo de invitación. Usa tablas, colores sólidos con respaldo y estilos en línea porque Gmail descarta las
/// hojas de estilo y Outlook ignora degradados, márgenes y flex.
/// </summary>
internal static partial class InvitationTemplate
{
    private const string Font = "Inter,'Segoe UI',Roboto,Helvetica,Arial,sans-serif";

    public static string Html(EmailMessage m)
    {
        static string E(string? value) => EmailTemplate.Encode(value);
        var sb = new StringBuilder();
        sb.Append($$"""
            <!doctype html>
            <html lang="es"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
            <meta name="color-scheme" content="light"><title>{{E(m.Subject)}}</title></head>
            <body style="margin:0;padding:0;background:#f4f5fa;font-family:{{Font}};color:#141a2b">
            <div style="display:none;max-height:0;overflow:hidden;opacity:0">{{E(m.Preheader)}}</div>
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" bgcolor="#f4f5fa" style="background:#f4f5fa">
            <tr><td align="center" style="padding:20px 10px">
            <!--[if mso]><table role="presentation" width="600" cellpadding="0" cellspacing="0" border="0"><tr><td><![endif]-->
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" bgcolor="#ffffff" style="max-width:600px;background:#ffffff;border:1px solid #e6e9f0;border-radius:14px;border-collapse:separate;overflow:hidden">
            <tr><td bgcolor="#14204a" style="padding:22px 28px;background:#14204a;background-image:linear-gradient(120deg,#14204a,#1e2d63 60%,#2563eb);border-radius:13px 13px 0 0">
              <table role="presentation" cellpadding="0" cellspacing="0" border="0"><tr>
                <td width="34" height="34" align="center" valign="middle" bgcolor="#ffffff" style="width:34px;height:34px;background:#ffffff;border-radius:9px;font-family:{{Font}};font-size:16px;font-weight:700;color:#14204a">N</td>
                <td valign="middle" style="padding-left:10px;font-family:{{Font}};font-size:15px;font-weight:700;color:#ffffff">Nexo Gestión</td>
              </tr></table>
            </td></tr>
            <tr><td style="padding:26px 28px;font-family:{{Font}}">
              <h1 style="margin:0 0 10px;font-size:22px;line-height:1.25;color:#141a2b">{{E(m.Heading)}}</h1>
            """);
        foreach (var paragraph in m.Paragraphs)
            sb.Append($"""<p style="margin:0 0 12px;font-size:14px;line-height:1.5;color:#3c4458">{Bold().Replace(E(paragraph), "<b>$1</b>")}</p>""");
        if (m.Note is not null)
            sb.Append($"""
                <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="margin:0 0 12px"><tr>
                  <td bgcolor="#eef4ff" style="padding:12px 14px;background:#eef4ff;border-radius:10px;font-family:{Font};font-size:14px;line-height:1.5;color:#141a2b">{string.Join("<br>", m.Note.ReplaceLineEndings("\n").Split('\n').Select(E))}</td>
                </tr></table>
                """);
        sb.Append($"""
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="margin:18px 0"><tr>
              <td align="center" bgcolor="#2563eb" style="background:#2563eb;border-radius:10px"><a href="{E(m.ActionUrl)}" style="display:block;padding:13px;font-family:{Font};font-size:15px;font-weight:600;color:#ffffff;text-decoration:none">{E(m.ActionText)}</a></td>
            </tr></table>
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" bgcolor="#f7f8fb" style="background:#f7f8fb;border-radius:10px;border-collapse:separate"><tr><td style="padding:9px 14px">
              <table role="presentation" cellpadding="0" cellspacing="0" border="0">
            """);
        foreach (var detail in m.Details)
            sb.Append($"""<tr><td valign="top" style="padding:3px 12px 3px 0;font-family:{Font};font-size:13px;line-height:1.45;color:#5d6680;white-space:nowrap">{E(detail.Label)}</td><td valign="top" style="padding:3px 0;font-family:{Font};font-size:13px;line-height:1.45;font-weight:700;color:#141a2b;word-break:break-word">{E(detail.Value)}</td></tr>""");
        sb.Append($"""
              </table>
            </td></tr></table>
            <p style="margin:14px 0 0;font-size:12px;line-height:1.5;color:#5d6680">¿El botón no funciona? Copia este enlace en tu navegador:<br><a href="{E(m.ActionUrl)}" style="color:#2563eb;text-decoration:none;word-break:break-all">{E(m.ActionUrl)}</a></p>
            </td></tr>
            <tr><td style="padding:16px 28px;border-top:1px solid #e6e9f0;font-family:{Font};font-size:12px;line-height:1.5;color:#5d6680">{E(m.Footnote)}<br>Nexo Gestión · Desarrollado por Cornerstone Develop · Guayaquil, Ecuador</td></tr>
            </table>
            <!--[if mso]></td></tr></table><![endif]-->
            </td></tr></table></body></html>
            """);
        return sb.ToString();
    }

    public static string Text(EmailMessage m)
    {
        var sb = new StringBuilder();
        sb.AppendLine(m.Heading).AppendLine();
        foreach (var paragraph in m.Paragraphs) sb.AppendLine(Bold().Replace(paragraph, "$1")).AppendLine();
        if (m.Note is not null) sb.AppendLine(m.Note).AppendLine();
        sb.AppendLine($"{m.ActionText}:").AppendLine(m.ActionUrl).AppendLine();
        foreach (var detail in m.Details) sb.AppendLine($"{detail.Label}: {detail.Value}");
        sb.AppendLine().AppendLine(m.Footnote);
        sb.AppendLine("Nexo Gestión · Desarrollado por Cornerstone Develop · Guayaquil, Ecuador");
        return sb.ToString();
    }

    [GeneratedRegex(@"\*\*([^*]+)\*\*")]
    private static partial Regex Bold();
}
