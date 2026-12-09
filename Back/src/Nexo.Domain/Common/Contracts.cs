namespace Nexo.Domain.Common;

/// <summary>Entidad operativa que pertenece a una empresa (espacio de trabajo).</summary>
public interface ITenantEntity
{
    Guid CompanyId { get; }
}

/// <summary>Campos de auditoría que se completan automáticamente al guardar.</summary>
public interface IAuditable
{
    DateTimeOffset CreatedAt { get; }
    Guid? CreatedBy { get; }
    DateTimeOffset? UpdatedAt { get; }
    Guid? UpdatedBy { get; }
}

/// <summary>Borrado lógico: la fila se conserva y queda oculta por un filtro global.</summary>
public interface ISoftDeletable
{
    bool IsDeleted { get; }
    DateTimeOffset? DeletedAt { get; }
    Guid? DeletedBy { get; }
}
