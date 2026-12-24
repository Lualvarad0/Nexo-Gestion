using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Tools;

namespace Nexo.Application.Inventory;

public sealed record HerramientaFila(
    Guid Id, string Codigo, string Nombre, string Categoria, ToolStatus Estado, bool Vencida, Guid? ResponsableId, string? Responsable,
    string Ubicacion, DateOnly? Desde, DateOnly? DevolverEl, DateOnly? ProximoMantenimiento, string? MotivoBaja, LoanDestination? Destino);

public sealed record HerramientasConteo(int Todas, int Disponibles, int Prestadas, int EnMantenimiento, int Vencidas, int DadasDeBaja);

public sealed record HerramientasVista(IReadOnlyList<HerramientaFila> Items, HerramientasConteo Conteo, IReadOnlyList<PersonaOpcion> Personas,
    bool Gestionar, Guid? Yo);

public sealed record PersonaOpcion(Guid Id, string Nombre);

public sealed record GuardarHerramienta(string Codigo, string Nombre, string Categoria, string? Ubicacion, DateOnly? ProximoMantenimiento);
public sealed record PrestarHerramienta(Guid UsuarioId, LoanDestination Destino, DateOnly? DevolverEl);
public sealed record DevolverHerramienta(string Estado, string? Observaciones);
public sealed record MantenimientoHerramienta(string? Observaciones, DateOnly? ProximoMantenimiento);
public sealed record BajaHerramienta(string Motivo);

public sealed record HistorialEntrada(DateOnly Fecha, string Descripcion);
public sealed record PrestamoDto(Guid Id, string Usuario, LoanDestination Destino, DateOnly Desde, DateOnly? DevolverEl, DateOnly? DevueltaEl,
    string? EstadoAlDevolver, string? Observaciones);
public sealed record HerramientaHistorial(HerramientaFila Herramienta, IReadOnlyList<HistorialEntrada> Eventos, IReadOnlyList<PrestamoDto> Prestamos);

