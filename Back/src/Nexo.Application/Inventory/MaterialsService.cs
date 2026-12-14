using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Catalog;
using Nexo.Domain.Common;
using Nexo.Domain.Inventory;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;
using Nexo.Domain.Visits;

namespace Nexo.Application.Inventory;

public sealed record MaterialLinea(
    Guid? Id, Guid ArticuloId, string Codigo, string Nombre, ItemKind Tipo, UnitOfMeasure Unidad, bool PermiteDecimales, string? Icono,
    Guid UbicacionId, string Ubicacion, decimal Cantidad, decimal Disponible, decimal? CostoUnitario, decimal PrecioUnitario, bool SeCobra,
    bool Sugerido, bool Confirmado);

public sealed record MaterialesResumen(decimal MaterialesCobrados, decimal ManoDeObra, decimal TotalCliente, decimal? CostoMateriales, decimal? Margen);

public sealed record MaterialesDto(
    Guid? OrdenId, Guid? VisitaId, string Codigo, string Equipo, string Cliente, string? TipoServicio, string? Receta,
    UbicacionOpcion UbicacionPorDefecto, IReadOnlyList<UbicacionOpcion> Ubicaciones, bool Confirmado, bool PuedeEditar, bool VerCostos,
    bool EsperandoRepuesto, IReadOnlyList<MaterialLinea> Lineas, MaterialesResumen Resumen, IReadOnlyList<string> TiposServicio);

public sealed record MaterialEntrada(Guid ArticuloId, decimal Cantidad, Guid? UbicacionId, bool Sugerido);
public sealed record GuardarMateriales(string? TipoServicio, IReadOnlyList<MaterialEntrada> Lineas);
public sealed record EsperarRepuesto(Guid ArticuloId, string? Nota);

public sealed record ArticuloBusqueda(Guid Id, string Codigo, string Nombre, ItemKind Tipo, UnitOfMeasure Unidad, bool PermiteDecimales,
    string? Icono, decimal? Precio, bool SeCobra, decimal Disponible, decimal DisponibleTotal);

