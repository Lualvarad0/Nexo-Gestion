using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Inventory;

namespace Nexo.Application.Inventory;

public sealed record CountListItem(Guid Id, string Code, string LocationName, string BranchName, CountStatus Status, DateTimeOffset StartedAt,
    string Counter, DateTimeOffset? ApprovedAt, string? ApprovedBy, int Lines, int Differences, DateOnly? ScheduledFor = null);

public sealed record CountLineDto(Guid ProductId, string Code, string Name, decimal? Expected, decimal? Counted, decimal? Difference, string? Explanation,
    decimal Cost);

public sealed record CountDetail(Guid Id, string Code, Guid LocationId, string LocationName, string BranchName, CountStatus Status, bool Blind,
    DateTimeOffset StartedAt, string StartedBy, string Counter, DateTimeOffset? ReviewedAt, string? ReviewedBy, DateTimeOffset? ApprovedAt,
    string? ApprovedBy, bool CanApprove, IReadOnlyList<CountLineDto> Lines, DateOnly? ScheduledFor = null, bool CanBegin = false);

public sealed record ListCountsQuery;

public sealed record GetCountQuery(Guid Id);

public sealed record StartCountCommand(Guid LocationId, Guid CounterUserId, bool Blind, DateOnly? ScheduledFor = null);

public sealed record CountLineInput(Guid ProductId, decimal? Counted, string? Explanation);

public sealed record SaveCountLinesCommand(IReadOnlyList<CountLineInput> Lines)
{
    public Guid CountId { get; init; }
}

public sealed record SubmitCountCommand(Guid CountId);
public sealed record BeginScheduledCountCommand(Guid CountId);
public sealed record CancelScheduledCountCommand(Guid CountId, string? Reason);

public sealed record ApproveCountCommand(Guid CountId);

internal static class CountShared
{
    public static DateOnly Today(DateTimeOffset now) => DateOnly.FromDateTime(
        TimeZoneInfo.ConvertTimeBySystemTimeZoneId(now, "America/Guayaquil").DateTime);

    public static bool CanCount(InventoryCount count, ICurrentUser user, DateOnly today) =>
        !count.ScheduledFor.HasValue || (count.CounterUserId == user.UserId && count.ScheduledFor == today);

    public static Task<List<(Guid ProductId, decimal Expected)>> Snapshot(IAppDbContext db, Guid location, CancellationToken ct) =>
        ReadSnapshot(db, location, ct);

    private static async Task<List<(Guid ProductId, decimal Expected)>> ReadSnapshot(IAppDbContext db, Guid location, CancellationToken ct) =>
        (await db.StockLevels.Where(s => s.LocationId == location)
            .Join(db.Products, s => s.ProductId, p => p.Id, (s, p) => new { s.ProductId, s.Quantity }).ToListAsync(ct))
            .Select(line => (line.ProductId, line.Quantity)).ToList();

    public static Error NotFound => Error.NotFound("count.not_found", "No encontramos la toma de inventario.");

    public static Task<InventoryCount?> LoadAsync(IAppDbContext db, Guid id, CancellationToken ct) =>
        db.InventoryCounts.Include(c => c.Lines).FirstOrDefaultAsync(c => c.Id == id, ct);
}

