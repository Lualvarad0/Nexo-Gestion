using System.Globalization;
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
        var y = 790;
        int Add(byte[] bytes) { objects.Add(bytes); return objects.Count; }

        void Page()
        {
            var data = Latin(body.ToString());
            var stream = Add(Stream("", data));
            var imageResources = images.Count == 0 ? "" : " /XObject << " + string.Join(' ', images) + " >>";
            pages.Add(Add(Latin($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >>{imageResources} >> /Contents {stream} 0 R >>")));
            body.Clear();
            images.Clear();
            y = 790;
        }

        void Text(string text, int size = 11)
        {
            foreach (var line in Wrap(text, size == 11 ? 88 : 58))
            {
                if (y < 55) Page();
                body.Append($"BT /F1 {size} Tf 42 {y} Td ({Escape(line)}) Tj ET\n");
                y -= size + 5;
            }
        }

        Text(doc.Company, 16);
        Text($"Informe de visita {visit.Codigo}", 16);
        Text($"{visit.Cliente} | {visit.Direccion}");
        Text($"Tipo: {doc.Label} | Técnico: {visit.Tecnico}");
        Text($"Llegada: {Time(visit.LlegoEn)} | Salida: {Time(visit.FinalizoEn)}");
        Text("Trabajo realizado", 13);
        Text(report.Work);
        foreach (var check in report.Checks) Text($"{(check.Ok ? "[X]" : "[ ]")} {check.Text}");
        if (report.Speed is { Length: > 0 }) Text($"Velocidad medida: {report.Speed} Mbps");
        Text($"Cobrado: USD {report.Paid.ToString("0.00", CultureInfo.InvariantCulture)} {report.Payment}");
        Text(report.Absence is null ? $"Firmado por: {report.SignedBy}" : $"Cliente ausente: {report.Absence}");
        foreach (var file in doc.Files)
        {
            if (file.Content is not { Length: > 0 } bytes) continue;
            using var image = new MagickImage(bytes);
            image.Resize(360, 180);
            image.BackgroundColor = MagickColors.White;
            image.Alpha(AlphaAction.Remove);
            var jpg = image.ToByteArray(MagickFormat.Jpeg);
            var name = "Im" + objects.Count;
            var reference = Add(Stream($" /Type /XObject /Subtype /Image /Width {image.Width} /Height {image.Height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode", jpg));
            var height = (int)image.Height;
            if (y - height < 45) Page();
            images.Add($"/{name} {reference} 0 R");
            Text(file.IsSignature ? "Firma" : file.FileName);
            body.Append($"q {image.Width} 0 0 {image.Height} 42 {y-height} cm /{name} Do Q\n");
            y -= height + 12;
        }
        Page();
        objects[0] = Latin("<< /Type /Catalog /Pages 2 0 R >>");
        objects[1] = Latin($"<< /Type /Pages /Count {pages.Count} /Kids [{string.Join(' ', pages.Select(p => p + " 0 R"))}] >>");
        objects[2] = Latin("<< /Producer (Nexo Gestion) >>");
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
    private static byte[] Latin(string value) => Encoding.Latin1.GetBytes(value);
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
