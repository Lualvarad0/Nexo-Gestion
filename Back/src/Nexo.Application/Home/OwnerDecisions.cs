using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Application.Team;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;

namespace Nexo.Application.Home;

public sealed record OwnerDecisionsQuery(Guid? BranchId);
public sealed record OwnerDecision(string Kind, Guid Id, string Title, string Detail, int? Quantity = null,
    Guid? LocationId = null, Guid? SupplierId = null);

internal sealed class OwnerDecisionsHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, TimeProvider clock)
    : IHandler<OwnerDecisionsQuery, IReadOnlyList<OwnerDecision>>
{
    public async Task<Result<IReadOnlyList<OwnerDecision>>> Handle(OwnerDecisionsQuery query, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        if (user.Role != CompanyRole.CompanyOwner || user.IsSupportSession)
            return Error.Forbidden("inicio.decisiones", "Solo el propietario puede ver estas decisiones.");
        if (!await OwnerHomeData.HasBranch(db, companyId, query.BranchId, ct)) return OwnerHomeData.InvalidBranch;

        var now = clock.GetUtcNow();
        var company = await db.Companies.AsNoTracking().SingleAsync(c => c.Id == companyId, ct);
        var decisions = new List<OwnerDecision>();
        if (user.HasPermission(Module.Service, PermissionAction.View))
        {
            var orders = OwnerHomeData.Orders(db, companyId, query.BranchId);
            var quoteCutoff = now.AddDays(-3);
            var pickupCutoff = now.AddDays(-30);
            var pending = await (
                from order in orders
                join customer in db.Customers on order.CustomerId equals customer.Id
                where (order.Status == ServiceOrderStatus.PendingApproval && order.QuoteState == "Enviado" &&
                       order.QuoteSentAt < quoteCutoff && order.QuoteAnsweredAt == null) ||
                      (order.Status == ServiceOrderStatus.ReadyForDelivery && order.ReadyAt < pickupCutoff)
                select new { order.Id, order.Number, order.Prefix, order.Status, order.QuoteSentAt, order.ReadyAt, customer.Name })
                .ToListAsync(ct);

            foreach (var row in pending.OrderBy(r => r.QuoteSentAt ?? r.ReadyAt))
            {
                var quote = row.Status == ServiceOrderStatus.PendingApproval;
                var since = (quote ? row.QuoteSentAt : row.ReadyAt)!.Value;
                var days = (int)(now - since).TotalDays;
                decisions.Add(new OwnerDecision(quote ? "quote" : "pickup", row.Id,
                    quote ? "Presupuesto sin respuesta" : "Equipo sin retirar",
                    $"{ServiceOrder.FormatCode(row.Number, row.Prefix)} · {row.Name} · {days} días"));
            }
        }

        if (user.HasPermission(Module.Inventory, PermissionAction.View) && user.HasPermission(Module.Purchases, PermissionAction.Create))
            decisions.AddRange(await Replenishment(companyId, query.BranchId, ct));

        var quota = await InvitationQuota.Read(db, company, now, ct);
        var used = quota.Used;
        if (quota.Limit is > 0 && used * 100m / quota.Limit.Value >= 85)
        {
            var percentage = Math.Round(used * 100m / quota.Limit.Value, 0);
            decisions.Add(quota.State switch
            {
                LimitState.Grace => new("plan", companyId, "Pasaste el límite de usuarios de tu plan", $"{used} de {quota.Limit} cupos" +
                    (quota.GraceEndsAt is { } ends ? $" · hasta el {PlanLabels.Date(DateOnly.FromDateTime(ends.ToOffset(TimeSpan.FromHours(-5)).DateTime))} puedes sumar hasta {quota.Limit + quota.Extra}" : "")),
                LimitState.GraceEnded => new("plan", companyId, "Tu plan no admite más usuarios", $"{used} de {quota.Limit} cupos · nadie pierde acceso, pero no puedes invitar a más personas"),
                _ => new("plan", companyId, "Límite de usuarios del plan", $"{used} de {quota.Limit} cupos ocupados · {percentage} %"),
            });
        }
        return decisions;
    }

    private async Task<IReadOnlyList<OwnerDecision>> Replenishment(Guid company, Guid? branch, CancellationToken ct)
    {
        var locations = db.Locations.Where(l => l.CompanyId == company && l.IsActive &&
            (branch == null || l.BranchId == branch));
        var stock = from level in db.StockLevels
                    join location in locations on level.LocationId equals location.Id
                    select level;
        var products = await db.Products.Where(p => p.CompanyId == company && p.IsActive && p.MinStock > 0 &&
                (branch == null || stock.Any(s => s.ProductId == p.Id)))
            .Select(p => new
            {
                p.Id, p.Name, p.Code, p.Supplier, p.MinStock,
                OnHand = stock.Where(s => s.ProductId == p.Id).Sum(s => s.Quantity),
            }).Where(p => p.OnHand < p.MinStock).OrderBy(p => p.OnHand - p.MinStock).ThenBy(p => p.Name).ToListAsync(ct);

        if (products.Count == 0) return [];
        var warehouses = await locations.Where(l => l.Type == LocationType.Warehouse)
            .Select(l => l.Id).Take(2).ToListAsync(ct);
        Guid? destination = warehouses.Count == 1 ? warehouses[0] : null;
        var suppliers = (await db.Suppliers.Where(s => s.CompanyId == company).Select(s => new { s.Id, s.Name }).ToListAsync(ct))
            .ToLookup(s => s.Name, StringComparer.OrdinalIgnoreCase);

        return products.Select(p =>
        {
            var matches = suppliers[p.Supplier];
            return new OwnerDecision("stock", p.Id, p.Name,
                $"{p.Code} · {p.OnHand:0.###} en stock · mínimo {p.MinStock:0.###}",
                (int)Math.Clamp(Math.Ceiling(p.MinStock - p.OnHand), 1, int.MaxValue),
                destination, matches.Count() == 1 ? matches.First().Id : null);
        }).ToList();
    }
}