internal sealed class ListCountsHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, ICurrentUser user, TimeProvider clock)
    : IHandler<ListCountsQuery, IReadOnlyList<CountListItem>>
{
    public async Task<Result<IReadOnlyList<CountListItem>>> Handle(ListCountsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var today = CountShared.Today(clock.GetUtcNow());
        var records = db.InventoryCounts.AsNoTracking();
        if (await records.AnyAsync(c => c.ScheduledFor == today && c.CounterUserId == user.UserId && c.Status != CountStatus.Cancelled, ct))
            records = records.Where(c => c.ScheduledFor == today && c.CounterUserId == user.UserId && c.Status != CountStatus.Cancelled);
        var counts = await records.Include(c => c.Lines).OrderByDescending(c => c.Number).ToListAsync(ct);
        var locations = await InventoryReads.LocationNamesAsync(db, ct);
        var people = await users.GetAsync(counts.Select(c => c.CounterUserId).Concat(counts.Where(c => c.ApprovedByUserId != null)
            .Select(c => c.ApprovedByUserId!.Value)), ct);
        string Name(Guid id) => people.TryGetValue(id, out var u) ? u.FullName : "Usuario";
        return Result.Success<IReadOnlyList<CountListItem>>([.. counts.Select(c => new CountListItem(c.Id, c.Code,
            locations.GetValueOrDefault(c.LocationId).Name ?? "", locations.GetValueOrDefault(c.LocationId).Branch ?? "", c.Status,
            c.StartedAt, Name(c.CounterUserId), c.ApprovedAt, c.ApprovedByUserId is { } a ? Name(a) : null, c.Lines.Count,
            c.Lines.Count(l => l.Counted is not null && l.Difference != 0), c.ScheduledFor))]);
    }
}

internal sealed class GetCountHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, IUserDirectory users, TimeProvider clock)
    : IHandler<GetCountQuery, CountDetail>
{
    public async Task<Result<CountDetail>> Handle(GetCountQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var c = await db.InventoryCounts.AsNoTracking().Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == q.Id, ct);
        if (c is null) return CountShared.NotFound;
        var locations = await InventoryReads.LocationNamesAsync(db, ct);
        var productIds = c.Lines.Select(l => l.ProductId).ToList();
        var products = await db.Products.IgnoreQueryFilters(["SoftDelete"]).Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);
        var ids = new[] { c.StartedByUserId, c.CounterUserId }.Concat(new[] { c.ReviewedByUserId, c.ApprovedByUserId }.Where(x => x != null).Select(x => x!.Value));
        var people = await users.GetAsync(ids, ct);
        string Name(Guid id) => people.TryGetValue(id, out var u) ? u.FullName : "Usuario";

        // En el conteo a ciegas el contador no ve lo registrado mientras cuenta.
        var hideExpected = c.Blind && c.Status == CountStatus.Counting && user.UserId == c.CounterUserId;
        var canApprove = user.HasPermission(Module.Inventory, PermissionAction.Approve) && !user.IsSupportSession && (!c.ScheduledFor.HasValue || (user.UserId != c.CounterUserId && user.UserId != c.ReviewedByUserId));
        return new CountDetail(c.Id, c.Code, c.LocationId, locations.GetValueOrDefault(c.LocationId).Name ?? "",
            locations.GetValueOrDefault(c.LocationId).Branch ?? "", c.Status, c.Blind, c.StartedAt, Name(c.StartedByUserId), Name(c.CounterUserId),
            c.ReviewedAt, c.ReviewedByUserId is { } r ? Name(r) : null, c.ApprovedAt, c.ApprovedByUserId is { } a ? Name(a) : null, canApprove,
            [.. c.Lines.OrderBy(l => products.TryGetValue(l.ProductId, out var p) ? p.Name : "").Select(l =>
            {
                var p = products.GetValueOrDefault(l.ProductId);
                return new CountLineDto(l.ProductId, p?.Code ?? "", p?.Name ?? "Producto", hideExpected ? null : l.Expected, l.Counted,
                    hideExpected || l.Counted is null ? null : l.Difference, l.Explanation, hideExpected ? 0 : p?.Cost ?? 0);
            })], c.ScheduledFor, c.Status == CountStatus.Scheduled && CountShared.CanCount(c, user, CountShared.Today(clock.GetUtcNow())));
    }
}

