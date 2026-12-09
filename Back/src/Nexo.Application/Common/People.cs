using Microsoft.EntityFrameworkCore;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;

namespace Nexo.Application.Common;

public sealed record PersonItem(Guid Id, string Name, CompanyRole Role);

/// <summary>Colaboradores activos de la empresa (para elegir responsables). Solo nombre y rol.</summary>
public sealed record ListPeopleQuery;

internal sealed class ListPeopleHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users) : IHandler<ListPeopleQuery, IReadOnlyList<PersonItem>>
{
    public async Task<Result<IReadOnlyList<PersonItem>>> Handle(ListPeopleQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var members = await db.Memberships.Where(m => m.Status == MembershipStatus.Active).Select(m => new { m.UserId, m.Role }).ToListAsync(ct);
        var names = await users.GetAsync(members.Select(m => m.UserId), ct);
        return Result.Success<IReadOnlyList<PersonItem>>([.. members
            .Where(m => names.ContainsKey(m.UserId))
            .Select(m => new PersonItem(m.UserId, names[m.UserId].FullName, m.Role))
            .OrderBy(p => p.Name)]);
    }
}

public sealed record CustomerRef(Guid Id, string Name, string IdNumber);

/// <summary>Clientes para elegir en pedidos y ventas (solo nombre e identificación).</summary>
public sealed record CustomerLookupQuery;

internal sealed class CustomerLookupHandler(IAppDbContext db, ITenantContext tenant) : IHandler<CustomerLookupQuery, IReadOnlyList<CustomerRef>>
{
    public async Task<Result<IReadOnlyList<CustomerRef>>> Handle(CustomerLookupQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        return Result.Success<IReadOnlyList<CustomerRef>>(await db.Customers.AsNoTracking()
            .OrderBy(c => c.Name).Select(c => new CustomerRef(c.Id, c.Name, c.IdNumber)).ToListAsync(ct));
    }
}
