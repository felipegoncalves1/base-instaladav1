using System.Text.Json;
using System.Text.Json.Serialization;

namespace Techub.Core.Application.Results;

/// <summary>Natureza do erro; o valor é o status HTTP correspondente (a Api traduz).</summary>
public enum ErrorType
{
    Validation = 400,
    Unauthorized = 401,
    Forbidden = 403,
    NotFound = 404,
    Conflict = 409,
    PayloadTooLarge = 413,
    UnsupportedMediaType = 415,
    TooManyRequests = 429,
    Unexpected = 500,
    Unavailable = 503,
}

/// <summary>
/// Erro de um caso de uso. <see cref="Code"/> nulo = código padrão do status (VALIDATION_ERROR, NOT_FOUND...), como o
/// <c>sendServiceError</c> do Node. <see cref="Details"/> traz os erros por campo (<c>{ field, message }</c>) ou outros
/// detalhes (<c>{ code }</c>), exatamente como o contrato do Node.
/// </summary>
public sealed record Error(ErrorType Type, string Message, string? Code = null, IReadOnlyList<ErrorDetail>? Details = null)
{
    public int Status => (int)Type;

    public IReadOnlyList<ErrorDetail> DetailsOrEmpty => Details ?? [];

    /// <summary>Erro de validação; com <paramref name="field"/>, vira o detalhe <c>{ field, message }</c>.</summary>
    public static Error Validation(string message, string? field = null) =>
        new(ErrorType.Validation, message, Details: field is null ? null : [ErrorDetail.Field(field, message)]);

    public static Error NotFound(string message, string? field = null) =>
        new(ErrorType.NotFound, message, Details: field is null ? null : [ErrorDetail.Field(field, message)]);

    public static Error Conflict(string message, string? field = null) =>
        new(ErrorType.Conflict, message, Details: field is null ? null : [ErrorDetail.Field(field, message)]);

    public static Error Forbidden(string message) => new(ErrorType.Forbidden, message);

    public static Error Unauthorized(string message) => new(ErrorType.Unauthorized, message);

    public static Error Unexpected(string message) => new(ErrorType.Unexpected, message);

    public static Error Unavailable(string message) => new(ErrorType.Unavailable, message);

    /// <summary>Mesmo erro com outro código.</summary>
    public Error WithCode(string code) => this with { Code = code };

    /// <summary>Mesmo erro com estes detalhes.</summary>
    public Error WithDetails(params ErrorDetail[] details) => this with { Details = details };
}

/// <summary>
/// Um item de <c>error.details</c>: objeto JSON com as chaves na ordem em que foram informadas, sem transformação de nome
/// (o contrato do Node mistura <c>{ field, message }</c>, <c>{ code }</c> e <c>{ code, moduleName, action }</c>).
/// </summary>
[JsonConverter(typeof(ErrorDetailJsonConverter))]
public sealed class ErrorDetail
{
    private readonly KeyValuePair<string, object?>[] _entries;

    private ErrorDetail(KeyValuePair<string, object?>[] entries) => _entries = entries;

    public IReadOnlyList<KeyValuePair<string, object?>> Entries => _entries;

    public object? this[string key] => _entries.FirstOrDefault(e => e.Key == key).Value;

    /// <summary>Erro de um campo do formulário: <c>{ field, message }</c>.</summary>
    public static ErrorDetail Field(string field, string message) =>
        new([new("field", field), new("message", message)]);

    /// <summary>Detalhe com um código: <c>{ code }</c>.</summary>
    public static ErrorDetail WithCode(string code) => new([new("code", code)]);

    /// <summary>Detalhe livre, com as chaves na ordem informada.</summary>
    public static ErrorDetail Of(params (string Key, object? Value)[] entries) =>
        new(entries.Select(e => new KeyValuePair<string, object?>(e.Key, e.Value)).ToArray());
}

internal sealed class ErrorDetailJsonConverter : JsonConverter<ErrorDetail>
{
    public override ErrorDetail Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new JsonException("error.details: cada item deve ser um objeto.");
        return ErrorDetail.Of(document.RootElement.EnumerateObject()
            .Select(p => (p.Name, (object?)(p.Value.ValueKind switch
            {
                JsonValueKind.String => p.Value.GetString(),
                JsonValueKind.Number => p.Value.GetDecimal(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Null => null,
                _ => p.Value.Clone(),
            })))
            .ToArray());
    }

    public override void Write(Utf8JsonWriter writer, ErrorDetail value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        foreach (var (key, item) in value.Entries)
        {
            writer.WritePropertyName(key);
            JsonSerializer.Serialize(writer, item, item?.GetType() ?? typeof(object), options);
        }
        writer.WriteEndObject();
    }
}
