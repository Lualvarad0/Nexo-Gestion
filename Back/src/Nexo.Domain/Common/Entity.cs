namespace Nexo.Domain.Common;

/// <summary>Base de toda entidad persistida. Los identificadores son GUID v7 (ordenables por tiempo).</summary>
public abstract class Entity
{
    public Guid Id { get; protected set; } = Guid.CreateVersion7();
}
