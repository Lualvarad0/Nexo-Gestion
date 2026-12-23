namespace Nexo.Domain.Customers;

public enum IdentificationType { Cedula, RucNatural, Pasaporte, ConsumidorFinal, Ruc, Exterior }
public readonly record struct DocumentCheck(bool Valid, string? Message = null, bool Warning = false);

public static class CustomerIdentification
{
    public const string FinalNumber = "9999999999999";
    public const string CheckWarning = "No pudimos comprobar el dígito verificador. Algunos RUC recientes no lo cumplen: confírmalo con el cliente.";

    public static IdentificationType Infer(string number) => number switch
    {
        FinalNumber => IdentificationType.ConsumidorFinal,
        { Length: 10 } => IdentificationType.Cedula,
        { Length: 13 } when number[2] is '6' or '9' => IdentificationType.Ruc,
        { Length: 13 } => IdentificationType.RucNatural,
        _ => IdentificationType.Pasaporte
    };

    public static bool ValidLocal(string value) =>
        value.Length is 10 or 13 && Check(Infer(value), value).Valid;

    public static DocumentCheck Check(IdentificationType type, string? value)
    {
        var n = value?.Trim() ?? "";
        if (type == IdentificationType.ConsumidorFinal)
            return n == FinalNumber ? new(true) : new(false, "Usa 9999999999999 para consumidor final.");
        if (n == FinalNumber) return new(false, "Selecciona Consumidor final.");
        if (type is IdentificationType.Pasaporte or IdentificationType.Exterior)
            return n.Length is > 0 and <= 40 ? new(true) : new(false, "Escribe una identificación de hasta 40 caracteres.");
        var cedula = type == IdentificationType.Cedula;
        var length = cedula ? 10 : 13;
        if (n.Length != length || !n.All(char.IsAsciiDigit)) return new(false, $"Escribe {length} dígitos.");
        var province = int.Parse(n.AsSpan(0, 2), System.Globalization.CultureInfo.InvariantCulture);
        if (province is not (>= 1 and <= 24 or 30)) return new(false, "Código de provincia no válido.");
        if (cedula || type == IdentificationType.RucNatural)
        {
            if (n[2] > '5') return new(false, "El tercer dígito debe ser menor que 6.");
            if (!cedula && n.EndsWith("000", StringComparison.Ordinal)) return new(false, "Establecimiento no válido.");
            int sum = 0;
            for (var i = 0; i < 9; i++)
            {
                var product = (n[i] - '0') * (i % 2 == 0 ? 2 : 1);
                sum += product > 9 ? product - 9 : product;
            }
            return (10 - sum % 10) % 10 == n[9] - '0' ? new(true) : new(false, "Dígito verificador no válido.");
        }
        if (type != IdentificationType.Ruc || n[2] is not ('6' or '9')) return new(false, "El tercer dígito debe ser 6 o 9.");
        bool government = n[2] == '6';
        if (n.EndsWith(government ? "0000" : "000", StringComparison.Ordinal)) return new(false, "Establecimiento no válido.");
        ReadOnlySpan<int> weights = government ? [3,2,7,6,5,4,3,2] : [4,3,2,7,6,5,4,3,2];
        var total = 0;
        for (int i = 0; i < weights.Length; i++) total += weights[i] * (n[i] - '0');
        return (11 - total % 11) % 11 == n[weights.Length] - '0' ? new(true) : new(true, CheckWarning, true);
    }
}
