using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;

namespace Nexo.Application.Service;

public sealed record CustomerQuote(string Company, string Code, QuoteVersion Quote, string[] Notes);
public sealed record QuoteDecision(bool Approved);

public sealed class PublicQuote(ISystemDbContext db, TimeProvider clock)
{
    public async Task<Result<CustomerQuote>> Read(Guid token, QuoteDecision? decision, CancellationToken ct)
    {
        var row = await (from order in db.ServiceOrders.Include(o => o.Notes)
                         join company in db.Companies on order.CompanyId equals company.Id
                         where order.QuoteToken == token && company.Status == CompanyStatus.Active
                         select new { Order = order, company.Name }).SingleOrDefaultAsync(ct);
        if (row is null || row.Order.Versions().LastOrDefault() is not { } version)
            return Error.NotFound("quote.missing", "El enlace ya no está disponible.");
        if (decision == null && row.Order.QuoteState == "Enviado" && row.Order.QuoteOpenedAt == null)
        {
            row.Order.RegisterOpening(clock.GetUtcNow());
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return Error.Conflict("quote.changed", "Actualiza el presupuesto."); }
        }
        if (decision != null)
        {
            if (row.Order.Status != ServiceOrderStatus.PendingApproval || row.Order.QuoteState != "Enviado")
                return Error.Conflict("quote.answered", "El presupuesto ya no admite respuestas.");
            row.Order.DecideBoardQuote(decision.Approved, clock.GetUtcNow());
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return Error.Conflict("quote.changed", "El presupuesto cambió. Actualiza la página."); }
            version = row.Order.Versions()[^1];
        }
        return new CustomerQuote(row.Name, row.Order.Code, version,
            row.Order.Notes.Where(n => n.VisibleToCustomer).OrderBy(n => n.At).Select(n => n.Text).ToArray());
    }
}
