using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;

namespace Nexo.Application.Service;

public sealed record IntakeReceiptData(string Code, string Company, string? Address, string? Phone, string? TaxId,
    byte[]? Logo, string Client, string Identification, string Equipment, string Serial, string[] Accessories, string[] Damage,
    string Power, string Condition, string Issue, decimal? Estimate, decimal Advance, string? PaymentMethod, DateOnly Delivery,
    DateTimeOffset Received, string Terms, string Tracking, byte[]? Signature, byte[]? ReceiverSignature = null);
public sealed record IntakeShareInfo(Guid CompanyId, Guid OrderId, string Code, string? Phone);
public interface IReceptionSignature
{
    Task<byte[]?> GetForCurrentUser(CancellationToken ct);
}

public interface IIntakeReceiptRenderer
{
    byte[] Render(IntakeReceiptData receipt, string trackingUrl, string format);
}
public interface IIntakeSharing
{
    string Protect(Guid company, Guid order);
    (Guid Company, Guid Order)? Unprotect(string token);
}

public sealed class IntakeReceipts(IAppDbContext db, ISystemDbContext system, ITenantContext tenant, IFileStore store)
{
    internal const string ReceiverSignatureLabel = "Firma de recepción";
    private static readonly Error Missing = Error.NotFound("intake.receipt_missing", "No encontramos ese comprobante.");

    public Task<Result<IntakeReceiptData>> Get(Guid id, CancellationToken ct) =>
        tenant.CompanyId is { } company ? Get(db, company, id, ct) : Task.FromResult<Result<IntakeReceiptData>>(Guard.NoCompany);

    public Task<Result<IntakeReceiptData>> Shared(Guid company, Guid id, CancellationToken ct) => Get(system, company, id, ct);

    private async Task<Result<IntakeReceiptData>> Get(IAppDbContext context, Guid company, Guid id, CancellationToken ct)
    {
        var data = await (from r in context.ServiceIntakes.AsNoTracking()
            join o in context.ServiceOrders.AsNoTracking() on r.OrderId equals o.Id
            join c in context.Companies.AsNoTracking() on r.CompanyId equals c.Id
            join customer in context.Customers.AsNoTracking().IgnoreQueryFilters(["SoftDelete"]) on o.CustomerId equals customer.Id
            where r.CompanyId == company && o.CompanyId == company && customer.CompanyId == company &&
                r.OrderId == id && c.Status == CompanyStatus.Active
            select new { Receipt = r, Order = o, Company = c, Client = customer.Name, Identification = customer.IdNumber })
            .SingleOrDefaultAsync(ct);
        if (data is null) return Missing;
        var signatures = await context.ServiceIntakeImages.AsNoTracking()
            .Where(img => img.CompanyId == company && img.OrderId == id && img.IsSignature)
            .Select(img => new { img.Label, img.Content, img.StorageKey }).ToListAsync(ct);
        var signature = signatures.SingleOrDefault(row => row.Label != ReceiverSignatureLabel) is { } client
            ? await store.LoadAsync(client.Content, client.StorageKey, ct) : null;
        var receiver = signatures.SingleOrDefault(row => row.Label == ReceiverSignatureLabel) is { } own
            ? await store.LoadAsync(own.Content, own.StorageKey, ct) : null;
        var intake = data.Receipt;
        var order = data.Order;
        var companyInfo = data.Company;
        return new IntakeReceiptData(order.Code, companyInfo.Name, companyInfo.Address, companyInfo.Phone, companyInfo.TaxId,
            companyInfo.LogoImage, data.Client, data.Identification,
            string.Join(" ", new[] { order.DeviceType, order.Brand, order.Model }.Where(s => s.Length > 0)), order.SerialNumber,
            EquipmentIntakeService.Strings(intake.AccessoriesJson), EquipmentIntakeService.Strings(intake.DamageJson),
            intake.Power switch { Domain.Service.PowerAtIntake.Si => "Sí enciende", Domain.Service.PowerAtIntake.No => "No enciende", _ => "No se probó" },
            order.Condition, order.ReportedIssue, order.EstimatedCost, order.AdvancePaid, order.AdvanceMethod, intake.EstimatedDelivery,
            TimeZoneInfo.ConvertTime(order.ReceivedAt, TimeZoneInfo.FindSystemTimeZoneById(companyInfo.TimeZone)), intake.Terms, intake.TrackingToken, signature, receiver);
    }

    public async Task<Result<IntakeShareInfo>> ShareInfo(Guid id, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } company) return Guard.NoCompany;
        var row = await (from receipt in db.ServiceIntakes.AsNoTracking()
            join order in db.ServiceOrders.AsNoTracking() on receipt.OrderId equals order.Id
            join customer in db.Customers.AsNoTracking().IgnoreQueryFilters(["SoftDelete"]) on order.CustomerId equals customer.Id
            where receipt.OrderId == id && receipt.CompanyId == company
            select new { order.Number, order.Prefix, customer.Phone }).SingleOrDefaultAsync(ct);
        if (row is null) return Missing;
        return new IntakeShareInfo(company, id, Domain.Service.ServiceOrder.FormatCode(row.Number, row.Prefix), row.Phone);
    }

    public static string? WhatsAppNumber(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
        if (digits.StartsWith("00", StringComparison.Ordinal)) digits = digits[2..];
        if (digits.StartsWith('0')) digits = "593" + digits[1..];
        else if (digits.Length is 8 or 9 && !digits.StartsWith("593", StringComparison.Ordinal)) digits = "593" + digits;
        return digits.Length is >= 10 and <= 15 ? digits : null;
    }
}

