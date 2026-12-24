using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Customers;
using Nexo.Domain.Service;

namespace Nexo.Application.Customers;

public sealed record CustomerListItem(
    Guid Id, string Name, string IdNumber, PersonType PersonType, CompanySize Size, string Relationship, CustomerSegment Segment,
    string? City, DateTimeOffset CreatedAt, decimal Purchased = 0, decimal Balance = 0, DateTimeOffset? LastPurchase = null,
    bool Incomplete = false, bool AcceptsWhatsApp = false);

public sealed record CustomerNoteDto(string Text, DateTimeOffset At, string By);

public sealed record CustomerServiceOrder(Guid Id, string Code, string Device, string Issue, DateTimeOffset ReceivedAt, ServiceOrderStatus Status);

public sealed record FollowUpDto(Guid Id, string Code, Guid CustomerId, string CustomerName, string Description, Guid ResponsibleId,
    string Responsible, DateOnly DueOn, string Origin, string Status);

public sealed record CustomerDetail(
    Guid Id, string Name, string IdNumber, PersonType PersonType, CompanySize Size, string Relationship, CustomerSegment Segment,
    string? City, string? Address, string? Phone, string? Email, string? ContactName, DateTimeOffset CreatedAt,
    IReadOnlyList<CustomerNoteDto> Notes, IReadOnlyList<CustomerServiceOrder> ServiceOrders, IReadOnlyList<FollowUpDto> FollowUps,
    decimal Purchased, decimal Balance, IReadOnlyList<CustomerSaleRow> Sales, IReadOnlyList<CustomerOrderRow> Orders);

public sealed record CustomerSaleRow(Guid Id, string Invoice, DateTimeOffset SoldAt, string Items, decimal Total, decimal Balance, string PaymentStatus);

public sealed record CustomerOrderRow(Guid Id, string Code, string Items, DateOnly RequiredOn, string Status);

public sealed record ListCustomersQuery(string? Search, PersonType? PersonType, CompanySize? Size, string? Relationship, CustomerSegment? Segment);

public sealed record GetCustomerQuery(Guid Id);

public sealed record SaveCustomerCommand(
    string Name, string IdNumber, PersonType PersonType, CompanySize Size, string Relationship, CustomerSegment Segment, string? City,
    string? Address, string? Phone, string? Email, string? ContactName)
{
    public Guid? Id { get; init; }
}

public sealed record AddCustomerNoteCommand(string Text)
{
    public Guid CustomerId { get; init; }
}

public sealed record ListRelationshipsQuery;

public sealed record AddRelationshipCommand(string Name);

public sealed record SegmentCell(string Relationship, CompanySize? Size, bool Natural, int Count);

public sealed record CustomerSegments(
    IReadOnlyList<NamedValue> ByPersonType, IReadOnlyList<NamedValue> BySize, IReadOnlyList<NamedValue> ByRelationship,
    IReadOnlyList<string> Relationships, IReadOnlyList<SegmentCell> Matrix);

public sealed record NamedValue(string Name, int Value);

public sealed record CustomerSegmentsQuery;

public sealed record CustomersSummary(
    int Total, int Legal, int Natural, int New, int Inactive, IReadOnlyList<NamedValue> ByRelationship,
    IReadOnlyList<NamedValue> NewPerMonth, IReadOnlyList<FollowUpDto> PendingFollowUps);

public sealed record CustomersSummaryQuery(string? Relationship, PersonType? PersonType);

public sealed record ListFollowUpsQuery(Guid? CustomerId, bool PendingOnly);

public sealed record CreateFollowUpCommand(Guid CustomerId, string Description, Guid ResponsibleId, DateOnly DueOn, string? Origin);

public sealed record CompleteFollowUpCommand(Guid Id);

internal static class CustomerShared
{
    public static Error NotFound => Error.NotFound("customer.not_found", "No encontramos el cliente.");

    public static CustomerListItem ToItem(this Customer c) =>
        new(c.Id, c.Name, c.IdNumber, c.PersonType, c.Size, c.Relationship, c.Segment, c.City, c.CreatedAt, Incomplete: c.Incomplete, AcceptsWhatsApp: c.AcceptsWhatsApp);

