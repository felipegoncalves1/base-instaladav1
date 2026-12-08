using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Techub.Core.Application.Json;

/// <summary>
/// Utilitários de compatibilidade com o comportamento do JavaScript/Node, usados para manter o contrato da Api idêntico
/// durante a migração (datas em ISO UTC com milissegundos, <c>Number.parseInt</c>).
/// </summary>
public static class NodeCompat
{
    /// <summary>
    /// Data local da aplicação (como gravada no banco) → texto ISO UTC com milissegundos, como o <c>Date.toJSON()</c> do Node:
    /// <c>2026-06-17T18:00:00.000Z</c>. <paramref name="utcOffset"/> é o fuso das datas gravadas (−03:00).
    /// </summary>
    public static string ToIsoUtc(DateTime value, TimeSpan utcOffset)
    {
        var utc = value.Kind switch
        {
            DateTimeKind.Utc => value,
            _ => DateTime.SpecifyKind(value - utcOffset, DateTimeKind.Utc),
        };
        return utc.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// <c>Number.parseInt(String(valor), 10)</c>: ignora espaços à esquerda, aceita sinal e lê os dígitos iniciais
    /// ("12abc" → 12). Nulo quando não há dígito (o <c>NaN</c> do JavaScript) ou o número não cabe em <see cref="int"/>.
    /// </summary>
    public static int? ParseInt(string? value)
    {
        if (value is null) return null;
        var span = value.AsSpan().TrimStart();
        var sign = 1;
        if (span.Length > 0 && (span[0] == '+' || span[0] == '-'))
        {
            sign = span[0] == '-' ? -1 : 1;
            span = span[1..];
        }
        var length = 0;
        while (length < span.Length && char.IsAsciiDigit(span[length])) length++;
        if (length == 0) return null;
        return long.TryParse(span[..length], NumberStyles.None, CultureInfo.InvariantCulture, out var number)
               && sign * number is >= int.MinValue and <= int.MaxValue
            ? (int)(sign * number)
            : null;
    }

    /// <summary>
    /// <c>parseInt(texto, 10)</c> do JavaScript como número: espaços do JavaScript à esquerda ignorados, sinal opcional e os dígitos
    /// iniciais ("12abc" → 12, "1e5" → 1, " -3" → −3); sem dígito = <see cref="double.NaN"/>. Sem limite de tamanho (ao contrário de
    /// <see cref="ParseInt(string?)"/>): "99999999999" → 99999999999.
    /// </summary>
    public static double JsParseInt(string? value)
    {
        if (value is null) return double.NaN;
        var i = 0;
        while (i < value.Length && IsJsWhitespace(value[i])) i++;
        var negative = false;
        if (i < value.Length && value[i] is '+' or '-')
        {
            negative = value[i] == '-';
            i++;
        }
        var start = i;
        while (i < value.Length && char.IsAsciiDigit(value[i])) i++;
        if (i == start) return double.NaN;
        var number = double.Parse(value.AsSpan(start, i - start), NumberStyles.None, CultureInfo.InvariantCulture);
        return negative ? -number : number;
    }

    /// <summary>
    /// <c>Number(valor)</c> restrito a inteiros, usado para ids de rota e parâmetros (<c>Number("12")</c> → 12;
    /// <c>Number("12abc")</c> → NaN = nulo). Espaços nas pontas são aceitos, como no JavaScript.
    /// </summary>
    public static int? ToNumber(string? value) =>
        value is not null && int.TryParse(value.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : null;

    /// <summary>
    /// Texto da propriedade de um corpo JSON só quando ela é texto (o <c>typeof valor === 'string'</c> do Node); ausente,
    /// null ou outro tipo = nulo.
    /// </summary>
    public static string? StringProperty(JsonElement? body, string name) =>
        body is { ValueKind: JsonValueKind.Object } json && json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>
    /// <c>String(valor ?? '')</c> do JavaScript para um valor JSON: texto como veio; ausente/null = ""; número no formato do
    /// JavaScript (inteiros sem casas); booleanos "true"/"false"; objeto "[object Object]"; lista com os itens separados por
    /// vírgula (null vira "").
    /// </summary>
    public static string ToJsString(JsonElement? value)
    {
        if (value is not { } element) return string.Empty;
        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString() ?? string.Empty,
            JsonValueKind.Number => element.TryGetInt64(out var integer) ? integer.ToString(CultureInfo.InvariantCulture)
                : element.GetDouble().ToString("R", CultureInfo.InvariantCulture),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Object => "[object Object]",
            JsonValueKind.Array => string.Join(",", element.EnumerateArray().Select(item =>
                item.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? string.Empty : ToJsString(item))),
            _ => string.Empty,
        };
    }

    /// <summary>
    /// Verdade do JavaScript para um valor JSON (o <c>if (!valor)</c> do Node): ausente, null, <c>false</c>, <c>0</c> e
    /// <c>""</c> são falsos; o resto (inclusive "0", objetos e listas) é verdadeiro.
    /// </summary>
    public static bool IsTruthy(JsonElement? value) => value is { } element && element.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined or JsonValueKind.False => false,
        JsonValueKind.Number => element.TryGetDouble(out var number) && number != 0 && !double.IsNaN(number),
        JsonValueKind.String => element.GetString() is { Length: > 0 },
        _ => true,
    };

