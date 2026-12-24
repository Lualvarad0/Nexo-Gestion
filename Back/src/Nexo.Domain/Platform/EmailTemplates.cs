using Nexo.Domain.Common;

namespace Nexo.Domain.Platform;

/// <summary>Lo que se puede editar de una plantilla de correo.</summary>
public sealed record EmailTemplateContent(string SenderName, string ReplyTo, string Subject, string Preview, string Title, string Body, string Button,
    IReadOnlyList<string> Details, int? LifetimeDays, bool RemindAfterThreeDays, bool RemindBeforeExpiry, bool NotifyExpiry, string Footer);

/// <summary>
/// Una versión guardada de una plantilla. Nunca se modifica: guardar o restaurar agrega otra, y la de número más alto es la que se envía.
/// La versión 1 es el texto original de Nexo Gestión.
/// </summary>
public sealed class EmailTemplateVersion : Entity
{
    private EmailTemplateVersion() { }

    public string Key { get; private set; } = "";
    public int Version { get; private set; }
    public string SenderName { get; private set; } = "";
    public string ReplyTo { get; private set; } = "";
    public string Subject { get; private set; } = "";
    public string Preview { get; private set; } = "";
    public string Title { get; private set; } = "";
    public string Body { get; private set; } = "";
    public string Button { get; private set; } = "";
    public string[] Details { get; private set; } = [];
    public int? LifetimeDays { get; private set; }
    public bool RemindAfterThreeDays { get; private set; }
    public bool RemindBeforeExpiry { get; private set; }
    public bool NotifyExpiry { get; private set; }
    public string Footer { get; private set; } = "";
    public string AuthorName { get; private set; } = "";
    public Guid? AuthorId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    /// <summary>Qué cambió respecto de la anterior: «Asunto, Mensaje».</summary>
    public string Summary { get; private set; } = "";

    public static EmailTemplateVersion Create(string key, int version, EmailTemplateContent content, string summary, Guid? author, string authorName, DateTimeOffset now) => new()
    {
        Key = key, Version = version, SenderName = content.SenderName, ReplyTo = content.ReplyTo, Subject = content.Subject, Preview = content.Preview,
        Title = content.Title, Body = content.Body, Button = content.Button, Details = [.. content.Details], LifetimeDays = content.LifetimeDays,
        RemindAfterThreeDays = content.RemindAfterThreeDays, RemindBeforeExpiry = content.RemindBeforeExpiry, NotifyExpiry = content.NotifyExpiry,
        Footer = content.Footer, Summary = summary, AuthorId = author, AuthorName = authorName, CreatedAt = now,
    };

    public EmailTemplateContent Content() => new(SenderName, ReplyTo, Subject, Preview, Title, Body, Button, Details, LifetimeDays,
        RemindAfterThreeDays, RemindBeforeExpiry, NotifyExpiry, Footer);
}

/// <summary>
/// Un correo de plantilla enviado, para medir su recorrido. No guarda a quién se envió ni el enlace. Las pruebas no se registran.
/// </summary>
public sealed class EmailDelivery : Entity
{
    private EmailDelivery() { }

    public string Key { get; private set; } = "";
    public int Version { get; private set; }
    public Guid? InvitationId { get; private set; }
    public DateTimeOffset SentAt { get; private set; }
    /// <summary>El servidor de correo lo aceptó. No garantiza que haya llegado a la bandeja.</summary>
    public DateTimeOffset? DeliveredAt { get; private set; }
    public DateTimeOffset? OpenedAt { get; private set; }
    public DateTimeOffset? ClickedAt { get; private set; }

    public static EmailDelivery Start(EmailTemplateVersion template, Guid? invitation, DateTimeOffset now) =>
        new() { Key = template.Key, Version = template.Version, InvitationId = invitation, SentAt = now };

    public void Deliver(DateTimeOffset now) => DeliveredAt ??= now;
    public void Open(DateTimeOffset now) => OpenedAt ??= now;

    /// <summary>Quien usó el botón también abrió el correo, aunque su programa no cargue imágenes.</summary>
    public void Click(DateTimeOffset now)
    {
        ClickedAt ??= now;
        Open(now);
    }
}
