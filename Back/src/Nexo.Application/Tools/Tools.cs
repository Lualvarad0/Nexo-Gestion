using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Application.Orders;
using Nexo.Domain.Tools;

namespace Nexo.Application.Tools;

public sealed record ToolDto(
    Guid Id, string Code, string Name, string Type, ToolStatus Status, string Location, Guid? ResponsibleId, string? ResponsibleName,
    DateOnly? AssignedFrom, DateOnly? DueOn, IReadOnlyList<ToolHistoryDto> History);

public sealed record ToolHistoryDto(DateOnly On, string Description);

public sealed record ListToolsQuery(ToolStatus? Status, string? Type, bool Mine);

internal sealed class ListToolsHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user, IUserDirectory users)
    : IHandler<ListToolsQuery, IReadOnlyList<ToolDto>>
{
    public async Task<Result<IReadOnlyList<ToolDto>>> Handle(ListToolsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var query = db.Tools.AsNoTracking().Include(t => t.History).AsQueryable();
        if (q.Status is { } status) query = query.Where(t => t.Status == status);
        if (!string.IsNullOrWhiteSpace(q.Type)) query = query.Where(t => t.Type == q.Type);
        if (q.Mine && user.UserId is { } me) query = query.Where(t => t.ResponsibleUserId == me);

        var tools = await query.OrderBy(t => t.Code).ToListAsync(ct);
        var names = await users.GetAsync(tools.Where(t => t.ResponsibleUserId is not null).Select(t => t.ResponsibleUserId!.Value), ct);
        return Result.Success<IReadOnlyList<ToolDto>>([.. tools.Select(t => new ToolDto(
            t.Id, t.Code, t.Name, t.Type, t.Status, t.Location, t.ResponsibleUserId,
            t.ResponsibleUserId is { } r && names.TryGetValue(r, out var u) ? u.FullName : null,
            t.AssignedFrom, t.DueOn,
            [.. t.History.OrderByDescending(h => h.On).Select(h => new ToolHistoryDto(h.On, h.Description))]))]);
    }
}

public sealed record SaveToolCommand(Guid? Id, string Code, string Name, string Type, ToolStatus Status, string Location,
    Guid? ResponsibleId, DateOnly? AssignedFrom, DateOnly? DueOn);

internal sealed class SaveToolValidator : AbstractValidator<SaveToolCommand>
{
    public SaveToolValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(160);
        RuleFor(x => x.Type).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Location).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.ResponsibleId).NotNull()
            .When(x => x.Status is ToolStatus.Assigned or ToolStatus.InField or ToolStatus.Overdue)
            .WithMessage("Selecciona la persona responsable.");
        RuleFor(x => x.DueOn).Must((x, due) => due is null || x.AssignedFrom is null || due >= x.AssignedFrom)
            .WithMessage("La devolución debe ser igual o posterior a la asignación.");
    }
}

internal sealed class SaveToolHandler(IAppDbContext db, ITenantContext tenant, TimeProvider clock) : IHandler<SaveToolCommand, Done>
{
    public async Task<Result<Done>> Handle(SaveToolCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        var code = c.Code.Trim().ToUpperInvariant();
        if (await db.Tools.AnyAsync(t => t.Code == code && t.Id != c.Id, ct))
            return Error.Conflict("tool.code_exists", "Ya existe una herramienta con ese código.");
        var tool = c.Id is { } id ? await db.Tools.SingleOrDefaultAsync(t => t.Id == id, ct) : null;
        if (c.Id is not null && tool is null) return Error.NotFound("tool.not_found", "No encontramos la herramienta.");
        if (c.ResponsibleId is { } responsible && responsible != tool?.ResponsibleUserId &&
            !await db.Memberships.AnyAsync(m => m.UserId == responsible && m.Status == MembershipStatus.Active, ct))
            return Error.Validation("tool.responsible", "Selecciona un colaborador activo de esta empresa.");

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime.AddHours(-5));
        if (DateRules.Check(DateField.Purchase, c.AssignedFrom, today, tool?.AssignedFrom) is { } fromError) return fromError;
        if (DateRules.Check(DateField.Promise, c.DueOn, today, tool?.DueOn) is { } dateError) return dateError;
        if (tool is null)
        {
            tool = Tool.Create(companyId, code, c.Name, c.Type, c.Status, c.Location, c.ResponsibleId, c.AssignedFrom, c.DueOn);
            tool.AddHistory(today, "Herramienta registrada.");
            db.Tools.Add(tool);
        }
        else
        {
            tool.Update(code, c.Name, c.Type, c.Status, c.Location, c.ResponsibleId, c.AssignedFrom, c.DueOn);
            tool.AddHistory(today, "Datos de la herramienta actualizados.");
        }

        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

public sealed record DeleteToolCommand(Guid Id);

internal sealed class DeleteToolHandler(IAppDbContext db, ITenantContext tenant) : IHandler<DeleteToolCommand, Done>
{
    public async Task<Result<Done>> Handle(DeleteToolCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var tool = await db.Tools.SingleOrDefaultAsync(t => t.Id == c.Id, ct);
        if (tool is null) return Error.NotFound("tool.not_found", "No encontramos la herramienta.");
        // Las herramientas nunca se borran (se conserva el historial): se dan de baja desde Inventario.
        return Error.Conflict("tool.no_delete", "Las herramientas no se eliminan: dala de baja con un motivo para conservar su historial.");
    }
}

public sealed record ToolPeopleQuery;
public sealed record ToolPerson(Guid Id, string Name);

internal sealed class ToolPeopleHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users)
    : IHandler<ToolPeopleQuery, IReadOnlyList<ToolPerson>>
{
    public async Task<Result<IReadOnlyList<ToolPerson>>> Handle(ToolPeopleQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var ids = await db.Memberships.Where(m => m.Status == MembershipStatus.Active).Select(m => m.UserId).ToListAsync(ct);
        var people = await users.GetAsync(ids, ct);
        return Result.Success<IReadOnlyList<ToolPerson>>([.. people.Values.OrderBy(u => u.FullName).Select(u => new ToolPerson(u.Id, u.FullName))]);
    }
}

public sealed record RepairStockQuery;
public sealed record RepairStockItem(Guid Id, string Code, string Name, string Category, decimal Available);

internal sealed class RepairStockHandler(IAppDbContext db, ITenantContext tenant)
    : IHandler<RepairStockQuery, IReadOnlyList<RepairStockItem>>
{
    public async Task<Result<IReadOnlyList<RepairStockItem>>> Handle(RepairStockQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var stock = await (
            from s in db.StockLevels
            join p in db.Products on s.ProductId equals p.Id
            join l in db.Locations on s.LocationId equals l.Id
            join b in db.Branches on l.BranchId equals b.Id
            where s.Quantity > 0 && l.IsActive && b.IsActive
            group s by new { p.Id, p.Code, p.Name, p.Category } into g
            orderby g.Key.Name, g.Key.Code
            select new RepairStockItem(g.Key.Id, g.Key.Code, g.Key.Name, g.Key.Category, g.Sum(s => s.Quantity))
        ).ToListAsync(ct);
        var reserved = await Availability.ReservedAsync(db, stock.Select(p => p.Id), null, ct);
        return Result.Success<IReadOnlyList<RepairStockItem>>([.. stock
            .Select(p => p with { Available = p.Available - reserved.GetValueOrDefault(p.Id) })
            .Where(p => p.Available > 0)]);
    }
}
