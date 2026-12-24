using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Support;
using Nexo.Domain.Common;
using Nexo.Domain.Support;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

public static class SupportEndpoints
{
    public static void MapTicketSupport(this WebApplication app)
    {
        var inbox = app.MapGroup("/api/soporte").WithTags("Soporte").RequireAuthorization(NexoPolicies.CompanyMember);
        MapInbox(inbox, false);
        inbox.MapPost("/tickets", async (HttpRequest request, TicketService tickets, SupportEvents events, CancellationToken ct) =>
        {
            var upload = await Upload.ReadAsync(request, ct);
            if (upload.IsFailure) return upload.ToHttp();
            var form = upload.Value.Form;
            if (!Enum.TryParse<TipoTicket>(form["tipo"], out var type) ||
                !Enum.TryParse<PrioridadTicket>(form["prioridad"], out var priority))
                return Invalid("Selecciona el tipo y la prioridad.");
            var result = await tickets.Create(new NuevoTicket(type, form["modulo"].ToString(), priority,
                form["asunto"].ToString(), form["contenido"].ToString(),
                form.TryGetValue("datosTecnicos", out var technical) ? technical.ToString() : null, upload.Value.Files), ct);
            if (result.IsSuccess) await events.Publish(result.Value, "MensajeNuevo", false);
            return result.ToHttp();
        }).DisableAntiforgery();
        inbox.MapPost("/tickets/{id:guid}/confirmar", (Guid id, TicketService tickets, SupportEvents events, CancellationToken ct) =>
            State(id, "confirmar", null, null, tickets, events, ct));
        inbox.MapPost("/tickets/{id:guid}/reabrir", (Guid id, Reopen body, TicketService tickets, SupportEvents events, CancellationToken ct) =>
            State(id, "reabrir", body.Contenido, null, tickets, events, ct));
        inbox.MapPost("/tickets/{id:guid}/calificar", (Guid id, CalificarTicket body, TicketService tickets, SupportEvents events, CancellationToken ct) =>
            State(id, "calificar", null, body, tickets, events, ct));

        var admin = app.MapGroup("/api/admin/soporte").WithTags("Administración de soporte").RequireAuthorization(NexoPolicies.PlatformAdmin);
        MapInbox(admin, true);
        admin.MapGet("/tablero", SupportBoard.Read);
        admin.MapGet("/opciones", async (TicketService tickets, ITenantContext tenant, CancellationToken ct) =>
            tenant.CompanyId is not null ? Results.Forbid() :
                Results.Ok(new { empresas = await tickets.Companies(ct), agentes = await tickets.Agents(ct) }));
        admin.MapPatch("/tickets/{id:guid}", async (Guid id, CambiosTicket body, TicketService tickets, SupportEvents events, CancellationToken ct) =>
        {
            var result = await tickets.Patch(id, body, ct);
            if (result.IsSuccess) await events.Publish(result.Value, "EstadoCambiado", true);
            return result.ToHttp();
        });
        app.MapHub<SupportHub>("/hubs/soporte", options => options.CloseOnAuthenticationExpiration = true);
    }

    private static async Task<IResult> State(Guid id, string action, string? message, CalificarTicket? rating,
        TicketService tickets, SupportEvents events, CancellationToken ct)
    {
        var result = await tickets.UserState(id, action, message, rating, ct);
        if (result.IsSuccess) await events.Publish(result.Value, "EstadoCambiado", false);
        return result.ToHttp();
    }

