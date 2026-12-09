using System.Globalization;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml;
using ExcelDataReader;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Customers;

namespace Nexo.Application.Customers;

public sealed record DirectoryImportRow(int Fila, string Nombre, string Identificacion, PersonType Tipo,
    string Telefono, string Correo, string Direccion, IReadOnlyList<string> Errores);
public sealed record DirectoryImportResult(IReadOnlyList<DirectoryImportRow> Filas, int Validas, int ConErrores, int Importadas);

public sealed class DirectoryImport(IAppDbContext db, ITenantContext tenant)
{
    public const int MaxSize = 2_000_000;
    private const int MaxRows = 5000;
    private static readonly int[] PublicWeights = [3, 2, 7, 6, 5, 4, 3, 2];
    private static readonly int[] PrivateWeights = [4, 3, 2, 7, 6, 5, 4, 3, 2];

    static DirectoryImport() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static bool ValidDocument(string value)
    {
        if (value.Length is not (10 or 13) || !value.All(char.IsAsciiDigit)) return false;
        var province = int.Parse(value[..2], CultureInfo.InvariantCulture);
        if (province is < 1 or > 24 && province != 30) return false;
        var digit = value[2] - '0';
        if (digit <= 5)
        {
            var sum = 0;
            for (var i = 0; i < 9; i++)
            {
                var weighted = (value[i] - '0') * (i % 2 == 0 ? 2 : 1);
                sum += weighted > 9 ? weighted - 9 : weighted;
            }
            return (10 - sum % 10) % 10 == value[9] - '0' &&
                (value.Length == 10 || value[10..] != "000");
        }
        if (value.Length != 13 || digit is not (6 or 9)) return false;
        var weights = digit == 6 ? PublicWeights : PrivateWeights;
        var total = weights.Select((weight, i) => weight * (value[i] - '0')).Sum();
        return (11 - total % 11) % 11 == value[weights.Length] - '0' &&
            value[(weights.Length + 1)..].Any(c => c != '0');
    }