    public static DateOnly Today(TimeProvider clock) => DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromHours(-5)).DateTime);

    public static async Task<IReadOnlyList<FollowUpDto>> FollowUpsAsync(IAppDbContext db, IUserDirectory users, IQueryable<FollowUp> query,
        DateOnly today, CancellationToken ct)
    {
        var list = await query.OrderBy(f => f.Status).ThenBy(f => f.DueOn).ToListAsync(ct);
        var customerIds = list.Select(f => f.CustomerId).Distinct().ToList();
        var customers = await db.Customers.IgnoreQueryFilters(["SoftDelete"]).Where(c => customerIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var people = await users.GetAsync(list.Select(f => f.ResponsibleUserId), ct);
        return [.. list.Select(f => new FollowUpDto(f.Id, f.Code, f.CustomerId, customers.GetValueOrDefault(f.CustomerId, "Cliente"), f.Description,
            f.ResponsibleUserId, people.TryGetValue(f.ResponsibleUserId, out var u) ? u.FullName : "Usuario", f.DueOn, f.Origin,
            f.Status == FollowUpStatus.Done ? "Done" : f.IsOverdue(today) ? "Overdue" : "Pending"))];
    }
}

internal sealed class ListCustomersHandler(IAppDbContext db, ITenantContext tenant) : IHandler<ListCustomersQuery, IReadOnlyList<CustomerListItem>>
{
    public async Task<Result<IReadOnlyList<CustomerListItem>>> Handle(ListCustomersQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var query = db.Customers.AsNoTracking();
        if (q.PersonType is { } type) query = query.Where(c => c.PersonType == type);
        if (q.Size is { } size) query = query.Where(c => c.Size == size);
        if (!string.IsNullOrWhiteSpace(q.Relationship)) query = query.Where(c => c.Relationship == q.Relationship);
        if (q.Segment is { } segment) query = query.Where(c => c.Segment == segment);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var term = q.Search.Trim().ToLower();
            query = query.Where(c => c.Name.ToLower().Contains(term) || c.IdNumber.Contains(term) || (c.ContactName != null && c.ContactName.ToLower().Contains(term)));
        }
        var list = await query.OrderBy(c => c.Name).ToListAsync(ct);
        var ids = list.Select(c => c.Id).ToList();
        var sales = (await db.Sales.AsNoTracking().Include(s => s.Lines).Include(s => s.Payments).Where(s => ids.Contains(s.CustomerId)).ToListAsync(ct))
            .GroupBy(s => s.CustomerId).ToDictionary(g => g.Key, g => (Total: g.Sum(s => s.Total), Balance: g.Sum(s => s.Balance), Last: g.Max(s => s.SoldAt)));
        return Result.Success<IReadOnlyList<CustomerListItem>>([.. list.Select(c => sales.TryGetValue(c.Id, out var s)
            ? c.ToItem() with { Purchased = s.Total, Balance = s.Balance, LastPurchase = s.Last }
            : c.ToItem())]);
    }
}