internal sealed class StartCountHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, TimeProvider clock, IUserDirectory people, IEmailSender email, Nexo.Application.Team.IInvitationQuotaLock companyLock)
    : IHandler<StartCountCommand, Guid>
{
    public async Task<Result<Guid>> Handle(StartCountCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId || user.UserId is not { } me) return Guard.NoCompany;
        var now = clock.GetUtcNow();
        var today = CountShared.Today(now);
        if (c.ScheduledFor is { } scheduled && (scheduled < today || !user.HasPermission(Module.Inventory, PermissionAction.Approve)))
            return Error.Validation("count.schedule", "La fecha debe ser de hoy o posterior y debe programarla un responsable de aprobación de inventario.");
        if (DateRules.Check(DateField.Visit, c.ScheduledFor, today) is { } dateError) return dateError;
        await using var tx = await companyLock.AcquireAsync(db, companyId, ct);
        var location = await db.Locations.FirstOrDefaultAsync(l => l.Id == c.LocationId && l.IsActive, ct);
        if (location is null) return Error.NotFound("location.not_found", "No encontramos la ubicación.");
        if (await db.InventoryCounts.AnyAsync(x => x.LocationId == c.LocationId && x.Status != CountStatus.Approved && x.Status != CountStatus.Cancelled, ct))
            return Error.Conflict("count.open_exists", $"Ya hay una toma abierta en {location.Name}.");
        if (!await db.Memberships.AnyAsync(m => m.UserId == c.CounterUserId && m.Status == MembershipStatus.Active, ct))
            return Error.Validation("count.counter_invalid", "El responsable del conteo no pertenece a la empresa.");

        var lines = await CountShared.Snapshot(db, location.Id, ct);
        if (lines.Count == 0) return Error.Validation("count.empty", $"{location.Name} no tiene productos registrados para contar.");
        var number = (await db.InventoryCounts.MaxAsync(x => (int?)x.Number, ct) ?? 0) + 1;
        var count = InventoryCount.Start(companyId, number, location.Id, c.CounterUserId, c.Blind, c.ScheduledFor.HasValue ? [] : lines, me, now);
        if (c.ScheduledFor is { } date) count.Schedule(date);
        db.InventoryCounts.Add(count);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        if (c.ScheduledFor is { } assignedDate && (await people.GetAsync([c.CounterUserId], ct)).TryGetValue(c.CounterUserId, out var person))
        {
            await email.SendAsync(new EmailMessage(person.Email, $"Toma de inventario {count.Code} asignada", "Conteo físico de inventario",
                [$"Hola, {person.FullName}. Debes contar el inventario de {location.Name} el {assignedDate:dd/MM/yyyy}.",
                 "Ingresa a Nexo Gestión ese día con tu cuenta para abrir la toma. Registra las cantidades físicas y explica cualquier diferencia antes de enviarla a revisión."]), ct);
        }
        return count.Id;
    }
}

internal sealed class BeginScheduledCountHandler(IAppDbContext db, ICurrentUser user, ITenantContext tenant, TimeProvider clock,
    Nexo.Application.Team.IInvitationQuotaLock companyLock) : IHandler<BeginScheduledCountCommand, Done>
{
    public async Task<Result<Done>> Handle(BeginScheduledCountCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } company) return Guard.NoCompany;
        await using var tx = await companyLock.AcquireAsync(db, company, ct);
        var count = await CountShared.LoadAsync(db, c.CountId, ct);
        if (count is null) return CountShared.NotFound;
        var now = clock.GetUtcNow();
        if (!CountShared.CanCount(count, user, CountShared.Today(now))) return Error.Forbidden("count.assigned", "Solo puede iniciar la persona asignada en la fecha programada.");
        if (count.Status != CountStatus.Scheduled) return Error.Conflict("count.started", "La toma ya fue iniciada.");
        var lines = await CountShared.Snapshot(db, count.LocationId, ct);
        if (lines.Count == 0) return Error.Conflict("count.empty", "La ubicación no tiene inventario para contar.");
        count.BeginScheduled(lines, now);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new Done();
    }
}

internal sealed class SaveCountLinesValidator : AbstractValidator<SaveCountLinesCommand>
{
    public SaveCountLinesValidator() =>
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.Counted).GreaterThanOrEqualTo(0).When(x => x.Counted is not null).WithMessage("La cantidad no puede ser negativa.");
            l.RuleFor(x => x.Explanation).MaximumLength(250);
        });
}

