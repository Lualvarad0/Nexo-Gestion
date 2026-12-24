using System.Text.RegularExpressions;
using Nexo.Application.Common;
using Nexo.Domain.Platform;

namespace Nexo.Application.Emails;

public sealed record TemplateIssue(string Level, string Text, string? Field = null)
{
    public const string Ok = "ok";
    public const string Warning = "warning";
    public const string Error = "error";
}

/// <summary>Lo que aporta quien envía: los datos de la plantilla, el enlace del botón y las filas propias de ese correo.</summary>
public sealed record TemplateMail(string Key, string To, IReadOnlyDictionary<string, string?> Values, string ActionUrl)
{
    public string? Note { get; init; }
    public IReadOnlyList<EmailDetail> Details { get; init; } = [];
    public Guid? InvitationId { get; init; }
    public bool PropagateFailure { get; init; }
}

/// <summary>Envía un correo con la versión vigente de su plantilla y registra el envío.</summary>
public interface ITemplateMailer
{
    Task<EmailTemplateVersion> CurrentAsync(string key, CancellationToken cancellationToken);
    Task SendAsync(TemplateMail mail, CancellationToken cancellationToken);

    /// <summary>Cuánto dura el enlace según la plantilla.</summary>
    async Task<TimeSpan?> LifetimeAsync(string key, CancellationToken cancellationToken) =>
        (await CurrentAsync(key, cancellationToken)).LifetimeDays is { } days ? TimeSpan.FromDays(days) : null;
}

/// <summary>
/// Único motor de las plantillas: sirve a la vista previa, a la prueba y al correo real. Aquí solo se arma texto; el HTML se
/// escribe después y escapa todo, de modo que ni un dato ni la plantilla pueden meter etiquetas.
/// </summary>
public static partial class EmailTemplateEngine
{
    public const int SubjectLimit = 60;
    public const int PreviewLimit = 90;

    /// <summary>Marcas invisibles que rodean un dato para resaltarlo en la vista previa. Los datos nunca pueden traerlas.</summary>
    public const char Mark = '\uE000';
    public const char Missing = '\uE001';
    public const char EndMark = '\uE002';

    public static EmailMessage Compose(EmailTemplateDefinition definition, EmailTemplateContent content, TemplateMail mail, bool highlight = false)
    {
        var values = new Dictionary<string, string?>(mail.Values, StringComparer.Ordinal) { ["enlace"] = mail.ActionUrl };
        string Line(string text) => Whitespace().Replace(Fill(text, definition, values, highlight), " ").Trim();
        string Block(string text) => Fill(text.ReplaceLineEndings("\n"), definition, values, highlight).Trim();
        List<EmailDetail> details = [];
        foreach (var (variable, _, label) in EmailTemplates.Box)
        {
            // Las filas propias del correo (rol, motivo…) van después de los datos de la cuenta.
            if (variable == "vence") details.AddRange(mail.Details);
            if (content.Details.Contains(variable) && definition.Box.Contains(variable) && values.GetValueOrDefault(variable) is { Length: > 0 } value)
                details.Add(new(label, variable == "vence" ? $"{value} (hora de Ecuador)" : value));
        }
        return new EmailMessage(mail.To, Line(content.Subject), Line(content.Title), Paragraph().Split(Block(content.Body)))
        {
            Layout = EmailLayout.Template, FromName = Line(content.SenderName), ReplyTo = content.ReplyTo, Preheader = Line(content.Preview),
            ActionText = Line(content.Button), ActionUrl = mail.ActionUrl, Details = details, Note = mail.Note, Footnote = Block(content.Footer),
        };
    }

