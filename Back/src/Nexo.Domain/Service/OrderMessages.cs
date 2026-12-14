using System.Globalization;
using System.Text.RegularExpressions;

namespace Nexo.Domain.Service;

public static class OrderMessages
{
    public static readonly IReadOnlyDictionary<string,string> Defaults = new Dictionary<string,string>
    {
        ["VisitaReprogramada"] = "Hola {cliente}, {empresa} reprogramó la visita {orden}. Consulta la nueva fecha en {enlace}",
        ["VisitaFinalizada"] = "Hola {cliente}, finalizamos la visita {orden}. Descarga el informe de {empresa} en {enlace}",
        ["RecordatorioVisita"] = "Hola {cliente}, recuerda que mañana tienes la visita {orden} de {empresa}. Consulta los detalles en {enlace}",
        ["EnCamino"] = "Hola {cliente}, voy en camino para la visita {orden} de {empresa}. Sigue mi visita en {enlace}",
        ["Recibido"] = "Hola {cliente}, en {empresa} recibimos tu {equipo}. Orden {orden}. Sigue el servicio en {enlace}",
        ["Presupuesto"] = "{cliente}, tu presupuesto de {equipo} para la orden {orden} es de {total}. Revísalo en {enlace} · {empresa}",
        ["Listo"] = "{cliente}, puedes retirar tu {equipo} en {empresa}. Orden {orden}. {enlace}",
        ["Entrega"] = "{empresa} registró la entrega de tu {equipo}. Orden {orden}. Gracias, {cliente}. {enlace}"
    };

    public static bool Valid(Dictionary<string,string> templates) => templates.Count == Defaults.Count &&
        templates.All(t => Defaults.ContainsKey(t.Key) && !string.IsNullOrWhiteSpace(t.Value) && t.Value.Length <= 600 &&
            t.Value.Contains("{orden}") && t.Value.Contains("{enlace}") &&
            !Regex.IsMatch(Regex.Replace(t.Value, @"{(cliente|equipo|orden|total|enlace|empresa)}", ""), @"[{}]|https?://|www\.", RegexOptions.IgnoreCase));

    public static string Render(string template, ServiceOrder order, string customer, string company, string link) =>
        Render(template, order.Code, $"{order.DeviceType} {order.Brand} {order.Model}".Trim(),
            order.Versions().LastOrDefault()?.Totals.Total ?? order.EstimatedCost ?? 0m, customer, company, link);

    public static string Render(string template, string code, string equipment, decimal total, string customer, string company, string link) =>
        Regex.Replace(template, @"{(cliente|equipo|orden|total|enlace|empresa)}", m => m.Value switch
        {
            "{cliente}" => customer,
            "{equipo}" => equipment,
            "{orden}" => code,
            "{total}" => "$" + total.ToString("N2", CultureInfo.GetCultureInfo("de-DE")),
            "{empresa}" => company,
            _ => link
        });
}
