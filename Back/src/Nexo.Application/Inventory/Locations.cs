using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Platform;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;

namespace Nexo.Application.Inventory;

public sealed record LocationDto(
    Guid Id, Guid BranchId, string BranchName, string Name, LocationType Type, string? Address, string? Responsible, bool IsActive,
    string? OperatedBy, string? OperatorTaxId, string? OperatorContact, string? OperatorEmail, decimal Units);

public sealed record BranchDto(Guid Id, string Name, string? City, string? Address, bool IsActive, IReadOnlyList<LocationDto> Locations);

public sealed record ListBranchesQuery;

public sealed record SaveBranchCommand(string Name, string? City, string? Address, bool IsActive, bool CreateStore)
{
    public Guid? Id { get; init; }
}

public sealed record SaveLocationCommand(
    Guid BranchId, string Name, LocationType Type, string? Address, string? Responsible, bool IsActive, string? OperatedBy,
    string? OperatorTaxId, string? OperatorContact, string? OperatorEmail)
{
    public Guid? Id { get; init; }
}

internal static class LocationCodes
{
    public static string From(string name) =>
        Company.SuggestSlug(name)[3..] is { Length: > 0 } slug ? slug[..Math.Min(slug.Length, 36)] : "ubicacion";

    public static async Task<string> UniqueAsync<T>(IQueryable<T> set, Func<string, System.Linq.Expressions.Expression<Func<T, bool>>> exists,
        string name, CancellationToken ct)
    {
        var baseCode = From(name);
        var code = baseCode;
        for (var i = 2; await set.AnyAsync(exists(code), ct); i++) code = $"{baseCode}-{i}";
        return code;
    }
}

internal sealed class ListBranchesHandler(IAppDbContext db, ITenantContext tenant) : IHandler<ListBranchesQuery, IReadOnlyList<BranchDto>>
{
    public async Task<Result<IReadOnlyList<BranchDto>>> Handle(ListBranchesQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var branches = await db.Branches.AsNoTracking().OrderBy(b => b.Name).ToListAsync(ct);
        var locations = await db.Locations.AsNoTracking().OrderBy(l => l.Name).ToListAsync(ct);
        var units = await db.StockLevels.GroupBy(s => s.LocationId).Select(g => new { g.Key, Units = g.Sum(s => s.Quantity) })
            .ToDictionaryAsync(x => x.Key, x => x.Units, ct);

        return Result.Success<IReadOnlyList<BranchDto>>([.. branches.Select(b => new BranchDto(b.Id, b.Name, b.City, b.Address, b.IsActive,
            [.. locations.Where(l => l.BranchId == b.Id).Select(l => l.ToDto(b.Name, units.GetValueOrDefault(l.Id)))]))]);
    }
}

internal static class LocationMapping
{
    public static LocationDto ToDto(this Location l, string branchName, decimal units) => new(
        l.Id, l.BranchId, branchName, l.Name, l.Type, l.Address, l.Responsible, l.IsActive, l.OperatedBy, l.OperatorTaxId,
        l.OperatorContact, l.OperatorEmail, units);
}

internal sealed class SaveBranchValidator : AbstractValidator<SaveBranchCommand>
{
    public SaveBranchValidator() => RuleFor(x => x.Name).NotEmpty().WithMessage("Escribe el nombre de la sucursal.").MaximumLength(120);
}

internal sealed class SaveBranchHandler(IAppDbContext db, ITenantContext tenant) : IHandler<SaveBranchCommand, Done>
{
    public async Task<Result<Done>> Handle(SaveBranchCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        Branch branch;
        if (c.Id is { } id)
        {
            var existing = await db.Branches.FirstOrDefaultAsync(b => b.Id == id, ct);
            if (existing is null) return Error.NotFound("branch.not_found", "No encontramos la sucursal.");
            if (c.IsActive && !existing.IsActive && await PlanLimits.CheckBranchesAsync(db, companyId, 1, ct) is { } closed) return closed;
            branch = existing;
        }
        else
        {
            if (c.IsActive && await PlanLimits.CheckBranchesAsync(db, companyId, 1, ct) is { } full) return full;
            var code = await LocationCodes.UniqueAsync(db.Branches, code => b => b.Code == code, c.Name, ct);
            branch = Branch.Create(c.Name, code, c.City, c.Address);
            db.Branches.Add(branch);
            if (c.CreateStore)
            {
                var storeName = $"Tienda {c.City?.Trim() ?? c.Name.Trim()}";
                var storeCode = await LocationCodes.UniqueAsync(db.Locations, code => l => l.Code == code, storeName, ct);
                var store = Location.Create(branch.Id, storeName, storeCode, LocationType.Store);
                store.Update(branch.Id, storeName, LocationType.Store, c.Address, null, true, null, null, null, null);
                db.Locations.Add(store);
            }
        }
        branch.Update(c.Name, c.City, c.Address, c.IsActive);
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

internal sealed class SaveLocationValidator : AbstractValidator<SaveLocationCommand>
{
    public SaveLocationValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Escribe el nombre de la ubicación.").MaximumLength(120);
        RuleFor(x => x.Address).NotEmpty().WithMessage("Escribe la dirección.").MaximumLength(250);
        RuleFor(x => x.BranchId).NotEmpty().WithMessage("Selecciona la sucursal.");
        RuleFor(x => x.OperatorEmail).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.OperatorEmail)).WithMessage("El correo no es válido.");
    }
}

internal sealed class SaveLocationHandler(IAppDbContext db, ITenantContext tenant) : IHandler<SaveLocationCommand, Done>
{
    public async Task<Result<Done>> Handle(SaveLocationCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        if (!await db.Branches.AnyAsync(b => b.Id == c.BranchId, ct))
            return Error.NotFound("branch.not_found", "No encontramos la sucursal.");

        Location location;
        if (c.Id is { } id)
        {
            var existing = await db.Locations.FirstOrDefaultAsync(l => l.Id == id, ct);
            if (existing is null) return Error.NotFound("location.not_found", "No encontramos la ubicación.");
            location = existing;
            if (!c.IsActive && location.IsActive && await db.StockLevels.AnyAsync(s => s.LocationId == id && s.Quantity > 0, ct))
                return Error.Conflict("location.has_stock", "Traslada sus existencias antes de desactivar la ubicación.");
        }
        else
        {
            var code = await LocationCodes.UniqueAsync(db.Locations, code => l => l.Code == code, c.Name, ct);
            location = Location.Create(c.BranchId, c.Name, code, c.Type);
            db.Locations.Add(location);
        }
        location.Update(c.BranchId, c.Name, c.Type, c.Address, c.Responsible, c.IsActive, c.OperatedBy, c.OperatorTaxId, c.OperatorContact,
            c.OperatorEmail);
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}
