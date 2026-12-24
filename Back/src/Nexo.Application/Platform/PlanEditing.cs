using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Emails;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;

namespace Nexo.Application.Platform;

/// <summary>Crea un plan (sin <see cref="Key"/>) o edita uno. Un límite vacío significa «sin límite».</summary>
public sealed record SavePlanCommand(string Name, string Tagline, string Color, decimal MonthlyPrice, decimal YearlyPrice, int? MaxUsers, int? MaxBranches,
    int? StorageGb, int? OrdersPerMonth, int SupportHours, IReadOnlyList<PlanModule>? Modules)
{
    public string? Key { get; init; }
}

public sealed record SetGraceCommand(int Users, int Days);

public sealed record PlanHistoryQuery(Guid CompanyId);

public sealed record PlanHistoryItem(DateTimeOffset At, string By, string Description, string? Reason, IReadOnlyList<AuditChange> Changes);

internal sealed class SavePlanHandler(ISystemDbContext db, ICurrentUser user, TimeProvider clock, ITemplateMailer mailer, IAppLinks links, ICompanyModuleCache cache)
    : IHandler<SavePlanCommand, PlanItem>
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-EC");

    public async Task<Result<PlanItem>> Handle(SavePlanCommand c, CancellationToken ct)
    {
        var content = new PlanContent(c.Name ?? "", c.Tagline ?? "", c.Color ?? "", c.MonthlyPrice, c.YearlyPrice, c.MaxUsers, c.MaxBranches, c.StorageGb, c.OrdersPerMonth,
            c.SupportHours, c.Modules ?? []);
        var name = content.Name.Trim();
        if (await db.Plans.AnyAsync(p => p.Key != c.Key && p.Name.ToLower() == name.ToLower(), ct)) return Error.Conflict("plan.name_taken", "Ya hay un plan con ese nombre.");
        var now = clock.GetUtcNow();
        if (c.Key is null)
        {
            var position = await db.Plans.MaxAsync(p => (int?)p.Position, ct) ?? 0;
            var created = Plan.Create($"plan-{Guid.NewGuid():N}"[..13], position + 1, content);
            if (created.IsFailure) return created.Error!;
            db.Plans.Add(created.Value);
            Audit("plan.created", $"Creó el plan {created.Value.Name}.", created.Value, Changes(null, Describe(created.Value)), now);
            await db.SaveChangesAsync(ct);
            return PlanItem.From(created.Value);
        }

        if (await db.Plans.FirstOrDefaultAsync(p => p.Key == c.Key, ct) is not { } plan) return PlatformShared.PlanNotFound;
        var before = Describe(plan);
        var updated = plan.Update(content);
        if (updated.IsFailure) return updated.Error!;
        var price = (Monthly: plan.NextMonthlyPrice ?? plan.MonthlyPrice, Yearly: plan.NextYearlyPrice ?? plan.YearlyPrice);
        var newPrice = price != (content.MonthlyPrice, content.YearlyPrice);
        var announced = false;
        if (newPrice)
        {
            // Sin cobros nadie paga todavía: el precio rige de inmediato y no hay a quién avisar.
            announced = await db.PlatformSettings.AsNoTracking().Select(s => s.BillingActive).SingleAsync(ct);
            if (announced) plan.AnnouncePrice(content.MonthlyPrice, content.YearlyPrice, now.AddDays(Plan.PriceNoticeDays));
            else plan.SetPrice(content.MonthlyPrice, content.YearlyPrice);
        }
        var changes = Changes(before, Describe(plan));
        if (changes.Count == 0) return PlanItem.From(plan);
        Audit("plan.updated", announced ? $"Editó el plan {plan.Name}. El precio nuevo rige desde el {When(plan)}." : $"Editó el plan {plan.Name}.", plan, changes, now);
        await db.SaveChangesAsync(ct);

        var companies = await db.Companies.AsNoTracking().Where(x => x.PlanKey == plan.Key).ToListAsync(ct);
        foreach (var company in companies) cache.Forget(company.Id);
        if (announced)
            foreach (var company in companies.Where(Billing.Pays))
                await mailer.SendAsync(CompanyEmail.Create(EmailTemplates.PlanPrice, company, company.ContactEmail, company.ContactName, links.Page("/app/configuracion/plan"),
                    [new("Precio actual", $"{Money(plan.MonthlyPrice)} al mes o {Money(plan.YearlyPrice)} al año, más IVA"),
                        new("Precio nuevo", $"{Money(content.MonthlyPrice)} al mes o {Money(content.YearlyPrice)} al año, más IVA"), new("Rige desde", When(plan))]), ct);
        return PlanItem.From(plan);
    }

    private static string When(Plan plan) => PlanLabels.Date(DateOnly.FromDateTime(plan.NextPriceAt!.Value.ToOffset(TimeSpan.FromHours(-5)).DateTime));

    private static string Money(decimal value) => "$" + value.ToString(decimal.Truncate(value) == value ? "N0" : "N2", Spanish);

    private static (string Field, string Value)[] Describe(Plan p) =>
    [
        ("Nombre", p.Name), ("Frase corta", p.Tagline), ("Color", p.Color), ("Precio mensual", Money(p.NextMonthlyPrice ?? p.MonthlyPrice)),
        ("Precio anual", Money(p.NextYearlyPrice ?? p.YearlyPrice)), ("Usuarios", Limit(p.MaxUsers)), ("Sucursales", Limit(p.MaxBranches)),
        ("Fotos y PDF", p.StorageGb is { } gb ? $"{gb} GB" : "Sin límite"), ("Órdenes por mes", Limit(p.OrdersPerMonth)), ("Respuesta de soporte", $"{p.SupportHours} h"),
        ("Módulos", string.Join(", ", Enum.GetValues<PlanModule>().Where(p.Includes).Select(Plan.Label))),
    ];

    private static string Limit(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "Sin límite";

    private static IReadOnlyList<AuditChange> Changes((string Field, string Value)[]? before, (string Field, string Value)[] after) =>
        PlatformShared.Changed([.. after.Select((a, i) => (a.Field, before?[i].Value, (string?)a.Value))]);

    private void Audit(string action, string text, Plan plan, IReadOnlyList<AuditChange> changes, DateTimeOffset now) =>
        db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, AuditCategory.DataChange, null, now, user.UserId, user.Name, action, text, "Plan", plan.Key,
            detail: new AuditDetail { Object = plan.Name, Changes = changes }));
}

