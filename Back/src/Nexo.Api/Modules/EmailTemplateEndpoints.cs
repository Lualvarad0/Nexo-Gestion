using Microsoft.EntityFrameworkCore;

using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Emails;
using Nexo.Application.Identity;
using Nexo.Application.Platform;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Persistence;
using Nexo.Infrastructure.Services;

namespace Nexo.Api.Modules;

/// <summary>«Correos y mensajes» del superadministrador: editar, previsualizar, probar y medir las plantillas de correo.</summary>
internal static class EmailTemplateEndpoints
{
    private const int MetricDays = 30;
    private static readonly string[] SampleNames = ["TecnoSur · Hernán", "Systecompu · Andrea"];

    internal sealed record PreviewInput(EmailTemplateContent Content, int Sample, bool Highlight);
    internal sealed record SaveInput(EmailTemplateContent Content, int Version);
    internal sealed record RestoreInput(int Version);
    internal sealed record TestInput(EmailTemplateContent Content, int Sample, string To);
    private sealed record Metrics(int Sent, int Delivered, int Opened, int? Clicked, int? Activated);

    public static void MapEmailTemplates(this RouteGroupBuilder platform)
    {
        var g = platform.MapGroup("/email-templates");
        g.MapGet("", List);
        g.MapGet("/{key}/versions", Versions);
        g.MapPost("/{key}/preview", (string key, PreviewInput input, TimeProvider clock, IAppLinks links, IPlatformSettings settings) =>
        {
            if (Read(key, input.Content) is not var (definition, content)) return NotFound();
            var mail = Sample(definition, content, input.Sample, "", clock.GetUtcNow(), links);
            var message = EmailTemplateEngine.Compose(definition, content, mail, input.Highlight);
            return Results.Ok(new
            {
                From = message.FromName, Subject = TemplateLayout.Inline(message.Subject), Preview = TemplateLayout.Inline(message.Preheader), Html = EmailTemplate.Html(message, platform: PlatformBrand.From(settings)),
                SubjectLength = EmailTemplateEngine.Length(definition, content.Subject, mail.Values),
                PreviewLength = EmailTemplateEngine.Length(definition, content.Preview, mail.Values),
                Issues = EmailTemplateEngine.Check(definition, content, mail.Values),
            });
        });
        g.MapPut("/{key}", Save);
        g.MapPost("/{key}/versions/{number:int}/restore", async (string key, int number, RestoreInput input, NexoSystem system, CancellationToken ct) =>
        {
            var old = await system.Db.EmailTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Key == key && t.Version == number, ct);
            return old is null ? NotFound() : await StoreAsync(system, EmailTemplates.Find(key)!, old.Content(), input.Version, number, ct);
        });
        g.MapPost("/{key}/test", Test);
    }

    /// <summary>Direcciones públicas que carga el correo. Responden igual exista o no el envío.</summary>
    public static void MapEmailTracking(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/correos").AllowAnonymous().ExcludeFromDescription();
        g.MapGet("/{id:guid}/abierto.gif", async (Guid id, HttpContext http, ISystemDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            await TrackAsync(db, id, d => d.Open(clock.GetUtcNow()), ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Bytes(Pixel, "image/gif");
        });
        g.MapPost("/{id:guid}/clic", async (Guid id, ISystemDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            await TrackAsync(db, id, d => d.Click(clock.GetUtcNow()), ct);
            return Results.NoContent();
        });
    }

    private static readonly byte[] Pixel = Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7");

    private static async Task TrackAsync(ISystemDbContext db, Guid id, Action<EmailDelivery> change, CancellationToken ct)
    {
        if (await ((NexoDbContext)db).EmailDeliveries.FirstOrDefaultAsync(d => d.Id == id, ct) is not { } delivery) return;
        change(delivery);
        await db.SaveChangesAsync(ct);
    }

    private static async Task<IResult> List(NexoSystem system, MailServer server, IWebHostEnvironment env, CancellationToken ct)
    {
        var db = system.Db;
        var versions = await db.EmailTemplates.AsNoTracking()
            .Where(t => t.Version == 1 || !db.EmailTemplates.Any(o => o.Key == t.Key && o.Version > t.Version)).ToListAsync(ct);
        var since = system.Clock.GetUtcNow().AddDays(-MetricDays);
        var metrics = await db.EmailDeliveries.AsNoTracking().Where(d => d.SentAt >= since).GroupBy(d => d.Key).Select(g => new
        {
            g.Key, Sent = g.Count(), Delivered = g.Count(d => d.DeliveredAt != null), Opened = g.Count(d => d.OpenedAt != null), Clicked = g.Count(d => d.ClickedAt != null),
        }).ToDictionaryAsync(g => g.Key, ct);
        // Un recordatorio y la invitación original pueden llevar a la misma activación: cuenta en ambos, una vez por invitación.
        var activated = await (from d in db.EmailDeliveries
                               join i in db.Invitations.IgnoreQueryFilters() on d.InvitationId equals i.Id
                               where d.SentAt >= since && i.Status == InvitationStatus.Accepted
                               group d.InvitationId by d.Key into g
                               select new { g.Key, Count = g.Distinct().Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        var o = server.Current;
        var test = o.Mode == EmailMode.Log || HealthRules.TestMail(true, o.Host);
        var me = system.User.UserId is { } id ? await db.Users.Where(u => u.Id == id).Select(u => u.Email).FirstOrDefaultAsync(ct) : null;
        return Results.Ok(new
        {
            Server = new
            {
                Production = env.IsProduction(), Test = test, Mode = o.Mode.ToString(), o.Host, o.Port, o.Security, o.FromAddress, o.FromName,
                Authenticated = !string.IsNullOrWhiteSpace(o.UserName), MyEmail = me,
            },
            MetricDays, Samples = SampleNames,
            Templates = EmailTemplates.All.Select(t =>
            {
                var current = versions.Where(v => v.Key == t.Key).MaxBy(v => v.Version)!;
                var m = metrics.GetValueOrDefault(t.Key);
                return new
                {
                    t.Key, t.Group, t.Name, t.When, t.InUse, t.Invites, t.HasLifetime, t.HasExpiryNotice, t.Variables,
                    Box = EmailTemplates.Box.Where(b => t.Box.Contains(b.Variable)).Select(b => new { Key = b.Variable, Label = b.Option }),
                    Edited = Changes(versions.First(v => v.Key == t.Key && v.Version == 1).Content(), current.Content()).Count > 0,
                    Current = View(current),
                    Metrics = new Metrics(m?.Sent ?? 0, m?.Delivered ?? 0, m?.Opened ?? 0, t.Clicks ? m?.Clicked ?? 0 : null,
                        t.Invites ? activated.GetValueOrDefault(t.Key) : null),
                };
            }),
        });
    }

    private static object View(EmailTemplateVersion v) => new { v.Version, v.AuthorName, v.CreatedAt, v.Summary, Content = v.Content() };

    private static async Task<IResult> Versions(string key, NexoSystem system, CancellationToken ct) =>
        Results.Ok((await system.Db.EmailTemplates.AsNoTracking().Where(t => t.Key == key).OrderByDescending(t => t.Version).ToListAsync(ct)).Select(View));

    private static async Task<IResult> Save(string key, SaveInput input, NexoSystem system, IAppLinks links, CancellationToken ct)
    {
        if (Read(key, input.Content) is not var (definition, content)) return NotFound();
        return Problem(definition, content, system.Clock, links) ?? await StoreAsync(system, definition, content, input.Version, null, ct);
    }

    private static async Task<IResult> StoreAsync(NexoSystem system, EmailTemplateDefinition definition, EmailTemplateContent content, int basedOn, int? restored, CancellationToken ct)
    {
        var db = system.Db;
        var current = await db.EmailTemplates.AsNoTracking().Where(t => t.Key == definition.Key).OrderByDescending(t => t.Version).FirstAsync(ct);
        if (current.Version != basedOn) return Stale(current);
        var changes = Changes(current.Content(), content);
        if (changes.Count == 0) return Results.Ok(View(current));

        var now = system.Clock.GetUtcNow();
        var summary = restored is null ? "Cambió: " + string.Join(", ", changes.Select(c => c.Field)) : restored == 1 ? "Volvió al texto original" : $"Restauró la versión {restored}";
        var version = EmailTemplateVersion.Create(definition.Key, current.Version + 1, content, summary, system.User.UserId, system.User.Name, now);
        db.EmailTemplates.Add(version);
        Audit(system, definition, restored is null ? "email_template.saved" : "email_template.restored", $"{summary}. Quedó como versión {version.Version} de «{definition.Name}».", changes);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            return Stale(null);
        }
        return Results.Ok(View(version));
    }

    private static async Task<IResult> Test(string key, TestInput input, NexoSystem system, IAppLinks links, IEmailSender sender, CancellationToken ct)
    {
        if (Read(key, input.Content) is not var (definition, content)) return NotFound();
        if (Problem(definition, content, system.Clock, links) is { } problem) return problem;
        var to = EmailRules.Normalize(input.To);
        if (!EmailRules.IsWellFormed(to)) return Error.Validation("email_template.to", "Escribe un correo válido para la prueba.").ToProblem();
        var message = EmailTemplateEngine.Compose(definition, content, Sample(definition, content, input.Sample, to, system.Clock.GetUtcNow(), links));
        try
        {
            await sender.SendAsync(message with { Subject = "[Prueba] " + message.Subject, PropagateFailure = true }, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Error.Conflict("email_template.server", "El servidor de correo no aceptó la prueba. Revisa «Remitente y servidor».").ToProblem();
        }
        Audit(system, definition, "email_template.tested", $"Envió a {to} una prueba de «{definition.Name}».", []);
        await system.Db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static void Audit(NexoSystem system, EmailTemplateDefinition definition, string action, string text, IReadOnlyList<AuditChange> changes) =>
        system.Db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, AuditCategory.Administrative, null, system.Clock.GetUtcNow(), system.User.UserId, system.User.Name,
            action, text, "EmailTemplate", definition.Key, detail: new AuditDetail { Object = definition.Name, Changes = changes }));

    private static IResult NotFound() => Error.NotFound("email_template.not_found", "No encontramos esa plantilla.").ToProblem();

    private static IResult Stale(EmailTemplateVersion? current) => Error.Conflict("email_template.stale",
        (current is null ? "Otra persona guardó esta plantilla" : $"{current.AuthorName} guardó la versión {current.Version}") + " mientras editabas. Copia tus cambios y vuelve a cargarla.").ToProblem();

    private static IResult? Problem(EmailTemplateDefinition definition, EmailTemplateContent content, TimeProvider clock, IAppLinks links)
    {
        var errors = EmailTemplateEngine.Check(definition, content, Sample(definition, content, 0, "", clock.GetUtcNow(), links).Values)
            .Where(i => i.Level == TemplateIssue.Error).ToList();
        return errors.Count == 0 ? null : (Error.Validation("email_template.invalid", errors[0].Text) with
        {
            Details = errors.GroupBy(e => e.Field!).ToDictionary(g => g.Key, g => g.Select(e => e.Text).ToArray()),
        }).ToProblem();
    }

    /// <summary>Quita espacios de los extremos y descarta las opciones que esa plantilla no usa.</summary>
    private static (EmailTemplateDefinition Definition, EmailTemplateContent Content)? Read(string key, EmailTemplateContent? c)
    {
        if (EmailTemplates.Find(key) is not { } t || c is null) return null;
        static string Trim(string? value) => (value ?? "").ReplaceLineEndings("\n").Trim();
        return (t, new(Trim(c.SenderName), Trim(c.ReplyTo), Trim(c.Subject), Trim(c.Preview), Trim(c.Title), Trim(c.Body), Trim(c.Button),
            [.. t.Box.Where(b => c.Details?.Contains(b) == true)], t.HasLifetime ? c.LifetimeDays : null, t.HasLifetime && c.RemindAfterThreeDays,
            t.HasLifetime && c.RemindBeforeExpiry, t.HasExpiryNotice && c.NotifyExpiry, Trim(c.Footer)));
    }

    private static List<AuditChange> Changes(EmailTemplateContent a, EmailTemplateContent b)
    {
        static string Cut(string value) => value.Length <= 300 ? value : value[..299] + "…";
        static string Yes(bool value) => value ? "Sí" : "No";
        static string Box(EmailTemplateContent c) => string.Join(", ", EmailTemplates.Box.Where(x => c.Details.Contains(x.Variable)).Select(x => x.Option));
        static string Days(EmailTemplateContent c) => c.LifetimeDays is { } days ? $"{days} días" : "";
        return [.. new (string Field, string Before, string After)[]
        {
            ("Remitente", a.SenderName, b.SenderName), ("Responder a", a.ReplyTo, b.ReplyTo), ("Asunto", a.Subject, b.Subject), ("Vista previa", a.Preview, b.Preview),
            ("Título", a.Title, b.Title), ("Mensaje", a.Body, b.Body), ("Botón", a.Button, b.Button), ("Vencimiento", Days(a), Days(b)), ("Cuadro de datos", Box(a), Box(b)),
            ("Recordatorio a los 3 días", Yes(a.RemindAfterThreeDays), Yes(b.RemindAfterThreeDays)),
            ("Recordatorio antes de vencer", Yes(a.RemindBeforeExpiry), Yes(b.RemindBeforeExpiry)), ("Aviso al vencer", Yes(a.NotifyExpiry), Yes(b.NotifyExpiry)),
            ("Pie", a.Footer, b.Footer),
        }.Where(f => f.Before != f.After).Select(f => new AuditChange(f.Field, Cut(f.Before), Cut(f.After)))];
    }

    /// <summary>Datos inventados para la vista previa y la prueba. El enlace no corresponde a ninguna invitación.</summary>
    private static TemplateMail Sample(EmailTemplateDefinition t, EmailTemplateContent content, int sample, string to, DateTimeOffset now, IAppLinks links)
    {
        var andrea = sample == 1;
        var member = t.Key == EmailTemplates.Member;
        var expires = now + (t.Key == EmailTemplates.Password ? TimeSpan.FromHours(1) : t.Key == EmailTemplates.AlertEmail ? TimeSpan.FromHours(48)
            : TimeSpan.FromDays(content.LifetimeDays ?? 7));
        var reason = t.Key == EmailTemplates.Suspended ? "Factura pendiente de pago" : "Revisar la configuración de recibos";
        IReadOnlyList<EmailDetail> details = t.Key switch
        {
            EmailTemplates.Member => [new("Rol", andrea ? "Ventas" : "Técnico"), new("Sucursal", "Matriz")],
            EmailTemplates.Support => [new("Motivo", reason), new("Duración", "30 min"), new("Acceso", "Soporte, solo lectura"), new("Ticket", "—")],
            EmailTemplates.SupportEnded => [new("Motivo", reason), new("Duración", "27 min"), new("Cierre", "Lo cerró soporte"), new("Ticket", "—")],
            EmailTemplates.Suspended => [new("Motivo", reason)],
            EmailTemplates.PlanPrice => [new("Precio actual", "$39 al mes o $390 al año, más IVA"), new("Precio nuevo", "$45 al mes o $450 al año, más IVA"),
                new("Rige desde", PlanLabels.Date(DateOnly.FromDateTime(now.AddDays(Plan.PriceNoticeDays).DateTime)))],
            EmailTemplates.PlanChanged => [new("Condiciones", $"Cortesía hasta el {PlanLabels.Date(DateOnly.FromDateTime(now.AddMonths(3).DateTime))}")],
            EmailTemplates.Digest => [new("Fecha", $"{now.ToOffset(TimeSpan.FromHours(-5)):dd/MM/yyyy}"), new("Pendientes de la empresa", "2 pendientes · 1 vencido"),
                new("OS-001024", "Laptop sin encender · venció ayer"), new("OS-001031", "Cambio de pantalla · vence hoy")],
            _ => [],
        };
        return new(t.Key, to, new Dictionary<string, string?>
        {
            ["nombre"] = andrea ? "Andrea" : "Hernán", ["empresa"] = andrea ? "Systecompu" : "TecnoSur",
            ["correo"] = andrea ? "gerencia@systecompu.ec" : "hmendoza@tecnosur.ec", ["rol"] = member ? details[0].Value : andrea ? "Propietaria" : "Propietario",
            ["plan"] = andrea ? "Básico · 4 usuarios" : "Profesional · 12 usuarios", ["vence"] = InvitationEmail.When(expires),
            ["invita"] = member ? (andrea ? "Andrea Salazar" : "Hernán Mendoza") : InvitationEmail.Developer, ["acceso"] = "solo lectura", ["motivo"] = reason,
            ["fecha"] = $"{now.ToOffset(TimeSpan.FromHours(-5)):dd/MM/yyyy}", ["pendientes"] = "2 pendientes", ["vencidos"] = "1 vencido",
            ["enlace"] = links.Invitation("enlace-de-prueba"),
        }, links.Invitation("enlace-de-prueba")) { Details = details };
    }
}

/// <summary>Lo que comparten las acciones del superadministrador sobre datos de la plataforma.</summary>
internal sealed class NexoSystem(ISystemDbContext db, ICurrentUser user, TimeProvider clock, IAppLinks links)
{
    public IAppLinks Links => links;
    public NexoDbContext Db { get; } = (NexoDbContext)db;
    public ICurrentUser User => user;
    public TimeProvider Clock => clock;
}