    private static void MapInbox(RouteGroupBuilder group, bool admin)
    {
        group.MapGet("/resumen", async (bool? empresa, TicketService tickets, CancellationToken ct) =>
            (await tickets.Summary(admin, empresa ?? false, ct)).ToHttp());
        group.MapGet("/tickets", async ([AsParameters] FiltroTickets filter, TicketService tickets, CancellationToken ct) =>
            (await tickets.List(admin, filter, ct)).ToHttp());
        group.MapGet("/tickets/{id:guid}", async (Guid id, TicketService tickets, CancellationToken ct) =>
            (await tickets.Detail(id, admin, ct)).ToHttp());
        group.MapGet("/tickets/{id:guid}/mensajes", async (Guid id, string? antesDe, TicketService tickets, CancellationToken ct) =>
            (await tickets.Thread(id, admin, antesDe, ct)).ToHttp());
        group.MapPost("/tickets/{id:guid}/leido", async (Guid id, TicketService tickets, SupportEvents events, CancellationToken ct) =>
        {
            var result = await tickets.Read(id, admin, ct);
            if (result.IsSuccess) await events.Read(result.Value);
            return result.ToHttp();
        });
        group.MapPost("/tickets/{id:guid}/mensajes", async (
            Guid id, HttpRequest request, TicketService tickets, SupportEvents events, CancellationToken ct) =>
        {
            var upload = await Upload.ReadAsync(request, ct);
            if (upload.IsFailure) return upload.ToHttp();
            var form = upload.Value.Form;
            var note = bool.TryParse(form["esNotaInterna"], out var internalNote) && internalNote;
            var result = await tickets.Send(id, admin, note, form["contenido"].ToString(), upload.Value.Files, ct);
            if (result.IsSuccess) await events.Publish(result.Value, "MensajeNuevo", admin, note);
            return result.ToHttp();
        }).DisableAntiforgery();
        group.MapGet("/tickets/{id:guid}/adjuntos/{fileId:guid}", async (
            Guid id, Guid fileId, HttpContext http, TicketService tickets, CancellationToken ct) =>
        {
            var result = await tickets.Attachment(id, fileId, admin, ct);
            if (result.IsFailure) return result.ToHttp();
            http.Response.Headers.CacheControl = "private, no-store";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(result.Value.Bytes, result.Value.Mime, result.Value.Nombre);
        });
    }

    private static IResult Invalid(string detail) => ErrorResult(detail).ToHttp();
    private static Result<Done> ErrorResult(string detail) => Error.Validation("ticket.form", detail);
    private sealed record Reopen(string Contenido);

    private sealed record Upload(IFormCollection Form, IReadOnlyList<ArchivoTicket> Files)
    {
        private const int FileLimit = 5 * 1024 * 1024;

        public static async Task<Result<Upload>> ReadAsync(HttpRequest request, CancellationToken ct)
        {
            if (!request.HasFormContentType)
                return Error.Validation("ticket.form", "Envía el reporte como formulario.");
            IFormCollection form;
            try { form = await request.ReadFormAsync(ct); }
            catch (InvalidDataException) { return Error.Validation("ticket.form", "El formulario supera el límite permitido."); }
            if (form.Files.Count > 5)
                return Error.Validation("ticket.attachments", "Puedes adjuntar hasta cinco archivos por mensaje.");
            var files = new List<ArchivoTicket>();
            foreach (var file in form.Files)
            {
                if (file.Length is <= 0 or > FileLimit)
                    return Error.Validation("ticket.attachments", "Cada adjunto debe pesar hasta 5 MB.");
                using var buffer = new MemoryStream((int)file.Length);
                await file.CopyToAsync(buffer, ct);
                var bytes = buffer.ToArray();
                var type = Detect(bytes);
                if (type is null || !string.Equals(type, file.ContentType, StringComparison.OrdinalIgnoreCase))
                    return Error.Validation("ticket.attachments", "Solo se aceptan imágenes PNG, JPG, GIF, WebP y PDF válidos.");
                var original = Path.GetFileName(file.FileName.Replace('\\', '/'));
                var name = new string(original.Where(c => !char.IsControl(c)).Take(180).ToArray());
                files.Add(new ArchivoTicket(name.Length == 0 ? "adjunto" : name, type, bytes));
            }
            return new Upload(form, files);
        }