/// <summary>
/// Herramientas del taller dentro de Inventario: préstamos, devoluciones, mantenimiento y baja. Nunca se borran: la baja
/// conserva el historial. El técnico solo presta o devuelve a su nombre.
/// </summary>
public sealed class ToolService(IAppDbContext db, InventoryAccess access, IUserDirectory users, TimeProvider clock)
{
    private static readonly TimeZoneInfo Ecuador = TimeZoneInfo.FindSystemTimeZoneById("America/Guayaquil");
    private static readonly Error Missing = Error.NotFound("tool.not_found", "No encontramos la herramienta.");
    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Ecuador).DateTime);

    public async Task<Result<HerramientasVista>> List(string? estado, CancellationToken ct)
    {
        if (!access.CanView) return InventoryAccess.Denied;
        var tools = await db.Tools.AsNoTracking().Include(t => t.Loans).OrderBy(t => t.Code).ToListAsync(ct);
        var people = await PeopleAsync(ct);
        var names = people.ToDictionary(p => p.Id, p => p.Nombre);
        var missing = tools.Where(t => t.ResponsibleUserId is { } r && !names.ContainsKey(r)).Select(t => t.ResponsibleUserId!.Value).ToList();
        foreach (var (id, user) in await users.GetAsync(missing, ct)) names[id] = user.FullName;
        var today = Today;
        var rows = tools.Select(t => Row(t, names, today)).ToList();
        var count = new HerramientasConteo(rows.Count(r => r.Estado != ToolStatus.Retired), rows.Count(r => r.Estado == ToolStatus.Available),
            rows.Count(r => r.Estado is ToolStatus.Assigned or ToolStatus.InField or ToolStatus.Overdue),
            rows.Count(r => r.Estado == ToolStatus.Maintenance), rows.Count(r => r.Vencida), rows.Count(r => r.Estado == ToolStatus.Retired));
        IEnumerable<HerramientaFila> filtered = estado switch
        {
            "disponibles" => rows.Where(r => r.Estado == ToolStatus.Available),
            "prestadas" => rows.Where(r => r.Estado is ToolStatus.Assigned or ToolStatus.InField or ToolStatus.Overdue),
            "mantenimiento" => rows.Where(r => r.Estado == ToolStatus.Maintenance),
            "vencidas" => rows.Where(r => r.Vencida),
            "baja" => rows.Where(r => r.Estado == ToolStatus.Retired),
            "mias" => rows.Where(r => r.ResponsableId == access.UserId && r.Estado != ToolStatus.Retired),
            _ => rows.Where(r => r.Estado != ToolStatus.Retired),
        };
        return new HerramientasVista([.. filtered], count, people, access.CanManageTools, access.UserId);
    }

    public async Task<Result<HerramientaFila>> Save(Guid? id, GuardarHerramienta body, CancellationToken ct)
    {
        if (!access.CanManageTools || access.CompanyId is not { } companyId) return InventoryAccess.Denied;
        if (string.IsNullOrWhiteSpace(body.Codigo) || string.IsNullOrWhiteSpace(body.Nombre))
            return Error.Validation("tool.required", "Escribe el código y el nombre de la herramienta.");
        var code = body.Codigo.Trim().ToUpperInvariant();
        if (await db.Tools.AnyAsync(t => t.Code == code && t.Id != id, ct))
            return Error.Conflict("tool.code_exists", "Ya existe una herramienta con ese código.");
        Tool? tool;
        if (id is { } existing)
        {
            tool = await db.Tools.FirstOrDefaultAsync(t => t.Id == existing, ct);
            if (tool is null) return Missing;
            if (DateRules.Check(DateField.Term, body.ProximoMantenimiento, clock, tool.NextMaintenanceOn) is { } dateError) return dateError;
            tool.Describe(code, body.Nombre, body.Categoria ?? "", body.Ubicacion ?? tool.Location, body.ProximoMantenimiento);
            tool.AddHistory(Today, "Datos de la herramienta actualizados.");
        }
        else
        {
            if (DateRules.Check(DateField.Term, body.ProximoMantenimiento, clock) is { } newDateError) return newDateError;
            tool = Tool.Create(companyId, code, body.Nombre, body.Categoria ?? "", ToolStatus.Available, body.Ubicacion ?? "Bodega", null, null, null);
            tool.Describe(code, body.Nombre, body.Categoria ?? "", body.Ubicacion ?? "Bodega", body.ProximoMantenimiento);
            tool.AddHistory(Today, "Herramienta registrada.");
            db.Tools.Add(tool);
        }
        await db.SaveChangesAsync(ct);
        return await RowAsync(tool.Id, ct);
    }

    public async Task<Result<HerramientaFila>> Lend(Guid id, PrestarHerramienta body, CancellationToken ct)
    {
        if (!access.CanUseTools && !access.CanManageTools) return InventoryAccess.Denied;
        if (!access.CanManageTools && body.UsuarioId != access.UserId)
            return Error.Forbidden("tool.own_only", "Solo puedes prestarte herramientas a tu nombre.");
        if (!await db.Memberships.AnyAsync(m => m.UserId == body.UsuarioId && m.Status == MembershipStatus.Active, ct))
            return Error.Validation("tool.person", "Elige un colaborador activo de esta empresa.");
        if (DateRules.Check(DateField.Promise, body.DevolverEl, clock) is { } dateError) return dateError;
        var tool = await LoadAsync(id, ct);
        if (tool is null) return Missing;
        var name = (await users.GetAsync([body.UsuarioId], ct)).GetValueOrDefault(body.UsuarioId)?.FullName ?? "colaborador";
        var lent = tool.Lend(body.UsuarioId, name, body.Destino, body.DevolverEl, Today, access.UserId!.Value);
        if (lent.IsFailure) return lent.Error!;
        await db.SaveChangesAsync(ct);
        return await RowAsync(id, ct);
    }

    public async Task<Result<HerramientaFila>> Return(Guid id, DevolverHerramienta body, CancellationToken ct)
    {
        var tool = await LoadAsync(id, ct);
        if (tool is null) return Missing;
        if (!access.CanManageTools && !(access.CanUseTools && tool.ResponsibleUserId == access.UserId)) return InventoryAccess.Denied;
        if (string.IsNullOrWhiteSpace(body.Estado)) return Error.Validation("tool.condition", "Indica en qué estado vuelve la herramienta.");
        var returned = tool.Return(body.Estado, body.Observaciones, Today);
        if (returned.IsFailure) return returned.Error!;
        await db.SaveChangesAsync(ct);
        return await RowAsync(id, ct);
    }

    public async Task<Result<HerramientaFila>> SendToMaintenance(Guid id, MantenimientoHerramienta body, CancellationToken ct) =>
        await ChangeAsync(id, tool => tool.SendToMaintenance(body.Observaciones, Today), ct);

    public async Task<Result<HerramientaFila>> ReceiveFromMaintenance(Guid id, MantenimientoHerramienta body, CancellationToken ct) =>
        DateRules.Check(DateField.Term, body.ProximoMantenimiento, clock) is { } dateError ? dateError : await ChangeAsync(id, tool => tool.ReceiveFromMaintenance(body.ProximoMantenimiento, Today), ct);

    public async Task<Result<HerramientaFila>> Retire(Guid id, BajaHerramienta body, CancellationToken ct) =>
        await ChangeAsync(id, tool => tool.Retire(body.Motivo ?? "", Today), ct);

    public async Task<Result<HerramientaHistorial>> History(Guid id, CancellationToken ct)
    {
        if (!access.CanView) return InventoryAccess.Denied;
        var tool = await db.Tools.AsNoTracking().Include(t => t.History).Include(t => t.Loans).FirstOrDefaultAsync(t => t.Id == id, ct);
        if (tool is null) return Missing;
        var ids = tool.Loans.Select(l => l.UserId).Append(tool.ResponsibleUserId ?? Guid.Empty).Where(g => g != Guid.Empty);
        var people = (await users.GetAsync(ids, ct)).ToDictionary(p => p.Key, p => p.Value.FullName);
        return new HerramientaHistorial(Row(tool, people, Today),
            [.. tool.History.OrderByDescending(h => h.On).Select(h => new HistorialEntrada(h.On, h.Description))],
            [.. tool.Loans.OrderByDescending(l => l.From).Select(l => new PrestamoDto(l.Id, people.GetValueOrDefault(l.UserId, "Colaborador"),
                l.Destination, l.From, l.DueOn, l.ReturnedOn, l.ReturnCondition, l.Notes))]);
    }

    private async Task<Result<HerramientaFila>> ChangeAsync(Guid id, Func<Tool, Result> change, CancellationToken ct)
    {
        if (!access.CanManageTools) return InventoryAccess.Denied;
        var tool = await LoadAsync(id, ct);
        if (tool is null) return Missing;
        var changed = change(tool);
        if (changed.IsFailure) return changed.Error!;
        await db.SaveChangesAsync(ct);
        return await RowAsync(id, ct);
    }

    private Task<Tool?> LoadAsync(Guid id, CancellationToken ct) =>
        db.Tools.Include(t => t.History).Include(t => t.Loans).FirstOrDefaultAsync(t => t.Id == id, ct);

    private async Task<HerramientaFila> RowAsync(Guid id, CancellationToken ct)
    {
        var tool = await db.Tools.AsNoTracking().Include(t => t.Loans).FirstAsync(t => t.Id == id, ct);
        var people = tool.ResponsibleUserId is { } r
            ? (await users.GetAsync([r], ct)).ToDictionary(p => p.Key, p => p.Value.FullName)
            : [];
        return Row(tool, people, Today);
    }

    private static HerramientaFila Row(Tool t, IReadOnlyDictionary<Guid, string> names, DateOnly today) => new(
        t.Id, t.Code, t.Name, t.Type, t.Status == ToolStatus.Overdue ? ToolStatus.Assigned : t.Status, t.IsOverdue(today) || t.Status == ToolStatus.Overdue,
        t.ResponsibleUserId, t.ResponsibleUserId is { } r ? names.GetValueOrDefault(r) : null, t.Location, t.AssignedFrom, t.DueOn,
        t.NextMaintenanceOn, t.RetiredReason, t.Loans.Where(l => l.ReturnedOn is null).OrderByDescending(l => l.From).FirstOrDefault()?.Destination);

    private async Task<IReadOnlyList<PersonaOpcion>> PeopleAsync(CancellationToken ct)
    {
        var ids = await db.Memberships.Where(m => m.Status == MembershipStatus.Active).Select(m => m.UserId).ToListAsync(ct);
        return [.. (await users.GetAsync(ids, ct)).Values.OrderBy(u => u.FullName).Select(u => new PersonaOpcion(u.Id, u.FullName))];
    }
}