/// <summary>
/// «Materiales usados» de una orden de servicio o de una visita: borrador con la receta sugerida, confirmación que descuenta
/// stock en una transacción (consume reservas y congela el costo) y reservas automáticas al aprobar el presupuesto.
/// </summary>
public sealed class MaterialsService(IAppDbContext db, InventoryAccess access, StockLedger ledger, InventoryService inventory,
    TimeProvider clock)
{
    private static readonly Error OrderMissing = Error.NotFound("service.order_missing", "No encontramos esa orden.");
    private static readonly Error VisitMissing = Error.NotFound("visit.not_found", "No encontramos esa visita.");
    private static readonly Error NotYours = Error.Forbidden("materials.not_assigned", "Solo puedes registrar materiales en tus órdenes y visitas.");

    private sealed record Owner(ServiceOrder? Order, Visit? Visit, Guid Technician, bool OnSite, string Code, string Device, Guid CustomerId,
        string? ServiceType, decimal Labor);

    // ------------------------------------------------------------------ Lectura

    public async Task<Result<MaterialesDto>> ForOrder(Guid orderId, CancellationToken ct) => await ReadAsync(await OrderOwnerAsync(orderId, ct), ct);

    public async Task<Result<MaterialesDto>> ForVisit(Guid visitId, CancellationToken ct) => await ReadAsync(await VisitOwnerAsync(visitId, ct), ct);

    public async Task<Result<IReadOnlyList<ArticuloBusqueda>>> Search(string? q, Guid? ubicacionId, CancellationToken ct)
    {
        if (!access.CanView) return InventoryAccess.Denied;
        var term = q?.Trim() ?? "";
        var products = await db.Products.AsNoTracking()
            .Where(p => p.IsActive && p.Kind != ItemKind.Tool &&
                        (term == "" || p.Name.ToLower().Contains(term.ToLower()) || p.Code.ToLower().Contains(term.ToLower()) ||
                         p.Category.ToLower().Contains(term.ToLower())))
            .OrderBy(p => p.Kind == ItemKind.SaleProduct ? 1 : 0).ThenBy(p => p.Name).Take(20).ToListAsync(ct);
        var ids = products.Select(p => p.Id).ToList();
        var levels = await db.StockLevels.AsNoTracking().Where(s => ids.Contains(s.ProductId)).ToListAsync(ct);
        return Result.Success<IReadOnlyList<ArticuloBusqueda>>([.. products.Select(p => new ArticuloBusqueda(p.Id, p.Code, p.Name, p.Kind, p.Unit,
            p.AllowsDecimals, p.Icon, p.IsBillable ? p.CashPrice : null, p.IsBillable,
            levels.Where(l => l.ProductId == p.Id && l.LocationId == ubicacionId).Sum(l => l.Available),
            levels.Where(l => l.ProductId == p.Id).Sum(l => l.Available)))]);
    }

    // ------------------------------------------------------------------ Borrador

    public async Task<Result<MaterialesDto>> SaveForOrder(Guid orderId, GuardarMateriales body, CancellationToken ct) =>
        await SaveAsync(await OrderOwnerAsync(orderId, ct), body, ct);

    public async Task<Result<MaterialesDto>> SaveForVisit(Guid visitId, GuardarMateriales body, CancellationToken ct) =>
        await SaveAsync(await VisitOwnerAsync(visitId, ct), body, ct);

    private async Task<Result<MaterialesDto>> SaveAsync(Result<Owner> found, GuardarMateriales body, CancellationToken ct)
    {
        if (found.IsFailure) return found.Error!;
        var owner = found.Value;
        var allowed = MayEdit(owner);
        if (allowed.IsFailure) return allowed.Error!;
        if (body.Lineas.Select(l => (l.ArticuloId, l.UbicacionId)).Distinct().Count() != body.Lineas.Count)
            return Error.Validation("materials.duplicated", "Hay artículos repetidos: ajusta la cantidad en una sola línea.");

        var current = await LinesQuery(owner).ToListAsync(ct);
        var drafts = current.Where(l => !l.Confirmed).ToList();
        var defaultLocation = await DefaultLocationAsync(owner, ct);
        if (defaultLocation is null) return Error.Validation("materials.no_location", "No hay una bodega o kit desde donde sacar los materiales.");
        var ids = body.Lineas.Select(l => l.ArticuloId).Distinct().ToList();
        var products = await db.Products.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var locationIds = body.Lineas.Where(l => l.UbicacionId != null).Select(l => l.UbicacionId!.Value).Distinct().ToList();
        if (await db.Locations.CountAsync(l => locationIds.Contains(l.Id) && l.IsActive, ct) != locationIds.Count)
            return Error.NotFound("location.not_found", "No encontramos esa ubicación.");

        foreach (var draft in drafts) db.OrderMaterials.Remove(draft);
        foreach (var line in body.Lineas)
        {
            if (!products.TryGetValue(line.ArticuloId, out var product) || product.Kind == ItemKind.Tool)
                return Error.NotFound("item.not_found", "No encontramos ese artículo.");
            var valid = product.ValidateQuantity(line.Cantidad);
            if (valid.IsFailure) return valid.Error!;
            var created = OrderMaterial.Draft(access.CompanyId!.Value, owner.Order?.Id, owner.Visit?.Id, product.Id,
                line.UbicacionId ?? defaultLocation.Id, line.Cantidad, product.Cost, product.CashPrice, product.IsBillable, line.Sugerido);
            if (created.IsFailure) return created.Error!;
            db.OrderMaterials.Add(created.Value);
        }
        if (owner.Order is { } order && body.TipoServicio is not null)
        {
            order.SetServiceType(body.TipoServicio);
            owner = owner with { ServiceType = order.ServiceType };
        }
        await db.SaveChangesAsync(ct);
        return await ReadAsync(owner, ct);
    }

    public async Task<Result<MaterialesDto>> MarkWaiting(Guid orderId, EsperarRepuesto body, CancellationToken ct)
    {
        var found = await OrderOwnerAsync(orderId, ct);
        if (found.IsFailure) return found.Error!;
        var allowed = MayEdit(found.Value);
        if (allowed.IsFailure) return allowed.Error!;
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == body.ArticuloId, ct);
        if (product is null) return Error.NotFound("item.not_found", "No encontramos ese artículo.");
        found.Value.Order!.MarkWaitingForParts(string.IsNullOrWhiteSpace(body.Nota) ? $"Espera «{product.Name}» (sin stock)" : body.Nota);
        found.Value.Order.AddNote($"Esperando repuesto: {product.Name}.", access.UserId!.Value, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return await ReadAsync(found.Value, ct);
    }

    // ------------------------------------------------------------------ Confirmación

    // La salida y el cambio de etapa se guardan juntos en el SaveChanges del llamador.
    public async Task<Result> ConsumeParts(ServiceOrder order, Guid? step, CancellationToken ct)
    {
        var pending = await db.OrderMaterials.Where(x => x.ServiceOrderId == order.Id && x.VisitId == null &&
            x.ProductId != null && !x.Confirmed && (step == null || x.Id == step)).ToListAsync(ct);
        if (step.HasValue && pending.Count == 0)
            return Error.Conflict("service.step", "Este repuesto ya se descontó o no corresponde a la orden.");
        foreach (var line in pending)
        {
            var product = await db.Products.SingleOrDefaultAsync(x => x.Id == line.ProductId, ct);
            if (product is null) return Error.Validation("service.product", "El artículo ya no está disponible.");
            var reserved = await db.StockReservations.Where(r => r.ServiceOrderId == order.Id &&
                r.ProductId == product.Id && r.Status == ReservationStatus.Active).ToListAsync(ct);
            var locationId = reserved.FirstOrDefault()?.LocationId ?? line.LocationId;
            var location = locationId.HasValue ? await db.Locations.SingleOrDefaultAsync(x => x.Id == locationId, ct)
                : await ledger.FindLocationWithStockAsync(product.Id, line.Quantity, order.BranchId, ct);
            if (location is null) return Error.Conflict("stock.insufficient", $"Sin stock suficiente de {product.Name}.");
            foreach (var reservation in reserved.Where(r => r.Status == ReservationStatus.Active && r.LocationId == location.Id))
            {
                var closed = await ledger.CloseReservationAsync(reservation, ReservationStatus.Consumed, order.Code, ct);
                if (closed.IsFailure) return closed.Error!;
            }
            var type = product.Kind == ItemKind.Supply ? MovementType.SupplyUse : MovementType.ServiceUse;
            var removed = await ledger.RemoveAsync(product, location, line.Quantity, type, "Repuesto instalado",
                order.Code, [], ct, link: new MovementLink(order.Id, null), unitCost: product.Cost);
            if (removed.IsFailure) return removed.Error!;
            line.Locate(location.Id);
            line.Confirm(product.Cost, access.UserId!.Value, clock.GetUtcNow());
        }
        return Result.Success();
    }

    public async Task<Result<MaterialesDto>> ConfirmVisit(Guid visitId, CancellationToken ct) => await ConfirmAsync(await VisitOwnerAsync(visitId, ct), ct);

    private async Task<Result<MaterialesDto>> ConfirmAsync(Result<Owner> found, CancellationToken ct)
    {
        if (found.IsFailure) return found.Error!;
        var owner = found.Value;
        var allowed = MayEdit(owner);
        if (allowed.IsFailure) return allowed.Error!;
        var drafts = await LinesQuery(owner).Where(l => !l.Confirmed).ToListAsync(ct);
        if (drafts.Count == 0) return Error.Validation("materials.empty", "No hay materiales por confirmar.");

        var ids = drafts.Select(d => d.ProductId).Distinct().ToList();
        var products = await db.Products.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var locIds = drafts.Select(d => d.LocationId).Distinct().ToList();
        var locations = await db.Locations.Where(l => locIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, ct);
        var orderId = owner.Order?.Id ?? owner.Visit?.ServiceOrderId;
        var reservations = orderId is { } oid
            ? await db.StockReservations.Where(r => r.ServiceOrderId == oid && r.Status == ReservationStatus.Active).ToListAsync(ct)
            : [];
        var reference = owner.Code;
        var link = new MovementLink(orderId, owner.Visit?.Id);
        var now = clock.GetUtcNow();
        var me = access.UserId!.Value;

        foreach (var line in drafts)
        {
            var product = products[line.ProductId!.Value];
            var location = locations[line.LocationId!.Value];
            // Primero se cierran las reservas de este artículo: así su cantidad vuelve al disponible y la salida la toma.
            foreach (var reservation in reservations.Where(r => r.ProductId == line.ProductId && r.Status == ReservationStatus.Active))
            {
                var closed = await ledger.CloseReservationAsync(reservation, ReservationStatus.Consumed, reference, ct);
                if (closed.IsFailure) return closed.Error!;
            }
            var type = product.Kind == ItemKind.Supply ? MovementType.SupplyUse : MovementType.ServiceUse;
            var reason = product.Kind == ItemKind.Supply ? "Consumo de insumo" : "Usado en orden";
            var removed = await ledger.RemoveAsync(product, location, line.Quantity, type, reason, reference, [], ct,
                link: link, unitCost: product.Cost);
            if (removed.IsFailure) return removed.Error!;
            var confirmed = line.Confirm(product.Cost, me, now);
            if (confirmed.IsFailure) return confirmed.Error!;
        }

        var charged = drafts.Sum(l => l.TotalPrice);
        var chargedOrder = owner.Order ?? (owner.Visit?.ServiceOrderId is { } linked
            ? await db.ServiceOrders.Include(o => o.Notes).FirstOrDefaultAsync(o => o.Id == linked, ct)
            : null);
        if (chargedOrder is not null)
        {
            var added = chargedOrder.AddMaterialsCharge(charged, me, now);
            if (added.IsFailure) return added.Error!;
            if (reservations.All(r => r.Status != ReservationStatus.Active)) chargedOrder.ClearWaitingForParts();
        }
        await db.SaveChangesAsync(ct);
        return await ReadAsync(owner, ct);
    }

    // ------------------------------------------------------------------ Reservas del presupuesto

    /// <summary>
    /// Al aprobar el presupuesto reserva los repuestos del borrador de materiales. Lo que no alcanza deja la orden con el
    /// indicador «Esperando repuesto» (no es un estado: la matriz de transiciones no lo contempla). No guarda.
    /// </summary>
    public async Task ReserveForApprovedQuoteAsync(ServiceOrder order, CancellationToken ct)
    {
        var drafts = await db.OrderMaterials.Where(m => m.ServiceOrderId == order.Id && m.ProductId != null && !m.Confirmed).ToListAsync(ct);
        if (drafts.Count == 0) return;
        var ids = drafts.Select(d => d.ProductId).Distinct().ToList();
        var products = await db.Products.Where(p => ids.Contains(p.Id) && p.Kind != ItemKind.Supply).ToDictionaryAsync(p => p.Id, ct);
        var active = await db.StockReservations.Where(r => r.ServiceOrderId == order.Id && r.Status == ReservationStatus.Active).ToListAsync(ct);
        var missing = new List<string>();
        foreach (var line in drafts.Where(d => d.ProductId.HasValue && products.ContainsKey(d.ProductId.Value)))
        {
            var already = active.Where(r => r.ProductId == line.ProductId).Sum(r => r.Quantity);
            var needed = line.Quantity - already;
            if (needed <= 0) continue;
            var product = products[line.ProductId!.Value];
            var location = await db.Locations.FirstOrDefaultAsync(l => l.Id == line.LocationId, ct);
            var level = location is null ? null : await db.StockLevels.FirstOrDefaultAsync(s => s.ProductId == product.Id && s.LocationId == location.Id, ct);
            if (location is null || level is null || level.Available < needed)
                location = await ledger.FindLocationWithStockAsync(product.Id, needed, order.BranchId, ct);
            if (location is null)
            {
                missing.Add(product.Name);
                continue;
            }
            var reserved = await ledger.ReserveAsync(product, location, needed, order.Id, order.Code, ct);
            if (reserved.IsFailure) missing.Add(product.Name);
        }
        if (missing.Count > 0) order.MarkWaitingForParts($"Espera «{string.Join("», «", missing)}» (sin stock)");
        else order.ClearWaitingForParts();
    }

    /// <summary>Libera las reservas activas de la orden (presupuesto rechazado u orden cancelada). No guarda.</summary>
    public async Task ReleaseReservationsAsync(ServiceOrder order, CancellationToken ct)
    {
        var active = await db.StockReservations.Where(r => r.ServiceOrderId == order.Id && r.Status == ReservationStatus.Active).ToListAsync(ct);
        foreach (var reservation in active) await ledger.CloseReservationAsync(reservation, ReservationStatus.Released, order.Code, ct);
        order.ClearWaitingForParts();
    }

    // ------------------------------------------------------------------ Internos

    private Result MayEdit(Owner owner)
    {
        if (!access.CanUseMaterials || owner.Order is { } order && !access.CanPrice(order)) return InventoryAccess.Denied;
        if (!access.CanUseAnyOrder && owner.Technician != access.UserId) return NotYours;
        if (owner.Visit is { Status: not VisitStatus.Started })
            return Error.Conflict("visit.materials", "Registra los materiales mientras estés en sitio.");
        if (owner.Order is { IsClosed: true }) return Error.Conflict("service.closed", "La orden ya fue entregada y no se puede modificar.");
        return Result.Success();
    }

    private IQueryable<OrderMaterial> LinesQuery(Owner owner) => owner.Visit is { } visit
        ? db.OrderMaterials.Where(m => m.VisitId == visit.Id)
        : db.OrderMaterials.Where(m => m.ServiceOrderId == owner.Order!.Id && m.VisitId == null && m.ProductId != null && m.LocationId != null);

    private async Task<Result<Owner>> OrderOwnerAsync(Guid id, CancellationToken ct)
    {
        if (!access.CanView) return InventoryAccess.Denied;
        var order = await db.ServiceOrders.Include(o => o.Notes).FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order is null) return OrderMissing;
        if (!access.CanUseAnyOrder && !access.CanSeeCosts && order.TechnicianUserId != access.UserId) return NotYours;
        var onSite = order.DeviceType == "EnSitio";
        var device = onSite ? $"Servicio en sitio · {order.Model}" : string.Join(" ", new[] { order.DeviceType, order.Brand, order.Model }.Where(s => s != ""));
        return new Owner(order, null, order.TechnicianUserId, onSite, order.Code, device, order.CustomerId, order.ServiceType, order.ServiceValue);
    }

    private async Task<Result<Owner>> VisitOwnerAsync(Guid id, CancellationToken ct)
    {
        if (!access.CanView) return InventoryAccess.Denied;
        var visit = await db.Visits.FirstOrDefaultAsync(v => v.Id == id, ct);
        if (visit is null) return VisitMissing;
        if (!access.CanUseAnyOrder && visit.AssignedUserId != access.UserId) return NotYours;
        var order = visit.ServiceOrderId is { } oid ? await db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == oid, ct) : null;
        return new Owner(null, visit, visit.AssignedUserId, true, $"V-{visit.Number:D3}", visit.VisitType ?? "Visita en sitio", visit.CustomerId,
            order?.ServiceType ?? visit.VisitType, order?.ServiceValue ?? visit.CollectBalance);
    }

    /// <summary>En sitio (o visita) sale del kit del técnico; en taller, de la bodega.</summary>
    private async Task<Location?> DefaultLocationAsync(Owner owner, CancellationToken ct)
    {
        if (owner.OnSite)
        {
            var kit = await db.Locations.FirstOrDefaultAsync(l => l.IsActive && l.Type == LocationType.TechnicianKit && l.ResponsibleUserId == owner.Technician, ct);
            if (kit is not null) return kit;
        }
        return await inventory.MainWarehouseAsync(ct);
    }

    private async Task<Result<MaterialesDto>> ReadAsync(Result<Owner> found, CancellationToken ct)
    {
        if (found.IsFailure) return found.Error!;
        var owner = found.Value;
        var lines = await LinesQuery(owner).AsNoTracking().OrderBy(l => l.Id).ToListAsync(ct);
        var defaultLocation = await DefaultLocationAsync(owner, ct);
        string? recipeName = null;
        var suggested = new List<OrderMaterial>();
        if (lines.Count == 0 && owner.ServiceType is { } type && defaultLocation is not null &&
            await db.ServiceRecipes.AsNoTracking().Include(r => r.Lines).FirstOrDefaultAsync(r => r.ServiceType == type, ct) is { } recipe)
        {
            recipeName = recipe.ServiceType;
            var recipeIds = recipe.Lines.Select(l => l.ProductId).ToList();
            var recipeProducts = await db.Products.AsNoTracking().Where(p => recipeIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
            foreach (var line in recipe.Lines.Where(l => recipeProducts.ContainsKey(l.ProductId)))
            {
                var p = recipeProducts[line.ProductId];
                var draft = OrderMaterial.Draft(owner.Order?.CompanyId ?? owner.Visit!.CompanyId, owner.Order?.Id, owner.Visit?.Id, p.Id,
                    defaultLocation.Id, line.Quantity, p.Cost, p.CashPrice, p.IsBillable, suggested: true);
                if (draft.IsSuccess) suggested.Add(draft.Value);
            }
        }
        else if (lines.Any(l => l.Suggested)) recipeName = owner.ServiceType;

        var shown = lines.Count > 0 ? lines : suggested;
        var ids = shown.Select(l => l.ProductId).Distinct().ToList();
        var products = await db.Products.IgnoreQueryFilters([QueryFilterNames.SoftDelete]).AsNoTracking().Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);
        var locationOptions = (await inventory.Locations(ct)).Value;
        var locationNames = await db.Locations.IgnoreQueryFilters([QueryFilterNames.SoftDelete]).ToDictionaryAsync(l => l.Id, l => l.Name, ct);
        var levels = await db.StockLevels.AsNoTracking().Where(s => ids.Contains(s.ProductId)).ToListAsync(ct);
        var orderId = owner.Order?.Id ?? owner.Visit?.ServiceOrderId;
        var reservedHere = orderId is { } oid
            ? await db.StockReservations.AsNoTracking().Where(r => r.ServiceOrderId == oid && r.Status == ReservationStatus.Active).ToListAsync(ct)
            : [];
        var costs = access.CanSeeCosts;

        var rows = shown.Select(l =>
        {
            var p = products[l.ProductId!.Value];
            // Lo reservado para esta misma orden cuenta como disponible para ella.
            var available = levels.Where(s => s.ProductId == l.ProductId && s.LocationId == l.LocationId).Sum(s => s.Available) +
                            reservedHere.Where(r => r.ProductId == l.ProductId && r.LocationId == l.LocationId).Sum(r => r.Quantity);
            return new MaterialLinea(lines.Count > 0 ? l.Id : null, p.Id, p.Code, p.Name, p.Kind, p.Unit, p.AllowsDecimals, p.Icon, l.LocationId!.Value,
                locationNames.GetValueOrDefault(l.LocationId.Value, "Ubicación"), l.Quantity, available, costs ? l.UnitCost : null, l.UnitPrice,
                l.Charged, l.Suggested, l.Confirmed);
        }).ToList();
        var summary = MaterialsSummary.Of(shown, owner.Labor);
        var customer = await db.Customers.IgnoreQueryFilters([QueryFilterNames.SoftDelete]).AsNoTracking()
            .Where(c => c.Id == owner.CustomerId).Select(c => c.Name).FirstOrDefaultAsync(ct) ?? "Cliente";
        var types = await db.ServiceRecipes.AsNoTracking().OrderBy(r => r.ServiceType).Select(r => r.ServiceType).ToListAsync(ct);
        var confirmed = lines.Count > 0 && lines.All(l => l.Confirmed);
        var editable = MayEdit(owner).IsSuccess;
        var fallback = defaultLocation is null
            ? new UbicacionOpcion(Guid.Empty, "Sin ubicación", LocationType.Warehouse, null, null)
            : new UbicacionOpcion(defaultLocation.Id, defaultLocation.Name, defaultLocation.Type, defaultLocation.ResponsibleUserId, null);

        return new MaterialesDto(owner.Order?.Id, owner.Visit?.Id, owner.Code, owner.Device, customer, owner.ServiceType, recipeName, fallback,
            locationOptions, confirmed, editable, costs, owner.Order?.WaitingForParts ?? false, rows,
            new MaterialesResumen(summary.ChargedMaterials, summary.Labor, summary.CustomerTotal, costs ? summary.MaterialsCost : null,
                costs ? summary.Margin : null), types);
    }
}

