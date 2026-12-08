using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Techub.Core.Application.Json;

/// <summary>
/// Coluna DECIMAL(p,2) escrita como TEXTO com 2 casas (<c>"1500.00"</c>), como o mysql2 sem <c>decimalNumbers</c> entrega ao
/// Node. Nulo continua <c>null</c>. Na leitura aceita número ou texto numérico.
/// </summary>
public sealed class DecimalTextJsonConverter : JsonConverter<decimal?>
{
    public override decimal? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType switch
    {
        JsonTokenType.Null => null,
        JsonTokenType.Number => reader.GetDecimal(),
        JsonTokenType.String when decimal.TryParse(reader.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) => value,
        _ => throw new JsonException("Valor decimal inválido."),
    };

    public override void Write(Utf8JsonWriter writer, decimal? value, JsonSerializerOptions options)
    {
        if (value is { } number) writer.WriteStringValue(Format(number));
        else writer.WriteNullValue();
    }

    /// <summary>Texto com 2 casas, ponto decimal (o formato do mysql2 para DECIMAL(14,2)).</summary>
    public static string Format(decimal value) => value.ToString("F2", CultureInfo.InvariantCulture);
}
