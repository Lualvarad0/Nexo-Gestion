using System.Globalization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Emails;
using Nexo.Application.Team;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;

namespace Nexo.Application.Platform;

public sealed record SubscriptionItem(PlanPayment Payment, DateOnly Since, DateOnly? Until, PlanEnd? AtEnd, string Reason, DateTimeOffset AssignedAt)
{
    public static SubscriptionItem? From(Subscription? s) => s is null ? null : new(s.Payment, s.Since, s.Until, s.AtEnd, s.Reason, s.AssignedAt);
}

/// <summary>Asigna o cambia el plan de una empresa y cómo lo tiene. La prueba dura siempre <see cref="Subscription.TrialDays"/> días.</summary>
public sealed record AssignPlanCommand(string Plan, PlanPayment Payment, DateOnly? Until, PlanEnd? AtEnd, string Reason)
{
    public Guid CompanyId { get; init; }
}

public static class PlanLabels
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-EC");

    public static string Payment(PlanPayment payment) => payment switch
    {
        PlanPayment.Courtesy => "Cortesía",
        PlanPayment.Trial => "Prueba",
        _ => "Pagado",
    };

    public static string? End(PlanEnd? end) => end switch
    {
        PlanEnd.NotifyMe => "Avisarme antes",
        PlanEnd.MoveToBasic => "Pasar a Básico",
        PlanEnd.MoveToPaid => "Pasar a pagado cuando haya cobros",
        _ => null,
    };

    public static string Date(DateOnly date) => date.ToString("d 'de' MMMM 'de' yyyy", Spanish);

    /// <summary>«Cortesía hasta el 31 de marzo de 2027».</summary>
    public static string Terms(Subscription? s) => s is null ? "Sin plan" : s.Until is { } until ? $"{Payment(s.Payment)} hasta el {Date(until)}"
        : s.Payment == PlanPayment.Paid ? "Pagado" : $"{Payment(s.Payment)} sin fecha de término";
}

internal sealed class AssignPlanValidator : AbstractValidator<AssignPlanCommand>
{
    public AssignPlanValidator()
    {
        RuleFor(x => x.Plan).NotEmpty().WithMessage("Elige un plan.");
        RuleFor(x => x.Payment).IsInEnum().WithMessage("Elige la forma de pago.");
        RuleFor(x => x.AtEnd).IsInEnum().WithMessage("Elige qué pasa al terminar.");
        RuleFor(x => x.Reason).Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage("Escribe el motivo: queda en Auditoría.")
            .MaximumLength(300).WithMessage("El motivo admite hasta 300 caracteres.");
    }
}

/// <summary>Cambios de plan: la misma regla para el diálogo, el alta de empresas y los vencimientos automáticos.</summary>
public static class PlanChanges
{
    /// <summary>Aplica el plan y devuelve su registro para la Auditoría, con el motivo.</summary>
    public static AuditLog Apply(Company company, Plan plan, Subscription terms, DateTimeOffset now, Guid? userId, string userName)
    {
        var before = (Key: company.PlanKey, Name: company.Plan?.Name, Users: PlatformShared.UserLimit(company), Terms: company.Subscription);
        company.AssignPlan(plan, terms);
        var changes = PlatformShared.Changed(("Plan", before.Name, plan.Name),
            ("Forma de pago", before.Terms is { } old ? PlanLabels.Payment(old.Payment) : null, PlanLabels.Payment(terms.Payment)),
            ("Hasta", Until(before.Terms), Until(terms)), ("Al terminar", PlanLabels.End(before.Terms?.AtEnd), PlanLabels.End(terms.AtEnd)),
            ("Usuarios incluidos", before.Users, PlatformShared.UserLimit(company)));
        var text = before.Key is null ? $"Asignó el plan {plan.Name}." : before.Key != plan.Key ? $"Cambió el plan de {before.Name} a {plan.Name}."
            : $"Cambió las condiciones del plan {plan.Name}.";
        return AuditLog.Create(AuditScope.Platform, AuditCategory.DataChange, company.Id, now, userId, userName, "company.plan_changed", text,
            "Company", company.Id.ToString(), detail: new AuditDetail { Object = company.Name, Reason = terms.Reason, Changes = changes });
    }

    /// <summary>Correo al propietario. No lleva el motivo: es una nota interna.</summary>
    public static TemplateMail Mail(Company company, IAppLinks links) =>
        CompanyEmail.Create(EmailTemplates.PlanChanged, company, company.ContactEmail, company.ContactName, links.Page("/app/configuracion/plan"),
            [new("Condiciones", PlanLabels.Terms(company.Subscription))]);

    private static string? Until(Subscription? s) => s is null || s.Payment == PlanPayment.Paid ? null
        : s.Until?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "Sin fecha";
}

internal sealed class AssignPlanHandler(ISystemDbContext db, ICurrentUser user, TimeProvider clock, IInvitationQuotaLock quotaLock, ITemplateMailer mailer, IAppLinks links,
    ICompanyModuleCache cache) : IHandler<AssignPlanCommand, CompanyListItem>
{
    public async Task<Result<CompanyListItem>> Handle(AssignPlanCommand c, CancellationToken ct)
    {
        await using var tx = await quotaLock.AcquireAsync(db, c.CompanyId, ct);
        var company = await db.Companies.FirstOrDefaultAsync(x => x.Id == c.CompanyId, ct);
        if (company is null) return PlatformShared.CompanyNotFound;
        if (company.Status == CompanyStatus.Archived) return Error.Conflict("company.archived", "Restaura la empresa antes de cambiar su plan.");
        if (await db.Plans.FirstOrDefaultAsync(p => p.Key == c.Plan, ct) is not { } plan) return PlatformShared.PlanNotFound;
        var now = clock.GetUtcNow();
        var billing = await db.PlatformSettings.AsNoTracking().Select(s => s.BillingActive).SingleAsync(ct);
        var terms = Terms(c.Payment, c.Until, c.AtEnd, c.Reason, DateRules.Today(clock), now, billing);
        if (terms.IsFailure) return terms.Error!;
        db.AuditLogs.Add(PlanChanges.Apply(company, plan, terms.Value, now, user.UserId, user.Name));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        cache.Forget(company.Id);
        await mailer.SendAsync(PlanChanges.Mail(company, links), ct);
        return (await PlatformShared.ListAsync(db, db.Companies.Where(x => x.Id == company.Id), now, ct))[0];
    }

    internal static Result<Subscription> Terms(PlanPayment payment, DateOnly? until, PlanEnd? atEnd, string reason, DateOnly today, DateTimeOffset now, bool billing)
    {
        if (payment == PlanPayment.Paid)
            return billing ? Subscription.Paid(today, reason.Trim(), now) : Error.Conflict("plan.billing_off", "Los cobros están desactivados: asigna el plan como cortesía o prueba.");
        if (payment == PlanPayment.Trial) return Subscription.Trial(today, atEnd ?? PlanEnd.NotifyMe, reason.Trim(), now);
        if (DateRules.Check(DateField.Term, until, today) is { } invalid) return invalid;
        return Subscription.Courtesy(today, until, atEnd, reason.Trim(), now);
    }
}
