using System.Globalization;
using System.IO.Compression;
using System.Text;
using ImageMagick;
using Nexo.Application.Visits;

namespace Nexo.Api.Modules;

internal static class FieldVisitPdf
{
    public static byte[] Build(FieldVisitDocument doc, string trackingUrl)
    {
        var visit = doc.Visit;
        var report = doc.Report;
        var objects = new List<byte[]> { Array.Empty<byte>(), Array.Empty<byte>(), Array.Empty<byte>(), Latin("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>") };
        var pages = new List<int>();
        var body = new StringBuilder();
        var images = new List<string>();
        var bold = AddFont();
        int AddFont() { objects.Add(Latin("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>")); return objects.Count; }
        var y = 734;
        void Label(string value, int x, int top, int size = 11, bool strong = false, string color = "0.08 0.15 0.27")
        {
            body.Append($"BT {color} rg /{(strong ? "F2" : "F1")} {size} Tf {x} {top} Td ({Escape(value)}) Tj ET\n");
        }
        static string? Field(string label, string? value) =>
            string.IsNullOrWhiteSpace(value) ? null : label + value.Trim();
        static string Join(params string?[] parts) => string.Join("   ·   ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
        void Band()
        {
            body.Append("0.055 0.13 0.25 rg 0 760 595 82 re f 0.02 0.65 0.48 rg 0 756 595 4 re f\n");
            body.Append("1 1 1 rg 42 772 54 54 re f\n");
            if (doc.Logo is { Length: > 0 }) Picture(doc.Logo, 44, 824, 50, 50);
            else Label(doc.Initials, 53, 793, 15, true);
            Label(doc.Company, 110, 810, 15, true, "1 1 1");
            Label(Join(Field("RUC ", doc.TaxId), Field("Tel. ", doc.Phone)), 110, 793, 10, false, "1 1 1");
            foreach (var (line, index) in Wrap(doc.Address ?? "", 60).Take(2).Select((s,i) => (s,i)))
                Label(line, 110, 780 - 11 * index, 9, false, "1 1 1");
            Label("INFORME DE VISITA", 448, 808, 10, true, "0.5 0.95 0.82");
            Label(visit.Codigo, 448, 782, 18, true, "1 1 1");
        }
        int Add(byte[] bytes) { objects.Add(bytes); return objects.Count; }

        void Page()
        {
            body.Append("0.84 0.88 0.92 RG 42 46 m 553 46 l S\n");
            Label("Nexo Gestión   ·   Informe de servicio", 42, 28, 9);
            Label($"Página {pages.Count + 1}", 500, 28, 9);
            var data = Latin(body.ToString());
            var stream = Add(Stream("", data));
            var imageResources = images.Count == 0 ? "" : " /XObject << " + string.Join(' ', images) + " >>";
            pages.Add(Add(Latin($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R /F2 {bold} 0 R >>{imageResources} >> /Contents {stream} 0 R >>")));
            body.Clear();
            images.Clear();
            y = 734;
            Band();
        }

        void Text(string text, int size = 11)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            if (size > 11) { if (y < 110) Page(); y -= 10; }
            foreach (var line in Wrap(text, size == 11 ? 78 : 50))
            {
                if (y < 65) Page();
                Label(line, 42, y, size, size > 11, size > 11 ? "0 0.42 0.34" : "0.08 0.15 0.27");
                y -= size + 5;
            }
        }

        Band();
        Text("Datos del servicio", 13);
        Text(Join(Field("Orden vinculada · ", visit.Orden)));
        Text(Join(Field("Cliente: ", visit.Cliente), Field("Tel. ", visit.Telefono)));
        Text(Join(Field("Dirección: ", visit.Direccion)));
        Text(Join(Field("Tipo: ", doc.Label), Field("Técnico: ", visit.Tecnico)));
        Text(Join(visit.LlegoEn is null ? null : "Llegada: " + Time(visit.LlegoEn),
            visit.FinalizoEn is null ? null : "Salida: " + Time(visit.FinalizoEn)));
        if (!string.IsNullOrWhiteSpace(report.Work))
        {
            Text("Trabajo realizado", 13);
            Text(report.Work);
        }
        var checks = report.Checks.Where(c => !string.IsNullOrWhiteSpace(c.Text)).ToArray();
        if (checks.Length > 0 || !string.IsNullOrWhiteSpace(report.Speed)) Text("Verificaciones", 13);
        foreach (var check in checks)
        {
            if (y < 70) Page();
            body.Append($"q 1.7 w 1 J 1 0 0 1 42 {y} cm " + (check.Ok
                ? "0 0.55 0.36 RG 0 4 m 3 1 l 9 8 l S" : "0.8 0.15 0.2 RG 0 0 m 8 8 l 0 8 m 8 0 l S") + " Q\n");
            foreach (var line in Wrap(check.Text, 72)) { if (y < 65) Page(); Label(line, 60, y); y -= 16; }
        }
        if (!string.IsNullOrWhiteSpace(report.Speed)) Text($"Velocidad medida: {report.Speed} Mbps");
        string Money(decimal amount) => "$" + amount.ToString("N2", CultureInfo.GetCultureInfo("de-DE"));
        void TableHeader()
        {
            Text("Materiales utilizados", 13);
            body.Append($"0.91 0.95 0.98 rg 42 {y-6} 511 20 re f\n");
            Label("Cantidad", 50, y, 10, true);
            Label("Descripción", 126, y, 10, true);
            if (doc.Materials.Any(m => m.Price.HasValue)) Label("Precio unitario", 460, y, 10, true);
            y -= 22;
        }
        if (doc.Materials.Count > 0) TableHeader();
        foreach (var item in doc.Materials)
        {
            if (y < 80) { Page(); TableHeader(); }
            Label(item.Quantity.ToString("0.###", CultureInfo.GetCultureInfo("es-EC")), 50, y, 10);
            if (item.Price is decimal price) Label(Money(price), 460, y, 10);
            foreach (var line in Wrap(item.Description, 52))
            {
                if (y < 65) { Page(); TableHeader(); }
                Label(line, 126, y, 10);
                y -= 15;
            }
        }
        foreach (var row in doc.Files.Where(f => !f.IsSignature && f.Content != null).Chunk(4))
        {
            if (y < 185) Page();
            Text("Fotos de la visita", 13);
            for (int i = 0; i < row.Length; i++) Picture(row[i].Content!, 42 + i * 129, y + 6, 122, 82);
            y -= 84;
        }
        if (y < 246) Page();
        Text("Cobro y conformidad", 13);
        Text($"Cobrado: {Money(report.Paid)} {report.Payment}");
        if (doc.Warranty is { } until) Text($"Garantía hasta el {until:dd/MM/yyyy}");
        if (!string.IsNullOrWhiteSpace(report.Absence)) Text("Cliente ausente: " + report.Absence);
        if (y < 200) Page();
        if (doc.Files.FirstOrDefault(f => f.IsSignature)?.Content is { } signature)
        {
            Picture(signature, 42, y, 230, 62);
            body.Append($"0.42 0.51 0.6 RG 42 {y-64} m 298 {y-64} l S\n");
            Label(report.SignedBy ?? "", 42, y-80, 11, true);
            if (Field("Cédula: ", report.SignerId) is { } id) Label(id, 42, y-96, 10);
        }
        Label(Time(report.CreatedAt), 42, y-(string.IsNullOrWhiteSpace(report.SignerId) ? 96 : 112), 10);
        using var qr = QRCoder.QRCodeGenerator.GenerateQrCode(trackingUrl, QRCoder.QRCodeGenerator.ECCLevel.M);
        var n = qr.ModuleMatrix.Count;
        var scale = (105d / n).ToString("0.######", CultureInfo.InvariantCulture);
        body.Append($"q {scale} 0 0 {scale} 433 {y-100} cm 0 0 0 rg\n");
        for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
                if (qr.ModuleMatrix[r][c]) body.Append($"{c} {n-1-r} 1 1 re ");
        body.Append("f Q\n");
        Label("Seguimiento de la visita", 434, y-112, 9, true);

        void Picture(byte[] bytes, int x, int top, int width, int height)
        {
            using var image = new MagickImage(bytes);
            image.AutoOrient();
            image.Resize((uint)width * 3, (uint)height * 3);
            image.BackgroundColor = MagickColors.White;
            image.Alpha(AlphaAction.Remove);
            // El codificador JPEG puede convertir una firma monocroma a un canal.
            // Escribir RGB explícito mantiene tres muestras por píxel según el diccionario PDF.
            image.ColorSpace = ColorSpace.sRGB;
            using var pixels = image.GetPixels();
            var rgb = pixels.ToByteArray(PixelMapping.RGB) ?? throw new InvalidDataException("Imagen sin píxeles.");
            using var compressed = new MemoryStream();
            using (var deflate = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
                deflate.Write(rgb);
            var name = "Im" + objects.Count;
            var reference = Add(Stream($" /Type /XObject /Subtype /Image /Width {image.Width} /Height {image.Height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode", compressed.ToArray()));
            images.Add($"/{name} {reference} 0 R");
            int w = (int)image.Width / 3, h = (int)image.Height / 3;
            body.Append($"q {w} 0 0 {h} {x+(width-w)/2} {top-(height+h)/2} cm /{name} Do Q\n");
        }
        Page();
        objects[0] = Latin("<< /Type /Catalog /Pages 2 0 R >>");
        objects[1] = Latin($"<< /Type /Pages /Count {pages.Count} /Kids [{string.Join(' ', pages.Select(p => p + " 0 R"))}] >>");
        objects[2] = Latin("<< /Producer (Nexo Gestión) >>");
        using var output = new MemoryStream();
        void Write(string value) => output.Write(Latin(value));
        Write("%PDF-1.4\n");
        var offsets = new List<long>();
        foreach (var bytes in objects)
        {
            offsets.Add(output.Position);
            Write($"{offsets.Count} 0 obj\n");
            output.Write(bytes);
            Write("\nendobj\n");
        }
        var xref = output.Position;
        Write($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) Write($"{offset:D10} 00000 n \n");
        Write($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R /Info 3 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return output.ToArray();
    }

    private static string Time(DateTimeOffset? value) => value?.ToOffset(TimeSpan.FromHours(-5)).ToString("dd/MM/yyyy HH:mm") ?? "—";
    private static byte[] Latin(string value) => Encoding.Latin1.GetBytes(value.Replace("—", "-").Replace("–", "-"));
    private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
    private static byte[] Stream(string attributes, byte[] data) =>
        [.. Latin($"<< /Length {data.Length}{attributes} >>\nstream\n"), .. data, .. Latin("\nendstream")];

    private static IEnumerable<string> Wrap(string text, int max)
    {
        foreach (var paragraph in text.Replace("\r", "").Split('\n'))
        {
            var line = "";
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.Length > 0 && line.Length + word.Length + 1 > max) { yield return line; line = ""; }
                for (var i = 0; i < word.Length; i += max)
                {
                    var chunk = word.Substring(i, Math.Min(max, word.Length - i));
                    if (chunk.Length == max && i + max < word.Length) yield return chunk;
                    else line = line.Length == 0 ? chunk : line + " " + chunk;
                }
            }
            yield return line;
        }
    }
}
