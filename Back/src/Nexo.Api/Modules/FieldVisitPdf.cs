using System.Globalization;
using System.IO.Compression;
using System.Text;
using ImageMagick;
using Nexo.Application.Visits;

namespace Nexo.Api.Modules;

internal static class FieldVisitPdf
{
    public static byte[] Build(FieldVisitDocument doc)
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
        void Band()
        {
            body.Append("0.055 0.13 0.25 rg 0 760 595 82 re f 0.02 0.65 0.48 rg 0 756 595 4 re f\n");
            Label("SERVICIO EN SITIO", 42, 813, 10, true, "0.5 0.95 0.82");
            Label("Informe de visita", 42, 782, 23, true, "1 1 1");
            Label(visit.Codigo, 476, 789, 16, true, "1 1 1");
        }
        Band();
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
            if (size > 11) { if (y < 110) Page(); y -= 10; }
            foreach (var line in Wrap(text, size == 11 ? 78 : 50))
            {
                if (y < 65) Page();
                Label(line, 42, y, size, size > 11, size > 11 ? "0 0.42 0.34" : "0.08 0.15 0.27");
                y -= size + 5;
            }
        }

        Text(doc.Company, 16);
        if (visit.Orden != null) Text($"Orden vinculada · {visit.Orden}");
        Text($"Cliente: {visit.Cliente}");
        Text($"Dirección: {visit.Direccion}");
        Text($"Tipo: {doc.Label} | Técnico: {visit.Tecnico}");
        Text($"Llegada: {Time(visit.LlegoEn)} | Salida: {Time(visit.FinalizoEn)}");
        Text("Trabajo realizado", 13);
        Text(report.Work);
        if (report.Checks.Length > 0 || !string.IsNullOrWhiteSpace(report.Speed)) Text("Verificaciones", 13);
        foreach (var check in report.Checks) Text($"{(check.Ok ? "[X]" : "[ ]")} {check.Text}");
        if (report.Speed is { Length: > 0 }) Text($"Velocidad medida: {report.Speed} Mbps");
        if (doc.Materials.Count > 0)
        {
            Text("Materiales utilizados", 13);
            foreach (var line in doc.Materials) Text(line);
        }
        Text("Cobro y conformidad", 13);
        Text($"Cobrado: ${report.Paid.ToString("N2", CultureInfo.GetCultureInfo("de-DE"))} {report.Payment}");
        Text(report.Absence is null ? $"Firmado por: {report.SignedBy}" : $"Cliente ausente: {report.Absence}");
        foreach (var file in doc.Files)
        {
            if (file.Content is not { Length: > 0 } bytes) continue;
            using var image = new MagickImage(bytes);
            image.Resize(360, 180);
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
            var height = (int)image.Height;
            if (y - height < 82) Page();
            images.Add($"/{name} {reference} 0 R");
            Text(file.IsSignature ? "Firma" : file.FileName);
            body.Append($"q {image.Width} 0 0 {image.Height} 42 {y-height} cm /{name} Do Q\n");
            y -= height + 12;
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