    /// <summary>
    /// <c>Number(valor)</c> de um valor JSON restrito a inteiros (ids): número inteiro como veio; texto como
    /// <see cref="ToNumber(string)"/>; <c>true</c> = 1, <c>false</c> = 0; o resto (fração, objeto, null) = nulo (o NaN, que
    /// nunca casa com um id).
    /// </summary>
    public static int? ToNumber(JsonElement? value) => value switch
    {
        { ValueKind: JsonValueKind.Number } n when n.TryGetInt32(out var integer) => integer,
        { ValueKind: JsonValueKind.String } s => ToNumber(s.GetString()),
        { ValueKind: JsonValueKind.True } => 1,
        { ValueKind: JsonValueKind.False } => 0,
        _ => null,
    };

    /// <summary><c>parseInt(valor, 10)</c> de um valor JSON (<c>parseInt(String(valor))</c>; null e objetos = nulo, o NaN).</summary>
    public static int? ParseInt(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } or null ? null : ParseInt(ToJsString(value));

    /// <summary>
    /// <c>String(número)</c> do JavaScript (Number::toString): menor representação que volta ao mesmo valor; notação comum
    /// entre 1e-6 e 1e21 (<c>0.000001</c>, <c>100000000000000000000</c>), exponencial fora disso (<c>1e-7</c>, <c>1.5e+21</c>);
    /// <c>-0</c> vira "0".
    /// </summary>
    public static string NumberToString(double value)
    {
        if (double.IsNaN(value)) return "NaN";
        if (double.IsPositiveInfinity(value)) return "Infinity";
        if (double.IsNegativeInfinity(value)) return "-Infinity";
        if (value == 0) return "0";

        // Dígitos significativos (k) e expoente decimal (n): valor = 0.d1d2…dk × 10^n.
        var roundTrip = Math.Abs(value).ToString("R", CultureInfo.InvariantCulture);
        var exponent = 0;
        var e = roundTrip.IndexOfAny(['E', 'e']);
        if (e >= 0)
        {
            exponent = int.Parse(roundTrip[(e + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            roundTrip = roundTrip[..e];
        }
        var point = roundTrip.IndexOf('.');
        var digits = point < 0 ? roundTrip : roundTrip.Remove(point, 1);
        var n = (point < 0 ? roundTrip.Length : point) + exponent;
        var leading = digits.Length - digits.TrimStart('0').Length;
        digits = digits.Trim('0');
        n -= leading;
        var k = digits.Length;

        string text;
        if (k <= n && n <= 21) text = digits + new string('0', n - k);
        else if (0 < n && n <= 21) text = $"{digits[..n]}.{digits[n..]}";
        else if (-6 < n && n <= 0) text = $"0.{new string('0', -n)}{digits}";
        else
        {
            var exp = n - 1;
            var mantissa = k == 1 ? digits : $"{digits[0]}.{digits[1..]}";
            text = $"{mantissa}e{(exp < 0 ? "-" : "+")}{Math.Abs(exp).ToString(CultureInfo.InvariantCulture)}";
        }
        return value < 0 ? "-" + text : text;
    }

    /// <summary>
    /// Espaço em branco do JavaScript (<c>\s</c> e <c>String.prototype.trim</c>): tab, quebras de linha, \v, \f, espaço, NBSP,
    /// os separadores Unicode (Zs, U+2028, U+2029) e o BOM U+FEFF. Diferente do <see cref="char.IsWhiteSpace(char)"/> do .NET,
    /// que inclui U+0085 e não inclui U+FEFF.
    /// </summary>
    public static bool IsJsWhitespace(char c) => c switch
    {
        '\t' or '\n' or '\v' or '\f' or '\r' or ' ' or '\u00a0' or '\u1680' or '\u2028' or '\u2029' or '\u202f' or '\u205f' or '\u3000'
            or '\ufeff' => true,
        >= '\u2000' and <= '\u200a' => true,
        _ => false,
    };

    /// <summary>
    /// <c>Number(texto)</c> do JavaScript: espaços nas pontas ignorados; vazio = 0; decimal com expoente; hexadecimal/octal/binário
    /// (<c>0x</c>/<c>0o</c>/<c>0b</c>); <c>Infinity</c>; o resto = <see cref="double.NaN"/>.
    /// </summary>
    public static double JsNumber(string? value)
    {
        if (value is null) return 0;
        var text = JsTrim(value);
        if (text.Length == 0) return 0;
        if (text is "Infinity" or "+Infinity") return double.PositiveInfinity;
        if (text == "-Infinity") return double.NegativeInfinity;
        if (text.Length > 2 && text[0] == '0' && char.ToLowerInvariant(text[1]) is 'x' or 'o' or 'b')
        {
            var radix = char.ToLowerInvariant(text[1]) switch { 'x' => 16, 'o' => 8, _ => 2 };
            double result = 0;
            foreach (var c in text[2..])
            {
                var digit = c switch
                {
                    >= '0' and <= '9' => c - '0',
                    >= 'a' and <= 'z' => c - 'a' + 10,
                    >= 'A' and <= 'Z' => c - 'A' + 10,
                    _ => 99,
                };
                if (digit >= radix) return double.NaN;
                result = result * radix + digit;
            }
            return result;
        }
        // StrDecimalLiteral: sinal opcional, dígitos com ponto opcional, expoente opcional (sem separadores nem "Infinity" parcial).
        var i = 0;
        if (text[i] is '+' or '-') i++;
        var digits = 0;
        while (i < text.Length && char.IsAsciiDigit(text[i])) { i++; digits++; }
        if (i < text.Length && text[i] == '.')
        {
            i++;
            while (i < text.Length && char.IsAsciiDigit(text[i])) { i++; digits++; }
        }
        if (digits == 0) return double.NaN;
        if (i < text.Length && text[i] is 'e' or 'E')
        {
            i++;
            if (i < text.Length && text[i] is '+' or '-') i++;
            var expDigits = 0;
            while (i < text.Length && char.IsAsciiDigit(text[i])) { i++; expDigits++; }
            if (expDigits == 0) return double.NaN;
        }
        return i == text.Length && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : double.NaN;
    }

    /// <summary>
    /// <c>parseFloat(texto)</c> do JavaScript: ignora espaços à esquerda e lê o maior prefixo que é um número decimal (sinal,
    /// dígitos com ponto, expoente só se tiver dígitos, ou <c>Infinity</c>): "12.5abc" → 12,5; "1,5" → 1; ".5" → 0,5; "5e" → 5; sem
    /// número = <see cref="double.NaN"/> (inclusive "0x10" → 0, como no JavaScript, que lê o "0").
    /// </summary>
    public static double ParseFloat(string? value)
    {
        if (value is null) return double.NaN;
        var start = 0;
        while (start < value.Length && IsJsWhitespace(value[start])) start++;
        var i = start;
        if (i < value.Length && value[i] is '+' or '-') i++;
        if (string.CompareOrdinal(value, i, "Infinity", 0, 8) == 0)
            return value[start] == '-' ? double.NegativeInfinity : double.PositiveInfinity;
        var digits = 0;
        while (i < value.Length && char.IsAsciiDigit(value[i])) { i++; digits++; }
        if (i < value.Length && value[i] == '.')
        {
            i++;
            while (i < value.Length && char.IsAsciiDigit(value[i])) { i++; digits++; }
        }
        if (digits == 0) return double.NaN;
        var end = i;
        if (i < value.Length && value[i] is 'e' or 'E')
        {
            var j = i + 1;
            if (j < value.Length && value[j] is '+' or '-') j++;
            var expDigits = 0;
            while (j < value.Length && char.IsAsciiDigit(value[j])) { j++; expDigits++; }
            if (expDigits > 0) end = j;
        }
        return double.Parse(value.AsSpan(start, end - start), NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// <c>n.toLocaleString('pt-BR', { minimumFractionDigits: d, maximumFractionDigits: d })</c> do JavaScript: milhar com ".",
    /// decimais com ",", arredondamento "metade para longe do zero" sobre a menor representação decimal do número (1.005 → "1,01",
    /// como o Intl), sinal também no zero negativo ("-0,00"), <c>Infinity</c> = "∞".
    /// </summary>
    public static string ToLocalePtBr(double value, int fractionDigits = 2)
    {
        if (double.IsNaN(value)) return "NaN";
        var negative = double.IsNegative(value);
        if (double.IsInfinity(value)) return negative ? "-∞" : "∞";

        // Menor representação que volta ao mesmo número: dígitos significativos e posição da vírgula.
        var roundTrip = Math.Abs(value).ToString("R", CultureInfo.InvariantCulture);
        var exponent = 0;
        var e = roundTrip.IndexOfAny(['E', 'e']);
        if (e >= 0)
        {
            exponent = int.Parse(roundTrip[(e + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            roundTrip = roundTrip[..e];
        }
        var point = roundTrip.IndexOf('.');
        var digits = point < 0 ? roundTrip : roundTrip.Remove(point, 1);
        var integerLength = (point < 0 ? roundTrip.Length : point) + exponent; // dígitos antes da vírgula (pode ser ≤ 0)

        // Alinha para ter exatamente integerLength dígitos inteiros e fractionDigits + 1 decimais (o último decide o arredondamento).
        if (integerLength <= 0)
        {
            digits = new string('0', 1 - integerLength) + digits;
            integerLength = 1;
        }
        var needed = integerLength + fractionDigits + 1;
        digits = digits.Length < needed ? digits.PadRight(needed, '0') : digits;
        var roundUp = digits[integerLength + fractionDigits] >= '5';
        var kept = digits[..(integerLength + fractionDigits)].ToCharArray();
        if (roundUp)
        {
            var k = kept.Length - 1;
            while (k >= 0)
            {
                if (kept[k] == '9') { kept[k] = '0'; k--; }
                else { kept[k]++; break; }
            }
            if (k < 0)
            {
                kept = ['1', .. kept];
                integerLength++;
            }
        }
        var integer = new string(kept, 0, integerLength).TrimStart('0');
        if (integer.Length == 0) integer = "0";
        var grouped = new StringBuilder();
        for (var i = 0; i < integer.Length; i++)
        {
            if (i > 0 && (integer.Length - i) % 3 == 0) grouped.Append('.');
            grouped.Append(integer[i]);
        }
        var fraction = new string(kept, integerLength, fractionDigits);
        return $"{(negative ? "-" : string.Empty)}{grouped}{(fractionDigits > 0 ? "," + fraction : string.Empty)}";
    }

    /// <summary><c>String.prototype.trim()</c> do JavaScript (ver <see cref="IsJsWhitespace"/>).</summary>
    public static string JsTrim(string value)
    {
        var start = 0;
        var end = value.Length;
        while (start < end && IsJsWhitespace(value[start])) start++;
        while (end > start && IsJsWhitespace(value[end - 1])) end--;
        return start == 0 && end == value.Length ? value : value[start..end];
    }

    /// <summary>Valor da propriedade de um corpo JSON (ausente = nulo), para <see cref="ToJsString"/>.</summary>
    public static JsonElement? Property(JsonElement? body, string name) =>
        body is { ValueKind: JsonValueKind.Object } json && json.TryGetProperty(name, out var value) ? value : null;

    /// <summary><c>encodeURIComponent</c> do JavaScript: mantém A-Z a-z 0-9 - _ . ! ~ * ' ( ) e codifica o resto em UTF-8 (<c>%XX</c>).</summary>
    public static string EncodeUriComponent(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var b in Encoding.UTF8.GetBytes(value))
        {
            var c = (char)b;
            if (b < 0x80 && (char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '!' or '~' or '*' or '\'' or '(' or ')'))
                builder.Append(c);
            else
                builder.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
        }
        return builder.ToString();
    }
}
