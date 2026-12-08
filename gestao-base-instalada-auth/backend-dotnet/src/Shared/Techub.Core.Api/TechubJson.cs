using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Techub.Core.Application.Json;

namespace Techub.Core.Api;

/// <summary>
/// Opções JSON do contrato Techub (herdado das Apis Node): propriedades em snake_case (colunas do banco), sem escapar
/// acentos (como o <c>JSON.stringify</c>), números aceitos também como texto na entrada, nulos escritos e datas no
/// formato do <c>Date.toJSON()</c> (ISO UTC com milissegundos). Campos que o contrato tem em camelCase (ex.: accessToken,
/// pageSize) levam <c>[JsonPropertyName]</c> explícito no DTO.
/// </summary>
public static class TechubJson
{
    public static JsonSerializerOptions Create(TimeSpan utcOffset)
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Configure(options, utcOffset);
        return options;
    }

    public static void Configure(JsonSerializerOptions options, TimeSpan utcOffset)
    {
        options.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
        options.DictionaryKeyPolicy = null;
        options.PropertyNameCaseInsensitive = true;
        options.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
        options.NumberHandling = JsonNumberHandling.AllowReadingFromString;
        options.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
        options.Converters.Add(new LocalDateTimeJsonConverter(utcOffset));
    }
}

/// <summary>
/// <see cref="DateTime"/> gravado no horário local da aplicação (−03:00) ↔ texto ISO UTC (<c>2026-06-17T18:00:00.000Z</c>),
/// o mesmo que o Node devolvia (mysql2 com <c>timezone: '-03:00'</c> + <c>Date.toJSON()</c>). Na leitura, texto com fuso
/// (Z/±hh:mm) é convertido para o horário local; sem fuso, é tomado como local.
/// </summary>
public sealed class LocalDateTimeJsonConverter(TimeSpan utcOffset) : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var text = reader.GetString();
        if (string.IsNullOrWhiteSpace(text)) throw new JsonException("Data inválida.");
        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var withOffset)
            && (text.EndsWith('Z') || text.EndsWith('z') || HasExplicitOffset(text)))
            return DateTime.SpecifyKind(withOffset.UtcDateTime + utcOffset, DateTimeKind.Unspecified);
        if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
            return DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        throw new JsonException($"Data inválida: {text}");
    }

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) =>
        writer.WriteStringValue(NodeCompat.ToIsoUtc(value, utcOffset));

    private static bool HasExplicitOffset(string text)
    {
        var t = text.IndexOf('T');
        if (t < 0) return false;
        var time = text[(t + 1)..];
        return time.Contains('+') || time.Contains('-');
    }
}
