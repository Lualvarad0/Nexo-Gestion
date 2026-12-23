using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;

namespace Nexo.Application.Service;

public sealed record CustomerQuote(string Company, string Code, QuoteVersion? Quote, string[] Notes, int Stage, string Equipment, DateOnly? Promised, string? Phone, string? BrandSlug = null);
public sealed record QuoteDecision(bool Approved);

public sealed class PublicQuote(ISystemDbContext db, TimeProvider clock)
{
    public async Task<Result<CustomerQuote>> Read(Guid token, QuoteDecision? decision, CancellationToken ct, int? number = null)
    {
        var row = await (from order in db.ServiceOrders.Include(o => o.Notes)
                         join company in db.Companies on order.CompanyId equals company.Id
                         where order.QuoteToken == token && (!number.HasValue || order.Number == number) && company.Status == CompanyStatus.Active
                         select new { Order = order, company.Name, company.Phone, company.Slug, HasLogo = company.LogoImage != null }).SingleOrDefaultAsync(ct);
        var version = row?.Order.Versions().LastOrDefault();
        if (row is null || version == null && (decision != null || !number.HasValue))
            return Error.NotFound("quote.missing", "El enlace ya no está disponible.");
        if (decision == null)
        {
            row.Order.RecordContact("El cliente abrió el seguimiento", "Seguimiento", clock.GetUtcNow());
            if (row.Order.QuoteState == "Enviado") row.Order.RegisterOpening(clock.GetUtcNow());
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
        var intake = await db.ServiceIntakes.AsNoTracking().SingleOrDefaultAsync(i => i.OrderId == row.Order.Id, ct);
        return new CustomerQuote(row.Name, row.Order.Code, version,
            row.Order.Notes.Where(n => n.VisibleToCustomer).OrderBy(n => n.At).Select(n => n.Text).ToArray(),
            (int)row.Order.Status, $"{row.Order.DeviceType} {row.Order.Brand} {row.Order.Model}".Trim(),
            intake?.EstimatedDelivery ?? row.Order.LegacyPromise, OrderChannels.Phone(row.Phone), row.HasLogo ? row.Slug : null);
    }
}
