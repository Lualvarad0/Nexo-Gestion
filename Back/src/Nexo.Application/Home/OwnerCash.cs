using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Sales;

namespace Nexo.Application.Home;

public sealed record OwnerCashQuery(Guid? BranchId);
public sealed record CashBranch(Guid Id, string Name);
public sealed record CashMethod(string Name, decimal Total, int Count);
public sealed record CashSession(Guid BranchId, string Branch, string Cashier, string Opens, decimal OpeningCash,
    decimal Expenses, decimal ExpectedCash);
public sealed record OwnerCash(IReadOnlyList<CashBranch> Branches, IReadOnlyList<CashSession> Sessions,
    IReadOnlyList<CashMethod> Methods, decimal Total, int Count, decimal Expenses);
public sealed record CashEntry(Guid BranchId, decimal Amount, string? Reason);
public sealed record CashAction(string Action, CashEntry Entry);

internal sealed class OwnerCashHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, IUserDirectory users, TimeProvider clock)
    : IHandler<OwnerCashQuery, OwnerCash>, IHandler<CashAction, Done>
{
    public async Task<Result<OwnerCash>> Handle(OwnerCashQuery query, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        if (!user.HasPermission(Module.Sales, PermissionAction.View))
            return Error.Forbidden("caja.acceso", "No tienes permiso para ver la caja.");
        if (!await OwnerHomeData.HasBranch(db, companyId, query.BranchId, ct)) return OwnerHomeData.InvalidBranch;
        var now = clock.GetUtcNow();
        var zoneId = await db.Companies.Where(c => c.Id == companyId).Select(c => c.TimeZone).SingleAsync(ct);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        var start = OwnerHomeData.Utc(TimeZoneInfo.ConvertTime(now, zone).Date, zone);
        var branches = await db.Branches.Where(b => b.CompanyId == companyId && b.IsActive).OrderBy(b => b.Name)
            .Select(b => new CashBranch(b.Id, b.Name)).ToListAsync(ct);
        var registers = await db.CashRegisters.Where(r => r.CompanyId == companyId && r.ClosedAt == null &&
            (query.BranchId == null || r.BranchId == query.BranchId)).OrderBy(r => r.OpenedAt).ToListAsync(ct);
        if (registers.Count == 0) return new OwnerCash(branches, [], [], 0, 0, 0);
        var names = await users.GetAsync(registers.Select(r => r.OpenedBy), ct);
        var activeBranches = registers.Select(r => r.BranchId).ToArray();
        var payments = await (
            from sale in OwnerHomeData.Sales(db, companyId, query.BranchId)
            join location in db.Locations on sale.LocationId equals location.Id
            where activeBranches.Contains(location.BranchId)
            from payment in sale.Payments
            where payment.At >= start && payment.At <= now
            select new { payment.Method, payment.Amount }).ToListAsync(ct);
        var methods = payments.GroupBy(p => Method(p.Method))
            .ToDictionary(g => g.Key, g => new CashMethod(g.Key, g.Sum(p => p.Amount), g.Count()));
        var details = new List<CashSession>();
        foreach (var register in registers)
        {
            var expenses = register.Expenses();
            details.Add(new CashSession(register.BranchId, branches.FirstOrDefault(b => b.Id == register.BranchId)?.Name ?? "Sucursal",
                names.GetValueOrDefault(register.OpenedBy)?.FullName ?? "Cajero",
                TimeZoneInfo.ConvertTime(register.OpenedAt, zone).ToString("HH:mm"),
                register.OpeningCash, expenses.Where(e => e.At >= start).Sum(e => e.Amount),
                await Expected(register, now, ct)));
        }
        return new OwnerCash(branches, details,
            [.. new[] { "Efectivo", "Tarjeta", "Transferencia", "Otros" }.Where(key => key != "Otros" || methods.ContainsKey(key))
                .Select(key => methods.GetValueOrDefault(key) ?? new CashMethod(key, 0, 0))],
            payments.Sum(p => p.Amount), payments.Count, details.Sum(r => r.Expenses));
    }

    public async Task<Result<Done>> Handle(CashAction action, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } company || user.UserId is not { } actor) return Guard.NoCompany;
        if (!user.HasPermission(Module.Sales, PermissionAction.Edit))
            return Error.Forbidden("caja.edicion", "No tienes permiso para operar la caja.");
        var entry = action.Entry;
        if (!await OwnerHomeData.HasBranch(db, company, entry.BranchId, ct)) return OwnerHomeData.InvalidBranch;
        if (entry.Amount is < 0 or > 999_999_999.99m || decimal.Round(entry.Amount, 2) != entry.Amount)
            return Error.Validation("caja.monto", "Ingresa un monto válido con hasta dos decimales.");

        var now = clock.GetUtcNow();
        var register = await db.CashRegisters.SingleOrDefaultAsync(r => r.CompanyId == company &&
            r.BranchId == entry.BranchId && r.ClosedAt == null, ct);
        if (action.Action == "open")
        {
            if (register != null) return Error.Conflict("caja.abierta", "Ya hay una caja abierta en esta sucursal.");
            db.CashRegisters.Add(CashRegister.Open(company, entry.BranchId, actor, now, entry.Amount));
        }
        else
        {
            if (register is null) return Error.Conflict("caja.cerrada", "La caja no está abierta.");
            if (action.Action == "expense")
            {
                var reason = entry.Reason?.Trim();
                if (entry.Amount <= 0 || string.IsNullOrEmpty(reason) || reason.Length > 250)
                    return Error.Validation("caja.gasto", "Indica el importe del gasto y un motivo de hasta 250 caracteres.");
                register.RecordExpense(entry.Amount, reason, now, actor);
            }
            else register.Close(entry.Amount, await Expected(register, now, ct), now, actor);
        }
        await db.SaveChangesAsync(ct);
        return new Done();
    }

    private async Task<decimal> Expected(CashRegister register, DateTimeOffset now, CancellationToken ct)
    {
        var payments = await OwnerHomeData.Sales(db, register.CompanyId, register.BranchId).SelectMany(s => s.Payments)
            .Where(p => p.At >= register.OpenedAt && p.At <= now)
            .Select(p => new { p.Method, p.Amount }).ToListAsync(ct);
        return register.OpeningCash + payments.Where(p => Method(p.Method) == "Efectivo").Sum(p => p.Amount)
            - register.Expenses().Sum(e => e.Amount);
    }

    private static string Method(string name)
    {
        if (name.Contains("efectivo", StringComparison.OrdinalIgnoreCase)) return "Efectivo";
        if (name.Contains("tarjeta", StringComparison.OrdinalIgnoreCase)) return "Tarjeta";
        if (name.Contains("transferencia", StringComparison.OrdinalIgnoreCase)) return "Transferencia";
        return "Otros";
    }
}
