using Nexo.Domain.Common;

namespace Nexo.Domain.Service;

/// <summary>Datos de inventario de la orden: tipo de servicio (para la receta) y espera de repuestos.</summary>
public sealed partial class ServiceOrder
{
    /// <summary>Tipo de servicio que define el consumo sugerido (ej. «Mantenimiento preventivo de laptop»).</summary>
    public string? ServiceType { get; private set; }

    /// <summary>
    /// Indicador «Esperando repuesto». No es un estado del flujo: la matriz de transiciones no lo contempla, así que se
    /// muestra como etiqueta en la orden y en el tablero sin cambiar el estado principal.
    /// </summary>
    public bool WaitingForParts { get; private set; }
    public string? WaitingForPartsNote { get; private set; }

    public void SetServiceType(string? serviceType) =>
        ServiceType = string.IsNullOrWhiteSpace(serviceType) ? null : serviceType.Trim();

    public void MarkWaitingForParts(string note)
    {
        WaitingForParts = true;
        WaitingForPartsNote = note.Trim();
    }

    public void ClearWaitingForParts()
    {
        WaitingForParts = false;
        WaitingForPartsNote = null;
    }

    /// <summary>Lleva al cobro el total de materiales cobrados al confirmar (se suma al valor del servicio).</summary>
    public Result AddMaterialsCharge(decimal amount, Guid by, DateTimeOffset now)
    {
        if (IsClosed) return Error.Conflict("service.closed", "La orden ya fue entregada y no se puede modificar.");
        if (amount <= 0) return Result.Success();
        MaterialsCharged += amount;
        return AddNote($"Materiales confirmados: USD {amount:0.00} al cobro.", by, now);
    }

    /// <summary>Total de materiales cobrables confirmados. El saldo de la orden lo incluye.</summary>
    public decimal MaterialsCharged { get; private set; }
}
