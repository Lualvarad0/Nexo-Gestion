using Nexo.Api.Common;
using Nexo.Application.Inventory;
using Nexo.Domain.Inventory;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

/// <summary>
/// Inventario de taller (repuestos, insumos y herramientas) y materiales de órdenes y visitas. Todo filtrado por la empresa
/// del token; los permisos finos los aplica <see cref="InventoryAccess"/> en cada caso de uso.
/// </summary>
public static class InventarioEndpoints
{
    public static void MapInventario(this WebApplication app)
    {
        var g = app.MapGroup("/api/inventario").WithTags("Inventario de taller").RequireAuthorization(NexoPolicies.CompanyMember);

        g.MapGet("/resumen", async (InventoryService s, CancellationToken ct) => (await s.Summary(ct)).ToHttp());
        g.MapGet("/articulos", async (string? q, string? tipo, string? categoria, string? filtro, int? pagina, InventoryService s, CancellationToken ct) =>
            (await s.Articles(q, tipo, categoria, filtro, pagina ?? 1, ct)).ToHttp());
        g.MapGet("/articulos/buscar", async (string? q, Guid? ubicacionId, MaterialsService s, CancellationToken ct) =>
            (await s.Search(q, ubicacionId, ct)).ToHttp());
        g.MapGet("/articulos/{id:guid}", async (Guid id, InventoryService s, CancellationToken ct) => (await s.Article(id, ct)).ToHttp());
        g.MapPost("/articulos", async (GuardarArticulo body, InventoryService s, CancellationToken ct) => (await s.SaveArticle(null, body, ct)).ToHttp());
        g.MapPut("/articulos/{id:guid}", async (Guid id, GuardarArticulo body, InventoryService s, CancellationToken ct) =>
            (await s.SaveArticle(id, body, ct)).ToHttp());
        g.MapPost("/articulos/{id:guid}/desactivar", async (Guid id, InventoryService s, CancellationToken ct) => (await s.SetActive(id, false, ct)).ToHttp());
        g.MapPost("/articulos/{id:guid}/activar", async (Guid id, InventoryService s, CancellationToken ct) => (await s.SetActive(id, true, ct)).ToHttp());

        g.MapPost("/entradas", async (RegistrarEntrada body, InventoryService s, CancellationToken ct) => (await s.RegisterEntry(body, ct)).ToHttp());
        g.MapPost("/traspasos", async (RegistrarTraspaso body, InventoryService s, CancellationToken ct) => (await s.RegisterTransfer(body, ct)).ToHttp());
        g.MapPost("/ajustes", async (RegistrarAjuste body, InventoryService s, CancellationToken ct) => (await s.RegisterAdjustment(body, ct)).ToHttp());
        g.MapGet("/movimientos", async (DateOnly? desde, DateOnly? hasta, MovementType? tipo, Guid? articuloId, Guid? ordenId, int? limite,
            InventoryService s, CancellationToken ct) => (await s.Movements(desde, hasta, tipo, articuloId, ordenId, limite ?? 500, ct)).ToHttp());

        g.MapGet("/ubicaciones", async (InventoryService s, CancellationToken ct) => (await s.Locations(ct)).ToHttp());
        g.MapGet("/kits/mio", async (InventoryService s, CancellationToken ct) => (await s.MyKit(ct)).ToHttp());
        g.MapGet("/kits/solicitudes", async (InventoryService s, CancellationToken ct) => (await s.PendingRequests(ct)).ToHttp());
        g.MapGet("/kits/{ubicacionId:guid}", async (Guid ubicacionId, InventoryService s, CancellationToken ct) => (await s.Kit(ubicacionId, ct)).ToHttp());
        g.MapPut("/kits/{ubicacionId:guid}/ideal", async (Guid ubicacionId, GuardarIdealKit body, InventoryService s, CancellationToken ct) =>
            (await s.SaveKitTargets(ubicacionId, body, ct)).ToHttp());
        g.MapPost("/kits/{ubicacionId:guid}/solicitar-reposicion", async (Guid ubicacionId, SolicitarReposicion? body, InventoryService s,
            CancellationToken ct) => (await s.RequestReplenishment(ubicacionId, body ?? new SolicitarReposicion(null), ct)).ToHttp());

        g.MapGet("/recetas", async (InventoryService s, CancellationToken ct) => (await s.Recipes(ct)).ToHttp());
        g.MapPost("/recetas", async (GuardarReceta body, InventoryService s, CancellationToken ct) => (await s.SaveRecipe(null, body, ct)).ToHttp());
        g.MapPut("/recetas/{id:guid}", async (Guid id, GuardarReceta body, InventoryService s, CancellationToken ct) => (await s.SaveRecipe(id, body, ct)).ToHttp());
        g.MapDelete("/recetas/{id:guid}", async (Guid id, InventoryService s, CancellationToken ct) => (await s.DeleteRecipe(id, ct)).ToHttp());
        g.MapGet("/configuracion", async (InventoryService s, CancellationToken ct) => (await s.Settings(ct)).ToHttp());
        g.MapPut("/configuracion", async (InventarioConfiguracion body, InventoryService s, CancellationToken ct) => (await s.SaveSettings(body, ct)).ToHttp());

        var tools = g.MapGroup("/herramientas");
        tools.MapGet("", async (string? estado, ToolService s, CancellationToken ct) => (await s.List(estado, ct)).ToHttp());
        tools.MapPost("", async (GuardarHerramienta body, ToolService s, CancellationToken ct) => (await s.Save(null, body, ct)).ToHttp());
        tools.MapPut("/{id:guid}", async (Guid id, GuardarHerramienta body, ToolService s, CancellationToken ct) => (await s.Save(id, body, ct)).ToHttp());
        tools.MapPost("/{id:guid}/prestar", async (Guid id, PrestarHerramienta body, ToolService s, CancellationToken ct) => (await s.Lend(id, body, ct)).ToHttp());
        tools.MapPost("/{id:guid}/devolver", async (Guid id, DevolverHerramienta body, ToolService s, CancellationToken ct) => (await s.Return(id, body, ct)).ToHttp());
        tools.MapPost("/{id:guid}/enviar-mantenimiento", async (Guid id, MantenimientoHerramienta? body, ToolService s, CancellationToken ct) =>
            (await s.SendToMaintenance(id, body ?? new MantenimientoHerramienta(null, null), ct)).ToHttp());
        tools.MapPost("/{id:guid}/recibir-mantenimiento", async (Guid id, MantenimientoHerramienta? body, ToolService s, CancellationToken ct) =>
            (await s.ReceiveFromMaintenance(id, body ?? new MantenimientoHerramienta(null, null), ct)).ToHttp());
        tools.MapPost("/{id:guid}/dar-de-baja", async (Guid id, BajaHerramienta body, ToolService s, CancellationToken ct) => (await s.Retire(id, body, ct)).ToHttp());
        tools.MapGet("/{id:guid}/historial", async (Guid id, ToolService s, CancellationToken ct) => (await s.History(id, ct)).ToHttp());

        var orders = app.MapGroup("/api/servicio/ordenes/{id:guid}/materiales").WithTags("Materiales usados").RequireAuthorization(NexoPolicies.CompanyMember);
        orders.MapGet("", async (Guid id, MaterialsService s, CancellationToken ct) => (await s.ForOrder(id, ct)).ToHttp());
        orders.MapPut("", async (Guid id, GuardarMateriales body, MaterialsService s, CancellationToken ct) => (await s.SaveForOrder(id, body, ct)).ToHttp());
        orders.MapPost("/confirmar", async (Guid id, MaterialsService s, CancellationToken ct) => (await s.ConfirmOrder(id, ct)).ToHttp());
        orders.MapPost("/esperar-repuesto", async (Guid id, EsperarRepuesto body, MaterialsService s, CancellationToken ct) =>
            (await s.MarkWaiting(id, body, ct)).ToHttp());

        var visits = app.MapGroup("/api/visitas/{id:guid}/materiales").WithTags("Materiales usados").RequireAuthorization(NexoPolicies.CompanyMember);
        visits.MapGet("", async (Guid id, MaterialsService s, CancellationToken ct) => (await s.ForVisit(id, ct)).ToHttp());
        visits.MapPut("", async (Guid id, GuardarMateriales body, MaterialsService s, CancellationToken ct) => (await s.SaveForVisit(id, body, ct)).ToHttp());
        visits.MapPost("/confirmar", async (Guid id, MaterialsService s, CancellationToken ct) => (await s.ConfirmVisit(id, ct)).ToHttp());
    }
}