internal sealed class GetCustomerHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, TimeProvider clock)
    : IHandler<GetCustomerQuery, CustomerDetail>
{
    public async Task<Result<CustomerDetail>> Handle(GetCustomerQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var c = await db.Customers.AsNoTracking().Include(x => x.Notes).FirstOrDefaultAsync(x => x.Id == q.Id, ct);
        if (c is null) return CustomerShared.NotFound;
        var people = await users.GetAsync(c.Notes.Select(n => n.ByUserId), ct);
        var orders = await db.ServiceOrders.AsNoTracking().Where(o => o.CustomerId == c.Id).OrderByDescending(o => o.ReceivedAt)
            .Select(o => new { o.Id, o.Number, o.Prefix, o.DeviceType, o.Brand, o.Model, o.ReportedIssue, o.ReceivedAt, o.Status }).ToListAsync(ct);
        var today = CustomerShared.Today(clock);
        var followUps = await CustomerShared.FollowUpsAsync(db, users, db.FollowUps.Where(f => f.CustomerId == c.Id), today, ct);
        var sales = await db.Sales.AsNoTracking().Include(s => s.Lines).Include(s => s.Payments).Where(s => s.CustomerId == c.Id)
            .OrderByDescending(s => s.SoldAt).ToListAsync(ct);
        var customerOrders = await db.CustomerOrders.AsNoTracking().Include(o => o.Lines).Where(o => o.CustomerId == c.Id)
            .OrderByDescending(o => o.Number).ToListAsync(ct);
        var productIds = sales.SelectMany(s => s.Lines.Select(l => l.ProductId)).Concat(customerOrders.SelectMany(o => o.Lines.Select(l => l.ProductId))).Distinct().ToList();
        var names = await db.Products.IgnoreQueryFilters(["SoftDelete"]).Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, ct);
        return new CustomerDetail(c.Id, c.Name, c.IdNumber, c.PersonType, c.Size, c.Relationship, c.Segment, c.City, c.Address, c.Phone, c.Email,
            c.ContactName, c.CreatedAt,
            [.. c.Notes.OrderByDescending(n => n.At).Select(n => new CustomerNoteDto(n.Text, n.At, people.TryGetValue(n.ByUserId, out var u) ? u.FullName : "Usuario"))],
            [.. orders.Select(o => new CustomerServiceOrder(o.Id, ServiceOrder.FormatCode(o.Number, o.Prefix), $"{o.DeviceType} {o.Brand} {o.Model}".Trim(),
                o.ReportedIssue, o.ReceivedAt, o.Status))],
            followUps, sales.Sum(s => s.Total), sales.Sum(s => s.Balance),
            [.. sales.Select(s => new CustomerSaleRow(s.Id, s.Invoice, s.SoldAt,
                string.Join(", ", s.Lines.Select(l => $"{l.Quantity} × {names.GetValueOrDefault(l.ProductId, "Producto")}")), s.Total, s.Balance,
                s.Balance <= 0 ? "Paid" : s.IsOverdue(today) ? "Overdue" : "Pending"))],
            [.. customerOrders.Select(o => new CustomerOrderRow(o.Id, o.Code,
                string.Join(", ", o.Lines.Select(l => $"{l.Quantity} × {names.GetValueOrDefault(l.ProductId, "Producto")}")), o.RequiredOn,
                o.IsLate(today) ? "Late" : o.Status.ToString()))]);
    }
}

internal sealed class SaveCustomerValidator : AbstractValidator<SaveCustomerCommand>
{
    public SaveCustomerValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("El nombre es obligatorio.").MaximumLength(160);
        RuleFor(x => x.IdNumber).NotEmpty().WithMessage("Escribe la cédula o RUC.")
            .Must(id => id != null && CustomerIdentification.ValidLocal(id.Trim())).WithMessage("Revisa la cédula o el RUC.");
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email) && x.Email != "—").WithMessage("El correo no es válido.");
        RuleFor(x => x.Relationship).NotEmpty().WithMessage("Selecciona la relación comercial.").MaximumLength(60);
        RuleFor(x => x.Phone).MaximumLength(40);
        RuleFor(x => x.Address).MaximumLength(250);
    }
}

internal sealed class SaveCustomerHandler(IAppDbContext db, ITenantContext tenant) : IHandler<SaveCustomerCommand, CustomerListItem>
{
    public async Task<Result<CustomerListItem>> Handle(SaveCustomerCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var idNumber = c.IdNumber.Trim();
        if (idNumber != CustomerIdentification.FinalNumber && await db.Customers.AnyAsync(x => x.IdNumber == idNumber && x.Id != c.Id, ct))
            return Error.Conflict("customer.id_taken", "Ya existe un cliente con esa cédula o RUC.");

        Customer customer;
        if (c.Id is { } id)
        {
            var existing = await db.Customers.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (existing is null) return CustomerShared.NotFound;
            customer = existing;
            customer.UpdateContact(c.Name, idNumber, c.City, c.Address, c.Phone, c.Email, c.ContactName);
        }
        else
        {
            customer = Customer.Create(c.Name, idNumber, c.PersonType, c.City, c.Address, c.Phone, c.Email, c.ContactName);
            db.Customers.Add(customer);
        }
        customer.Classify(c.PersonType, c.Size, c.Relationship, c.Segment);
        await db.SaveChangesAsync(ct);
        return customer.ToItem();
    }
}

