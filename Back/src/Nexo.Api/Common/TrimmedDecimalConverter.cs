using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nexo.Api.Common;

/// <summary>
/// Escribe los decimales sin ceros de más (2 en lugar de 2.000): las cantidades de inventario son numeric(18,3) y
/// PostgreSQL devuelve la escala completa. El valor no cambia, solo su representación.
/// </summary>
public sealed class TrimmedDecimalConverter : JsonConverter<decimal>
{
    public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String && decimal.TryParse(reader.GetString(), System.Globalization.CultureInfo.InvariantCulture, out var s)
            ? s
            : reader.GetDecimal();

    public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options) =>
        writer.WriteNumberValue(value / 1.000000000000000000000000000000000m);
}
