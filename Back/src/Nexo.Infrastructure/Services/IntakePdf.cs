using System.Collections;
using System.Globalization;
using System.Text;
using ImageMagick;
using Microsoft.AspNetCore.DataProtection;
using Nexo.Application.Service;
using Nexo.Domain.Platform;
using QRCoder;

namespace Nexo.Infrastructure.Services;

public sealed class IntakeSharing(IDataProtectionProvider provider) : IIntakeSharing
{
    private ITimeLimitedDataProtector Protector => provider.CreateProtector("Nexo.ComprobanteRecepcion").ToTimeLimitedDataProtector();
    public string Protect(Guid company, Guid order) => Protector.Protect($"{company:N}:{order:N}", TimeSpan.FromHours(48));
    public (Guid Company, Guid Order)? Unprotect(string token)
    {
        if (token.Length > 512) return null;
        try
        {
            var fields = Protector.Unprotect(token).Split(':');
            return fields.Length == 2 && Guid.TryParseExact(fields[0], "N", out var company) &&
                Guid.TryParseExact(fields[1], "N", out var order) ? (company, order) : null;
        }
        catch (Exception error) when (error is System.Security.Cryptography.CryptographicException or FormatException) { return null; }
    }
}

/// <summary>Comprobante PDF con fuente estándar, imágenes JPEG y QR vectorial. Las cadenas se escriben como hex.</summary>
public sealed class IntakePdf : IIntakeReceiptRenderer
{
    private static readonly CultureInfo Money = CultureInfo.GetCultureInfo("en-US");
    private sealed record Jpeg(byte[] Bytes, int Width, int Height);

