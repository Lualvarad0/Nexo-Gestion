using Nexo.Domain.Common;

namespace Nexo.Domain.Service;

public sealed class OrderNotice : Entity, ITenantEntity
{
    public Guid CompanyId { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid Version { get; private set; }
    public string Kind { get; private set; } = "";
    public DateTimeOffset Due { get; private set; }
    public DateTimeOffset? Completed { get; set; }
    public string? Outcome { get; set; }
    public DateTimeOffset? Claim { get; set; }
    public int Attempts { get; set; }

    public static OrderNotice Schedule(ServiceOrder order, string kind, DateTimeOffset due) =>
        new() { CompanyId = order.CompanyId, OrderId = order.Id, Version = order.QuoteToken!.Value, Kind = kind, Due = due };

    public bool Applicable(ServiceOrder order) => Version == order.QuoteToken && order.CancellationReason == null &&
        Kind switch
        {
            "Presupuesto" => order.QuoteState is "Enviado" or "Aprobado" or "Rechazado",
            "Listo" => order.Status is ServiceOrderStatus.ReadyForDelivery or ServiceOrderStatus.Delivered,
            "Entrega" => order.Status == ServiceOrderStatus.Delivered,
            _ => order.Status == ServiceOrderStatus.PendingApproval && order.QuoteState == "Enviado"
        };
}
