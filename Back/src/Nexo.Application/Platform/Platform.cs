using Nexo.Application.Team;
using System.Globalization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Emails;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;

namespace Nexo.Application.Platform;

// Área del superadministrador. Usa el contexto de sistema porque trabaja sobre todas las empresas, pero solo lee
// datos de cuentas (empresas, membresías, invitaciones, auditoría): nunca datos operativos.

public enum OwnerInvitationState { NotSent, Pending, Accepted, Expired, Revoked }

public sealed record CompanyListItem(
    Guid Id, string Name, string LegalName, string Slug, string Country, string? Plan, string? PlanName, CompanyStatus Status, string? StatusReason,
    string OwnerName, string OwnerEmail, DateTimeOffset CreatedAt, int Users, OwnerInvitationState Invitation,
    DateTimeOffset? InvitationSentAt, DateTimeOffset? InvitationExpiresAt, InventoryMode InventoryMode, int? UserLimit = null,
    int PendingInvitations = 0, BusinessActivity? Activity = null, DateTimeOffset? PlanAssignedAt = null,
    string? City = null, DateTimeOffset? LastActivity = null, bool IsTest = false)
{
    public string Estado => Status switch
    {
        CompanyStatus.Active => "activa",
        CompanyStatus.Pending => "por_activar",
        CompanyStatus.Suspended => "suspendida",
        _ => "archivada",
    };
    public SubscriptionItem? Subscription { get; init; }
    /// <summary>Si está al límite de usuarios, en gracia o con la gracia terminada. Cuenta también las invitaciones vigentes.</summary>
    public LimitState LimitState { get; init; }
    public DateTimeOffset? GraceEndsAt { get; init; }
    /// <summary>Cupo fijado a mano para esta empresa. Nulo: rige el del plan.</summary>
    public int? OwnUserLimit { get; init; }
    public string? InvitationUrl { get; init; }
    public string? TaxId { get; init; }
    public string? LogoBackground { get; init; }
    public string? LogoInitials { get; init; }
    public int Orders30Days { get; init; }
    public IReadOnlyList<int> Orders14Days { get; init; } = [];
    public int ActivationStep => Status != CompanyStatus.Pending ? 4 : Invitation switch
    {
        OwnerInvitationState.Accepted => 3,
        OwnerInvitationState.Pending or OwnerInvitationState.Expired => 2,
        _ => 1,
    };
    public bool InvitationExpired => Invitation == OwnerInvitationState.Expired;
    public string? Atencion => Status switch
    {
        CompanyStatus.Suspended => string.IsNullOrWhiteSpace(StatusReason) ? "Suspendida" : $"Suspendida: {StatusReason}",
        CompanyStatus.Pending when InvitationExpired => "Invitación vencida",
        CompanyStatus.Active when Users > UserLimit => $"Supera su plan: {Users} de {UserLimit} usuarios",
        CompanyStatus.Active when UserLimit is > 0 && Users * 100m / UserLimit.Value >= 85 =>
            $"Usa el {Math.Round(Users * 100m / UserLimit.Value)} % de sus usuarios",
        _ => null,
    };
}

public sealed record MonthCount(int Year, int Month, int Count, int RealCount, int TestCount);

public sealed record AuditEntryDto(
    Guid Id, DateTimeOffset At, string UserName, string Action, string Description, AuditCategory Category, Guid? CompanyId,
    string? CompanySlug, string? CompanyName = null);

public sealed record PlatformDashboard(
    int Active, int Pending, int Suspended, int Users, IReadOnlyList<MonthCount> CreatedPerMonth,
    IReadOnlyList<AuditEntryDto> RecentActions, IReadOnlyList<CompanyListItem> ExpiredInvitations);

public sealed record GetPlatformDashboardQuery;

public sealed record ListCompaniesQuery(string? Search, CompanyStatus? Status, DateOnly? CreatedFrom, bool IncludeTestSpaces = false);

public sealed record PlatformCompanyDirectory(IReadOnlyList<CompanyListItem> Items, int Total, int Page, int Size,
    IReadOnlyDictionary<string, int> StatusCounts, int HiddenTestCount = 0);
public sealed record ListCompanyDirectoryQuery(string? Search, CompanyStatus? Status, DateOnly? CreatedFrom,
    bool IncludeTestSpaces, int Page, int Size, string Sort, string? Plan = null, string? Activity = null, bool IncludeMetrics = false);

public sealed record GetCompanyQuery(Guid Id);

public sealed record SlugAvailabilityQuery(string Slug);

public sealed record SlugAvailability(string Slug, bool Available, string Suggestion);

public sealed record CreateCompanyCommand(
    string Name, string LegalName, string ContactName, string ContactEmail, string Country, InventoryMode InventoryMode,
    string? OperatorName, string? OperatorTaxId, string? OperatorContact, string Slug, string? Plan, BusinessActivity? Activity = null,
    PlanPayment Payment = PlanPayment.Trial, string? PlanReason = null);

public sealed record UpdateCompanyCommand(string Name, string LegalName, string ContactEmail, string Country, BusinessActivity? Activity = null)
{
    public Guid Id { get; init; }
}

public sealed record SuspendCompanyCommand(string Reason)
{
    public Guid Id { get; init; }
}