        private static string? Detect(ReadOnlySpan<byte> bytes)
        {
            if (bytes.StartsWith("%PDF-"u8)) return "application/pdf";
            if (bytes.StartsWith(new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a })) return "image/png";
            if (bytes.StartsWith(new byte[] { 0xff, 0xd8, 0xff })) return "image/jpeg";
            if (bytes.StartsWith("GIF87a"u8) || bytes.StartsWith("GIF89a"u8)) return "image/gif";
            return bytes.Length >= 12 && bytes.StartsWith("RIFF"u8) && bytes[8..].StartsWith("WEBP"u8)
                ? "image/webp" : null;
        }
    }
}

[Authorize]
public sealed class SupportHub(TicketService tickets, ICurrentUser user, ITenantContext tenant) : Hub
{
    private static int activeConnections;
    internal static int ActiveConnections => Volatile.Read(ref activeConnections);
    private bool Admin => user.IsPlatformAdmin && tenant.CompanyId is null && !user.IsSupportSession;
    internal const string AdminInbox = "support:admin";
    internal static string PendingInbox(Guid company) => $"pending:{company}";
    internal static string UserInbox(Guid company, Guid userId) => $"support:user:{company}:{userId}";
    internal static string Room(Guid id, bool admin) => $"support:ticket:{id}:{admin}";

    public override async Task OnConnectedAsync()
    {
        if (Admin) await Groups.AddToGroupAsync(Context.ConnectionId, AdminInbox);
        else if (!user.IsSupportSession && tenant.CompanyId is { } company && user.UserId is { } id)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, UserInbox(company, id));
            await Groups.AddToGroupAsync(Context.ConnectionId, PendingInbox(company));
        }
        else Context.Abort();
        Interlocked.Increment(ref activeConnections);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        Interlocked.Decrement(ref activeConnections);
        await base.OnDisconnectedAsync(exception);
    }

    public async Task Abrir(Guid id)
    {
        var target = await tickets.GetDestination(id, Admin, Context.ConnectionAborted);
        if (target.IsFailure) throw new HubException("No tienes acceso al ticket.");
        await Groups.AddToGroupAsync(Context.ConnectionId, Room(id, Admin));
    }

    public Task Salir(Guid id) => Groups.RemoveFromGroupAsync(Context.ConnectionId, Room(id, Admin));

    public async Task Escribiendo(Guid id)
    {
        var target = await tickets.GetDestination(id, Admin, Context.ConnectionAborted);
        if (target.IsSuccess && (Admin || target.Value.UsuarioId == user.UserId))
            await Clients.Group(Room(id, !Admin)).SendAsync("Escribiendo", id, Context.ConnectionAborted);
    }
}

public sealed class SupportEvents(IHubContext<SupportHub> hub, Nexo.Api.Identity.ProfileAlertEmail email)
{
    public Task Read(DestinoTicket target) => hub.Clients.Groups(
        SupportHub.Room(target.Id, true), SupportHub.Room(target.Id, false)).SendAsync("Leido", target.Id);

    public async Task Publish(DestinoTicket target, string name, bool admin, bool internalNote = false)
    {
        var rooms = internalNote
            ? new[] { SupportHub.Room(target.Id, true), SupportHub.AdminInbox }
            : new[] { SupportHub.Room(target.Id, true), SupportHub.Room(target.Id, false), SupportHub.AdminInbox,
                SupportHub.UserInbox(target.EmpresaId, target.UsuarioId) };
        await hub.Clients.Groups(rooms).SendAsync(name, target.Id);
        if (admin && !internalNote && name == "EstadoCambiado")
            await email.Send(target.EmpresaId,target.UsuarioId,"support","Tu ticket se actualizó",
                "Cambió el estado, la prioridad o el responsable. Consulta el detalle en Nexo Gestión.",$"/app/soporte/{target.Id}");
        if (admin && !internalNote && name == "MensajeNuevo")
            await email.Send(target.EmpresaId, target.UsuarioId, "support", "Soporte respondió tu ticket",
                "Tienes una respuesta nueva. Abre el ticket en Nexo Gestión para leerla.", $"/app/soporte/{target.Id}");
    }
}

