using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;

namespace Nexo.Application.Platform;

/// <summary>Estado de los cobros. <paramref name="Expected"/> es lo que entraría al mes con los planes pagados, sin cortesías ni pruebas.</summary>
public sealed record BillingState(bool Active, DateTimeOffset? ChangedAt, decimal Collected, decimal Expected, int PayingCompanies, int GraceUsers, int GraceDays);

public sealed record BillingQuery;

/// <summary>Enciende o apaga los cobros de toda la plataforma.</summary>
public sealed record SetBillingCommand(bool Active);

public static class Billing
{
    /// <summary>Si la empresa paga su plan: está activa, no es de prueba y no lo tiene por cortesía ni por prueba.</summary>
    public static bool Pays(Company c) => c is { Status: CompanyStatus.Active, IsTest: false, Subscription.Payment: PlanPayment.Paid };

    public static async Task<BillingState> ReadAsync(ISystemDbContext db, CancellationToken ct)
    {
        var settings = await db.PlatformSettings.AsNoTracking().SingleAsync(ct);
        var paying = (await db.Companies.AsNoTracking().Where(c => c.Status == CompanyStatus.Active && !c.IsTest).ToListAsync(ct)).Where(Pays).ToList();
        // Nexo todavía no tiene con qué cobrar: lo cobrado es cero también con el interruptor encendido.
        return new(settings.BillingActive, settings.BillingChangedAt, 0, paying.Sum(c => c.Plan!.MonthlyPrice), paying.Count, settings.GraceUsers, settings.GraceDays);
    }
}

internal sealed class BillingHandler(ISystemDbContext db) : IHandler<BillingQuery, BillingState>
{
    public async Task<Result<BillingState>> Handle(BillingQuery q, CancellationToken ct) => await Billing.ReadAsync(db, ct);
}

internal sealed class SetBillingHandler(ISystemDbContext db, ICurrentUser user, TimeProvider clock) : IHandler<SetBillingCommand, BillingState>
{
    public async Task<Result<BillingState>> Handle(SetBillingCommand c, CancellationToken ct)
    {
        var settings = await db.PlatformSettings.SingleAsync(ct);
        var now = clock.GetUtcNow();
        if (settings.SetBilling(c.Active, now) is { IsFailure: true } failed) return failed.Error!;
        db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, AuditCategory.DataChange, null, now, user.UserId, user.Name, "platform.billing_changed",
            c.Active ? "Activó los cobros de la plataforma." : "Desactivó los cobros de la plataforma.", "Platform", null, detail: new AuditDetail
            {
                Object = "la plataforma", Changes = [new("Cobros", c.Active ? "Desactivados" : "Activos", c.Active ? "Activos" : "Desactivados")],
            }));
        await db.SaveChangesAsync(ct);
        return await Billing.ReadAsync(db, ct);
    }
}