    public byte[] Render(IntakeReceiptData r, string trackingUrl, string format)
    {
        var ticket = format == ReceiptFormats.Ticket;
        var (width, pageHeight) = format switch { ReceiptFormats.Ticket => (227, 0), ReceiptFormats.A4 => (595, 842), _ => (420, 595) };
        const int margin = 22;
        const int font = 10;
        const int line = 15;
        var lines = new List<(string Text, bool Bold)>();
        void Add(string text, bool bold = false)
        {
            foreach (var wrapped in Wrap(text, (width - 2 * margin) / 6)) lines.Add((wrapped, bold));
        }
        string Amount(decimal value) => value.ToString("C2", Money);
        Add(r.Company, true);
        if (r.TaxId is { Length: > 0 }) Add("RUC " + r.TaxId);
        if (r.Address is { Length: > 0 }) Add(r.Address);
        if (r.Phone is { Length: > 0 }) Add(r.Phone);
        Add("Comprobante de recepción · " + r.Code, true);
        Add("Ingreso: " + r.Received.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture));
        Add("Cliente: " + r.Client + " · " + r.Identification);
        Add("Equipo: " + r.Equipment);
        Add("Serie: " + (r.Serial.Length > 0 ? r.Serial : "Sin registrar"));
        Add("Enciende: " + r.Power);
        Add("Accesorios: " + (r.Accessories.Length > 0 ? string.Join(", ", r.Accessories) : "Sin accesorios"));
        Add("Daños: " + (r.Damage.Length > 0 ? string.Join(", ", r.Damage) : "Sin daños visibles registrados"));
        if (r.Condition.Length > 0) Add("Estado físico: " + r.Condition);
        Add("Falla reportada: " + r.Issue);
        Add("Estimado: " + (r.Estimate.HasValue ? Amount(r.Estimate.Value) : "Por definir"));
        Add("Abono: " + Amount(r.Advance) + (r.PaymentMethod is { Length: > 0 } ? " · " + r.PaymentMethod : ""));
        Add("Saldo: " + (r.Estimate.HasValue ? Amount(Math.Max(0, r.Estimate.Value - r.Advance)) : "Por definir"), true);
        Add("Entrega estimada: " + r.Delivery.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
        if (!string.IsNullOrWhiteSpace(r.Terms)) { Add("Condiciones del servicio", true); Add(r.Terms); }

        using var qr = QRCodeGenerator.GenerateQrCode(trackingUrl, QRCodeGenerator.ECCLevel.M);
        var logo = ConvertImage(r.Logo);
        var firma = ConvertImage(r.Signature);
        var recepcion = ConvertImage(r.ReceiverSignature);
        var logoHeight = logo == null ? 0 : 46;
        const int qrSide = 94;
        var bottomSize = qrSide + 27 + (firma == null ? 0 : 70) + (recepcion == null ? 0 : 70);
        var document = new List<byte[]> { Array.Empty<byte>(), Array.Empty<byte>(), Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"),
            Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>") };
        int AddObject(byte[] bytes) { document.Add(bytes); return document.Count; }
        int AddJpeg(Jpeg img) => AddObject(StreamObject(
            $"/Type /XObject /Subtype /Image /Width {img.Width} /Height {img.Height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode", img.Bytes));
        var logoId = logo is null ? 0 : AddJpeg(logo);
        var firmaId = firma is null ? 0 : AddJpeg(firma);
        var recepcionId = recepcion is null ? 0 : AddJpeg(recepcion);
        var pages = new List<int>();
        var cursor = 0;
        while (true)
        {
            var showLogo = cursor == 0 && logo is not null;
            var topSize = margin + (showLogo ? logoHeight : 0);
            var capacity = (pageHeight - topSize - margin) / line;
            var remaining = lines.Count - cursor;
            var last = ticket || remaining * line + bottomSize <= pageHeight - topSize - margin;
            var count = last ? remaining : Math.Min(remaining, capacity);
            var height = ticket ? topSize + count * line + bottomSize + margin : pageHeight;
            var layout = new StringBuilder();
            var y = height - topSize;
            if (showLogo) Image(layout, "Logo", logo!, margin, y + 4, 125, logoHeight - 4);
            for (var i = 0; i < count; i++, y -= line)
            {
                var text = lines[cursor + i];
                Text(layout, text.Text, margin, y, font, text.Bold);
            }
            if (last)
            {
                if (firma is not null)
                {
                    Text(layout, "Firma del cliente", margin, y, font, true);
                    Image(layout, "Firma", firma, margin, y - 57, 150, 52);
                    y -= 70;
                }
                if (recepcion is not null)
                {
                    Text(layout, "Firma de recepción", margin, y, font, true);
                    Image(layout, "Recepcion", recepcion, margin, y - 57, 150, 52);
                    y -= 70;
                }
                Text(layout, "Consulta el estado de tu orden", margin, y, font, true);
                DrawQr(layout, qr.ModuleMatrix, margin, y - qrSide - 5, qrSide);
            }
            var stream = AddObject(StreamObject("", Ascii(layout.ToString())));
            var xObjects = (showLogo ? $"/Logo {logoId} 0 R " : "") + (last && firmaId != 0 ? $"/Firma {firmaId} 0 R " : "") + (last && recepcionId != 0 ? $"/Recepcion {recepcionId} 0 R " : "");
            pages.Add(AddObject(Ascii($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {width} {height}] /Resources << /Font << /R 3 0 R /B 4 0 R >> /XObject << {xObjects} >> >> /Contents {stream} 0 R >>")));
            cursor += count;
            if (last) break;
        }

        document[0] = Ascii("<< /Type /Catalog /Pages 2 0 R >>");
        document[1] = Ascii($"<< /Type /Pages /Count {pages.Count} /Kids [{string.Join(' ', pages.Select(id => $"{id} 0 R"))}] >>");
        using var pdf = new MemoryStream();
        pdf.Write(Ascii("%PDF-1.4\n"));
        var offsets = new List<long>();
        foreach (var obj in document)
        {
            offsets.Add(pdf.Position);
            pdf.Write(Ascii($"{offsets.Count} 0 obj\n"));
            pdf.Write(obj);
            pdf.Write(Ascii("\nendobj\n"));
        }
        var xref = pdf.Position;
        pdf.Write(Ascii($"xref\n0 {document.Count + 1}\n0000000000 65535 f \n"));
        foreach (var offset in offsets) pdf.Write(Ascii($"{offset:D10} 00000 n \n"));
        pdf.Write(Ascii($"trailer\n<< /Size {document.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n"));
        return pdf.ToArray();
    }

    private static IEnumerable<string> Wrap(string input, int width)
    {
        foreach (var paragraph in input.Replace("\r", "").Split('\n'))
        {
            var text = paragraph.Trim();
            while (text.Length > width)
            {
                var split = text.LastIndexOf(' ', width);
                if (split <= 0) split = width;
                yield return text[..split];
                text = text[split..].TrimStart();
            }
            yield return text;
        }
    }

    private static Jpeg? ConvertImage(byte[]? bytes)
    {
        if (bytes is null) return null;
        try
        {
            using var image = new MagickImage(bytes);
            image.Resize(new MagickGeometry(380, 220) { Greater = true });
            image.BackgroundColor = MagickColors.White;
            image.Alpha(AlphaAction.Remove);
            image.ColorSpace = ColorSpace.sRGB;
            image.Strip();
            return new Jpeg(image.ToByteArray(MagickFormat.Jpeg), (int)image.Width, (int)image.Height);
        }
        catch (MagickException) { return null; }
    }

    private static void Text(StringBuilder content, string value, int x, int y, int font, bool bold)
    {
        var hex = Convert.ToHexString(Encoding.Latin1.GetBytes(value.Where(c => !char.IsControl(c)).ToArray()));
        content.AppendLine($"BT /{(bold ? "B" : "R")} {font} Tf {x} {y} Td <{hex}> Tj ET");
    }

    private static void Image(StringBuilder content, string name, Jpeg img, int x, int y, int maxWidth, int maxHeight)
    {
        var scale = Math.Min((double)maxWidth / img.Width, (double)maxHeight / img.Height);
        content.AppendLine(FormattableString.Invariant($"q {img.Width * scale:F3} 0 0 {img.Height * scale:F3} {x} {y} cm /{name} Do Q"));
    }

    private static void DrawQr(StringBuilder content, List<BitArray> matrix, int x, int y, int side)
    {
        var size = (double)side / matrix.Count;
        for (var row = 0; row < matrix.Count; row++)
            for (var col = 0; col < matrix.Count; col++)
                if (matrix[row][col])
                    content.AppendLine(FormattableString.Invariant($"{x + col * size:F3} {y + (matrix.Count - row - 1) * size:F3} {size:F3} {size:F3} re f"));
    }

    private static byte[] StreamObject(string attributes, byte[] bytes)
    {
        using var stream = new MemoryStream();
        stream.Write(Ascii($"<< {attributes} /Length {bytes.Length} >>\nstream\n"));
        stream.Write(bytes);
        stream.Write(Ascii("\nendstream"));
        return stream.ToArray();
    }

    private static byte[] Ascii(string value) => Encoding.ASCII.GetBytes(value);
}

