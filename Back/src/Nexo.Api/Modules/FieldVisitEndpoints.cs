using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Nexo.Api.Common;
using Nexo.Api.Identity;
using Nexo.Application.Common;
using Nexo.Application.Service;
using Nexo.Application.Visits;
using Nexo.Domain.Common;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

public static class FieldVisitEndpoints
{
    private static Task Assigned(ProfileAlertEmail email, Guid company, Guid technician, Guid visit, DateOnly date, TimeOnly hour) =>
        email.Send(company, technician, "visit", "Te asignaron una visita",
            $"Consulta en Nexo la visita del {date:dd/MM/yyyy} a las {hour:HH:mm}.", $"/app/visitas?fecha={date:yyyy-MM-dd}&visita={visit}");

    private static async Task<IResult> ScheduleOnSite(OnSiteRequest body, FieldVisits service, ITenantContext tenant,
        ProfileAlertEmail email, CancellationToken ct)
    {
        var result = await service.ScheduleOnSite(body, ct);
        if (result.IsSuccess && tenant.CompanyId is { } company)
            await Assigned(email, company, body.TecnicoId, result.Value.VisitaId, body.Fecha, body.Hora);
        return result.ToHttp();
    }

    public static void MapFieldVisits(this WebApplication app)
    {
        app.MapPost("/api/servicio/ordenes/en-sitio", ScheduleOnSite).RequireAuthorization(NexoPolicies.CompanyMember);
        app.MapGet("/api/clientes/{id:guid}/direcciones", async (Guid id, FieldVisits service, CancellationToken ct) =>
            (await service.Addresses(id, ct)).ToHttp()).RequireAuthorization(NexoPolicies.CompanyMember);
        app.MapPost("/api/clientes/{id:guid}/direcciones", async (Guid id, SiteAddressInput body, FieldVisits service, CancellationToken ct) =>
            (await service.AddAddress(id, body, ct)).ToHttp()).RequireAuthorization(NexoPolicies.CompanyMember);
        VisitDeparture.Map(app);
        var group = app.MapGroup("/api/visitas").WithTags("Visitas en sitio").RequireAuthorization(NexoPolicies.CompanyMember);
        group.MapGet("", async (DateOnly? desde, DateOnly? hasta, Guid? tecnicoId, FieldVisits service, CancellationToken ct) =>
            (await service.List(desde, hasta, tecnicoId, ct)).ToHttp());
        group.MapGet("/disponibilidad", async (Guid tecnicoId, DateOnly fecha, int duracionMin, FieldVisits service, CancellationToken ct) =>
            (await service.Availability(tecnicoId, fecha, duracionMin, ct)).ToHttp());
        app.MapGet("/api/servicio/en-sitio/tipos", async (FieldVisits service, CancellationToken ct) =>
            (await service.OnSiteTypes(ct)).ToHttp()).RequireAuthorization(NexoPolicies.CompanyMember);
        app.MapPut("/api/servicio/en-sitio/tipos", async (OnSiteType[] tipos, FieldVisits service, CancellationToken ct) =>
            (await service.SetOnSiteTypes(tipos, ct)).ToHttp()).RequireAuthorization(NexoPolicies.CompanyMember);
        app.MapGet("/api/servicio/en-sitio/materiales", async (string? q, Guid? tecnicoId, FieldVisits service, CancellationToken ct) =>
            (await service.MaterialOptions(q, tecnicoId, ct)).ToHttp()).RequireAuthorization(NexoPolicies.CompanyMember);
        app.MapPost("/api/servicio/en-sitio", ScheduleOnSite).RequireAuthorization(NexoPolicies.CompanyMember);
        group.MapGet("/resumen-semana", async (DateOnly? inicio, Guid? tecnicoId, FieldVisits service, CancellationToken ct) =>
            (await service.Week(inicio, tecnicoId, ct)).ToHttp());
        group.MapGet("/proximas", async (DateOnly? despues, Guid? tecnicoId, int? limite, FieldVisits service, CancellationToken ct) =>
            (await service.Upcoming(despues, tecnicoId, limite ?? 4, ct)).ToHttp());
        group.MapPut("/configuracion", async (Dictionary<string, Nexo.Domain.Visits.VisitChecklist> types,
            FieldVisits service, bool? reprogramar, bool? finalizar, bool? recordar, CancellationToken ct) =>
            (await service.Configure(types, ct, reprogramar.HasValue && finalizar.HasValue && recordar.HasValue
                ? new VisitNotifications(reprogramar.Value, finalizar.Value, recordar.Value) : null)).ToHttp());
        group.MapGet("/configuracion", async (FieldVisits service, CancellationToken ct) => (await service.Options(ct)).ToHttp());
        group.MapGet("/{id:guid}", async (Guid id, FieldVisits service, CancellationToken ct) => (await service.Get(id, ct)).ToHttp());
        group.MapPost("", async (FieldVisitSchedule body, FieldVisits service, ITenantContext tenant, ProfileAlertEmail email, CancellationToken ct) =>
        {
            var result = await service.Schedule(null, body, ct);
            if (result.IsSuccess && tenant.CompanyId is { } company)
                await Assigned(email, company, body.TecnicoId, result.Value.Id, body.Fecha, body.Hora);
            return result.ToHttp();
        });
        group.MapPut("/{id:guid}", async (Guid id, FieldVisitSchedule body, FieldVisits service, CancellationToken ct) =>
            (await service.Schedule(id, body, ct)).ToHttp());
        group.MapPost("/{id:guid}/salir", async (Guid id, FieldVisitVersion body, FieldVisits service, VisitMessenger messenger, CancellationToken ct) =>
            await messenger.After(await service.Move(id, body.RowVersion, "salir", null, null, ct), "EnCamino", ct));
        group.MapPost("/{id:guid}/llegar", async (Guid id, FieldVisitVersion body, FieldVisits service, CancellationToken ct) =>
            (await service.Move(id, body.RowVersion, "llegar", null, body, ct)).ToHttp());
        group.MapPost("/{id:guid}/reprogramar", async (Guid id, FieldVisitChange body, FieldVisits service, VisitMessenger messenger, CancellationToken ct) =>
            await messenger.After(await service.Move(id, body.RowVersion, "reprogramar", body, null, ct),
                body.AvisarCliente ? "VisitaReprogramada" : null, ct));
        group.MapPost("/{id:guid}/cancelar", async (Guid id, FieldVisitChange body, FieldVisits service, CancellationToken ct) =>
            (await service.Move(id, body.RowVersion, "cancelar", body, null, ct)).ToHttp());
        group.MapGet("/{id:guid}/enlace", async (Guid id, FieldVisits service, HttpResponse response,
            Microsoft.AspNetCore.DataProtection.IDataProtectionProvider protection, IConfiguration config, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "private, no-store";
            var result = await service.Get(id, ct);
            if (result.IsFailure) return result.Error!.ToProblem();
            if (!result.Value.TieneInforme) return Results.NotFound();
            return Results.Ok(new { url = VisitDeparture.Link(protection, config, id) });
        });
        group.MapGet("/{id:guid}/informe", async (Guid id, HttpContext http, Microsoft.AspNetCore.DataProtection.IDataProtectionProvider protection, IConfiguration config, FieldVisits service, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "private, no-store";
            var result = await service.Document(id, ct);
            return result.IsSuccess ? Results.File(FieldVisitPdf.Build(result.Value, VisitDeparture.Link(protection, config, id)), "application/pdf") : result.Error!.ToProblem();
        });
        group.MapGet("/{id:guid}/archivos/{archivo:guid}", async (Guid id, Guid archivo, HttpContext http, FieldVisits service, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "private, no-store";
            var result = await service.File(id, archivo, ct);
            return result.IsSuccess ? Results.File(result.Value.Content!, result.Value.Mime!) : result.Error!.ToProblem();
        });
        group.MapPost("/{id:guid}/finalizar", Finish).DisableAntiforgery().WithMetadata(new RequestSizeLimitAttribute(84 * 1024 * 1024));
    }

