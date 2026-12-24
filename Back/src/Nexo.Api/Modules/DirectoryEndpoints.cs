using Nexo.Application.Common;
using Nexo.Domain.Platform;
using Nexo.Domain.Customers;
using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Nexo.Api.Common;
using Nexo.Application.Customers;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

public static class DirectoryEndpoints
{
    public static void MapCustomerDirectory(this WebApplication app)
    {
        app.MapGet("/api/clientes/verificar", async (IdentificationType tipo, string? numero, string? celular,
            Guid? excluir, CustomerDirectory directory, ICurrentUser user, HttpContext http, CancellationToken ct) =>
        {
            if (!user.HasPermission(Module.Customers, PermissionAction.View) &&
                !user.HasPermission(Module.Service, PermissionAction.Create) &&
                !user.HasPermission(Module.Sales, PermissionAction.Create) &&
                !user.HasPermission(Module.Visits, PermissionAction.Create)) return Results.Forbid();
            http.Response.Headers.CacheControl = "private, no-store";
            return (await directory.Verify(tipo, numero, celular, excluir, ct)).ToHttp();
        }).RequireAuthorization(NexoPolicies.CompanyMember);

        var group = app.MapGroup("/api/clientes").WithTags("Directorio de servicio")
            .RequirePermission(Module.Service, PermissionAction.View)
            .RequireAuthorization(policy => policy.RequireRole(nameof(CompanyRole.Technician)));
        group.MapGet("", async ([AsParameters] DirectoryFilters filter, CustomerDirectory directory, CancellationToken ct) =>
            (await directory.List(filter, ct)).ToHttp());
        group.MapGet("/resumen", async (CustomerDirectory directory, CancellationToken ct) =>
            (await directory.Summary(ct)).ToHttp());
        group.MapGet("/{id:guid}", async (Guid id, CustomerDirectory directory, CancellationToken ct) =>
            (await directory.Detail(id, ct)).ToHttp());
        group.MapGet("/{id:guid}/historial", async (Guid id, int? limite, CustomerDirectory directory, CancellationToken ct) =>
            (await directory.History(id, limite, ct)).ToHttp());
        group.MapPost("", async (DirectoryCreate body, CustomerDirectory directory, CancellationToken ct) =>
            (await directory.Create(body, ct)).ToHttp()).RequirePermission(Module.Service, PermissionAction.Create);
        group.MapPatch("/{id:guid}", Patch).RequirePermission(Module.Service, PermissionAction.Edit);
        group.MapPut("/{id:guid}/notas", async (Guid id, DirectoryNotes body, CustomerDirectory directory, CancellationToken ct) =>
            (await directory.Notes(id, body, ct)).ToHttp()).RequirePermission(Module.Service, PermissionAction.Edit);
        group.MapPost("/{id:guid}/desactivar", async (Guid id, CustomerDirectory directory, CancellationToken ct) =>
            (await directory.Deactivate(id, ct)).ToHttp()).RequirePermission(Module.Service, PermissionAction.Edit);
        group.MapGet("/exportar", Export);
        var import = group.MapGroup("/importar").RequirePermission(Module.Service, PermissionAction.Create);
        import.MapGet("/plantilla", async (CancellationToken ct) => Results.File(
            await DirectoryWorkbook.Write(["Nombre", "Identificación", "Tipo", "Teléfono", "Correo", "Dirección"],
                DirectoryWorkbook.Empty(), ct), DirectoryWorkbook.Mime, "plantilla-clientes.xlsx"));
        import.MapPost("/validar", (HttpRequest request, DirectoryImport handler, CancellationToken ct) =>
            Import(request, handler, false, ct)).DisableAntiforgery();
        import.MapPost("/confirmar", (HttpRequest request, DirectoryImport handler, CancellationToken ct) =>
            Import(request, handler, true, ct)).DisableAntiforgery();
    }

    private static async Task<IResult> Patch(Guid id, JsonElement body, CustomerDirectory directory, CancellationToken ct)
    {
        if (body.ValueKind != JsonValueKind.Object || body.EnumerateObject().Any(p =>
            p.Name is not ("nombre" or "telefono" or "correo" or "direccion") ||
            p.Value.ValueKind is not (JsonValueKind.String or JsonValueKind.Null)))
            return Error.Validation("customer.patch", "Envía los campos de contacto que deseas editar.").ToProblem();
        string? Value(string key) => body.TryGetProperty(key, out var value) ? value.GetString() : null;
        var request = new DirectoryContact(Value("nombre"), Value("telefono"), Value("correo"), Value("direccion"),
            body.TryGetProperty("telefono", out _), body.TryGetProperty("correo", out _), body.TryGetProperty("direccion", out _));
        return (await directory.Edit(id, request, ct)).ToHttp();
    }

    private static async Task<IResult> Import(HttpRequest request, DirectoryImport handler, bool confirm, CancellationToken ct)
    {
        if (!request.HasFormContentType)
            return Error.Validation("customer.import_type", "Selecciona un archivo .xlsx o .csv.").ToProblem();
        IFormCollection form;
        try { form = await request.ReadFormAsync(ct); }
        catch (InvalidDataException) { return Error.Validation("customer.import_size", "Selecciona un archivo de hasta 2 MB.").ToProblem(); }
        var file = form.Files.GetFile("archivo");
        if (file is null || file.Length is <= 0 or > DirectoryImport.MaxSize)
            return Error.Validation("customer.import_size", "Selecciona un archivo de hasta 2 MB.").ToProblem();
        using var stream = file.OpenReadStream();
        return (await handler.Run(stream, file.FileName, confirm, ct)).ToHttp();
    }

    private static async Task<IResult> Export([AsParameters] DirectoryFilters filter, CustomerDirectory directory, ITenantContext tenant, ICompanyModuleCache plan, CancellationToken ct)
    {
        if (tenant.CompanyId is { } company && !await plan.IncludesAsync(company, PlanModule.FullExport, ct))
            return Error.Forbidden("plan.export", "Tu plan no incluye la exportación completa. Mejora tu plan en Configuración para descargar tus clientes.").ToProblem();
        var data = await DirectoryWorkbook.Write(
            ["Nombre", "Identificación", "Tipo", "Teléfono", "Correo", "Equipos en taller", "Último estado", "Último servicio", "Cliente desde"],
            DirectoryWorkbook.Rows(directory.Export(filter)), ct);
        return Results.File(data, DirectoryWorkbook.Mime,
            $"clientes-{DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.xlsx");
    }
}