public sealed record ReactivateCompanyCommand(string? Note)
{
    public Guid Id { get; init; }
}

public sealed record ActivateCompanyCommand(Guid Id);

public sealed record SendOwnerInvitationCommand(string FullName, string Email, CompanyRole Role, string? Message, bool CopyOnly = false, string? Reason = null, bool PendingOnly = false)
{
    public Guid CompanyId { get; init; }
}

public sealed record RevokeOwnerInvitationCommand(Guid CompanyId);

public sealed record ListAuditQuery(string? Search, AuditCategory? Category, Guid? CompanyId, int Take = 200);

public static class CompanyLabels
{
    public static string Status(CompanyStatus status) => status switch
    {
        CompanyStatus.Active => "Activa",
        CompanyStatus.Pending => "Por activar",
        CompanyStatus.Suspended => "Suspendida",
        _ => "Archivada",
    };
}

internal static class PlatformShared
{
    public static Error CompanyNotFound => Error.NotFound("company.not_found", "No encontramos la empresa.");

    public static Error PlanNotFound => Error.Validation("plan.not_found", "Elige un plan de la lista.");

    public static string Plan(Company company) => company.Plan?.Name ?? "Sin plan";

    public static string InventoryLabel(InventoryMode mode) => mode switch
    {
        InventoryMode.ThirdPartyWarehouse => "bodega operada por otra entidad",
        InventoryMode.Mixed => "mixto",
        _ => "ubicaciones propias",
    };

