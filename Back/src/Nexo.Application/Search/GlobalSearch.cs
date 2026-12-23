using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Customers;
using Nexo.Domain.Identity;
using Nexo.Domain.Service;

namespace Nexo.Application.Search;

public sealed record SearchHit(string Group, string Title, string Detail, string Route, string? Status = null,
    string? Exact = null, IReadOnlyDictionary<string, string>? Query = null);
public sealed record SearchResponse(IReadOnlyList<SearchHit> Items, bool ExactCustomer, IReadOnlyDictionary<string, int>? Totals = null);

public sealed class GlobalSearch(IAppDbContext db, ICurrentUser user)
{
    public async Task<SearchResponse> FindAsync(string query, string type, bool customers, bool serviceCustomers,
        bool service, bool inventory, bool visits, CancellationToken ct)
    {
        var hits = new List<SearchHit>();
        var totals = new Dictionary<string, int>();
        var matches = CustomerDirectory.Normalize(query);
        var limit = type == "todo" ? 4 : 20;
        var exact = false;
        var digits = new string(matches.Where(char.IsAsciiDigit).ToArray());
        var phoneTerm = digits.Length > 0 && matches.All(c => char.IsAsciiDigit(c) || char.IsWhiteSpace(c) || "+()-.".Contains(c));
        var nationalPhone = digits.StartsWith("593", StringComparison.Ordinal) && digits.Length >= 11 ? digits[3..]
            : digits.StartsWith('0') && digits.Length is 9 or 10 ? digits[1..] : digits;
        var fullPhone = phoneTerm && nationalPhone.Length is 8 or 9 && digits.Length is not 13;
        if (customers || serviceCustomers)
        {
            var matching = db.Customers.AsNoTracking()
                .Where(c => EF.Property<string>(c, "DirectoryName").Contains(matches) || c.IdNumber.Contains(matches) ||
                    phoneTerm && EF.Property<string>(c, "DirectoryPhone").Contains(nationalPhone));
            exact = await matching.AnyAsync(c => c.IdNumber == matches || EF.Property<string>(c, "DirectoryName") == matches ||
                fullPhone && EF.Property<string>(c, "DirectoryPhone").EndsWith(nationalPhone), ct);
            if (type is "todo" or "clientes")
            {
                totals["clientes"] = await matching.CountAsync(ct);
                var rows = await matching
                    .Select(c => new { c.Id, c.Name, c.IdNumber, c.Phone, ExactId = c.IdNumber == matches,
                        ExactPhone = fullPhone && EF.Property<string>(c, "DirectoryPhone").EndsWith(nationalPhone) })
                    .OrderByDescending(c => c.ExactId).ThenByDescending(c => c.ExactPhone).ThenBy(c => c.Name).ThenBy(c => c.Id)
                    .Take(limit).ToListAsync(ct);
                hits.AddRange(rows.Select(c => new SearchHit("clientes", c.Name, string.Join(" · ", new[] { c.IdNumber, c.Phone }.Where(x => !string.IsNullOrWhiteSpace(x))),
                    customers ? $"/app/clientes/directorio/{c.Id}" : $"/app/clientes-servicio/{c.Id}",
                    Exact: c.ExactId ? "Identificación" : c.ExactPhone ? "Teléfono" : null)));
            }
        }

        if (service && type is "todo" or "ordenes")
        {
            var code = matches.StartsWith("st-", StringComparison.Ordinal);
            int? number = int.TryParse(code ? matches[3..] : matches, out var parsed) ? parsed : null;
            var matching = db.ServiceOrders.AsNoTracking()
                .Where(o => o.Number == number || (o.DeviceType + " " + o.Brand + " " + o.Model).ToLower().Contains(matches)
                    || o.SerialNumber.ToLower().Contains(matches));
            totals["ordenes"] = await matching.CountAsync(ct);
            var rows = await matching.OrderByDescending(o => o.Number == number).ThenByDescending(o => o.ReceivedAt).ThenBy(o => o.Id)
                .Select(o => new { o.Id, o.Number, o.Prefix, o.DeviceType, o.Brand, o.Model, o.SerialNumber, o.Status })
                .Take(limit).ToListAsync(ct);
            hits.AddRange(rows.Select(o => new SearchHit("ordenes",
                $"{ServiceOrder.FormatCode(o.Number, o.Prefix)} · {o.DeviceType} {o.Brand} {o.Model}".Trim(),
                o.SerialNumber, $"/app/servicio/ordenes/{o.Id}", o.Status.ToString(), code && o.Number == number ? "Código" : null)));
        }

        if (service && type is "todo" or "equipos")
        {
            var matching = db.ServiceOrders.AsNoTracking().Where(o => o.SerialNumber != "" && o.SerialNumber.ToLower().Contains(matches))
                .GroupBy(o => o.SerialNumber.ToLower())
                .Select(g => new { Serial = g.Key, Display = g.Min(o => o.SerialNumber), Model = g.Max(o => o.Brand + " " + o.Model), Count = g.Count() });
            totals["equipos"] = await matching.CountAsync(ct);
            var rows = await matching.OrderByDescending(s => s.Serial == matches).ThenBy(s => s.Serial).Take(limit).ToListAsync(ct);
            hits.AddRange(rows.Select(s => new SearchHit("equipos", s.Display!,
                $"{s.Model} · {s.Count} {(s.Count == 1 ? "ingreso" : "ingresos")}", "/app/servicio-tecnico/historial-serie",
                Exact: s.Serial == matches ? "Serie" : null, Query: new Dictionary<string, string> { ["serie"] = s.Display! })));
        }

        if (inventory && type is "todo" or "inventario")
        {
            var matching = db.Products.AsNoTracking()
                .Where(p => p.Name.ToLower().Contains(matches) || p.Code.ToLower().Contains(matches) ||
                    db.SerialUnits.Any(s => s.ProductId == p.Id && s.Serial.ToLower().Contains(matches)));
            totals["inventario"] = await matching.CountAsync(ct);
            var rows = await matching.OrderBy(p => p.Name).ThenBy(p => p.Id)
                .Select(p => new { p.Id, p.Name, p.Code, Serial = db.SerialUnits
                    .Where(s => s.ProductId == p.Id && s.Serial.ToLower().Contains(matches))
                    .OrderBy(s => s.Id).Select(s => s.Serial).FirstOrDefault() })
                .Take(limit).ToListAsync(ct);
            hits.AddRange(rows.Select(p => new SearchHit("inventario", p.Name,
                p.Serial is null ? p.Code : $"{p.Code} · {p.Serial}", $"/app/inventario/catalogo/{p.Id}")));
        }

        if (visits && !user.IsSupportSession && user.UserId.HasValue && type is "todo" or "visitas")
        {
            var scope = db.Visits.AsNoTracking();
            if (user.Role is not (CompanyRole.CompanyOwner or CompanyRole.CompanyAdmin or CompanyRole.GeneralManager))
                scope = scope.Where(v => v.AssignedUserId == user.UserId);
            var matching = from v in scope
                           join c in db.Customers.AsNoTracking() on v.CustomerId equals c.Id
                           where EF.Property<string>(c, "DirectoryName").Contains(matches) || v.Reason.ToLower().Contains(matches)
                           select new { v.Id, v.Date, v.Time, v.VisitType, c.Name };
            totals["visitas"] = await matching.CountAsync(ct);
            var rows = await matching.OrderByDescending(v => v.Date).ThenBy(v => v.Time).ThenBy(v => v.Id).Take(limit).ToListAsync(ct);
            hits.AddRange(rows.Select(v => new SearchHit("visitas", v.Name, $"{v.Date:dd/MM/yyyy} · {v.Time:HH:mm} · {v.VisitType}", "/app/visitas",
                Query: new Dictionary<string, string> { ["fecha"] = v.Date.ToString("yyyy-MM-dd"), ["visita"] = v.Id.ToString() })));
        }

        totals["todo"] = totals.Values.Sum();
        return new SearchResponse(hits, exact, totals);
    }
}
