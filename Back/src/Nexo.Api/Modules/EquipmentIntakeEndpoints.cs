using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Nexo.Api.Common;
using Nexo.Application.Service;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

public static class EquipmentIntakeEndpoints
{
    /// <summary>Política de límite de intentos de los enlaces públicos (presupuesto, seguimiento y comprobante compartido).</summary>
    public const string PublicLinkRateLimit = "enlace-publico";
    private const int ImageLimit = 10 * 1024 * 1024;
    private const int RequestLimit = 84 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    public static void MapEquipmentIntake(this WebApplication app)
    {
        var group = app.MapGroup("/api/servicio").WithTags("Recepción de equipos");
        var quotes = group.MapGroup("/presupuesto").AllowAnonymous().RequireRateLimiting(PublicLinkRateLimit);
        quotes.MapGet("/{number:int}", async (int number, [FromHeader(Name = "X-Quote-Token")] Guid token, PublicQuote service, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return (await service.Read(token, null, ct, number)).ToHttp();
        });
        quotes.MapGet("", async ([FromHeader(Name = "X-Quote-Token")] Guid token, PublicQuote service, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return (await service.Read(token, null, ct)).ToHttp();
        });
        quotes.MapPost("", async ([FromHeader(Name = "X-Quote-Token")] Guid token, QuoteDecision decision, PublicQuote service, CancellationToken ct) =>
            (await service.Read(token, decision, ct)).ToHttp());
        var secured = group.MapGroup("").RequirePermission(Module.Service, PermissionAction.View);
        secured.MapGet("/tipos-equipo", async (EquipmentIntakeService service, CancellationToken ct) => (await service.Catalog(ct)).ToHttp());
        secured.MapPost("/tipos-equipo", async (IntakeCatalogUpdate body, EquipmentIntakeService service, CancellationToken ct) =>
            (await service.AddType(body, ct)).ToHttp()).RequirePermission(Module.Settings, PermissionAction.Edit);
        secured.MapPut("/recepcion/configuracion", async (IntakeCompanySettings body, EquipmentIntakeService service, CancellationToken ct) =>
            (await service.UpdateSettings(body, ct)).ToHttp()).RequirePermission(Module.Settings, PermissionAction.Edit);
        secured.MapGet("/recepcion/clientes", async (string? q, Guid? id, EquipmentIntakeService service, CancellationToken ct) =>
            (await service.Customers(q, id, ct)).ToHttp());
        secured.MapPost("/recepcion/clientes", async (IntakeQuickCustomer body, EquipmentIntakeService service, CancellationToken ct) =>
            (await service.AddCustomer(body, ct)).ToHttp()).RequirePermission(Module.Service, PermissionAction.Create);
        secured.MapGet("/equipos/historial-rapido", async (string? serie, EquipmentIntakeService service, CancellationToken ct) =>
            (await service.History(serie, ct)).ToHttp());
        secured.MapGet("/ordenes/siguiente-codigo", async (EquipmentIntakeService service, CancellationToken ct) =>
        {
            var result = await service.Next(ct);
            return result.IsSuccess ? Results.Ok(new { codigo = result.Value }) : result.Error!.ToProblem();
        });
        secured.MapPost("/ordenes/recepcion", Create)
            .RequirePermission(Module.Service, PermissionAction.Create)
            .WithMetadata(new RequestSizeLimitAttribute(RequestLimit)).DisableAntiforgery();
        secured.MapGet("/ordenes/{id:guid}/recepcion", async (Guid id, EquipmentIntakeService service, CancellationToken ct) =>
            (await service.Detail(id, ct)).ToHttp());
        secured.MapGet("/ordenes/{id:guid}/secretos", async (Guid id, HttpContext http, EquipmentIntakeService service, CancellationToken ct) =>
        {
            Private(http);
            return (await service.ReadSecrets(id, ct)).ToHttp();
        }).RequirePermission(Module.Service, PermissionAction.VerSecretosEquipo);
        secured.MapGet("/ordenes/{id:guid}/archivos/{archivo:guid}", async (Guid id, Guid archivo,
            HttpContext http, EquipmentIntakeService service, CancellationToken ct) =>
        {
            Private(http);
            var file = await service.File(id, archivo, ct);
            return file.IsSuccess ? Results.File(file.Value.Content, file.Value.Mime) : file.Error!.ToProblem();
        });
        secured.MapGet("/ordenes/{id:guid}/comprobante", async (Guid id, string? formato, HttpContext http,
            IntakeReceipts receipts, IIntakeReceiptRenderer renderer, IConfiguration config, CancellationToken ct) =>
            Receipt(await receipts.Get(id, ct), formato, http, renderer, config));
        secured.MapPost("/ordenes/{id:guid}/enviar-comprobante", Share);
        group.MapGet("/seguimiento/{token}", Tracking).AllowAnonymous().RequireRateLimiting(PublicLinkRateLimit);
        group.MapGet("/comprobante-compartido", async (string t, HttpContext http, IntakeReceipts receipts,
            IIntakeSharing sharing, IIntakeReceiptRenderer renderer, IConfiguration config, CancellationToken ct) =>
        {
            Private(http);
            var target = sharing.Unprotect(t);
            return target is { } key
                ? Receipt(await receipts.Shared(key.Company, key.Order, ct), "a5", http, renderer, config)
                : Results.NotFound();
        }).AllowAnonymous().RequireRateLimiting(PublicLinkRateLimit);
    }

