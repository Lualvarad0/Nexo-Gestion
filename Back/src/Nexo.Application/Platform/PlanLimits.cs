using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;

namespace Nexo.Application.Platform;

public enum LimitState
{
    Ok,
    AtLimit,
    /// <summary>Pasó el límite y todavía está dentro del plazo de gracia.</summary>
    Grace,
    /// <summary>Sigue por encima del límite y la gracia terminó: nadie pierde acceso, pero no puede sumar a nadie.</summary>
    GraceEnded,
}

/// <summary>Reglas de los límites del plan, en un solo lugar para la empresa y para la plataforma.</summary>
public static class PlanLimits
{
    private const long Gigabyte = 1L << 30;

    /// <summary>Hasta cuándo dura la gracia. Nulo si todavía no empezó.</summary>
    public static DateTimeOffset? GraceEnds(Company company, PlatformSettings settings) => company.Subscription?.GraceStartedAt?.AddDays(settings.GraceDays);

    /// <param name="used">Personas activas más invitaciones vigentes.</param>
    public static LimitState State(Company company, int used, PlatformSettings settings, DateTimeOffset now) => company.EffectiveUserLimit() switch
    {
        null => LimitState.Ok,
        { } limit when used < limit => LimitState.Ok,
        { } limit when used == limit => LimitState.AtLimit,
        _ => settings.GraceUsers > 0 && (GraceEnds(company, settings) is not { } ends || ends > now) ? LimitState.Grace : LimitState.GraceEnded,
    };

    /// <summary>Lo que ocupan las fotos y firmas de órdenes y visitas.</summary>
    public static async Task<long> StorageBytesAsync(IAppDbContext db, Guid company, CancellationToken ct) =>
        await db.ServiceIntakeImages.Where(i => i.CompanyId == company).SumAsync(i => (long)i.Content.Length, ct) +
        await db.Visits.Where(v => v.CompanyId == company).SelectMany(v => v.Attachments).Where(a => a.Content != null).SumAsync(a => (long)a.Content!.Length, ct);

    public static Task<int> OrdersThisMonthAsync(IAppDbContext db, Guid company, DateTimeOffset now, CancellationToken ct)
    {
        var local = now.ToOffset(TimeSpan.FromHours(-5));
        var start = new DateTimeOffset(local.Year, local.Month, 1, 0, 0, 0, local.Offset).ToUniversalTime();
        return db.ServiceOrders.CountAsync(o => o.CompanyId == company && o.ReceivedAt >= start, ct);
    }

    public static async Task<Error?> CheckStorageAsync(IAppDbContext db, Guid company, long adding, CancellationToken ct)
    {
        if (adding <= 0 || (await PlanAsync(db, company, ct))?.StorageGb is not { } limit) return null;
        return await StorageBytesAsync(db, company, ct) + adding <= limit * Gigabyte ? null
            : Error.Conflict("plan.storage", $"Tu plan incluye {limit} GB para fotos y ya no queda espacio. Guarda sin fotos nuevas o mejora tu plan en Configuración.");
    }

    public static async Task<Error?> CheckOrdersAsync(IAppDbContext db, Guid company, DateTimeOffset now, CancellationToken ct)
    {
        if ((await PlanAsync(db, company, ct))?.OrdersPerMonth is not { } limit) return null;
        return await OrdersThisMonthAsync(db, company, now, ct) < limit ? null
            : Error.Conflict("plan.orders", $"Tu plan incluye {limit} órdenes al mes y ya las usaste. Mejora tu plan en Configuración para registrar más.");
    }

    /// <summary>Cuenta solo las sucursales activas que quedarían. Las que ya existen nunca se cierran por el límite.</summary>
    public static async Task<Error?> CheckBranchesAsync(IAppDbContext db, Guid company, int adding, CancellationToken ct)
    {
        if (adding <= 0 || (await PlanAsync(db, company, ct))?.MaxBranches is not { } limit) return null;
        return await db.Branches.CountAsync(b => b.CompanyId == company && b.IsActive, ct) + adding <= limit ? null
            : Error.Conflict("plan.branches", $"Tu plan incluye {limit} {(limit == 1 ? "sucursal" : "sucursales")}. Mejora tu plan en Configuración para sumar otra.");
    }

    private static async Task<Plan?> PlanAsync(IAppDbContext db, Guid company, CancellationToken ct) =>
        await (from c in db.Companies where c.Id == company join p in db.Plans on c.PlanKey equals p.Key select p).AsNoTracking().FirstOrDefaultAsync(ct);
}
