using Nexo.Domain.Common;

namespace Nexo.Domain.Service;

public sealed partial class ServiceOrder
{
    public static ServiceOrder ScheduleOnSite(Guid company, int number, Guid customer, Guid actor, Guid technician,
        string workType, string description, decimal? estimate, DateTimeOffset now)
    {
        var order = Receive(company, number, customer, null, "EnSitio", "", workType, "", "", "", description, actor, technician, now);
        order._notes.Clear();
        order._notes.Add(new ServiceOrderNote(company, "Servicio en sitio agendado. No ingresó un equipo al taller.", now, actor));
        order.EstimatedCost = estimate;
        return order;
    }

    public Result ApplyFieldVisit(string work, decimal amount, string? payment, Guid actor, DateTimeOffset now)
    {
        if (IsClosed) return Error.Conflict("service.visit_closed", "La orden vinculada ya está cerrada.");
        if (amount > Balance) return Error.Conflict("service.visit_balance", "El cobro supera el saldo actual de la orden vinculada.");
        WorkPerformed = work;
        if (amount > 0)
        {
            AdvancePaid += amount;
            AdvanceMethod = payment;
        }
        return AddNote(amount > 0 ? $"Visita finalizada. Cobro USD {amount:0.00} ({payment})." : "Visita finalizada.", actor, now);
    }
}
