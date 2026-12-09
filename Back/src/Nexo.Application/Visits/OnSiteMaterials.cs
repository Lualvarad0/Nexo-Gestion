using Microsoft.EntityFrameworkCore;
using Nexo.Application.Inventory;
using Nexo.Domain.Catalog;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Inventory;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;
using Nexo.Domain.Visits;

namespace Nexo.Application.Visits;

public sealed record OnSiteMaterial(Guid ArticuloId, decimal Cantidad);
public sealed record OnSiteStock(Guid Id, string Nombre, decimal Precio, decimal Kit, decimal Bodega, bool Decimales);

public sealed partial class FieldVisits
{
    public async Task<Result<IReadOnlyList<OnSiteStock>>> MaterialOptions(string? q, Guid? technicianId, CancellationToken ct)
    {
        if (!Active || user.Role is not { } role || !RolePermissions.Has(role, Module.Service, PermissionAction.Create) ||
            technicianId.HasValue && technicianId != user.UserId && !Admin) return Forbidden;
        var search = q?.Trim().ToLower() ?? "";
        var technician = technicianId ?? user.UserId;
        var specific = Guid.TryParse(search, out var parsed) ? parsed : (Guid?)null;
        var products = await db.Products.AsNoTracking().Where(p => p.IsActive && p.Kind != ItemKind.Tool &&
            (specific.HasValue ? p.Id == specific : p.Name.ToLower().Contains(search) || p.Code.ToLower().Contains(search))).OrderBy(p => p.Name).Take(15).ToListAsync(ct);
        var ids = products.Select(p => p.Id).ToArray();
        var supplies = await (from s in db.StockLevels.AsNoTracking()
            join l in db.Locations.AsNoTracking() on s.LocationId equals l.Id
            where ids.Contains(s.ProductId) && l.IsActive &&
                (l.Type == LocationType.Warehouse || l.Type == LocationType.TechnicianKit && l.ResponsibleUserId == technician)
            select new { s.ProductId, s.Quantity, s.Reserved, l.Type }).ToListAsync(ct);
        return Result.Success<IReadOnlyList<OnSiteStock>>(products.Select(p => new OnSiteStock(p.Id, p.Name,
            p.IsBillable ? p.CashPrice : 0, supplies.Where(s => s.ProductId == p.Id && s.Type == LocationType.TechnicianKit).Sum(s => s.Quantity - s.Reserved),
            supplies.Where(s => s.ProductId == p.Id && s.Type == LocationType.Warehouse).Sum(s => s.Quantity - s.Reserved), p.AllowsDecimals)).ToArray());
    }

    private async Task<Result> ReserveOnSite(Visit visit, ServiceOrder order, IReadOnlyList<OnSiteMaterial> lines, CancellationToken ct)
    {
        if (lines.Count > 25 || lines.Select(l => l.ArticuloId).Distinct().Count() != lines.Count)
            return Error.Validation("visit.materials", "Agrega hasta 25 artículos distintos.");
        foreach (var line in lines.OrderBy(l => l.ArticuloId))
        {
            var product = await db.Products.SingleOrDefaultAsync(p => p.Id == line.ArticuloId && p.IsActive && p.Kind != ItemKind.Tool, ct);
            if (product is null) return Error.Validation("visit.material", "Un artículo ya no está disponible.");
            var valid = product.ValidateQuantity(line.Cantidad);
            if (valid.IsFailure) return valid.Error!;
            var location = await (from s in db.StockLevels
                join l in db.Locations on s.LocationId equals l.Id
                where s.ProductId == product.Id && s.Quantity - s.Reserved >= line.Cantidad && l.IsActive &&
                    (l.Type == LocationType.Warehouse || l.Type == LocationType.TechnicianKit && l.ResponsibleUserId == visit.AssignedUserId)
                orderby l.Type == LocationType.TechnicianKit descending, l.Name
                select l).FirstOrDefaultAsync(ct);
            if (location is null) return Error.Conflict("visit.stock", $"No hay existencias suficientes de {product.Name}.");
            var reservation = await ledger.ReserveAsync(product, location, line.Cantidad, order.Id, order.Code, ct);
            if (reservation.IsFailure) return reservation.Error!;
            var draft = OrderMaterial.Draft(visit.CompanyId, order.Id, visit.Id, product.Id,
                location.Id, line.Cantidad, product.Cost, product.CashPrice, product.IsBillable, false);
            if (draft.IsFailure) return draft.Error!;
            db.OrderMaterials.Add(draft.Value);
        }
        return Result.Success();
    }
}