internal sealed class SaveCountLinesHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock) : IHandler<SaveCountLinesCommand, Done>
{
    public async Task<Result<Done>> Handle(SaveCountLinesCommand c, CancellationToken ct)
    {
        var count = await CountShared.LoadAsync(db, c.CountId, ct);
        if (count is null) return CountShared.NotFound;
        if (!CountShared.CanCount(count, user, CountShared.Today(clock.GetUtcNow()))) return Error.Forbidden("count.assigned", "Solo puede contar la persona asignada en la fecha programada.");
        foreach (var line in c.Lines)
        {
            var result = count.SetCounted(line.ProductId, line.Counted, line.Explanation);
            if (result.IsFailure) return result.Error!;
        }
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

internal sealed class SubmitCountHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock) : IHandler<SubmitCountCommand, Done>
{
    public async Task<Result<Done>> Handle(SubmitCountCommand c, CancellationToken ct)
    {
        var count = await CountShared.LoadAsync(db, c.CountId, ct);
        if (count is null) return CountShared.NotFound;
        if (!CountShared.CanCount(count, user, CountShared.Today(clock.GetUtcNow()))) return Error.Forbidden("count.assigned", "Solo puede contar la persona asignada en la fecha programada.");
        var result = count.SubmitForReview(user.UserId!.Value, clock.GetUtcNow());
        if (result.IsFailure) return result.Error!;
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

internal sealed class CancelScheduledCountHandler(IAppDbContext db, ICurrentUser user, ITenantContext tenant, TimeProvider clock,
    Nexo.Application.Team.IInvitationQuotaLock companyLock) : IHandler<CancelScheduledCountCommand, Done>
{
    public async Task<Result<Done>> Handle(CancelScheduledCountCommand command, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } company) return Guard.NoCompany;
        var reason = command.Reason?.Trim();
        if (reason is not { Length: >= 8 and <= 250 }) return Error.Validation("count.cancel_reason", "Escribe un motivo de 8 a 250 caracteres.");
        await using var tx = await companyLock.AcquireAsync(db, company, ct);
        var count = await CountShared.LoadAsync(db, command.CountId, ct);
        if (count is null) return CountShared.NotFound;
        if (!count.ScheduledFor.HasValue || count.Status is CountStatus.Approved or CountStatus.Cancelled)
            return Error.Conflict("count.cancel_status", "Solo se pueden cancelar tomas programadas sin aprobar.");
        count.CancelScheduled();
        db.AuditLogs.Add(AuditLog.Create(AuditScope.Company, AuditCategory.DataChange,
            company, clock.GetUtcNow(), user.UserId, user.Name, "inventory.count_cancelled", $"Canceló {count.Code}. Motivo: {reason}", "InventoryCount", count.Id.ToString()));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new Done();
    }
}

internal sealed class ApproveCountHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock, StockLedger ledger, ITenantContext tenant, Nexo.Application.Team.IInvitationQuotaLock companyLock)
    : IHandler<ApproveCountCommand, Done>
{
    public async Task<Result<Done>> Handle(ApproveCountCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } company) return Guard.NoCompany;
        await using var tx = await companyLock.AcquireAsync(db, company, ct);
        var count = await CountShared.LoadAsync(db, c.CountId, ct);
        if (count is null) return CountShared.NotFound;
        if (count.ScheduledFor.HasValue && count.Status == CountStatus.InReview)
        {
            var current = (await CountShared.Snapshot(db, count.LocationId, ct)).ToDictionary(line => line.ProductId, line => line.Expected);
            if (count.Lines.Any(line => current.GetValueOrDefault(line.ProductId) != line.Expected) ||
                current.Any(line => line.Value != 0 && count.Lines.All(expected => expected.ProductId != line.Key)))
                return Error.Conflict("count.stock_changed", "El stock cambió desde el inicio de la toma. Concilia los movimientos o cancela y programa un nuevo conteo.");
        }
        var result = count.Approve(user.UserId!.Value, clock.GetUtcNow());
        if (result.IsFailure) return result.Error!;
        foreach (var line in count.Lines.Where(l => l.Difference != 0))
            await ledger.AdjustAsync(line.ProductId, count.LocationId, line.Difference, line.Explanation ?? "Diferencia de toma física", count.Code, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new Done();
    }
}
