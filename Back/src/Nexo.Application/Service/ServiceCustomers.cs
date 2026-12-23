using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using ExcelDataReader;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Customers;
using Nexo.Application.Settings;
using Nexo.Domain.Common;
using Nexo.Domain.Service;

namespace Nexo.Application.Service;

public sealed record ServiceCustomer(Guid Id, string Name, string IdNumber, string? Phone, string? Email, string? City, DateTimeOffset CreatedAt);

public sealed record ServiceCustomerHistory(ServiceCustomer Customer, string? Address, IReadOnlyList<CustomerServiceOrder> Orders);

public sealed record ListServiceCustomersQuery(string? Search);
public sealed record GetServiceCustomerQuery(Guid Id);
public sealed record ImportServiceCustomersCommand(string? Csv, string? Workbook);

internal sealed class ListServiceCustomersHandler(IAppDbContext db, ITenantContext tenant)
    : IHandler<ListServiceCustomersQuery, IReadOnlyList<ServiceCustomer>>
{
    public async Task<Result<IReadOnlyList<ServiceCustomer>>> Handle(ListServiceCustomersQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var query = db.Customers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var term = q.Search.Trim().ToLowerInvariant();
            query = query.Where(c => c.Name.ToLower().Contains(term) || c.IdNumber.Contains(term));
        }

        var customers = await query.OrderBy(c => c.Name).ThenBy(c => c.Id)
            .Select(c => new ServiceCustomer(c.Id, c.Name, c.IdNumber, c.Phone, c.Email, c.City, c.CreatedAt)).ToListAsync(ct);
        return Result.Success<IReadOnlyList<ServiceCustomer>>(customers);
    }
}

internal sealed class GetServiceCustomerHandler(IAppDbContext db, ITenantContext tenant)
    : IHandler<GetServiceCustomerQuery, ServiceCustomerHistory>
{
    public async Task<Result<ServiceCustomerHistory>> Handle(GetServiceCustomerQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var c = await db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == q.Id, ct);
        if (c is null) return CustomerShared.NotFound;
        var orders = await db.ServiceOrders.AsNoTracking().Where(o => o.CustomerId == c.Id)
            .OrderByDescending(o => o.ReceivedAt).ThenByDescending(o => o.Number)
            .Select(o => new { o.Id, o.Number, o.Prefix, o.DeviceType, o.Brand, o.Model, o.ReportedIssue, o.ReceivedAt, o.Status }).ToListAsync(ct);
        return new ServiceCustomerHistory(new(c.Id, c.Name, c.IdNumber, c.Phone, c.Email, c.City, c.CreatedAt), c.Address,
            [.. orders.Select(o => new CustomerServiceOrder(o.Id, ServiceOrder.FormatCode(o.Number, o.Prefix), $"{o.DeviceType} {o.Brand} {o.Model}".Trim(),
                o.ReportedIssue, o.ReceivedAt, o.Status))]);
    }
}

internal sealed class ImportServiceCustomersHandler(IHandler<ImportCustomersCommand, ImportResult> importer)
    : IHandler<ImportServiceCustomersCommand, ImportResult>
{
    private const int MaxFileSize = 2_000_000;

    static ImportServiceCustomersHandler() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public async Task<Result<ImportResult>> Handle(ImportServiceCustomersCommand command, CancellationToken ct)
    {
        if ((command.Csv is null) == (command.Workbook is null))
            return Error.Validation("import.file", "Selecciona un archivo Excel (.xlsx) o CSV.");
        if (command.Csv is { } csv)
            return await importer.Handle(new ImportCustomersCommand(csv) { CreateOnly = true }, ct);

        if (command.Workbook!.Length > 4 * ((MaxFileSize + 2) / 3))
            return Error.Validation("import.size", "El archivo supera 2 MB.");
        try
        {
            var bytes = Convert.FromBase64String(command.Workbook);
            if (bytes.Length > MaxFileSize) return Error.Validation("import.size", "El archivo supera 2 MB.");
            using var stream = new MemoryStream(bytes, writable: false);
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true))
            {
                if (archive.Entries.Count > 200 || archive.Entries.Sum(entry => entry.Length) > 16_000_000)
                    return Error.Validation("import.workbook_size", "El contenido del libro de Excel supera el límite de importación.");
            }
            stream.Position = 0;
            using var reader = ExcelReaderFactory.CreateOpenXmlReader(stream);
            var rows = new StringBuilder();
            var row = 0;
            while (reader.Read())
            {
                ct.ThrowIfCancellationRequested();
                if (++row > 5001 || reader.FieldCount > 100)
                    return Error.Validation("import.workbook_shape", "Usa hasta 5.000 filas y 100 columnas en la primera hoja.");
                rows.AppendLine(string.Join(",", Enumerable.Range(0, reader.FieldCount).Select(i => CsvCell(reader, i))));
                if (rows.Length > MaxFileSize) return Error.Validation("import.size", "Los datos de la hoja superan 2 MB.");
            }
            return await importer.Handle(new ImportCustomersCommand(rows.ToString()) { CreateOnly = true }, ct);
        }
        catch (Exception error) when (error is FormatException or InvalidDataException or XmlException or IOException or
            ExcelDataReader.Exceptions.ExcelReaderException or ArgumentException or NotSupportedException)
        {
            return Error.Validation("import.xlsx", "No pudimos leer la primera hoja. Selecciona un archivo .xlsx sin contraseña.");
        }
    }

    private static string CsvCell(IExcelDataReader reader, int index)
    {
        var value = reader.GetValue(index);
        var format = reader.GetNumberFormatString(index);
        var text = value is double number && format is { Length: > 1 and <= 40 } && format.All(c => c == '0')
            ? number.ToString(format, CultureInfo.InvariantCulture)
            : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        return "\"" + text.Replace('\r', ' ').Replace('\n', ' ').Replace("\"", "\"\"") + "\"";
    }
}
