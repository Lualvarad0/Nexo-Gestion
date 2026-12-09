using Microsoft.EntityFrameworkCore;
using Nexo.Domain.Common;
using Nexo.Domain.Customers;
using Nexo.Domain.Identity;

namespace Nexo.Application.Visits;

public sealed record SiteAddressInput(string Alias, string Direccion, string? Referencia, double? Latitud, double? Longitud,
    string? ContactoNombre, string? ContactoTelefono);
public sealed record SiteAddressDto(Guid Id, string Alias, string Direccion, string? Referencia, double? Latitud, double? Longitud,
    string? ContactoNombre, string? ContactoTelefono, bool EsPrincipal);

public sealed partial class FieldVisits
{
    private bool MayReadAddresses => Active && user.Role is { } r &&
        (RolePermissions.Has(r, Module.Service, PermissionAction.View) || RolePermissions.Has(r, Module.Customers, PermissionAction.View));
    private bool MayWriteAddresses => Active && user.Role is { } r &&
        (RolePermissions.Has(r, Module.Service, PermissionAction.Create) || RolePermissions.Has(r, Module.Customers, PermissionAction.Edit));

    private static SiteAddressDto AddressRow(CustomerAddress address) => new(address.Id, address.Alias, address.Address,
        address.Reference, address.Latitude, address.Longitude, address.ContactName, address.ContactPhone, address.Primary);

    public async Task<Result<IReadOnlyList<SiteAddressDto>>> Addresses(Guid id, CancellationToken ct)
    {
        if (!MayReadAddresses) return Forbidden;
        var client = await db.Customers.AsNoTracking().Include(c => c.SiteAddresses).SingleOrDefaultAsync(c => c.Id == id, ct);
        if (client is null) return Error.NotFound("customer.not_found", "No encontramos ese cliente.");
        var rows = client.SiteAddresses.OrderByDescending(a => a.Primary).ThenBy(a => a.Alias).Select(AddressRow).ToList();
        if (!rows.Any(a => a.EsPrincipal) && !string.IsNullOrWhiteSpace(client.Address))
            rows.Insert(0, new(Guid.Empty, "Principal", client.Address, null, null, null, client.ContactName, client.Phone, true));
        return Result.Success<IReadOnlyList<SiteAddressDto>>(rows);
    }

    public Task<Result<SiteAddressDto>> AddAddress(Guid id, SiteAddressInput input, CancellationToken ct) =>
        MayWriteAddresses ? transactions.RunAsync(tenant.CompanyId!.Value, token => SaveAddress(id, input, token), ct)
            : Task.FromResult<Result<SiteAddressDto>>(Forbidden);

    private async Task<Result<SiteAddressDto>> SaveAddress(Guid id, SiteAddressInput input, CancellationToken ct)
    {
        var client = await db.Customers.Include(c => c.SiteAddresses).SingleOrDefaultAsync(c => c.Id == id, ct);
        if (client is null) return Error.NotFound("customer.not_found", "No encontramos ese cliente.");
        var result = AddToClient(client, input);
        if (result.IsFailure) return result.Error!;
        await db.SaveChangesAsync(ct);
        return AddressRow(result.Value);
    }

    private static Result<CustomerAddress> AddToClient(Customer client, SiteAddressInput input)
    {
        if (input.Alias?.Trim().Length is not (>= 2 and <= 80) || input.Direccion?.Trim().Length is not (>= 6 and <= 200) ||
            input.Referencia?.Length > 200 || input.ContactoNombre?.Length > 120 || input.ContactoTelefono?.Length > 40 ||
            input.Latitud.HasValue != input.Longitud.HasValue || input.Latitud is < -90 or > 90 || input.Longitud is < -180 or > 180)
            return Error.Validation("customer.address", "Revisa el alias, la dirección y los datos de contacto.");
        var same = client.SiteAddresses.FirstOrDefault(address => string.Equals(address.Address, input.Direccion.Trim(), StringComparison.OrdinalIgnoreCase));
        return same ?? client.AddSiteAddress(input.Alias.Trim(), input.Direccion.Trim(), input.Referencia?.Trim(),
            input.Latitud, input.Longitud, input.ContactoNombre?.Trim(), input.ContactoTelefono?.Trim(),
            !client.SiteAddresses.Any(address => address.Primary) && string.IsNullOrWhiteSpace(client.Address));
    }
}