    public static void Audit(this IAppDbContext db, ICurrentUser user, DateTimeOffset now, AuditCategory category, Guid? companyId,
        string action, string description, AuditDetail? detail = null) =>
        db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, category, companyId, now, user.UserId, user.Name, action, description,
            "Company", companyId?.ToString(), detail: detail));

    public static string UserLimit(Company company) => company.EffectiveUserLimit() is { } limit ? $"{limit} usuarios" : company.Plan is null ? "" : "Sin límite";

    /// <summary>Solo los campos que de verdad cambiaron.</summary>
    public static IReadOnlyList<AuditChange> Changed(params (string Field, string? Before, string? After)[] fields) =>
        [.. fields.Where(f => (f.Before ?? "") != (f.After ?? "")).Select(f => new AuditChange(f.Field, f.Before, f.After))];

    public static string? ActivityLabel(BusinessActivity? activity) => activity switch
    {
        null => null,
        BusinessActivity.MobileRepair => "Reparación de celulares",
        BusinessActivity.ComputerRepair => "Reparación de computadoras",
        BusinessActivity.ElectronicsRetail => "Venta de electrónica",
        BusinessActivity.FieldServices => "Servicios en sitio",
        BusinessActivity.TechnicalService => "Servicio técnico",
        _ => "Otra",
    };

    public static async Task<IReadOnlyList<CompanyListItem>> ListAsync(IAppDbContext db, IQueryable<Company> companies,
        DateTimeOffset now, CancellationToken ct)
    {
        var list = await companies.AsNoTracking().OrderByDescending(c => c.CreatedAt).ToListAsync(ct);
        var ids = list.Select(c => c.Id).ToList();
        var users = await db.Memberships.Where(m => ids.Contains(m.CompanyId) && m.Status == MembershipStatus.Active)
            .GroupBy(m => m.CompanyId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var activity = await db.Memberships.Where(m => ids.Contains(m.CompanyId) && m.Status == MembershipStatus.Active && m.LastAccessAt != null)
            .GroupBy(m => m.CompanyId).Select(g => new { g.Key, Last = g.Max(m => m.LastAccessAt) }).ToDictionaryAsync(x => x.Key, x => x.Last, ct);
        var invitations = (await db.Invitations
                .Where(i => ids.Contains(i.CompanyId) && i.Kind == InvitationKind.Owner)
                .OrderByDescending(i => i.SentAt).ToListAsync(ct))
            .GroupBy(i => i.CompanyId).ToDictionary(g => g.Key, g => g.First());

        var reserved = await db.Invitations.Where(i => ids.Contains(i.CompanyId) && i.Status == InvitationStatus.Pending && i.ExpiresAt > now)
            .GroupBy(i => i.CompanyId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        var settings = await db.PlatformSettings.AsNoTracking().SingleAsync(ct);
        return [.. list.Select(c =>
        {
            invitations.TryGetValue(c.Id, out var inv);
            var state = inv is null ? OwnerInvitationState.NotSent : inv.EffectiveStatus(now) switch
            {
                InvitationStatus.Accepted => OwnerInvitationState.Accepted,
                InvitationStatus.Expired => OwnerInvitationState.Expired,
                InvitationStatus.Revoked => OwnerInvitationState.Revoked,
                _ => OwnerInvitationState.Pending,
            };
            return new CompanyListItem(c.Id, c.Name, c.LegalName, c.Slug, c.Country, c.PlanKey, c.Plan?.Name, c.Status, c.StatusReason, c.ContactName,
                c.ContactEmail, c.CreatedAt, users.GetValueOrDefault(c.Id), state, inv?.SentAt, inv?.ExpiresAt, c.InventoryMode, c.EffectiveUserLimit(), reserved.GetValueOrDefault(c.Id), c.ReadTechnicalPreferences().Activity, c.Subscription?.AssignedAt, c.City, activity.GetValueOrDefault(c.Id), c.IsTest)
            { TaxId = c.TaxId, LogoBackground = c.LogoBackground, LogoInitials = c.LogoInitials, Subscription = SubscriptionItem.From(c.Subscription),
                LimitState = PlanLimits.State(c, users.GetValueOrDefault(c.Id) + reserved.GetValueOrDefault(c.Id), settings, now),
                GraceEndsAt = PlanLimits.GraceEnds(c, settings), OwnUserLimit = c.ReadTechnicalPreferences().InvitationUserLimit };
        })];
    }

    public static async Task<IReadOnlyList<AuditEntryDto>> AuditAsync(IAppDbContext db, IQueryable<AuditLog> query, int take,
        CancellationToken ct)
    {
        var rows = await query.OrderByDescending(a => a.OccurredAt).Take(take).ToListAsync(ct);
        var companyIds = rows.Where(r => r.CompanyId is not null).Select(r => r.CompanyId!.Value).Distinct().ToList();
        var companies = await db.Companies.Where(c => companyIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => new { c.Slug, c.Name }, ct);
        return [.. rows.Select(a => new AuditEntryDto(a.Id, a.OccurredAt, a.UserName, a.Action, a.Description, a.Category, a.CompanyId,
            a.CompanyId is { } id ? companies.GetValueOrDefault(id)?.Slug : null, a.CompanyId is { } companyId ? companies.GetValueOrDefault(companyId)?.Name : null))];
    }
}

internal sealed class GetPlatformDashboardHandler(ISystemDbContext db, TimeProvider clock)
    : IHandler<GetPlatformDashboardQuery, PlatformDashboard>
{
    public async Task<Result<PlatformDashboard>> Handle(GetPlatformDashboardQuery q, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var companies = await PlatformShared.ListAsync(db, db.Companies.Where(company => !company.IsTest), now, ct);
        var companyIds = companies.Select(company => company.Id).ToList();
        var users = await db.Memberships.Where(m => companyIds.Contains(m.CompanyId) && m.Status == MembershipStatus.Active)
            .Select(m => m.UserId).Distinct().CountAsync(ct);

        var firstMonth = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero).AddMonths(-5);
        var afterLastMonth = firstMonth.AddMonths(6);
        var monthlyCounts = await db.Companies.Where(company => company.CreatedAt >= firstMonth && company.CreatedAt < afterLastMonth)
            .GroupBy(company => new { company.CreatedAt.Year, company.CreatedAt.Month, company.IsTest })
            .Select(group => new { group.Key.Year, group.Key.Month, group.Key.IsTest, Count = group.Count() })
            .ToListAsync(ct);
        var perMonth = Enumerable.Range(0, 6).Select(offset => firstMonth.AddMonths(offset)).Select(month =>
        {
            var real = monthlyCounts.Where(count => count.Year == month.Year && count.Month == month.Month && !count.IsTest).Sum(count => count.Count);
            var test = monthlyCounts.Where(count => count.Year == month.Year && count.Month == month.Month && count.IsTest).Sum(count => count.Count);
            return new MonthCount(month.Year, month.Month, real + test, real, test);
        }).ToList();

        var recent = await PlatformShared.AuditAsync(db, db.AuditLogs.Where(a => a.Scope == AuditScope.Platform), 5, ct);
        return new PlatformDashboard(
            companies.Count(c => c.Status == CompanyStatus.Active), companies.Count(c => c.Status == CompanyStatus.Pending),
            companies.Count(c => c.Status == CompanyStatus.Suspended), users, perMonth, recent,
            [.. companies.Where(c => c.Invitation == OwnerInvitationState.Expired)]);
    }
}

internal sealed class ListCompaniesHandler(ISystemDbContext db, TimeProvider clock) : IHandler<ListCompaniesQuery, IReadOnlyList<CompanyListItem>>
{
    public async Task<Result<IReadOnlyList<CompanyListItem>>> Handle(ListCompaniesQuery q, CancellationToken ct)
    {
        var query = db.Companies.AsQueryable();
        if (!q.IncludeTestSpaces) query = query.Where(company => !company.IsTest);
        if (q.Status is { } status) query = query.Where(c => c.Status == status);
        if (q.CreatedFrom is { } from)
        {
            var fromUtc = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            query = query.Where(c => c.CreatedAt >= fromUtc);
        }
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var term = q.Search.Trim().ToLower();
            query = query.Where(c => c.Name.ToLower().Contains(term) || c.LegalName.ToLower().Contains(term) ||
                                     c.Slug.Contains(term) || c.ContactEmail.Contains(term) || c.ContactName.ToLower().Contains(term));
        }
        return Result.Success(await PlatformShared.ListAsync(db, query, clock.GetUtcNow(), ct));
    }
}