    private static async Task<IResult> Create(HttpRequest request, EquipmentIntakeService service, IIntakeImages images, CancellationToken ct)
    {
        if (!request.HasFormContentType) return Error.Validation("intake.form", "Envía la recepción como formulario multipart.").ToProblem();
        IFormCollection form;
        try { form = await request.ReadFormAsync(ct); }
        catch (InvalidDataException) { return Error.Validation("intake.form", "El formulario o los archivos superan el límite.").ToProblem(); }
        IntakeUpload? input;
        try
        {
            var text = form["datos"].ToString();
            input = text.Length is > 0 and <= 32_000 ? JsonSerializer.Deserialize<IntakeUpload>(text, Json) : null;
        }
        catch (JsonException) { input = null; }
        if (input is null) return Error.Validation("intake.input", "Los datos de recepción no son válidos.").ToProblem();
        var photos = form.Files.Where(f => f.Name is "fotos" or "fotos[]").ToArray();
        var signatures = form.Files.Where(f => f.Name == "firma").ToArray();
        if (photos.Length > 8 || signatures.Length > 1 || photos.Length + signatures.Length != form.Files.Count)
            return Error.Validation("intake.files", "Adjunta hasta ocho fotos y una firma PNG opcional.").ToProblem();
        var output = new List<IntakeImagePayload>(photos.Length);
        foreach (var photo in photos)
        {
            var decoded = await Image(photo, false, images, ct);
            if (decoded.IsFailure) return decoded.Error!.ToProblem();
            output.Add(decoded.Value);
        }
        IntakeImagePayload? signature = null;
        if (signatures.Length > 0)
        {
            var decoded = await Image(signatures[0], true, images, ct);
            if (decoded.IsFailure) return decoded.Error!.ToProblem();
            signature = decoded.Value;
        }
        return (await service.Receive(input, output, signature, ct)).ToHttp();
    }

    private static async Task<Result<IntakeImagePayload>> Image(IFormFile file, bool signature, IIntakeImages images, CancellationToken ct)
    {
        if (file.Length <= 0 || file.Length > (signature ? 2 * 1024 * 1024 : ImageLimit))
            return Error.Validation("intake.image_size", signature ? "La firma PNG admite hasta 2 MB." : "Cada foto admite hasta 10 MB.");
        using var buffer = new MemoryStream((int)file.Length);
        await file.CopyToAsync(buffer, ct);
        return images.Resize(buffer.ToArray(), signature);
    }

    private static async Task<IResult> Share(Guid id, ShareRequest body, IntakeReceipts receipts, IIntakeSharing sharing,
        IConfiguration config, HttpContext http, CancellationToken ct)
    {
        Private(http);
        if (body.Canal != "whatsapp") return Error.Validation("intake.channel", "Selecciona WhatsApp.").ToProblem();
        var response = await receipts.ShareInfo(id, ct);
        if (response.IsFailure) return response.Error!.ToProblem();
        var receipt = response.Value;
        if (IntakeReceipts.WhatsAppNumber(receipt.Phone) is not { } phone)
            return Error.Validation("intake.phone", "El cliente no tiene un teléfono válido para WhatsApp.").ToProblem();
        var link = PublicRoot(config) + "/api/servicio/comprobante-compartido?t=" +
            Uri.EscapeDataString(sharing.Protect(receipt.CompanyId, receipt.OrderId));
        var message = Uri.EscapeDataString($"Tu equipo fue recibido. Comprobante de la orden {receipt.Code}: {link}");
        return Results.Ok(new { url = $"https://wa.me/{phone}?text={message}" });
    }

    private static async Task<IResult> Tracking(string token, EquipmentIntakeService service, HttpContext http, CancellationToken ct)
    {
        Private(http);
        var result = await service.Track(token, ct);
        if (result.IsFailure) return Results.NotFound();
        var order = result.Value;
        var status = order.Status switch
        {
            ServiceOrderStatus.Received => "Recibido", ServiceOrderStatus.Diagnosing => "En diagnóstico",
            ServiceOrderStatus.PendingApproval => "Esperando aprobación", ServiceOrderStatus.Repairing => "En reparación",
            ServiceOrderStatus.ReadyForDelivery => "Listo para entregar", ServiceOrderStatus.Delivered => "Entregado",
            _ => "En revisión",
        };
        return Results.Content($"""
            <!doctype html><html lang="es"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
            <title>Seguimiento · Nexo Gestión</title></head><body><main><h1>Orden {ServiceOrder.FormatCode(order.Number)}</h1>
            <p>Estado: <strong>{WebUtility.HtmlEncode(status)}</strong></p><p>Entrega estimada: {order.Delivery:dd/MM/yyyy}</p>
            {string.Concat(order.Notes.Select(note => $"<p>{WebUtility.HtmlEncode(note)}</p>"))}</main></body></html>
            """, "text/html; charset=utf-8");
    }

    private static IResult Receipt(Result<IntakeReceiptData> result, string? format, HttpContext http,
        IIntakeReceiptRenderer renderer, IConfiguration config)
    {
        Private(http);
        if (result.IsFailure) return result.Error!.ToProblem();
        format ??= ReceiptFormats.A5;
        if (!ReceiptFormats.All.Contains(format))
            return Error.Validation("intake.receipt_format", "Selecciona A5, A4 o ticket de 80 mm.").ToProblem();
        var data = result.Value;
        var tracking = PublicRoot(config) + "/api/servicio/seguimiento/" + data.Tracking;
        return Results.File(renderer.Render(data, tracking, format), "application/pdf");
    }

    private static string PublicRoot(IConfiguration config) => (config["App:PublicUrl"] ?? "http://localhost:4200").TrimEnd('/');
    private static void Private(HttpContext http)
    {
        http.Response.Headers.CacheControl = "no-store, private";
        http.Response.Headers["X-Content-Type-Options"] = "nosniff";
        http.Response.Headers["Referrer-Policy"] = "no-referrer";
    }

    private sealed record ShareRequest(string Canal);
}