    private static async Task<IResult> Finish(Guid id, HttpRequest request, FieldVisits service, IIntakeImages processor, VisitMessenger messenger, CancellationToken ct)
    {
        if (!request.HasFormContentType) return Error.Validation("visit.form", "Envía el informe como formulario multipart.").ToProblem();
        IFormCollection form;
        try { form = await request.ReadFormAsync(ct); }
        catch (InvalidDataException) { return Error.Validation("visit.form", "El formulario supera el límite.").ToProblem(); }
        FieldVisitFinish? body;
        try { body = JsonSerializer.Deserialize<FieldVisitFinish>(form["datos"].ToString(), JsonSerializerOptions.Web); }
        catch (JsonException) { body = null; }
        if (body is null) return Error.Validation("visit.form", "Los datos del informe no son válidos.").ToProblem();
        var recognized = form.Files.All(f => f.Name is "fotos" or "fotos[]" or "firma");
        if (!recognized || form.Files.Count(f => f.Name != "firma") > 8 || form.Files.Count(f => f.Name == "firma") > 1)
            return Error.Validation("visit.files", "Adjunta hasta ocho fotos y una firma.").ToProblem();
        var files = new List<FieldVisitImage>();
        foreach (var file in form.Files)
        {
            var signature = file.Name == "firma";
            if (file.Length <= 0 || file.Length > (signature ? 2 : 10) * 1024 * 1024)
                return Error.Validation("visit.file_size", "Cada foto admite hasta 10 MB y la firma hasta 2 MB.").ToProblem();
            using var buffer = new MemoryStream((int)file.Length);
            await file.CopyToAsync(buffer, ct);
            var output = processor.Resize(buffer.ToArray(), signature);
            if (output.IsFailure) return output.Error!.ToProblem();
            files.Add(new(output.Value, signature));
        }
        return await messenger.After(await service.Finish(id, body, files, ct), "VisitaFinalizada", ct);
    }
}
