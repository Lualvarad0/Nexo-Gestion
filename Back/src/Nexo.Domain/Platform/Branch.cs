using Nexo.Domain.Common;

namespace Nexo.Domain.Platform;

/// <summary>Sucursal o sede de una empresa.</summary>
public sealed class Branch : TenantEntity
{
    private Branch() { }

    public string Name { get; private set; } = "";
    public string Code { get; private set; } = "";
    public string? City { get; private set; }
    public string? Address { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static Branch Create(string name, string code, string? city = null, string? address = null) => new()
    {
        Name = name.Trim(),
        Code = code.Trim().ToLowerInvariant(),
        City = city,
        Address = address,
    };

    public void Update(string name, string? city, string? address, bool isActive)
    {
        Name = name.Trim();
        City = string.IsNullOrWhiteSpace(city) ? null : city.Trim();
        Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim();
        IsActive = isActive;
    }
}

/// <summary>
/// Tipo de ubicación. Warehouse = bodega; TechnicianKit = kit que lleva un técnico (tiene responsable);
/// Vehicle = vehículo; Workshop = taller.
/// </summary>
public enum LocationType { Warehouse, Store, Premises, Other, TechnicianKit, Vehicle, Workshop }

/// <summary>
/// Bodega, tienda o local de una sucursal. Una bodega operada por otra entidad sigue siendo de la empresa:
/// la entidad queda registrada en <see cref="OperatedBy"/> como responsable de la operación.
/// </summary>
public sealed class Location : TenantEntity
{
    private Location() { }

    public Guid BranchId { get; private set; }
    public string Name { get; private set; } = "";
    public string Code { get; private set; } = "";
    public LocationType Type { get; private set; }
    public string? Address { get; private set; }
    public string? Responsible { get; private set; }
    public bool IsActive { get; private set; } = true;
    public string? OperatedBy { get; private set; }
    public string? OperatorTaxId { get; private set; }
    public string? OperatorContact { get; private set; }
    public string? OperatorEmail { get; private set; }

    public bool IsThirdParty => OperatedBy is not null;

    /// <summary>Colaborador a cargo (obligatorio en los kits de técnico).</summary>
    public Guid? ResponsibleUserId { get; private set; }
    /// <summary>Vehículo con el que se mueve el kit (texto libre, ej. «Moto ABC-123»).</summary>
    public string? Vehicle { get; private set; }

    public bool IsKit => Type == LocationType.TechnicianKit;

    public void AssignResponsible(Guid? userId, string? vehicle)
    {
        ResponsibleUserId = userId;
        Vehicle = Clean(vehicle);
    }

    public static Location Create(Guid branchId, string name, string code, LocationType type,
        string? operatedBy = null, string? operatorTaxId = null, string? operatorContact = null)
    {
        var location = new Location { Code = code.Trim().ToLowerInvariant() };
        location.Update(branchId, name, type, null, null, true, operatedBy, operatorTaxId, operatorContact, null);
        return location;
    }

    public void Update(Guid branchId, string name, LocationType type, string? address, string? responsible, bool isActive,
        string? operatedBy, string? operatorTaxId, string? operatorContact, string? operatorEmail)
    {
        BranchId = branchId;
        Name = name.Trim();
        Type = type;
        Address = Clean(address);
        Responsible = Clean(responsible);
        IsActive = isActive;
        OperatedBy = Clean(operatedBy);
        OperatorTaxId = OperatedBy is null ? null : Clean(operatorTaxId);
        OperatorContact = OperatedBy is null ? null : Clean(operatorContact);
        OperatorEmail = OperatedBy is null ? null : Clean(operatorEmail);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
