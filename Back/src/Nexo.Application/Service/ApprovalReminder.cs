using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Service;
using Nexo.Domain.Customers;

namespace Nexo.Application.Service;

public sealed record SendApprovalReminderCommand(Guid OrderId, string PublicUrl = "");

internal sealed class SendApprovalReminderHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser user,
    IEmailSender email, TimeProvider clock) : IHandler<SendApprovalReminderCommand, Done>
{
    public async Task<Result<Done>> Handle(SendApprovalReminderCommand request, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId || user.UserId is not { } actor) return Guard.NoCompany;
        var order = await db.ServiceOrders.SingleOrDefaultAsync(o => o.Id == request.OrderId, ct);
        if (order is null) return ServiceShared.NotFound;
        if (order.Status != ServiceOrderStatus.PendingApproval)
            return Error.Conflict("service.approval_status", "La orden debe estar esperando aprobación.");
        if (order.QuoteState != "Enviado" || !order.QuoteToken.HasValue ||
            !await db.OrderMaterials.AnyAsync(l => l.ServiceOrderId == order.Id && l.Charged && l.UnitPrice > 0, ct))
            return Error.Conflict("service.quote_empty", "Agrega líneas y envía el presupuesto antes de recordarlo.");
        var customer = await db.Customers.IgnoreQueryFilters(["SoftDelete"]).Include(c => c.Contacts).SingleOrDefaultAsync(c => c.Id == order.CustomerId, ct);
        if (customer is null) return ServiceShared.NotFound;
        var recipients = customer.Contacts.Where(x => x.Role == CustomerContactRole.ApruebaPresupuestos &&
            !string.IsNullOrWhiteSpace(x.Email)).Select(x => x.Email!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (recipients.Count == 0 && !string.IsNullOrWhiteSpace(customer.Email)) recipients.Add(customer.Email);
        if (recipients.Count == 0)
            return Error.Validation("service.customer_email", "El cliente no tiene un correo registrado.");
        var company = await db.Companies.SingleAsync(c => c.Id == companyId, ct);
        try
        {
            foreach (var recipient in recipients)
                await email.SendAsync(new EmailMessage(recipient, $"Presupuesto pendiente de aprobación · {order.Code}",
                "Confirma el presupuesto de tu equipo",
                [$"Hola, {customer.Name}. El presupuesto de la orden {order.Code} sigue pendiente de tu aprobación.",
                 "Comunícate con nosotros para confirmar si deseas continuar con el servicio."])
            {
                ActionText = "Ver presupuesto",
                ActionUrl = $"{request.PublicUrl.TrimEnd('/')}/seguimiento/{order.Number}#{order.QuoteToken}",
                Brand = new EmailBrand(company.Name, company.LogoInitials, company.LogoBackground)
                {
                    Logo = company.LogoImage, LogoContentType = company.LogoContentType,
                },
                Footnote = string.Join(" · ", new[] { company.Address, company.City, company.Phone }.Where(x => !string.IsNullOrWhiteSpace(x))),
                PropagateFailure = true,
            }, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Error.Conflict("service.reminder_failed", "No pudimos enviar el recordatorio por correo.");
        }
        return await ServiceShared.SaveAsync(db, order.AddNote("Recordatorio de aprobación enviado por correo.", actor,
            clock.GetUtcNow(), channel: "Correo · enviado"), ct);
    }
}