internal sealed class ListCompanyDirectoryHandler(ISystemDbContext db, TimeProvider clock, IUserDirectory directory)
    : IHandler<ListCompanyDirectoryQuery, PlatformCompanyDirectory>
{
    public async Task<Result<PlatformCompanyDirectory>> Handle(ListCompanyDirectoryQuery q, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var query = db.Companies.AsNoTracking();
        var hidden = q.IncludeMetrics && !q.IncludeTestSpaces ? await query.CountAsync(c => c.IsTest, ct) : 0;
        if (!q.IncludeTestSpaces) query = query.Where(company => !company.IsTest);
        if (q.Plan is { Length: > 0 } plan) query = query.Where(company => company.PlanKey == plan);
        if (q.CreatedFrom is { } from)
        {
            var fromUtc = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            query = query.Where(company => company.CreatedAt >= fromUtc);
        }
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var term = q.Search.Trim().ToLowerInvariant();
            query = query.Where(company => company.Name.ToLower().Contains(term) || company.LegalName.ToLower().Contains(term) ||
                company.Slug.Contains(term) || company.ContactEmail.ToLower().Contains(term) || company.ContactName.ToLower().Contains(term) ||
                (company.TaxId != null && company.TaxId.Contains(term)));
        }
        if (q.Activity is { Length: > 0 } activity)
        {
            if (activity != "Unspecified" && (!Enum.TryParse<BusinessActivity>(activity, true, out var parsed) || !Enum.IsDefined(parsed)))
                return Error.Validation("empresa.actividad", "Selecciona un rubro válido.");
            var candidates = await query.ToListAsync(ct);
            var ids = candidates.Where(c => string.Equals(c.ReadTechnicalPreferences().Activity?.ToString() ?? "Unspecified",
                activity, StringComparison.OrdinalIgnoreCase)).Select(c => c.Id).ToArray();
            query = query.Where(c => ids.Contains(c.Id));
        }
        var counts = await query.GroupBy(company => company.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Status.ToString(), group => group.Count, ct);
        var filtered = q.Status is { } status ? query.Where(company => company.Status == status) : query.Where(company => company.Status != CompanyStatus.Archived);
        var total = await filtered.CountAsync(ct);
        var size = Math.Clamp(q.Size, 10, 50);
        var page = Math.Clamp(q.Page, 0, Math.Max(0, (total - 1) / size));
        var since = now.AddDays(-30);
        var orders = db.ServiceOrders.AsNoTracking().Where(o => o.ReceivedAt >= since && o.ReceivedAt <= now);
        var sorted = q.Sort switch
        {
            "name" => filtered.OrderBy(company => company.Name),
            "activity" => filtered.OrderByDescending(company => orders.Count(o => o.CompanyId == company.Id)).ThenBy(company => company.Name),
            _ => filtered.OrderByDescending(company => company.CreatedAt),
        };
        var selectedIds = await sorted.ThenBy(c => c.Id).Skip(page * size).Take(size).Select(c => c.Id).ToListAsync(ct);
        var selected = db.Companies.Where(company => selectedIds.Contains(company.Id));
        var mapped = await PlatformShared.ListAsync(db, selected, now, ct);
        if (q.IncludeMetrics) mapped = await WithMetrics(mapped, selected, orders, now, ct);
        var byId = mapped.ToDictionary(company => company.Id);
        return new PlatformCompanyDirectory(selectedIds.Where(byId.ContainsKey).Select(id => byId[id]).ToArray(), total, page, size, counts, hidden);
    }

    private async Task<IReadOnlyList<CompanyListItem>> WithMetrics(IReadOnlyList<CompanyListItem> items, IQueryable<Company> selected,
        IQueryable<ServiceOrder> orders, DateTimeOffset now, CancellationToken ct)
    {
        var ids = items.Select(c => c.Id).ToArray();
        var metrics = orders.Where(o => ids.Contains(o.CompanyId));
        var counts = await metrics.GroupBy(o => o.CompanyId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        var owners = (await db.Memberships.Where(m => ids.Contains(m.CompanyId) && m.Status == MembershipStatus.Active &&
                m.Role == CompanyRole.CompanyOwner).OrderBy(m => m.CreatedAt).Select(m => new { m.CompanyId, m.UserId }).ToListAsync(ct))
            .GroupBy(m => m.CompanyId).ToDictionary(g => g.Key, g => g.First().UserId);
        var names = await directory.GetAsync(owners.Values, ct);
        var zones = await selected.ToDictionaryAsync(c => c.Id, c => c.TimeZone, ct);
        var recent = now.AddDays(-15);
        var dates = (await metrics.Where(o => o.ReceivedAt >= recent).Select(o => new { o.CompanyId, o.ReceivedAt }).ToListAsync(ct))
            .ToLookup(o => o.CompanyId);
        return [.. items.Select(item =>
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(zones[item.Id]);
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
            var daily = dates[item.Id].GroupBy(o => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(o.ReceivedAt, zone).DateTime))
                .ToDictionary(g => g.Key, g => g.Count());
            return item with
            {
                OwnerName = owners.TryGetValue(item.Id, out var owner) && names.TryGetValue(owner, out var person) ? person.FullName : item.OwnerName,
                Orders30Days = counts.GetValueOrDefault(item.Id),
                Orders14Days = Enumerable.Range(0, 14).Select(i => daily.GetValueOrDefault(today.AddDays(i - 13))).ToArray(),
            };
        })];
    }
}