    /// <summary>Revisa una plantilla. Con algún problema de nivel «error» no se puede guardar ni probar.</summary>
    public static IReadOnlyList<TemplateIssue> Check(EmailTemplateDefinition definition, EmailTemplateContent content, IReadOnlyDictionary<string, string?> sample)
    {
        List<TemplateIssue> issues = [];
        void Fail(string field, string text) => issues.Add(new(TemplateIssue.Error, text, field));
        void Required(string field, string value, int max, string empty, string name)
        {
            if (string.IsNullOrWhiteSpace(value)) Fail(field, empty);
            else if (value.Length > max) Fail(field, $"{name} admite hasta {max} caracteres");
        }

        Required("senderName", content.SenderName, 80, "Escribe el nombre del remitente", "El nombre del remitente");
        if (Braces().IsMatch(content.SenderName) || content.SenderName.Any(char.IsControl)) Fail("senderName", "El nombre del remitente no admite datos variables");
        if (!EmailRules.IsWellFormed(content.ReplyTo)) Fail("replyTo", "«Responder a» necesita un correo válido");
        Required("subject", content.Subject, 200, "Escribe el asunto", "El asunto");
        if (content.Preview.Length > 250) Fail("preview", "El texto de vista previa admite hasta 250 caracteres");
        Required("title", content.Title, 200, "Escribe el título", "El título");
        Required("body", content.Body, 4000, "Escribe el mensaje", "El mensaje");
        Required("button", content.Button, 60, "El botón necesita un texto", "El texto del botón");
        if (content.Footer.Length > 600) Fail("footer", "El pie admite hasta 600 caracteres");
        if (definition.HasLifetime && content.LifetimeDays is not (3 or 7 or 14)) Fail("lifetimeDays", "El enlace puede vencer en 3, 7 o 14 días");

        var unknown = false;
        foreach (var (field, text) in new[] { ("subject", content.Subject), ("preview", content.Preview), ("title", content.Title), ("body", content.Body),
                     ("button", content.Button), ("footer", content.Footer) })
        {
            foreach (var name in Variable().Matches(text).Select(m => m.Groups[1].Value).Where(name => !definition.Variables.Contains(name)).Distinct())
            {
                unknown = true;
                Fail(field, $"Dato desconocido: {{{{{name}}}}}. Corrígelo o no se podrá guardar");
            }
            if (Braces().IsMatch(Variable().Replace(text, "")))
            {
                unknown = true;
                Fail(field, "Hay llaves {{ }} sin completar. Corrígelas o no se podrá guardar");
            }
        }

        var subject = Length(definition, content.Subject, sample);
        issues.Insert(0, subject <= SubjectLimit
            ? new(TemplateIssue.Ok, $"Asunto de {subject} caracteres: se ve completo en el celular")
            : new(TemplateIssue.Warning, $"Asunto de {subject} caracteres: en el celular se corta después de {SubjectLimit}", "subject"));
        var preview = Length(definition, content.Preview, sample);
        if (preview > PreviewLimit) issues.Add(new(TemplateIssue.Warning, $"Vista previa de {preview} caracteres: la bandeja muestra unos {PreviewLimit}", "preview"));
        if (!unknown) issues.Add(new(TemplateIssue.Ok, "Todos los datos variables existen"));
        if (!string.IsNullOrWhiteSpace(content.Button)) issues.Add(new(TemplateIssue.Ok, definition.Invites ? "El botón lleva al enlace de activación" : "El botón tiene texto"));
        issues.Add(Advice().IsMatch(content.Footer)
            ? new(TemplateIssue.Ok, "El pie explica qué hacer si no esperaba el correo")
            : new(TemplateIssue.Warning, "El pie no explica qué hacer si no esperaba el correo", "footer"));
        return issues;
    }

    /// <summary>Largo del texto con los datos de ejemplo puestos, que es como se verá.</summary>
    public static int Length(EmailTemplateDefinition definition, string text, IReadOnlyDictionary<string, string?> sample) =>
        Fill(text, definition, sample, false).Trim().Length;

    private static string Fill(string text, EmailTemplateDefinition definition, IReadOnlyDictionary<string, string?> values, bool highlight)
    {
        // Si se invitó solo con el correo no hay nombre: «Hola {{nombre}}, …» queda «Hola, …» y «{{nombre}}, tu cuenta…» queda «Tu cuenta…».
        var clean = Clean(text);
        if (string.IsNullOrWhiteSpace(values.GetValueOrDefault("nombre")))
        {
            clean = NameAtStart().Replace(clean, m => m.Groups[1].Value.ToUpperInvariant());
            clean = NameElsewhere().Replace(clean, "");
        }
        return Variable().Replace(clean, m =>
        {
            var name = m.Groups[1].Value;
            if (!definition.Variables.Contains(name)) return highlight ? $"{Missing}{m.Value}{EndMark}" : m.Value;
            var value = Clean((values.GetValueOrDefault(name) ?? "").ReplaceLineEndings(" "));
            return highlight && value.Length > 0 ? $"{Mark}{value}{EndMark}" : value;
        });
    }

    private static string Clean(string value) => new([.. value.Where(c => c is not (Mark or Missing or EndMark) && (c == '\n' || !char.IsControl(c)))]);

    [GeneratedRegex(@"\{\{\s*([^{}]*?)\s*\}\}")]
    private static partial Regex Variable();

    [GeneratedRegex(@"\{\{|\}\}")]
    private static partial Regex Braces();

    [GeneratedRegex(@"(?m)^\{\{\s*nombre\s*\}\},?[ ]*(.?)")]
    private static partial Regex NameAtStart();

    [GeneratedRegex(@",?[ ]*\{\{\s*nombre\s*\}\}(?=[!?.])|[ ]*\{\{\s*nombre\s*\}\}")]
    private static partial Regex NameElsewhere();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"\n[ ]*\n\s*")]
    private static partial Regex Paragraph();

    [GeneratedRegex("ign[oó]r|resp[oó]nd|cámbialo", RegexOptions.IgnoreCase)]
    private static partial Regex Advice();
}
