using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Catalog;
using Nexo.Domain.Common;
using Nexo.Domain.Inventory;
using Nexo.Domain.Platform;

namespace Nexo.Application.Inventory;

/// <summary>Enlace opcional de un movimiento con una orden de servicio o una visita.</summary>
public sealed record MovementLink(Guid? ServiceOrderId, Guid? VisitId)
{
    public static MovementLink None { get; } = new(null, null);
}

/// <summary>
/// Único punto que cambia existencias. Cada cambio deja un movimiento en el kardex y respeta los números de serie.
/// Lo usan el ingreso de mercadería, salidas, traslados, tomas físicas, servicio técnico, compras, ventas, reservas y
/// materiales de órdenes y visitas. No guarda: quien lo llama confirma todo en un solo SaveChanges (misma transacción).
/// La concurrencia la cuida el xmin de <see cref="StockLevel"/>: si dos personas usan la última unidad a la vez, el segundo
/// SaveChanges falla con conflicto y el stock nunca queda en −1.
/// </summary>
public sealed class StockLedger(IAppDbContext db, ITenantContext tenant, ICurrentUser user, TimeProvider clock)
{
    private bool? _allowNegative;
    private readonly Dictionary<Guid, decimal> _pending = [];

    public async Task<Result> AddAsync(Product product, Location location, decimal quantity, MovementType type, string reason,
        string? reference, decimal? unitCost, IReadOnlyCollection<string> serials, CancellationToken ct, Guid? fromLocationId = null,
        MovementLink? link = null)
    {
        var valid = product.ValidateQuantity(quantity);
        if (valid.IsFailure) return valid;
        var check = await ValidateNewSerialsAsync(product, quantity, serials, ct);
        if (check.IsFailure) return check;

        if (type == MovementType.Entry && unitCost is { } cost)
            product.ApplyPurchaseCost(await TotalStockAsync(product.Id, ct), quantity, cost);
        (await LevelAsync(product.Id, location.Id, ct)).Add(quantity);
        Track(product.Id, quantity);
        foreach (var serial in Normalize(serials))
            db.SerialUnits.Add(SerialUnit.Create(CompanyId, product.Id, serial, location.Id));
        Log(type, product.Id, quantity, fromLocationId, location.Id, reason, reference, unitCost, serials, link);
        return Result.Success();
    }

    public async Task<Result> RemoveAsync(Product product, Location location, decimal quantity, MovementType type, string reason,
        string? reference, IReadOnlyCollection<string> serials, CancellationToken ct, SerialStatus releaseAs = SerialStatus.Removed,
        MovementLink? link = null, decimal? unitCost = null)
    {
        var valid = product.ValidateQuantity(quantity);
        if (valid.IsFailure) return valid;
        var units = await SerialsAtAsync(product, location, quantity, serials, ct);
        if (units.IsFailure) return units.Error!;

        var removed = (await LevelAsync(product.Id, location.Id, ct)).Remove(quantity, location.Name, await AllowNegativeAsync(ct));
        if (removed.IsFailure) return removed;
        foreach (var unit in units.Value) unit.Release(releaseAs);
        Track(product.Id, -quantity);
        Log(type, product.Id, quantity, location.Id, null, reason, reference, unitCost, serials, link);
        return Result.Success();
    }

    public async Task<Result> TransferAsync(Product product, Location from, Location to, decimal quantity, string reason, string? reference,
        IReadOnlyCollection<string> serials, CancellationToken ct)
    {
        if (from.Id == to.Id) return Error.Validation("stock.same_location", "Elige ubicaciones distintas.");
        var valid = product.ValidateQuantity(quantity);
        if (valid.IsFailure) return valid;
        var units = await SerialsAtAsync(product, from, quantity, serials, ct);
        if (units.IsFailure) return units.Error!;

        var removed = (await LevelAsync(product.Id, from.Id, ct)).Remove(quantity, from.Name, await AllowNegativeAsync(ct));
        if (removed.IsFailure) return removed;
        (await LevelAsync(product.Id, to.Id, ct)).Add(quantity);
        foreach (var unit in units.Value) unit.MoveTo(to.Id);
        Log(MovementType.Transfer, product.Id, quantity, from.Id, to.Id, reason, reference, null, serials, null);
        return Result.Success();
    }

    /// <summary>
    /// Aplica la diferencia de una toma física (contado − registrado al iniciar), de modo que las ventas hechas durante el
    /// conteo no se pierdan. Queda como ajuste en el kardex.
    /// </summary>
    public async Task AdjustAsync(Guid productId, Guid locationId, decimal difference, string reason, string reference, CancellationToken ct)
    {
        if (difference == 0) return;
        var level = await LevelAsync(productId, locationId, ct);
        level.Set(level.Quantity + difference, await AllowNegativeAsync(ct));
        Log(MovementType.Adjustment, productId, difference, null, locationId, reason, reference, null, [], null);
    }

    /// <summary>Aparta stock para una orden: sube «reservado» y deja un movimiento de reserva (no cambia la cantidad).</summary>
    public async Task<Result<StockReservation>> ReserveAsync(Product product, Location location, decimal quantity, Guid serviceOrderId,
        string reference, CancellationToken ct)
    {
        var level = await LevelAsync(product.Id, location.Id, ct);
        var reserved = level.Reserve(quantity, location.Name);
        if (reserved.IsFailure) return reserved.Error!;
        var reservation = StockReservation.Create(CompanyId, product.Id, location.Id, serviceOrderId, quantity, clock.GetUtcNow());
        db.StockReservations.Add(reservation);
        Log(MovementType.Reserve, product.Id, quantity, location.Id, null, "Reserva para orden", reference, null, [],
            new MovementLink(serviceOrderId, null));
        return reservation;
    }