    public async Task<Result<DirectoryImportResult>> Run(Stream source, string filename, bool confirm, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        try
        {
            using var file = new MemoryStream();
            var buffer = new byte[81920];
            for (int count; (count = await source.ReadAsync(buffer, ct)) > 0;)
            {
                if (file.Length + count > MaxSize)
                    return Error.Validation("customer.import_size", "Selecciona un archivo de hasta 2 MB.");
                file.Write(buffer, 0, count);
            }
            var rows = Read(file, filename, ct);
            if (rows.IsFailure) return rows.Error!;
            var documents = rows.Value.Where(row => row.Errores.Count == 0).Select(row => row.Identificacion).Distinct().ToArray();
            var existing = (await db.Customers.Where(c => documents.Contains(c.IdNumber))
                .Select(c => c.IdNumber).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var checkedRows = rows.Value.Select(row =>
            {
                if (row.Errores.Count > 0) return row;
                if (existing.Contains(row.Identificacion))
                    return row with { Errores = ["La identificación ya existe en esta empresa."] };
                return seen.Add(row.Identificacion) ? row : row with { Errores = ["Identificación repetida en el archivo."] };
            }).ToArray();
            var valid = checkedRows.Where(row => row.Errores.Count == 0).ToArray();
            if (confirm && valid.Length > 0)
            {
                db.Customers.AddRange(valid.Select(row => Customer.Create(row.Nombre, row.Identificacion,
                    row.Tipo, null, row.Direccion, row.Telefono, row.Correo, null)));
                await db.SaveChangesAsync(ct);
            }
            return new DirectoryImportResult(checkedRows, valid.Length, checkedRows.Length - valid.Length, confirm ? valid.Length : 0);
        }
        catch (Exception error) when (error is FormatException or InvalidDataException or XmlException or IOException or
            ExcelDataReader.Exceptions.ExcelReaderException or ArgumentException or NotSupportedException)
        {
            return Error.Validation("customer.import_file", "No pudimos leer el archivo. Usa la plantilla y conserva las identificaciones como texto.");
        }
    }

    private static Result<List<DirectoryImportRow>> Read(MemoryStream file, string filename, CancellationToken ct)
    {
        if (file.Length is <= 0 or > MaxSize)
            return Error.Validation("customer.import_size", "Selecciona un archivo de hasta 2 MB.");
        file.Position = 0;
        var extension = Path.GetExtension(filename).ToLowerInvariant();
        if (extension == ".xlsx")
        {
            using var zip = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
            if (zip.Entries.Count > 200 || zip.Entries.Sum(e => e.Length) > 16_000_000)
                return Error.Validation("customer.import_size", "El contenido del libro supera el límite de importación.");
        }
        else if (extension != ".csv") return Error.Validation("customer.import_type", "Selecciona un archivo .xlsx o .csv.");
        file.Position = 0;
        using var reader = extension == ".xlsx" ? ExcelReaderFactory.CreateOpenXmlReader(file) :
            ExcelReaderFactory.CreateCsvReader(file, new ExcelReaderConfiguration { AutodetectSeparators = [',', ';', '\t'] });
        if (!reader.Read() || reader.FieldCount > 100)
            return Error.Validation("customer.import_headers", "La primera fila debe contener los encabezados de la plantilla.");
        var headers = Enumerable.Range(0, reader.FieldCount).Select(i => CustomerDirectory.Normalize(Cell(reader, i))).ToArray();
        int Column(params string[] labels) => Array.FindIndex(headers, h => labels.Contains(h));
        var nameAt = Column("nombre", "cliente");
        var idAt = Column("identificacion", "cedula", "ruc");
        if (nameAt < 0 || idAt < 0)
            return Error.Validation("customer.import_headers", "El archivo requiere las columnas Nombre e Identificación.");
        var typeAt = Column("tipo");
        var phoneAt = Column("telefono");
        var emailAt = Column("correo", "email");
        var addressAt = Column("direccion");
        var rows = new List<DirectoryImportRow>();
        for (var number = 2; reader.Read(); number++)
        {
            ct.ThrowIfCancellationRequested();
            if (number > MaxRows + 1)
                return Error.Validation("customer.import_rows", "El archivo admite hasta 5.000 filas.");
            var name = Cell(reader, nameAt);
            var id = Cell(reader, idAt);
            var type = CustomerDirectory.Normalize(Cell(reader, typeAt));
            var phone = Cell(reader, phoneAt);
            var email = Cell(reader, emailAt);
            var address = Cell(reader, addressAt);
            if (name == "" && id == "" && type == "" && phone == "" && email == "" && address == "") continue;
            var isCompany = type is "empresa" or "legal" or "juridica" ||
                type == "" && id.Length == 13 && id[2] is '6' or '9';
            var errors = new List<string>();
            if (name.Length is < 1 or > 160) errors.Add("Nombre obligatorio, hasta 160 caracteres.");
            if (!ValidDocument(id) || isCompany && (id.Length != 13 || id[2] is not ('6' or '9')) ||
                !isCompany && id.Length == 13 && id[2] is '6' or '9')
                errors.Add("Cédula o RUC inválido para el tipo de cliente.");
            if (type is not ("" or "persona" or "natural" or "empresa" or "legal" or "juridica"))
                errors.Add("Indica Persona o Empresa en la columna Tipo.");
            if (!CustomerDirectory.ValidContact(phone, email, address)) errors.Add("Revisa el teléfono, correo o dirección.");
            rows.Add(new DirectoryImportRow(number, name, id, isCompany ? PersonType.Legal : PersonType.Natural, phone, email, address, errors));
        }
        return rows;
    }

    private static string Cell(IExcelDataReader reader, int index)
    {
        if (index < 0 || index >= reader.FieldCount) return "";
        var value = reader.GetValue(index);
        var format = reader.GetNumberFormatString(index);
        return (value is double number && format is { Length: > 1 and <= 40 } && format.All(c => c == '0')
            ? number.ToString(format, CultureInfo.InvariantCulture)
            : Convert.ToString(value, CultureInfo.InvariantCulture))?.Trim() ?? "";
    }
}

public static class DirectoryWorkbook
{
    public const string Mime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string Sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relationships = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    public static async Task<byte[]> Write(string[] headers, IAsyncEnumerable<string[]> rows, CancellationToken ct)
    {
        using var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            WritePart(zip, "[Content_Types].xml", """
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                <Default Extension="xml" ContentType="application/xml"/>
                <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
                <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
                </Types>
                """);
            WritePart(zip, "_rels/.rels", $"""
                <Relationships xmlns="{Relationships}"><Relationship Id="rId1" Type="{Office}/officeDocument" Target="xl/workbook.xml"/></Relationships>
                """);
            WritePart(zip, "xl/workbook.xml", $"""
                <workbook xmlns="{Sheet}" xmlns:r="{Office}"><sheets><sheet name="Clientes" sheetId="1" r:id="rId1"/></sheets></workbook>
                """);
            WritePart(zip, "xl/_rels/workbook.xml.rels", $"""
                <Relationships xmlns="{Relationships}"><Relationship Id="rId1" Type="{Office}/worksheet" Target="worksheets/sheet1.xml"/></Relationships>
                """);
            using var entry = zip.CreateEntry("xl/worksheets/sheet1.xml").Open();
            using var xml = XmlWriter.Create(entry, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });
            xml.WriteStartElement("worksheet", Sheet);
            xml.WriteStartElement("sheetData", Sheet);
            Row(xml, headers);
            await foreach (var row in rows.WithCancellation(ct)) Row(xml, row);
            xml.WriteEndElement();
            xml.WriteEndElement();
        }
        return file.ToArray();
    }

    public static async IAsyncEnumerable<string[]> Rows(IAsyncEnumerable<DirectoryItem> items,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        await foreach (var c in items.WithCancellation(ct))
            yield return [c.Nombre, c.Identificacion, c.Tipo == PersonType.Legal ? "Empresa" : "Persona",
                c.Telefono ?? "", c.Correo ?? "", c.EquiposEnTaller.ToString(CultureInfo.InvariantCulture),
                c.UltimoServicio?.Estado.ToString() ?? "", c.UltimoServicio?.Fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
                c.CreadoEn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)];
    }

    public static async IAsyncEnumerable<string[]> Empty()
    {
        await Task.CompletedTask;
        yield break;
    }

    private static void WritePart(ZipArchive archive, string path, string value)
    {
        using var writer = new StreamWriter(archive.CreateEntry(path).Open(), new UTF8Encoding(false));
        writer.Write(value);
    }

    private static void Row(XmlWriter xml, string[] fields)
    {
        xml.WriteStartElement("row", Sheet);
        foreach (var field in fields)
        {
            xml.WriteStartElement("c", Sheet);
            xml.WriteAttributeString("t", "inlineStr");
            xml.WriteStartElement("is", Sheet);
            xml.WriteElementString("t", Sheet, new string(field.Where(c => XmlConvert.IsXmlChar(c) || char.IsSurrogate(c)).ToArray()));
            xml.WriteEndElement();
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
    }
}