internal sealed class SetGraceHandler(ISystemDbContext db, ICurrentUser user, TimeProvider clock) : IHandler<SetGraceCommand, BillingState>
{
    public async Task<Result<BillingState>> Handle(SetGraceCommand c, CancellationToken ct)
    {
        var settings = await db.PlatformSettings.SingleAsync(ct);
        var before = Text(settings);
        if (settings.SetGrace(c.Users, c.Days) is { IsFailure: true } failed) return failed.Error!;
        if (before != Text(settings))
        {
            db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, AuditCategory.DataChange, null, clock.GetUtcNow(), user.UserId, user.Name, "platform.grace_changed",
                $"Cambió la gracia al pasar el límite: {Text(settings)}.", "Platform", null,
                detail: new AuditDetail { Object = "la plataforma", Changes = [new("Gracia", before, Text(settings))] }));
            await db.SaveChangesAsync(ct);
        }
        return await Billing.ReadAsync(db, ct);
    }

    private static string Text(PlatformSettings s) => s.GraceUsers == 0 ? "sin gracia" : $"+{s.GraceUsers} {(s.GraceUsers == 1 ? "usuario" : "usuarios")} por {s.GraceDays} {(s.GraceDays == 1 ? "día" : "días")}";
}

internal sealed class PlanHistoryHandler(ISystemDbContext db) : IHandler<PlanHistoryQuery, IReadOnlyList<PlanHistoryItem>>
{
    public async Task<Result<IReadOnlyList<PlanHistoryItem>>> Handle(PlanHistoryQuery q, CancellationToken ct)
    {
        if (!await db.Companies.AnyAsync(c => c.Id == q.CompanyId, ct)) return PlatformShared.CompanyNotFound;
        var rows = await db.AuditLogs.AsNoTracking().Where(a => a.CompanyId == q.CompanyId && (a.Action == "company.plan_changed" || a.Action == "company.created"))
            .OrderByDescending(a => a.OccurredAt).ToListAsync(ct);
        return Result.Success<IReadOnlyList<PlanHistoryItem>>([.. rows.Select(a => new PlanHistoryItem(a.OccurredAt, a.UserName, a.Description, a.Reason, a.ReadChanges()))]);
    }
}