internal sealed class AddCustomerNoteHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock) : IHandler<AddCustomerNoteCommand, Done>
{
    public async Task<Result<Done>> Handle(AddCustomerNoteCommand c, CancellationToken ct)
    {
        var customer = await db.Customers.Include(x => x.Notes).FirstOrDefaultAsync(x => x.Id == c.CustomerId, ct);
        if (customer is null) return CustomerShared.NotFound;
        var added = customer.AddNote(c.Text, user.UserId!.Value, clock.GetUtcNow());
        if (added.IsFailure) return added.Error!;
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

internal sealed class ListRelationshipsHandler(IAppDbContext db, ITenantContext tenant) : IHandler<ListRelationshipsQuery, IReadOnlyList<string>>
{
    public async Task<Result<IReadOnlyList<string>>> Handle(ListRelationshipsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var stored = await db.CustomerRelationships.OrderBy(r => r.CreatedAt).Select(r => r.Name).ToListAsync(ct);
        return Result.Success<IReadOnlyList<string>>(stored.Count > 0 ? stored : CustomerRelationship.Defaults);
    }
}

internal sealed class AddRelationshipValidator : AbstractValidator<AddRelationshipCommand>
{
    public AddRelationshipValidator() => RuleFor(x => x.Name).NotEmpty().WithMessage("Escribe el nombre del segmento.").MaximumLength(60);
}

internal sealed class AddRelationshipHandler(IAppDbContext db, ITenantContext tenant) : IHandler<AddRelationshipCommand, Done>
{
    public async Task<Result<Done>> Handle(AddRelationshipCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var name = c.Name.Trim();
        var existing = await db.CustomerRelationships.Select(r => r.Name).ToListAsync(ct);
        if (existing.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
            return Error.Conflict("relationship.exists", "Ese segmento ya existe.");
        // La primera vez se guardan también los segmentos predeterminados para que sigan disponibles.
        if (existing.Count == 0)
            foreach (var d in CustomerRelationship.Defaults) db.CustomerRelationships.Add(CustomerRelationship.Create(d));
        db.CustomerRelationships.Add(CustomerRelationship.Create(name));
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}

internal sealed class CustomerSegmentsHandler(IAppDbContext db, ITenantContext tenant, IHandler<ListRelationshipsQuery, IReadOnlyList<string>> relationships)
    : IHandler<CustomerSegmentsQuery, CustomerSegments>
{
    public async Task<Result<CustomerSegments>> Handle(CustomerSegmentsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var customers = await db.Customers.AsNoTracking().Select(c => new { c.PersonType, c.Size, c.Relationship }).ToListAsync(ct);
        var rels = (await relationships.Handle(new ListRelationshipsQuery(), ct)).Value
            .Concat(customers.Select(c => c.Relationship)).Distinct().ToList();
        var sizes = new[] { CompanySize.Micro, CompanySize.Small, CompanySize.Medium, CompanySize.Large };
        var matrix = rels.SelectMany(r => sizes.Select(s => new SegmentCell(r, s, false, customers.Count(c => c.Relationship == r && c.Size == s && c.PersonType == PersonType.Legal)))
            .Append(new SegmentCell(r, null, true, customers.Count(c => c.Relationship == r && c.PersonType == PersonType.Natural)))).ToList();
        return new CustomerSegments(
            [new("Natural", customers.Count(c => c.PersonType == PersonType.Natural)), new("Legal", customers.Count(c => c.PersonType == PersonType.Legal))],
            [.. sizes.Select(s => new NamedValue(s.ToString(), customers.Count(c => c.Size == s)))],
            [.. rels.Select(r => new NamedValue(r, customers.Count(c => c.Relationship == r)))],
            rels, matrix);
    }
}

internal sealed class CustomersSummaryHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, TimeProvider clock)
    : IHandler<CustomersSummaryQuery, CustomersSummary>
{
    public async Task<Result<CustomersSummary>> Handle(CustomersSummaryQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var query = db.Customers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q.Relationship)) query = query.Where(c => c.Relationship == q.Relationship);
        if (q.PersonType is { } type) query = query.Where(c => c.PersonType == type);
        var customers = await query.Select(c => new { c.PersonType, c.Segment, c.Relationship, c.CreatedAt }).ToListAsync(ct);

        var now = clock.GetUtcNow().ToOffset(TimeSpan.FromHours(-5));
        var months = Enumerable.Range(0, 6).Select(i => now.AddMonths(i - 5)).ToList();
        var followUps = await CustomerShared.FollowUpsAsync(db, users, db.FollowUps.Where(f => f.Status == FollowUpStatus.Pending),
            CustomerShared.Today(clock), ct);

        return new CustomersSummary(
            customers.Count, customers.Count(c => c.PersonType == PersonType.Legal), customers.Count(c => c.PersonType == PersonType.Natural),
            customers.Count(c => c.Segment == CustomerSegment.New), customers.Count(c => c.Segment == CustomerSegment.Inactive),
            [.. customers.GroupBy(c => c.Relationship).OrderByDescending(g => g.Count()).Select(g => new NamedValue(g.Key, g.Count()))],
            [.. months.Select(m => new NamedValue($"{m.Year}-{m.Month:D2}",
                customers.Count(c => c.CreatedAt.ToOffset(TimeSpan.FromHours(-5)) is var at && at.Year == m.Year && at.Month == m.Month)))],
            [.. followUps.Take(8)]);
    }
}

internal sealed class ListFollowUpsHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, TimeProvider clock)
    : IHandler<ListFollowUpsQuery, IReadOnlyList<FollowUpDto>>
{
    public async Task<Result<IReadOnlyList<FollowUpDto>>> Handle(ListFollowUpsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var query = db.FollowUps.AsNoTracking();
        if (q.CustomerId is { } customerId) query = query.Where(f => f.CustomerId == customerId);
        if (q.PendingOnly) query = query.Where(f => f.Status == FollowUpStatus.Pending);
        return Result.Success(await CustomerShared.FollowUpsAsync(db, users, query, CustomerShared.Today(clock), ct));
    }
}

