using System.Text.Json;
using System.Text.Json.Serialization;

namespace Techub.Core.Application.Json;

/// <summary>
/// Campo de um corpo de alteração parcial (PUT/PATCH) que distingue "não enviado" de "enviado com null" — o
/// <c>payload.campo !== undefined</c> dos services do Node. Sem a chave no JSON: <see cref="HasValue"/> = false.
/// </summary>
[JsonConverter(typeof(OptionalJsonConverterFactory))]
public readonly struct Optional<T>
{
    private readonly T? _value;

    public Optional(T? value)
    {
        _value = value;
        HasValue = true;
    }

    /// <summary>A chave veio no corpo (mesmo com null).</summary>
    public bool HasValue { get; }

    /// <summary>Valor enviado (pode ser null); <c>default</c> se não enviado.</summary>
    public T? Value => _value;

    public static Optional<T> Unset => default;

    public static implicit operator Optional<T>(T? value) => new(value);

    public override string ToString() => HasValue ? $"{_value}" : "(não enviado)";
}

public sealed class OptionalJsonConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) =>
        typeToConvert.IsGenericType && typeToConvert.GetGenericTypeDefinition() == typeof(Optional<>);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(OptionalJsonConverter<>).MakeGenericType(typeToConvert.GetGenericArguments()[0]))!;

    private sealed class OptionalJsonConverter<T> : JsonConverter<Optional<T>>
    {
        // Lê também o null explícito (chave presente com null = HasValue true).
        public override bool HandleNull => true;

        public override Optional<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.Null ? new Optional<T>(default) : new Optional<T>(JsonSerializer.Deserialize<T>(ref reader, options));

        public override void Write(Utf8JsonWriter writer, Optional<T> value, JsonSerializerOptions options)
        {
            if (value.HasValue) JsonSerializer.Serialize(writer, value.Value, options);
            else writer.WriteNullValue();
        }
    }
}