internal sealed class GetCompanyHandler(ISystemDbContext db, TimeProvider clock) : IHandler<GetCompanyQuery, CompanyListItem>
{
    public async Task<Result<CompanyListItem>> Handle(GetCompanyQuery q, CancellationToken ct)
    {
        var list = await PlatformShared.ListAsync(db, db.Companies.Where(c => c.Id == q.Id), clock.GetUtcNow(), ct);
        return list.Count == 0 ? PlatformShared.CompanyNotFound : list[0];
    }
}

internal sealed class SlugAvailabilityHandler(ISystemDbContext db) : IHandler<SlugAvailabilityQuery, SlugAvailability>
{
    public async Task<Result<SlugAvailability>> Handle(SlugAvailabilityQuery q, CancellationToken ct)
    {
        var slug = q.Slug.Trim().ToLowerInvariant();
        var taken = await db.Companies.AnyAsync(c => c.Slug == slug, ct);
        var suggestion = slug;
        for (var i = 2; taken && i < 50 && await db.Companies.AnyAsync(c => c.Slug == suggestion, ct); i++)
            suggestion = $"{slug}-{i}";
        return new SlugAvailability(slug, !taken, suggestion);
    }
}

internal sealed class CreateCompanyValidator : AbstractValidator<CreateCompanyCommand>
{
    public CreateCompanyValidator(IEmailDomainVerifier emails)
    {
        RuleFor(x => x.Activity).IsInEnum().WithMessage("Selecciona una actividad comercial válida.");
        RuleFor(x => x.Name).NotEmpty().WithMessage("Escribe el nombre comercial.").MaximumLength(120);
        RuleFor(x => x.LegalName).NotEmpty().WithMessage("Escribe la razón social.").MaximumLength(160);
        RuleFor(x => x.ContactName).NotEmpty().WithMessage("Escribe el nombre del responsable.").MaximumLength(120);
        RuleFor(x => x.ContactEmail).Cascade(CascadeMode.Stop).NotEmpty().WithMessage("Escribe el correo de contacto.").RealEmail(emails);
        RuleFor(x => x.Country).NotEmpty().WithMessage("Selecciona el país.");
        RuleFor(x => x.Slug).NotEmpty().WithMessage("Escribe el identificador del espacio.")
            .Matches("^[a-z0-9]+(-[a-z0-9]+)*$").WithMessage("El identificador solo admite minúsculas, números y guiones.")
            .MaximumLength(60);
        RuleFor(x => x.OperatorName).NotEmpty().When(x => x.InventoryMode != InventoryMode.OwnLocations)
            .WithMessage("Registra la entidad que opera la bodega.");
        RuleFor(x => x.Payment).IsInEnum().WithMessage("Elige la forma de pago.");
        RuleFor(x => x.PlanReason).NotEmpty().When(x => !string.IsNullOrEmpty(x.Plan) && x.Payment == PlanPayment.Courtesy)
            .WithMessage("Escribe el motivo de la cortesía: queda en Auditoría.").MaximumLength(300);
    }
}

internal sealed class CreateCompanyHandler(ISystemDbContext db, ICurrentUser user, TimeProvider clock, IPlatformSettings settings)
    : IHandler<CreateCompanyCommand, CompanyListItem>
{
    public async Task<Result<CompanyListItem>> Handle(CreateCompanyCommand c, CancellationToken ct)
    {
        var slug = c.Slug.Trim().ToLowerInvariant();
        if (await db.Companies.AnyAsync(x => x.Slug == slug, ct))
            return Error.Conflict("company.slug_taken", "Ese identificador ya existe.");

        var created = Company.Create(c.Name, c.LegalName, slug, c.ContactName, c.ContactEmail, c.Country, c.InventoryMode);
        if (created.IsFailure) return created.Error!;
        var company = created.Value;
        var now = clock.GetUtcNow();
        company.SetTechnicalPreferences(company.ReadTechnicalPreferences() with { Activity = c.Activity });
        if (!string.IsNullOrEmpty(c.Plan))
        {
            if (await db.Plans.FirstOrDefaultAsync(p => p.Key == c.Plan, ct) is not { } plan) return PlatformShared.PlanNotFound;
            var terms = AssignPlanHandler.Terms(c.Payment, null, null, c.PlanReason ?? "Alta de la empresa", DateRules.Today(clock), now,
                await db.PlatformSettings.AsNoTracking().Select(s => s.BillingActive).SingleAsync(ct));
            if (terms.IsFailure) return terms.Error!;
            company.AssignPlan(plan, terms.Value);
        }
        var general = settings.Read<GeneralSettings>();
        company.SetRegion(general.TimeZone, general.Currency);
        db.Companies.Add(company);

        // Sede inicial con su bodega. Si la opera otra entidad, se registra como responsable de la operación.
        var branch = Branch.Create("Matriz", "matriz");
        branch.AssignCompany(company.Id);
        db.Branches.Add(branch);
        var thirdParty = c.InventoryMode != InventoryMode.OwnLocations;
        var warehouse = Location.Create(branch.Id, thirdParty ? $"Bodega {c.OperatorName!.Trim()}" : "Bodega principal", "bodega",
            LocationType.Warehouse, thirdParty ? c.OperatorName : null, c.OperatorTaxId, c.OperatorContact);
        warehouse.AssignCompany(company.Id);
        db.Locations.Add(warehouse);

        foreach (var requirement in DefaultDeliveryRequirements())
        {
            requirement.AssignCompany(company.Id);
            db.DeliveryRequirements.Add(requirement);
        }

        db.Audit(user, now, AuditCategory.Administrative, company.Id, "company.created",
            $"Creó el espacio {slug} ({PlatformShared.Plan(company)}) · inventario: {PlatformShared.InventoryLabel(c.InventoryMode)}",
            new AuditDetail
            {
                Object = company.Name,
                Reason = company.Subscription?.Reason,
                Changes = [new("Plan", null, PlatformShared.Plan(company)), new("Condiciones", null, PlanLabels.Terms(company.Subscription)), new("Inventario", null, PlatformShared.InventoryLabel(c.InventoryMode)),
                    new("Correo de contacto", null, company.ContactEmail)],
            });
        await db.SaveChangesAsync(ct);

        return (await PlatformShared.ListAsync(db, db.Companies.Where(x => x.Id == company.Id), now, ct))[0];
    }

    public static IEnumerable<DeliveryRequirement> DefaultDeliveryRequirements() =>
    [
        DeliveryRequirement.Create(DeliveryRequirement.RepairCompletedKey, "Reparación completada", "El técnico registró el trabajo realizado.", 1),
        DeliveryRequirement.Create("final-check", "Revisión final realizada", "Prueba de funcionamiento con el cliente o supervisor.", 2),
        DeliveryRequirement.Create("customer-consent", "Conformidad del cliente", "Nombre y cédula de quien retira.", 3),
    ];
}

