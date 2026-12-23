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
    public string? ProviderId { get; private set; }
    public string? Destination { get; private set; }
    public string? Body { get; set; }
    public DateTimeOffset? Delivered { get; private set; }
    public DateTimeOffset? Read { get; private set; }
    public bool Failed { get; private set; }
    public bool Fallback { get; set; }
    // La clave única (orden, versión, tipo) distingue destinatarios sin guardar datos personales en el tipo.
    public string EventKind => Kind.Split('/')[0];
    public static string QuoteRecipientKey(string? phone, string? email)
    {
        var target = OrderChannels.Phone(phone) ?? email!.Trim().ToLowerInvariant();
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(target));
        return "Presupuesto/" + Convert.ToHexString(hash);
    }

    public void Manual(string phone) => Destination = phone;

    public void Sent(string id, string destination)
    {
        ProviderId = id;
        Destination = destination;
    }

    public void UpdateState(string status, DateTimeOffset at)
    {
        if (Read != null) return;
        switch (status.ToUpperInvariant())
        {
            case "READ": case "PLAYED": case "4": case "5":
                Delivered ??= at;
                Read = at;
                Failed = false;
                break;
            case "DELIVERY_ACK": case "DELIVERED": case "3":
                Delivered ??= at;
                Failed = false;
                break;
            case "ERROR": case "FAILED": case "0":
                if (Delivered == null) Failed = true;
                break;
        }
    }

    public DateTimeOffset? Claim { get; set; }
    public int Attempts { get; set; }

    public static OrderNotice Schedule(ServiceOrder order, string kind, DateTimeOffset due) =>
        new() { CompanyId = order.CompanyId, OrderId = order.Id, Version = order.QuoteToken!.Value, Kind = kind, Due = due };

    public bool Applicable(ServiceOrder order) => Version == order.QuoteToken && order.CancellationReason == null &&
        EventKind switch
        {
            "Recibido" => true,
            "Presupuesto" => order.QuoteState is "Enviado" or "Aprobado" or "Rechazado",
            "Listo" => order.Status is ServiceOrderStatus.ReadyForDelivery or ServiceOrderStatus.Delivered,
            "Entrega" => order.Status == ServiceOrderStatus.Delivered,
            _ => false
        };
}