internal sealed class CreateFollowUpValidator : AbstractValidator<CreateFollowUpCommand>
{
    public CreateFollowUpValidator()
    {
        RuleFor(x => x.CustomerId).NotEmpty().WithMessage("Elige el cliente.");
        RuleFor(x => x.Description).NotEmpty().WithMessage("Describe el seguimiento.").MaximumLength(250);
        RuleFor(x => x.ResponsibleId).NotEmpty().WithMessage("Elige el responsable.");
    }
}

internal sealed class CreateFollowUpHandler(IAppDbContext db, ITenantContext tenant, TimeProvider clock) : IHandler<CreateFollowUpCommand, Done>
{
    public async Task<Result<Done>> Handle(CreateFollowUpCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        if (DateRules.Check(DateField.Visit, c.DueOn, clock) is { } dateError) return dateError;
        if (!await db.Customers.AnyAsync(x => x.Id == c.CustomerId, ct)) return CustomerShared.NotFound;
        if (!await db.Memberships.AnyAsync(m => m.UserId == c.ResponsibleId && m.Status == Domain.Identity.MembershipStatus.Active, ct))
            return Error.Validation("followup.responsible_invalid", "El responsable no pertenece a la empresa.");
        // Correlativo por empresa: si otra persona tomó el mismo número al mismo tiempo, se reintenta con el siguiente.
        for (var attempt = 0; ; attempt++)
        {
            var number = (await db.FollowUps.MaxAsync(f => (int?)f.Number, ct) ?? 100) + 1;
            var followUp = FollowUp.Create(companyId, number, c.CustomerId, c.Description, c.ResponsibleId, c.DueOn, c.Origin ?? "Manual");
            db.FollowUps.Add(followUp);
            try
            {
                await db.SaveChangesAsync(ct);
                return new Done();
            }
            catch (DbUpdateException) when (attempt < 2)
            {
                db.FollowUps.Remove(followUp);
            }
        }
    }
}

internal sealed class CompleteFollowUpHandler(IAppDbContext db, ICurrentUser user, TimeProvider clock) : IHandler<CompleteFollowUpCommand, Done>
{
    public async Task<Result<Done>> Handle(CompleteFollowUpCommand c, CancellationToken ct)
    {
        var followUp = await db.FollowUps.FirstOrDefaultAsync(f => f.Id == c.Id, ct);
        if (followUp is null) return Error.NotFound("followup.not_found", "No encontramos el seguimiento.");
        var done = followUp.Complete(user.UserId!.Value, clock.GetUtcNow());
        if (done.IsFailure) return done.Error!;
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}