internal sealed class UpdateCompanyValidator : AbstractValidator<UpdateCompanyCommand>
{
    public UpdateCompanyValidator()
    {
        RuleFor(x => x.Activity).IsInEnum().WithMessage("Selecciona una actividad comercial válida.");
        RuleFor(x => x.Name).NotEmpty().WithMessage("Escribe el nombre comercial.").MaximumLength(120);
        RuleFor(x => x.LegalName).NotEmpty().WithMessage("Escribe la razón social.").MaximumLength(160);
        RuleFor(x => x.ContactEmail).NotEmpty().WithMessage("Escribe el correo de contacto.")
            .Must(EmailRules.IsWellFormed).WithMessage("El correo de contacto no es válido.");
        RuleFor(x => x.Country).NotEmpty().WithMessage("Selecciona el país.");
    }
}

internal sealed class UpdateCompanyHandler(ISystemDbContext db, ICurrentUser user, TimeProvider clock)
    : IHandler<UpdateCompanyCommand, CompanyListItem>
{
    public async Task<Result<CompanyListItem>> Handle(UpdateCompanyCommand c, CancellationToken ct)
    {
        var company = await db.Companies.FirstOrDefaultAsync(x => x.Id == c.Id, ct);
        if (company is null) return PlatformShared.CompanyNotFound;
        var before = (company.Name, company.LegalName, company.ContactEmail, company.Country);
        company.UpdateBasics(c.Name, c.LegalName, c.ContactEmail, c.Country);
        var now = clock.GetUtcNow();
        var settings = company.ReadTechnicalPreferences();
        var changes = PlatformShared.Changed(("Nombre comercial", before.Name, company.Name), ("Razón social", before.LegalName, company.LegalName),
            ("Correo de contacto", before.ContactEmail, company.ContactEmail), ("País", before.Country, company.Country),
            ("Actividad", PlatformShared.ActivityLabel(settings.Activity), PlatformShared.ActivityLabel(c.Activity)));
        company.SetTechnicalPreferences(settings with { Activity = c.Activity });
        if (changes.Count > 0)
            db.Audit(user, now, AuditCategory.DataChange, company.Id, "company.updated", $"Editó datos básicos de {company.Slug}",
                new AuditDetail { Object = company.Name, Changes = changes });
        await db.SaveChangesAsync(ct);
        return (await PlatformShared.ListAsync(db, db.Companies.Where(x => x.Id == company.Id), now, ct))[0];
    }
}

internal sealed class SuspendCompanyHandler(ISystemDbContext db, ICurrentUser user, TimeProvider clock, ITemplateMailer mailer, IAppLinks links)
    : IHandler<SuspendCompanyCommand, Done>
{
    public async Task<Result<Done>> Handle(SuspendCompanyCommand c, CancellationToken ct)
    {
        var company = await db.Companies.FirstOrDefaultAsync(x => x.Id == c.Id, ct);
        if (company is null) return PlatformShared.CompanyNotFound;
        var previousStatus = CompanyLabels.Status(company.Status);
        var result = company.Suspend(c.Reason);
        if (result.IsFailure) return result.Error!;

        var now = clock.GetUtcNow();
        // Al suspender se cierran las sesiones abiertas en ese espacio.
        var sessions = await db.Sessions.Where(s => s.CompanyId == company.Id && s.RevokedAt == null).ToListAsync(ct);
        foreach (var session in sessions) session.Revoke(now, "company_suspended");
        db.Audit(user, now, AuditCategory.Suspension, company.Id, "company.suspended",
            $"Suspendió {company.Slug} · Motivo: {company.StatusReason}", new AuditDetail
            {
                Object = company.Name, Reason = company.StatusReason,
                Changes = [new("Estado", previousStatus, CompanyLabels.Status(company.Status)),
                    new("Sesiones abiertas", sessions.Count.ToString(CultureInfo.InvariantCulture), "0")],
            });
        await db.SaveChangesAsync(ct);

        await mailer.SendAsync(CompanyEmail.Create(EmailTemplates.Suspended, company, company.ContactEmail, company.ContactName,
            $"mailto:{links.SupportEmail}?subject={Uri.EscapeDataString($"Reactivar {company.Name}")}",
            [new("Motivo", company.StatusReason ?? ""), new("Espacio", company.Slug)], ("motivo", company.StatusReason)), ct);
        return new Done();
    }
}

