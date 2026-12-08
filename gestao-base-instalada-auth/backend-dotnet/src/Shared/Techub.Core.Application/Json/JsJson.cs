using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Techub.Core.Application.Json;

/// <summary>
/// Operações do JavaScript sobre valores JSON já lidos (o resultado de um <c>JSON.parse</c>), para reproduzir o Node onde ele guarda ou compara o
/// que veio no corpo: <c>JSON.stringify</c>, <c>String(valor)</c>, <c>Object.entries</c> e <c>objeto[chave]</c>.
/// </summary>
public static class JsJson
{
    /// <summary>
    /// <c>JSON.stringify</c> de um valor vindo do <c>JSON.parse</c>: compacto; chaves na ordem do objeto do JavaScript (as de índice — inteiro
    /// canônico até 2³²−2 — primeiro, em ordem crescente; as outras na ordem de inclusão; chave repetida fica com o último valor, na posição da
    /// primeira); números no formato do <c>Number.prototype.toString</c>; texto com o escape do JavaScript (aspas, barra invertida, controles
    /// e surrogates isolados), acentos como estão.
    /// </summary>
    public static string Stringify(JsonElement value)
    {
        var builder = new StringBuilder();
        Write(builder, value);
        return builder.ToString();
    }

    private static void Write(StringBuilder builder, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                builder.Append('{');
                var first = true;
                foreach (var (key, item) in OrderedProperties(value))
                {
                    if (!first) builder.Append(',');
                    first = false;
                    WriteString(builder, key);
                    builder.Append(':');
                    Write(builder, item);
                }
                builder.Append('}');
                break;
            case JsonValueKind.Array:
                builder.Append('[');
                var index = 0;
                foreach (var item in value.EnumerateArray())
                {
                    if (index++ > 0) builder.Append(',');
                    Write(builder, item);
                }
                builder.Append(']');
                break;
            case JsonValueKind.String:
                WriteString(builder, value.GetString() ?? string.Empty);
                break;
            case JsonValueKind.Number:
                builder.Append(NodeCompat.NumberToString(value.GetDouble()));
                break;
            case JsonValueKind.True:
                builder.Append("true");
                break;
            case JsonValueKind.False:
                builder.Append("false");
                break;
            default:
                builder.Append("null");
                break;
        }
    }

    private static void WriteString(StringBuilder builder, string text)
    {
        builder.Append('"');
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            switch (c)
            {
                case '"': builder.Append("\\\""); break;
                case '\\': builder.Append("\\\\"); break;
                case '\b': builder.Append("\\b"); break;
                case '\f': builder.Append("\\f"); break;
                case '\n': builder.Append("\\n"); break;
                case '\r': builder.Append("\\r"); break;
                case '\t': builder.Append("\\t"); break;
                default:
                    if (c < ' ' || (char.IsSurrogate(c) && !IsPairedSurrogate(text, i)))
                        builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else
                        builder.Append(c);
                    break;
            }
        }
        builder.Append('"');
    }

    private static bool IsPairedSurrogate(string text, int index) =>
        char.IsHighSurrogate(text[index])
            ? index + 1 < text.Length && char.IsLowSurrogate(text[index + 1])
            : index > 0 && char.IsHighSurrogate(text[index - 1]);

    /// <summary>
    /// <c>Object.entries(valor)</c>: objeto = pares na ordem do JavaScript; lista = índice → item; texto = índice → caractere (unidade UTF-16);
    /// número/booleano = nada. <c>null</c> lança <see cref="InvalidOperationException"/> (o <c>TypeError</c> do JavaScript).
    /// </summary>
    public static IReadOnlyList<(string Key, JsonElement Value)> Entries(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => OrderedProperties(value),
        JsonValueKind.Array => value.EnumerateArray().Select((item, i) => (i.ToString(CultureInfo.InvariantCulture), item)).ToList(),
        JsonValueKind.String => (value.GetString() ?? string.Empty)
            .Select((c, i) => (i.ToString(CultureInfo.InvariantCulture), JsonSerializer.SerializeToElement(c.ToString()))).ToList(),
        JsonValueKind.Null or JsonValueKind.Undefined => throw new InvalidOperationException("Cannot convert undefined or null to object"),
        _ => [],
    };

    /// <summary>
    /// <c>valor[chave]</c>: propriedade do objeto (a última, se repetida), item da lista pelo índice canônico, caractere do texto pelo índice; o
    /// resto = <c>undefined</c> (nulo).
    /// </summary>
    public static JsonElement? Get(JsonElement value, string key)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                JsonElement? found = null;
                foreach (var property in value.EnumerateObject())
                    if (property.Name == key) found = property.Value;
                return found;
            case JsonValueKind.Array when IsArrayIndex(key, out var index) && index < value.GetArrayLength():
                return value[(int)index];
            case JsonValueKind.String when IsArrayIndex(key, out var position) && position < (value.GetString()?.Length ?? 0):
                return JsonSerializer.SerializeToElement(value.GetString()![(int)position].ToString());
            default:
                return null;
        }
    }

    /// <summary>
    /// <c>String(valor)</c> do JavaScript (nulo = <c>undefined</c>): <c>null</c> = "null"; número no formato do JavaScript; lista com os itens
    /// separados por vírgula (<c>null</c> e listas vazias = ""); objeto = "[object Object]".
    /// </summary>
    public static string ToJsString(JsonElement? value)
    {
        if (value is not { } element) return "undefined";
        return element.ValueKind switch
        {
            JsonValueKind.Null => "null",
            JsonValueKind.Undefined => "undefined",
            JsonValueKind.Array => string.Join(",", element.EnumerateArray().Select(item =>
                item.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? string.Empty : ToJsString(item))),
            JsonValueKind.Object => "[object Object]",
            JsonValueKind.String => element.GetString() ?? string.Empty,
            JsonValueKind.Number => NodeCompat.NumberToString(element.GetDouble()),
            JsonValueKind.True => "true",
            _ => "false",
        };
    }

    /// <summary>Verdade do JavaScript (<c>!!valor</c>); nulo = <c>undefined</c> (falso).</summary>
    public static bool IsTruthy(JsonElement? value) => NodeCompat.IsTruthy(value);

    private static List<(string Key, JsonElement Value)> OrderedProperties(JsonElement value)
    {
        var order = new List<string>();
        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in value.EnumerateObject())
        {
            if (!values.ContainsKey(property.Name)) order.Add(property.Name);
            values[property.Name] = property.Value;
        }
        var indexes = order.Where(k => IsArrayIndex(k, out _)).OrderBy(k => uint.Parse(k, CultureInfo.InvariantCulture));
        var others = order.Where(k => !IsArrayIndex(k, out _));
        return indexes.Concat(others).Select(k => (k, values[k])).ToList();
    }

    /// <summary>Chave de índice do JavaScript: inteiro canônico (sem zeros à esquerda) entre 0 e 2³²−2.</summary>
    private static bool IsArrayIndex(string key, out uint index)
    {
        index = 0;
        if (key.Length == 0 || key.Length > 10 || (key.Length > 1 && key[0] == '0') || !key.All(char.IsAsciiDigit)) return false;
        return uint.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out index) && index != uint.MaxValue;
    }
}
