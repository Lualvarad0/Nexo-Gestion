namespace Nexo.Domain.Common;

public abstract class AuditableEntity : Entity, IAuditable, ISoftDeletable
{
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }
    public Guid? UpdatedBy { get; private set; }
    public bool IsDeleted { get; private set; }
    public DateTimeOffset? DeletedAt { get; private set; }
    public Guid? DeletedBy { get; private set; }

    public void MarkCreated(DateTimeOffset at, Guid? by)
    {
        CreatedAt = at;
        CreatedBy = by;
    }

    public void MarkUpdated(DateTimeOffset at, Guid? by)
    {
        UpdatedAt = at;
        UpdatedBy = by;
    }

    public void MarkDeleted(DateTimeOffset at, Guid? by)
    {
        IsDeleted = true;
        DeletedAt = at;
        DeletedBy = by;
    }
}

/// <summary>Entidad auditable que pertenece a una empresa. La empresa se asigna al guardar y no cambia.</summary>
public abstract class TenantEntity : AuditableEntity, ITenantEntity
{
    public Guid CompanyId { get; private set; }

    /// <summary>Lo usa la infraestructura al guardar; no se expone a los casos de uso.</summary>
    public void AssignCompany(Guid companyId)
    {
        if (CompanyId != Guid.Empty && CompanyId != companyId)
            throw new InvalidOperationException("Una entidad no puede cambiar de empresa.");
        CompanyId = companyId;
    }
}