internal sealed class ReactivateCompanyHandler(ISystemDbContext db, ICurrentUser user, TimeProvider clock, ITemplateMailer mailer, IAppLinks links) : IHandler<ReactivateCompanyCommand, Done>
{
    public async Task<Result<Done>> Handle(ReactivateCompanyCommand c, CancellationToken ct)
    {
        var company = await db.Companies.FirstOrDefaultAsync(x => x.Id == c.Id, ct);
        if (company is null) return PlatformShared.CompanyNotFound;
        var result = company.Reactivate(c.Note);
        if (result.IsFailure) return result.Error!;
        db.Audit(user, clock.GetUtcNow(), AuditCategory.Reactivation, company.Id, "company.reactivated",
            $"Volvió a activar {company.Slug} · Motivo: {company.StatusReason}", new AuditDetail
            {
                Object = company.Name, Reason = company.StatusReason,
                Changes = [new("Estado", CompanyLabels.Status(CompanyStatus.Suspended), CompanyLabels.Status(company.Status))],
            });
        await db.SaveChangesAsync(ct);
        await mailer.SendAsync(CompanyEmail.Create(EmailTemplates.Reactivated, company, company.ContactEmail, company.ContactName, links.Page("/ingresar")), ct);
        return new Done();
    }
}

internal sealed class ActivateCompanyHandler(ISystemDbContext db, ICurrentUser user, TimeProvider clock) : IHandler<ActivateCompanyCommand, Done>
{
    public async Task<Result<Done>> Handle(ActivateCompanyCommand c, CancellationToken ct)
    {
        var company = await db.Companies.FirstOrDefaultAsync(x => x.Id == c.Id, ct);
        if (company is null) return PlatformShared.CompanyNotFound;
        if (company.Status != CompanyStatus.Pending)
            return Error.Conflict("company.not_pending", "Solo se puede activar manualmente un espacio pendiente.");
        if (company.Activate(DateRules.Today(clock)) is { IsFailure: true } activated) return activated.Error!;
        db.Audit(user, clock.GetUtcNow(), AuditCategory.Reactivation, company.Id, "company.activated", $"Activó manualmente {company.Slug}",
            new AuditDetail
            {
                Object = company.Name,
                Changes = [new("Estado", CompanyLabels.Status(CompanyStatus.Pending), CompanyLabels.Status(company.Status))],
            });
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

internal sealed class SendOwnerInvitationValidator : AbstractValidator<SendOwnerInvitationCommand>
{
    public SendOwnerInvitationValidator(IEmailDomainVerifier emails)
    {
        RuleFor(x => x.FullName).NotEmpty().WithMessage("Ingresa el nombre del propietario.").MaximumLength(120);
        RuleFor(x => x.Email).Cascade(CascadeMode.Stop).NotEmpty().WithMessage("Ingresa el correo del propietario.").RealEmail(emails);
        RuleFor(x => x.Role).Must(r => r is CompanyRole.CompanyOwner or CompanyRole.CompanyAdmin)
            .WithMessage("El rol inicial debe ser propietario o administrador de empresa.");
        RuleFor(x => x.Message).MaximumLength(1000);
    }
}

/// <summary>Envía o reenvía la invitación del propietario. Cualquier enlace anterior deja de funcionar.</summary>
internal sealed class SendOwnerInvitationHandler(
    ISystemDbContext db, ICurrentUser user, TimeProvider clock, ISecureTokens tokens, IAppLinks links, ITemplateMailer mailer, IInvitationQuotaLock quotaLock)
    : IHandler<SendOwnerInvitationCommand, CompanyListItem>
{
    public async Task<Result<CompanyListItem>> Handle(SendOwnerInvitationCommand c, CancellationToken ct)
    {
        await using var quotaTx = await quotaLock.AcquireAsync(db, c.CompanyId, ct);
        var company = await db.Companies.FirstOrDefaultAsync(x => x.Id == c.CompanyId, ct);
        if (company is null) return PlatformShared.CompanyNotFound;
        if (company.Status == CompanyStatus.Archived) return Error.Conflict("company.archived", "Restaura la empresa antes de enviar invitaciones.");
        if (company.Subscription is null) return Error.Conflict("company.without_plan", "Asígnale un plan antes de invitar a su propietario.");
        var reason = c.Reason?.Trim();
        if ((c.CopyOnly || c.PendingOnly) && (company.Status != CompanyStatus.Pending || c.Role != CompanyRole.CompanyOwner ||
            !string.Equals(c.Email, company.ContactEmail, StringComparison.OrdinalIgnoreCase) ||
            reason is not { Length: >= 8 and <= 300 }))
            return Error.Validation("invitation.pending", "La empresa debe estar por activar y la acción requiere un motivo válido.");
        var now = clock.GetUtcNow();
        var previous = await db.Invitations.Where(i => i.CompanyId == company.Id && i.Kind == InvitationKind.Owner).ToListAsync(ct);
        if (previous.Any(i => i.Status == InvitationStatus.Accepted))
            return Error.Conflict("invitation.already_accepted", "El propietario ya aceptó la invitación.");
        var quota = await InvitationQuota.Read(db, company, now, ct);
        if (quota.Reserve(company, 1 - previous.Count(i => i.EffectiveStatus(now) == InvitationStatus.Pending), now) is { } full) return full;
        foreach (var old in previous.Where(i => i.Status is InvitationStatus.Pending or InvitationStatus.Expired))
            old.Revoke(now);

        var (token, hash) = tokens.Generate();
        var invitation = Invitation.Create(company.Id, InvitationKind.Owner, c.Email, c.FullName, c.Role, [], hash, now, user.UserId, c.Message,
            await mailer.LifetimeAsync(EmailTemplates.Invitation, ct));
        db.Invitations.Add(invitation);
        company.SetOwnerContact(c.FullName, c.Email);
        db.Audit(user, now, AuditCategory.Administrative, company.Id,
            c.CopyOnly ? "invitation.link_created" : previous.Count == 0 ? "invitation.sent" : "invitation.resent",
            c.CopyOnly ? $"Generó un enlace de invitación de propietario para {company.Slug}. Motivo: {reason}" :
            $"{(previous.Count == 0 ? "Envió" : "Reenvió")} invitación de propietario a {invitation.Email} para {company.Slug}" +
            (c.PendingOnly ? $". Motivo: {reason}" : ""), new AuditDetail
            {
                Object = invitation.Email, Reason = reason,
                Changes = [new("Rol", null, Identity.RoleNames.Spanish(invitation.Role)),
                    new("Vence", null, invitation.ExpiresAt.ToOffset(TimeSpan.FromHours(-5)).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture))],
            });
        await db.SaveChangesAsync(ct);
        await quotaTx.CommitAsync(ct);

        if (c.CopyOnly)
        {
            var item = (await PlatformShared.ListAsync(db, db.Companies.Where(x => x.Id == company.Id), now, ct))[0];
            return item with { InvitationUrl = links.Invitation(token) };
        }
        await mailer.SendAsync(Identity.InvitationEmail.Owner(company, invitation, token, links), ct);

        return (await PlatformShared.ListAsync(db, db.Companies.Where(x => x.Id == company.Id), now, ct))[0];
    }
}

internal sealed class RevokeOwnerInvitationHandler(ISystemDbContext db, ICurrentUser user, TimeProvider clock, IInvitationQuotaLock quotaLock)
    : IHandler<RevokeOwnerInvitationCommand, Done>
{
    public async Task<Result<Done>> Handle(RevokeOwnerInvitationCommand c, CancellationToken ct)
    {
        await using var quotaTx = await quotaLock.AcquireAsync(db, c.CompanyId, ct);
        var company = await db.Companies.FirstOrDefaultAsync(x => x.Id == c.CompanyId, ct);
        if (company is null) return PlatformShared.CompanyNotFound;
        var invitation = await db.Invitations
            .Where(i => i.CompanyId == company.Id && i.Kind == InvitationKind.Owner &&
                        (i.Status == InvitationStatus.Pending || i.Status == InvitationStatus.Expired))
            .OrderByDescending(i => i.SentAt).FirstOrDefaultAsync(ct);
        if (invitation is null) return Error.NotFound("invitation.not_found", "No hay una invitación pendiente para revocar.");
        var now = clock.GetUtcNow();
        var result = invitation.Revoke(now);
        if (result.IsFailure) return result.Error!;
        db.Audit(user, now, AuditCategory.Administrative, company.Id, "invitation.revoked", $"Revocó la invitación de propietario de {company.Slug}",
            new AuditDetail { Object = invitation.Email });
        await db.SaveChangesAsync(ct);
        await quotaTx.CommitAsync(ct);
        return new Done();
    }
}

internal sealed class ListAuditHandler(ISystemDbContext db) : IHandler<ListAuditQuery, IReadOnlyList<AuditEntryDto>>
{
    public async Task<Result<IReadOnlyList<AuditEntryDto>>> Handle(ListAuditQuery q, CancellationToken ct)
    {
        var query = db.AuditLogs.Where(a => a.Scope == AuditScope.Platform);
        if (q.Category is { } category) query = query.Where(a => a.Category == category);
        if (q.CompanyId is { } companyId) query = query.Where(a => a.CompanyId == companyId);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var term = q.Search.Trim().ToLower();
            query = query.Where(a => a.Description.ToLower().Contains(term) || a.UserName.ToLower().Contains(term));
        }
        return Result.Success(await PlatformShared.AuditAsync(db, query, Math.Clamp(q.Take, 1, 500), ct));
    }
}
