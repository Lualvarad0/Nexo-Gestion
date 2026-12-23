using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Catalog;
using Nexo.Domain.Common;
using Nexo.Domain.Inventory;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;
using Nexo.Domain.Tools;

namespace Nexo.Application.Inventory;

/// <summary>
/// Inventario único de repuestos, insumos y herramientas: resumen, artículos, entradas, traspasos, ajustes, movimientos,
/// kits de técnico y recetas. Todo cambio de cantidad pasa por <see cref="StockLedger"/> en una sola transacción.
/// </summary>
public sealed class InventoryService(IAppDbContext db, InventoryAccess access, StockLedger ledger, IUserDirectory users, TimeProvider clock)
{
    public const int PageSize = 50;
    private static readonly TimeZoneInfo Ecuador = TimeZoneInfo.FindSystemTimeZoneById("America/Guayaquil");
    private static readonly ItemKind[] WorkshopKinds = [ItemKind.SparePart, ItemKind.Supply];
    private static readonly Error NotFound = Error.NotFound("item.not_found", "No encontramos ese artículo.");
    private static readonly Error LocationMissing = Error.NotFound("location.not_found", "No encontramos esa ubicación.");

    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Ecuador).DateTime);

    // ------------------------------------------------------------------ Resumen

    public async Task<Result<InventarioResumen>> Summary(CancellationToken ct)
    {
        if (!access.CanView) return InventoryAccess.Denied;
        var rows = await RowsAsync(null, ct);
        var workshop = rows.Where(r => WorkshopKinds.Contains(r.Tipo) && r.Activo).ToList();
        var waiting = await db.ServiceOrders.AsNoTracking().Where(o => o.WaitingForParts && o.Status != ServiceOrderStatus.Delivered)
            .OrderBy(o => o.Number).Select(o => new { o.Id, o.Number, o.Prefix, o.WaitingForPartsNote }).ToListAsync(ct);
        var today = Today;
        var overdue = (await db.Tools.AsNoTracking().Where(t => t.DueOn != null && t.DueOn < today).ToListAsync(ct)).Count(t => t.IsOverdue(today));
        var myKit = await MyKitIdAsync(ct);
        var kitMissing = myKit is { } kitId ? (await KitAsync(kitId, ct)).PorReponer : 0;
        decimal? value = access.CanSeeCosts
            ? Math.Round(await db.StockLevels.Join(db.Products, s => s.ProductId, p => p.Id, (s, p) => s.Quantity * p.Cost).SumAsync(ct), 2)
            : null;
        return new InventarioResumen(workshop.Count, workshop.Count(r => r.Estado != "Ok"), workshop.Count(r => r.Reservado > 0), value,
            [.. waiting.Select(o => new OrdenEsperando(o.Id, ServiceOrder.FormatCode(o.Number, o.Prefix), o.WaitingForPartsNote))],
            overdue, kitMissing, new InventarioPermisos(access.CanManage, access.CanSeeCosts, access.CanManageTools, myKit));
    }

    // ------------------------------------------------------------------ Artículos

    public async Task<Result<ArticulosPagina>> Articles(string? q, string? tipo, string? categoria, string? filtro, int pagina, CancellationToken ct)
    {
        if (!access.CanView) return InventoryAccess.Denied;
        var kinds = ParseKinds(tipo);
        var rows = await RowsAsync(null, ct);
        var categories = rows.Where(r => kinds.Contains(r.Tipo)).Select(r => r.Categoria).Where(c => c != "").Distinct().Order().ToList();
        IEnumerable<ArticuloFila> list = rows.Where(r => kinds.Contains(r.Tipo));
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            list = list.Where(r => r.Nombre.Contains(term, StringComparison.OrdinalIgnoreCase) || r.Codigo.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                                   r.Categoria.Contains(term, StringComparison.OrdinalIgnoreCase));
        }
        if (!string.IsNullOrWhiteSpace(categoria)) list = list.Where(r => r.Categoria == categoria);
        list = filtro switch
        {
            "bajoMinimo" => list.Where(r => r.Estado != "Ok"),
            "reservados" => list.Where(r => r.Reservado > 0),
            "inactivos" => list.Where(r => !r.Activo),
            _ => list.Where(r => r.Activo),
        };
        var ordered = list.OrderBy(r => r.Estado switch { "Agotado" => 0, "Bajo" => 1, _ => 2 }).ThenBy(r => r.Nombre).ToList();
        var page = Math.Max(1, pagina);
        return new ArticulosPagina([.. ordered.Skip((page - 1) * PageSize).Take(PageSize)], ordered.Count, page, PageSize, categories);
    }

    public async Task<Result<ArticuloFila>> Article(Guid id, CancellationToken ct)
    {
        if (!access.CanView) return InventoryAccess.Denied;
        var row = (await RowsAsync([id], ct)).FirstOrDefault();
        return row is null ? NotFound : row;
    }

    public async Task<Result<ArticuloFila>> SaveArticle(Guid? id, GuardarArticulo body, CancellationToken ct)
    {
        if (!access.CanManage || access.CompanyId is not { } companyId) return InventoryAccess.Denied;
        if (string.IsNullOrWhiteSpace(body.Codigo) || string.IsNullOrWhiteSpace(body.Nombre))
            return Error.Validation("item.required", "Escribe el código y el nombre del artículo.");
        if (body.StockMinimo < 0 || body.PrecioVenta < 0 || body.CostoInicial < 0)
            return Error.Validation("item.negative", "Mínimo, costo y precio no pueden ser negativos.");
        var code = body.Codigo.Trim().ToUpperInvariant();
        if (await db.Products.AnyAsync(p => p.Code == code && p.Id != id, ct))
            return Error.Conflict("item.code_exists", "Ya existe un artículo con ese código.");

        Product? product;
        if (id is { } existingId)
        {
            product = await db.Products.FirstOrDefaultAsync(p => p.Id == existingId, ct);
            if (product is null) return NotFound;
            product.Update(code, body.Nombre, body.Categoria ?? "", body.Proveedor ?? product.Supplier, product.Cost,
                body.PrecioVenta ?? 0, product.CardPrice, body.ControlaSerie, body.StockMinimo);
        }
        else
        {
            product = Product.Create(code, body.Nombre, body.Categoria ?? "", body.Proveedor ?? "", body.CostoInicial ?? 0,
                body.PrecioVenta ?? 0, null, body.ControlaSerie, body.StockMinimo);
            product.AssignCompany(companyId);
            db.Products.Add(product);
        }
        var configured = product.ConfigureItem(body.Tipo, body.Unidad, body.PermiteDecimales, body.SeCobraPorUnidad, body.Icono);
        if (configured.IsFailure) return configured.Error!;
        product.SetActive(body.Activo);
        await db.SaveChangesAsync(ct);
        return await Article(product.Id, ct);
    }

    public async Task<Result<ArticuloFila>> SetActive(Guid id, bool active, CancellationToken ct)
    {
        if (!access.CanManage) return InventoryAccess.Denied;
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (product is null) return NotFound;
        product.SetActive(active);
        await db.SaveChangesAsync(ct);
        return await Article(id, ct);
    }

    // ------------------------------------------------------------------ Entradas, traspasos y ajustes

    public async Task<Result<Done>> RegisterEntry(RegistrarEntrada body, CancellationToken ct)
    {
        if (!access.CanManage) return InventoryAccess.Denied;
        if (body.Lineas is not { Count: > 0 }) return Error.Validation("entry.lines", "Agrega al menos un artículo.");
        if (DateRules.Check(DateField.Purchase, body.Fecha, clock) is { } dateError) return dateError;
        var location = body.UbicacionId is { } locId
            ? await db.Locations.FirstOrDefaultAsync(l => l.Id == locId && l.IsActive, ct)
            : await MainWarehouseAsync(ct);
        if (location is null) return LocationMissing;
        var products = await ProductsAsync(body.Lineas.Select(l => l.ArticuloId), ct);
        var reference = string.Join(" · ", new[] { body.NumeroFactura is { Length: > 0 } f ? $"Factura {f.Trim()}" : null, body.Proveedor?.Trim() }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
        foreach (var line in body.Lineas)
        {
            if (!products.TryGetValue(line.ArticuloId, out var product)) return NotFound;
            if (line.CostoUnitario < 0) return Error.Validation("entry.cost", "El costo no puede ser negativo.");
            var added = await ledger.AddAsync(product, location, line.Cantidad, MovementType.Entry, "Entrada por compra",
                reference.Length > 0 ? reference : null, line.CostoUnitario, line.Series ?? [], ct);
            if (added.IsFailure) return added.Error!;
        }
        await db.SaveChangesAsync(ct);
        return new Done();
    }

    public async Task<Result<Done>> RegisterTransfer(RegistrarTraspaso body, CancellationToken ct)
    {
        if (!access.CanManage) return InventoryAccess.Denied;
        if (body.Lineas is not { Count: > 0 }) return Error.Validation("transfer.lines", "Agrega al menos un artículo.");
        var from = await db.Locations.FirstOrDefaultAsync(l => l.Id == body.OrigenId, ct);
        var to = await db.Locations.FirstOrDefaultAsync(l => l.Id == body.DestinoId && l.IsActive, ct);
        if (from is null || to is null) return LocationMissing;
        var products = await ProductsAsync(body.Lineas.Select(l => l.ArticuloId), ct);
        var reason = to.IsKit ? "Traspaso a kit" : from.IsKit ? "Devolución de kit" : "Traspaso";
        foreach (var line in body.Lineas)
        {
            if (!products.TryGetValue(line.ArticuloId, out var product)) return NotFound;
            var moved = await ledger.TransferAsync(product, from, to, line.Cantidad, reason, body.Nota, line.Series ?? [], ct);
            if (moved.IsFailure) return moved.Error!;
        }
        if (body.SolicitudId is { } requestId &&
            await db.KitReplenishmentRequests.FirstOrDefaultAsync(r => r.Id == requestId, ct) is { } request)
            request.Close(ReplenishmentStatus.Done);
        await db.SaveChangesAsync(ct);
        return new Done();
    }

    public async Task<Result<Done>> RegisterAdjustment(RegistrarAjuste body, CancellationToken ct)
    {
        if (!access.CanManage) return InventoryAccess.Denied;
        if (string.IsNullOrWhiteSpace(body.Motivo)) return Error.Validation("adjust.reason", "Escribe el motivo del ajuste.");
        if (body.Lineas is not { Count: > 0 }) return Error.Validation("adjust.lines", "Agrega al menos un artículo.");
        var location = await db.Locations.FirstOrDefaultAsync(l => l.Id == body.UbicacionId, ct);
        if (location is null) return LocationMissing;
        var products = await ProductsAsync(body.Lineas.Select(l => l.ArticuloId), ct);
        foreach (var line in body.Lineas)
        {
            if (!products.TryGetValue(line.ArticuloId, out var product)) return NotFound;
            if (line.CantidadContada < 0) return Error.Validation("adjust.negative", "La cantidad contada no puede ser negativa.");
            if (!product.AllowsDecimals && line.CantidadContada != decimal.Truncate(line.CantidadContada))
                return Error.Validation("item.quantity_integer", $"{product.Name} se cuenta en unidades enteras.");
            var level = await db.StockLevels.FirstOrDefaultAsync(s => s.ProductId == product.Id && s.LocationId == location.Id, ct);
            await ledger.AdjustAsync(product.Id, location.Id, line.CantidadContada - (level?.Quantity ?? 0), body.Motivo.Trim(),
                $"Conteo en {location.Name}", ct);
        }
        await db.SaveChangesAsync(ct);
        return new Done();
    }

    // ------------------------------------------------------------------ Movimientos

    public static readonly MovementType[] Outgoing = [MovementType.Exit, MovementType.Sale, MovementType.ServiceUse, MovementType.SupplyUse];

    public async Task<Result<IReadOnlyList<MovimientoFila>>> Movements(DateOnly? desde, DateOnly? hasta, MovementType? tipo, Guid? articuloId,
        Guid? ordenId, int limite, CancellationToken ct)
    {
        if (!access.CanView) return InventoryAccess.Denied;
        if (DateRules.Check(DateField.Report, desde, clock) is { } fromError) return fromError;
        if (DateRules.Check(DateField.Report, hasta, clock) is { } toError) return toError;
        var query = db.StockMovements.AsNoTracking().AsQueryable();
        if (desde is { } from) query = query.Where(m => m.At >= StartOf(from));
        if (hasta is { } to) query = query.Where(m => m.At < StartOf(to.AddDays(1)));
        if (tipo is { } type) query = query.Where(m => m.Type == type);
        if (articuloId is { } product) query = query.Where(m => m.ProductId == product);
        if (ordenId is { } order) query = query.Where(m => m.ServiceOrderId == order);
        var rows = await query.OrderByDescending(m => m.At).Take(Math.Clamp(limite, 1, 2000)).ToListAsync(ct);

        var productIds = rows.Select(r => r.ProductId).Distinct().ToList();
        var products = await db.Products.IgnoreQueryFilters([QueryFilterNames.SoftDelete]).Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);
        var locations = await db.Locations.IgnoreQueryFilters([QueryFilterNames.SoftDelete]).ToDictionaryAsync(l => l.Id, l => l.Name, ct);
        var orderIds = rows.Where(r => r.ServiceOrderId != null).Select(r => r.ServiceOrderId!.Value).Distinct().ToList();
        var orders = await db.ServiceOrders.IgnoreQueryFilters([QueryFilterNames.SoftDelete]).Where(o => orderIds.Contains(o.Id))
            .ToDictionaryAsync(o => o.Id, o => ServiceOrder.FormatCode(o.Number, o.Prefix), ct);
        var people = await users.GetAsync(rows.Where(r => r.ByUserId != null).Select(r => r.ByUserId!.Value), ct);
        string? Loc(Guid? id) => id is { } x ? locations.GetValueOrDefault(x) : null;

        return Result.Success<IReadOnlyList<MovimientoFila>>([.. rows.Select(m =>
        {
            var p = products.GetValueOrDefault(m.ProductId);
            var signed = Outgoing.Contains(m.Type) ? -Math.Abs(m.Quantity) : m.Quantity;
            return new MovimientoFila(m.Id, m.At, m.Type, m.ProductId, p?.Name ?? "Artículo", p?.Code ?? "", p?.Unit ?? UnitOfMeasure.Unit,
                signed, Loc(m.FromLocationId), Loc(m.ToLocationId), m.Reason, m.Reference,
                m.ByUserId is { } u && people.TryGetValue(u, out var who) ? who.FullName : "Sistema",
                m.ServiceOrderId, m.ServiceOrderId is { } o && orders.TryGetValue(o, out var n) ? n : null, m.VisitId);
        })]);
    }

    // ------------------------------------------------------------------ Ubicaciones y kits

    public async Task<Result<IReadOnlyList<UbicacionOpcion>>> Locations(CancellationToken ct)
    {
        if (!access.CanView) return InventoryAccess.Denied;
        var locations = await db.Locations.AsNoTracking().Where(l => l.IsActive).OrderBy(l => l.Type).ThenBy(l => l.Name).ToListAsync(ct);
        var names = await users.GetAsync(locations.Where(l => l.ResponsibleUserId != null).Select(l => l.ResponsibleUserId!.Value), ct);
        return Result.Success<IReadOnlyList<UbicacionOpcion>>([.. locations.Select(l => new UbicacionOpcion(l.Id, l.Name, l.Type, l.ResponsibleUserId,
            l.ResponsibleUserId is { } r && names.TryGetValue(r, out var u) ? u.FullName : null))]);
    }

    public async Task<Result<KitDto>> MyKit(CancellationToken ct)
    {
        if (!access.CanView) return InventoryAccess.Denied;
        return await MyKitIdAsync(ct) is { } id
            ? await KitAsync(id, ct)
            : Error.NotFound("kit.none", "No tienes un kit asignado. Pide a bodega que te asigne uno.");
    }

    public async Task<Result<KitDto>> Kit(Guid locationId, CancellationToken ct)
    {
        if (!access.CanView) return InventoryAccess.Denied;
        var kit = await db.Locations.AsNoTracking().FirstOrDefaultAsync(l => l.Id == locationId && l.Type == LocationType.TechnicianKit, ct);
        if (kit is null) return LocationMissing;
        if (!access.CanManage && kit.ResponsibleUserId != access.UserId) return InventoryAccess.Denied;
        return await KitAsync(locationId, ct);
    }

    public async Task<Result<KitDto>> SaveKitTargets(Guid locationId, GuardarIdealKit body, CancellationToken ct)
    {
        if (!access.CanManage || access.CompanyId is not { } companyId) return InventoryAccess.Denied;
        if (!await db.Locations.AnyAsync(l => l.Id == locationId && l.Type == LocationType.TechnicianKit, ct)) return LocationMissing;
        var targets = await db.KitTargets.Where(t => t.LocationId == locationId).ToListAsync(ct);
        var products = await ProductsAsync(body.Lineas.Select(l => l.ArticuloId), ct);
        foreach (var line in body.Lineas)
        {
            if (!products.ContainsKey(line.ArticuloId)) return NotFound;
            if (line.Ideal < 0) return Error.Validation("kit.ideal", "La cantidad ideal no puede ser negativa.");
            var target = targets.FirstOrDefault(t => t.ProductId == line.ArticuloId);
            if (target is null) db.KitTargets.Add(KitTarget.Create(companyId, locationId, line.ArticuloId, line.Ideal));
            else target.SetIdeal(line.Ideal);
        }
        foreach (var removed in targets.Where(t => body.Lineas.All(l => l.ArticuloId != t.ProductId))) db.KitTargets.Remove(removed);
        await db.SaveChangesAsync(ct);
        return await KitAsync(locationId, ct);
    }

    public async Task<Result<KitDto>> RequestReplenishment(Guid locationId, SolicitarReposicion body, CancellationToken ct)
    {
        if (!access.Active || access.CompanyId is not { } companyId || access.UserId is not { } me) return InventoryAccess.Denied;
        var kit = await db.Locations.AsNoTracking().FirstOrDefaultAsync(l => l.Id == locationId && l.Type == LocationType.TechnicianKit, ct);
        if (kit is null) return LocationMissing;
        if (!access.CanManage && kit.ResponsibleUserId != me) return InventoryAccess.Denied;
        if (await db.KitReplenishmentRequests.AnyAsync(r => r.LocationId == locationId && r.Status == ReplenishmentStatus.Pending, ct))
            return Error.Conflict("kit.request_pending", "Ya hay una solicitud de reposición pendiente para este kit.");
        var dto = await KitAsync(locationId, ct);
        var missing = dto.Lineas.Where(l => l.Faltante > 0).Select(l => new IdealKit(l.ArticuloId, l.Faltante)).ToList();
        if (missing.Count == 0) return Error.Validation("kit.complete", "El kit está completo: no hay nada que reponer.");
        db.KitReplenishmentRequests.Add(KitReplenishmentRequest.Create(companyId, locationId, me, clock.GetUtcNow(),
            JsonSerializer.Serialize(missing, JsonSerializerOptions.Web), body.Nota));
        await db.SaveChangesAsync(ct);
        return await KitAsync(locationId, ct);
    }

    public async Task<Result<IReadOnlyList<SolicitudReposicionDto>>> PendingRequests(CancellationToken ct)
    {
        if (!access.CanManage) return InventoryAccess.Denied;
        var requests = await db.KitReplenishmentRequests.AsNoTracking().Where(r => r.Status == ReplenishmentStatus.Pending)
            .OrderBy(r => r.RequestedAt).ToListAsync(ct);
        var kits = await db.Locations.AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.Name, ct);
        var people = await users.GetAsync(requests.Select(r => r.RequestedByUserId), ct);
        return Result.Success<IReadOnlyList<SolicitudReposicionDto>>([.. requests.Select(r => new SolicitudReposicionDto(r.Id, r.LocationId,
            kits.GetValueOrDefault(r.LocationId, "Kit"), people.TryGetValue(r.RequestedByUserId, out var u) ? u.FullName : "Técnico",
            r.RequestedAt, JsonSerializer.Deserialize<List<IdealKit>>(r.Lines, JsonSerializerOptions.Web) ?? [], r.Note))]);
    }

    // ------------------------------------------------------------------ Recetas y configuración

    public async Task<Result<IReadOnlyList<RecetaDto>>> Recipes(CancellationToken ct)
    {
        if (!access.CanView) return InventoryAccess.Denied;
        var recipes = await db.ServiceRecipes.AsNoTracking().Include(r => r.Lines).OrderBy(r => r.ServiceType).ToListAsync(ct);
        var ids = recipes.SelectMany(r => r.Lines.Select(l => l.ProductId)).Distinct().ToList();
        var products = await db.Products.IgnoreQueryFilters([QueryFilterNames.SoftDelete]).Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        return Result.Success<IReadOnlyList<RecetaDto>>([.. recipes.Select(r => new RecetaDto(r.Id, r.ServiceType,
            [.. r.Lines.Select(l => new RecetaLineaDto(l.ProductId, products.GetValueOrDefault(l.ProductId)?.Name ?? "Artículo",
                products.GetValueOrDefault(l.ProductId)?.Unit ?? UnitOfMeasure.Unit, l.Quantity))]))]);
    }

    public async Task<Result<Done>> SaveRecipe(Guid? id, GuardarReceta body, CancellationToken ct)
    {
        if (!access.CanManage || access.CompanyId is not { } companyId) return InventoryAccess.Denied;
        var type = body.TipoServicio?.Trim() ?? "";
        if (await db.ServiceRecipes.AnyAsync(r => r.ServiceType == type && r.Id != id, ct))
            return Error.Conflict("recipe.exists", "Ya hay una receta para ese tipo de servicio.");
        var products = await ProductsAsync(body.Lineas.Select(l => l.ArticuloId), ct);
        if (body.Lineas.Any(l => !products.ContainsKey(l.ArticuloId))) return NotFound;
        ServiceRecipe? recipe;
        if (id is { } existing)
        {
            recipe = await db.ServiceRecipes.Include(r => r.Lines).FirstOrDefaultAsync(r => r.Id == existing, ct);
            if (recipe is null) return Error.NotFound("recipe.not_found", "No encontramos la receta.");
        }
        else
        {
            recipe = ServiceRecipe.Create(companyId, type);
            db.ServiceRecipes.Add(recipe);
        }
        var updated = recipe.Update(type, body.Lineas.Select(l => (l.ArticuloId, l.Cantidad)));
        if (updated.IsFailure) return updated.Error!;
        await db.SaveChangesAsync(ct);
        return new Done();
    }

    public async Task<Result<Done>> DeleteRecipe(Guid id, CancellationToken ct)
    {
        if (!access.CanManage) return InventoryAccess.Denied;
        var recipe = await db.ServiceRecipes.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (recipe is null) return Error.NotFound("recipe.not_found", "No encontramos la receta.");
        db.ServiceRecipes.Remove(recipe);
        await db.SaveChangesAsync(ct);
        return new Done();
    }

    public async Task<Result<InventarioConfiguracion>> Settings(CancellationToken ct)
    {
        if (!access.CanView) return InventoryAccess.Denied;
        return new InventarioConfiguracion(await ledger.AllowNegativeAsync(ct));
    }

    public async Task<Result<InventarioConfiguracion>> SaveSettings(InventarioConfiguracion body, CancellationToken ct)
    {
        if (!access.CanManage || access.CompanyId is not { } companyId) return InventoryAccess.Denied;
        var settings = await db.InventorySettings.FirstOrDefaultAsync(ct);
        if (settings is null)
        {
            settings = InventorySettings.Create(companyId);
            db.InventorySettings.Add(settings);
        }
        settings.Update(body.PermitirStockNegativo);
        await db.SaveChangesAsync(ct);
        return body;
    }

    // ------------------------------------------------------------------ Consultas internas

    internal async Task<List<ArticuloFila>> RowsAsync(IReadOnlyCollection<Guid>? ids, CancellationToken ct)
    {
        var productQuery = db.Products.AsNoTracking();
        if (ids is not null) productQuery = productQuery.Where(p => ids.Contains(p.Id));
        var products = await productQuery.ToListAsync(ct);
        var productIds = products.Select(p => p.Id).ToList();
        var levels = await db.StockLevels.AsNoTracking().Where(s => productIds.Contains(s.ProductId))
            .Join(db.Locations.Where(l => l.IsActive), s => s.LocationId, l => l.Id, (s, l) => new { s.ProductId, l.Id, l.Name, l.Type, s.Quantity, s.Reserved })
            .ToListAsync(ct);
        var waiting = await db.StockReservations.AsNoTracking().Where(r => r.Status == ReservationStatus.Active && productIds.Contains(r.ProductId))
            .Join(db.ServiceOrders.Where(o => o.WaitingForParts), r => r.ServiceOrderId, o => o.Id, (r, o) => new { r.ProductId, o.Number, o.Prefix })
            .ToListAsync(ct);
        var waitingNotes = await db.ServiceOrders.AsNoTracking().Where(o => o.WaitingForParts && o.WaitingForPartsNote != null)
            .Select(o => new { o.Number, o.Prefix, o.WaitingForPartsNote }).ToListAsync(ct);
        var showCosts = access.CanSeeCosts;

        return [.. products.Select(p =>
        {
            var mine = levels.Where(l => l.ProductId == p.Id).ToList();
            var stock = mine.Sum(l => l.Quantity);
            var reserved = mine.Sum(l => l.Reserved);
            var status = stock <= 0 ? "Agotado" : stock < p.MinStock ? "Bajo" : "Ok";
            var orders = waiting.Where(w => w.ProductId == p.Id).Select(w => ServiceOrder.FormatCode(w.Number, w.Prefix))
                .Concat(waitingNotes.Where(w => w.WaitingForPartsNote!.Contains(p.Name, StringComparison.OrdinalIgnoreCase))
                    .Select(w => ServiceOrder.FormatCode(w.Number, w.Prefix)))
                .Distinct().ToList();
            return new ArticuloFila(p.Id, p.Code, p.Name, p.Category, p.Kind, p.Unit, p.AllowsDecimals, p.ChargedPerUnit, p.Icon, p.IsActive,
                p.TracksSerial, p.MinStock, stock, reserved, stock - reserved, showCosts ? Math.Round(p.Cost, 4) : null,
                p.IsBillable ? p.CashPrice : null, p.IsBillable, status,
                [.. mine.OrderBy(l => l.Type == LocationType.TechnicianKit ? 1 : 0).ThenByDescending(l => l.Quantity)
                    .Select(l => new ExistenciaUbicacion(l.Id, l.Name, l.Type, l.Quantity, l.Reserved))],
                orders, showCosts ? p.Supplier : null);
        })];
    }

    internal async Task<Guid?> MyKitIdAsync(CancellationToken ct) =>
        access.UserId is { } me
            ? await db.Locations.Where(l => l.IsActive && l.Type == LocationType.TechnicianKit && l.ResponsibleUserId == me)
                .Select(l => (Guid?)l.Id).FirstOrDefaultAsync(ct)
            : null;

    internal async Task<KitDto> KitAsync(Guid locationId, CancellationToken ct)
    {
        var kit = await db.Locations.AsNoTracking().FirstAsync(l => l.Id == locationId, ct);
        var targets = await db.KitTargets.AsNoTracking().Where(t => t.LocationId == locationId).ToListAsync(ct);
        var levels = await db.StockLevels.AsNoTracking().Where(s => s.LocationId == locationId).ToListAsync(ct);
        var ids = targets.Select(t => t.ProductId).Union(levels.Where(l => l.Quantity != 0).Select(l => l.ProductId)).ToList();
        var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var lines = ids.Where(products.ContainsKey).Select(id =>
        {
            var p = products[id];
            var current = levels.FirstOrDefault(l => l.ProductId == id)?.Quantity ?? 0;
            var ideal = targets.FirstOrDefault(t => t.ProductId == id)?.IdealQuantity ?? 0;
            return new KitLinea(id, p.Code, p.Name, p.Unit, p.Icon, p.AllowsDecimals, current, ideal, Math.Max(0, ideal - current));
        }).OrderBy(l => l.Faltante > 0 ? 0 : 1).ThenBy(l => l.Nombre).ToList();
        var today = Today;
        var tools = kit.ResponsibleUserId is { } owner
            ? await db.Tools.AsNoTracking().Where(t => t.ResponsibleUserId == owner && t.Status != ToolStatus.Retired).OrderBy(t => t.Code).ToListAsync(ct)
            : [];
        var responsible = kit.ResponsibleUserId is { } r ? (await users.GetAsync([r], ct)).GetValueOrDefault(r)?.FullName : null;
        var pending = await db.KitReplenishmentRequests.AnyAsync(x => x.LocationId == locationId && x.Status == ReplenishmentStatus.Pending, ct);
        return new KitDto(kit.Id, kit.Name, kit.ResponsibleUserId, responsible, kit.Vehicle, lines,
            [.. tools.Select(t => new KitHerramienta(t.Id, t.Code, t.Name, t.Status, t.IsOverdue(today), t.DueOn))],
            pending, lines.Count(l => l.Faltante > 0));
    }

    internal async Task<Location?> MainWarehouseAsync(CancellationToken ct) =>
        await db.Locations.Where(l => l.IsActive && l.Type == LocationType.Warehouse).OrderBy(l => l.Name).FirstOrDefaultAsync(ct)
        ?? await db.Locations.Where(l => l.IsActive && l.Type != LocationType.TechnicianKit).OrderBy(l => l.Name).FirstOrDefaultAsync(ct);

    private async Task<Dictionary<Guid, Product>> ProductsAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.Distinct().ToList();
        return await db.Products.Where(p => list.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
    }

    private static ItemKind[] ParseKinds(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value == "taller") return WorkshopKinds;
        if (value == "todos") return Enum.GetValues<ItemKind>();
        var kinds = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(v => Enum.TryParse<ItemKind>(v, true, out var k) ? (ItemKind?)k : null).OfType<ItemKind>().ToArray();
        return kinds.Length > 0 ? kinds : WorkshopKinds;
    }

    private static DateTimeOffset StartOf(DateOnly day) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-5)).ToUniversalTime();
}

/// <summary>Nombres de los filtros globales de EF (los define la infraestructura).</summary>
public static class QueryFilterNames
{
    public const string SoftDelete = "SoftDelete";
}