    /// <summary>Cierra una reserva: la libera (cancelación) o la marca consumida (la salida real se registra aparte).</summary>
    public async Task<Result> CloseReservationAsync(StockReservation reservation, ReservationStatus status, string reference, CancellationToken ct)
    {
        var closed = reservation.Close(status, clock.GetUtcNow());
        if (closed.IsFailure) return closed;
        (await LevelAsync(reservation.ProductId, reservation.LocationId, ct)).Release(reservation.Quantity);
        if (status == ReservationStatus.Released)
            Log(MovementType.ReleaseReservation, reservation.ProductId, reservation.Quantity, reservation.LocationId, null,
                "Liberación de reserva", reference, null, [], new MovementLink(reservation.ServiceOrderId, null));
        return Result.Success();
    }

    /// <summary>Primera ubicación activa con existencias disponibles suficientes (prefiere la sucursal indicada y las bodegas).</summary>
    public async Task<Location?> FindLocationWithStockAsync(Guid productId, decimal quantity, Guid? preferredBranchId, CancellationToken ct)
    {
        var candidates = await db.StockLevels.Where(s => s.ProductId == productId && s.Quantity - s.Reserved >= quantity)
            .Join(db.Locations.Where(l => l.IsActive && l.Type != LocationType.TechnicianKit), s => s.LocationId, l => l.Id, (s, l) => l)
            .ToListAsync(ct);
        return candidates.OrderBy(l => l.BranchId == preferredBranchId ? 0 : 1).ThenBy(l => l.Type).FirstOrDefault();
    }

    public async Task<bool> AllowNegativeAsync(CancellationToken ct) =>
        _allowNegative ??= await db.InventorySettings.Select(s => (bool?)s.AllowNegativeStock).FirstOrDefaultAsync(ct) ?? false;

    private Guid CompanyId => tenant.CompanyId ?? throw new InvalidOperationException("No hay empresa activa.");

    private async Task<decimal> TotalStockAsync(Guid productId, CancellationToken ct)
    {
        // Lo guardado más lo que esta misma operación ya movió (varias líneas del mismo artículo en una entrada).
        var stored = await db.StockLevels.Where(s => s.ProductId == productId).SumAsync(s => s.Quantity, ct);
        return stored + _pending.GetValueOrDefault(productId);
    }

    private void Track(Guid productId, decimal delta) => _pending[productId] = _pending.GetValueOrDefault(productId) + delta;

    private async Task<StockLevel> LevelAsync(Guid productId, Guid locationId, CancellationToken ct)
    {
        var level = db.StockLevels.Local.FirstOrDefault(s => s.ProductId == productId && s.LocationId == locationId)
                    ?? await db.StockLevels.FirstOrDefaultAsync(s => s.ProductId == productId && s.LocationId == locationId, ct);
        if (level is null)
        {
            level = StockLevel.Create(CompanyId, productId, locationId);
            db.StockLevels.Add(level);
        }
        return level;
    }

    private async Task<Result> ValidateNewSerialsAsync(Product product, decimal quantity, IReadOnlyCollection<string> serials, CancellationToken ct)
    {
        var list = Normalize(serials);
        if (list.Count == 0) return Result.Success();
        if (!product.TracksSerial) return Error.Validation("stock.serial_not_tracked", $"{product.Name} no se controla por número de serie.");
        if (list.Count != quantity)
            return Error.Validation("stock.serial_count", $"Las series de {product.Name} no coinciden con la cantidad.");
        if (list.Distinct().Count() != list.Count) return Error.Validation("stock.serial_duplicated", "Hay series repetidas.");
        var existing = await db.SerialUnits.Where(s => s.ProductId == product.Id && list.Contains(s.Serial) && s.Status == SerialStatus.InStock)
            .Select(s => s.Serial).ToListAsync(ct);
        return existing.Count > 0
            ? Error.Conflict("stock.serial_exists", $"Ya hay en stock la serie {string.Join(", ", existing)}.")
            : Result.Success();
    }

    private async Task<Result<List<SerialUnit>>> SerialsAtAsync(Product product, Location location, decimal quantity,
        IReadOnlyCollection<string> serials, CancellationToken ct)
    {
        var list = Normalize(serials);
        if (list.Count == 0) return new List<SerialUnit>();
        if (list.Count != quantity)
            return Error.Validation("stock.serial_count", $"Las series de {product.Name} no coinciden con la cantidad.");
        var units = await db.SerialUnits.Where(s => s.ProductId == product.Id && list.Contains(s.Serial) &&
                                                     s.Status == SerialStatus.InStock && s.LocationId == location.Id).ToListAsync(ct);
        var missing = list.Except(units.Select(u => u.Serial)).ToList();
        return missing.Count > 0
            ? Error.Validation("stock.serial_not_here", $"La serie {string.Join(", ", missing)} no está en {location.Name}.")
            : units;
    }

    private void Log(MovementType type, Guid productId, decimal quantity, Guid? from, Guid? to, string reason, string? reference,
        decimal? unitCost, IReadOnlyCollection<string> serials, MovementLink? link) =>
        db.StockMovements.Add(StockMovement.Create(CompanyId, type, productId, quantity, from, to, reason, reference, unitCost,
            Normalize(serials), clock.GetUtcNow(), user.UserId).ForOrder(link?.ServiceOrderId, link?.VisitId));

    private static List<string> Normalize(IReadOnlyCollection<string> serials) =>
        [.. serials.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim().ToUpperInvariant())];
}

public static class StockStatus
{
    public const string Available = "Available";
    public const string Low = "Low";
    public const string Out = "Out";

    public static string Of(decimal quantity, decimal minStock) => quantity <= 0 ? Out : quantity < minStock ? Low : Available;
}
