using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MySqlConnector;
using Techub.BaseInstalada.DataLoad.Schema;

namespace Techub.BaseInstalada.DataLoad.Conversion;

/// <summary>Gravidade de um achado: erro (bloqueia o <c>--execute</c>) ou aviso (o valor é gravado convertido, e o relatório conta).</summary>
public enum Severity
{
    Aviso,
    Erro,
}

/// <summary>Tipos de achado (os códigos vão para o relatório; nunca o valor, que pode ser dado pessoal).</summary>
public static class IssueKinds
{
    // Erros: o valor não cabe/não converte no destino.
    public const string NuloEmObrigatoria = "nulo_em_coluna_obrigatoria";
    public const string TextoMaiorQueColuna = "texto_maior_que_a_coluna";
    public const string InteiroForaDaFaixa = "inteiro_fora_da_faixa";
    public const string DecimalForaDaPrecisao = "decimal_fora_da_precisao";
    public const string DataInvalidaObrigatoria = "data_zero_ou_invalida_em_coluna_obrigatoria";
    public const string JsonInvalido = "json_invalido";
    public const string ValorForaDaLista = "valor_fora_da_lista_do_check";
    public const string TipoNaoConvertivel = "tipo_nao_convertivel";

    // Avisos: gravado com conversão.
    public const string DataInvalidaGravadaNula = "data_zero_ou_invalida_gravada_nula";
    public const string BooleanoForaDe01 = "booleano_diferente_de_0_ou_1_gravado_como_1";
    public const string FracaoDeSegundo = "fracao_de_segundo_arredondada";
    public const string HoraDescartada = "hora_descartada_em_coluna_date";
    public const string DecimalArredondado = "decimal_arredondado";
    public const string PossivelDuplicidade = "possivel_duplicidade_em_indice_unico";
}

/// <summary>Resultado da conversão de um valor: o valor do destino e, se houver, o achado.</summary>
public readonly record struct Converted(object? Value, string? Issue = null, Severity Severity = Severity.Aviso)
{
    public bool IsError => Issue is not null && Severity == Severity.Erro;
}

/// <summary>Regras da coluna tiradas dos CHECKs do destino: lista do <c>IN (...)</c> e o <c>ISJSON(...) = 1</c>.</summary>
public sealed partial record ColumnRules(IReadOnlyList<string>? AllowedValues = null, bool MustBeJson = false)
{
    public static readonly ColumnRules None = new();

    /// <summary>Regras por coluna a partir dos CHECKs da tabela (os outros CHECKs — datas, escopo — o banco confere na carga).</summary>
    public static IReadOnlyDictionary<string, ColumnRules> FromChecks(IEnumerable<CheckSchema> checks)
    {
        var rules = new Dictionary<string, ColumnRules>(StringComparer.OrdinalIgnoreCase);
        foreach (var check in checks)
        {
            if (InList().Match(check.Sql) is { Success: true } inList)
            {
                var values = InValue().Matches(inList.Groups["values"].Value).Select(m => m.Groups[1].Value.Replace("''", "'", StringComparison.Ordinal)).ToList();
                var column = inList.Groups["column"].Value;
                rules[column] = (rules.GetValueOrDefault(column) ?? None) with { AllowedValues = values };
            }
            else if (IsJson().Match(check.Sql) is { Success: true } json)
            {
                var column = json.Groups["column"].Value;
                rules[column] = (rules.GetValueOrDefault(column) ?? None) with { MustBeJson = true };
            }
        }
        return rules;
    }

    [GeneratedRegex(@"^\s*\[(?<column>[^\]]+)\]\s+IN\s*\((?<values>(\s*N'(?:[^']|'')*'\s*,?)+)\)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex InList();

    [GeneratedRegex(@"N'((?:[^']|'')*)'")]
    private static partial Regex InValue();

    [GeneratedRegex(@"^\s*ISJSON\(\s*\[(?<column>[^\]]+)\]\s*\)\s*=\s*1\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex IsJson();
}

/// <summary>
/// Conversão de um valor lido do MySQL (tipos do MySqlConnector, com <c>TreatTinyAsBoolean=false</c> e <c>AllowZeroDateTime=true</c>) para o tipo da
/// coluna do SQL Server: <c>tinyint(1)</c> → <c>bit</c> (0/1; outro valor = 1 com aviso), inteiros com conferência de faixa (<c>int unsigned</c> →
/// <c>int</c>), DECIMAL exato (escala do destino; não cabe = erro), datas zero/inválidas (coluna nula = NULL com aviso; obrigatória = erro), datas com a
/// precisão do <c>datetime2(n)</c>, enum/JSON/texto → <c>nvarchar</c> com o tamanho conferido em UTF-16 (o que o <c>nvarchar(n)</c> conta: emoji ocupa 2),
/// valores dos CHECKs <c>IN (...)</c> (sem caixa/acento, como a collation <c>_CI_AI</c>) e JSON válido onde há <c>ISJSON</c>. Os horários são copiados como
/// estão: a sessão da origem usa <c>time_zone = '-03:00'</c> (o horário de parede de São Paulo que o app grava — ADR-004).
/// </summary>
public static class ValueConverter
{
    public static Converted Convert(object? raw, ColumnSchema target, ColumnRules? rules = null)
    {
        rules ??= ColumnRules.None;
        if (raw is null or DBNull) return Null(target);
        var converted = target.Kind switch
        {
            TargetKind.Bit => ToBit(raw),
            TargetKind.Int => ToInteger(raw, int.MinValue, int.MaxValue, v => (int)v),
            TargetKind.BigInt => ToInteger(raw, long.MinValue, long.MaxValue, v => v),
            TargetKind.SmallInt => ToInteger(raw, short.MinValue, short.MaxValue, v => (short)v),
            TargetKind.Decimal => ToDecimal(raw, target.DecimalPrecision ?? (18, 0)),
            TargetKind.Date => ToDate(raw, target, dateOnly: true),
            TargetKind.DateTime2 => ToDate(raw, target, dateOnly: false),
            TargetKind.NVarChar => ToText(raw, target, rules),
            TargetKind.VarBinary => raw is byte[] bytes ? new Converted(bytes) : Error(IssueKinds.TipoNaoConvertivel),
            _ => new Converted(raw),
        };
        // Data zero em coluna obrigatória já veio como erro; valor nulo depois da conversão (data zero) em coluna nula = aviso.
        return converted;
    }

    private static Converted Null(ColumnSchema target) =>
        target.IsNullable ? new Converted(null) : Error(IssueKinds.NuloEmObrigatoria);

    private static Converted Error(string kind, object? value = null) => new(value, kind, Severity.Erro);

    private static Converted Warning(object? value, string kind) => new(value, kind, Severity.Aviso);

    private static Converted ToBit(object raw)
    {
        if (raw is bool b) return new Converted(b);
        if (raw is string s)
        {
            var text = s.Trim();
            if (text is "0" or "1") return new Converted(text == "1");
            return Error(IssueKinds.TipoNaoConvertivel);
        }
        if (TryInteger(raw, out var value, out _))
            return value switch
            {
                0 => new Converted(false),
                1 => new Converted(true),
                _ => Warning(true, IssueKinds.BooleanoForaDe01),
            };
        return Error(IssueKinds.TipoNaoConvertivel);
    }

    private static Converted ToInteger<T>(object raw, long min, long max, Func<long, T> cast)
    {
        if (raw is bool b) return new Converted(cast(b ? 1 : 0));
        if (!TryInteger(raw, out var value, out var overflow))
            return Error(overflow ? IssueKinds.InteiroForaDaFaixa : IssueKinds.TipoNaoConvertivel);
        return value < min || value > max ? Error(IssueKinds.InteiroForaDaFaixa) : new Converted(cast(value));
    }

    /// <summary>Inteiro de qualquer tipo numérico inteiro (inclusive <c>ulong</c> acima de <see cref="long.MaxValue"/> = estouro) ou DECIMAL sem fração.</summary>
    private static bool TryInteger(object raw, out long value, out bool overflow)
    {
        overflow = false;
        value = 0;
        switch (raw)
        {
            case sbyte v: value = v; return true;
            case byte v: value = v; return true;
            case short v: value = v; return true;
            case ushort v: value = v; return true;
            case int v: value = v; return true;
            case uint v: value = v; return true;
            case long v: value = v; return true;
            case ulong v:
                if (v > long.MaxValue) { overflow = true; return false; }
                value = (long)v;
                return true;
            case decimal d when d == decimal.Truncate(d):
                if (d < long.MinValue || d > long.MaxValue) { overflow = true; return false; }
                value = (long)d;
                return true;
            default:
                return false;
        }
    }

    private static Converted ToDecimal(object raw, (int Precision, int Scale) target)
    {
        decimal value;
        switch (raw)
        {
            case decimal d: value = d; break;
            case double or float:
                try
                {
                    value = System.Convert.ToDecimal(raw, CultureInfo.InvariantCulture);
                }
                catch (OverflowException)
                {
                    return Error(IssueKinds.DecimalForaDaPrecisao);
                }
                break;
            default:
                if (TryInteger(raw, out var integer, out var overflow)) { value = integer; break; }
                return Error(overflow ? IssueKinds.DecimalForaDaPrecisao : IssueKinds.TipoNaoConvertivel);
        }
        var rounded = Math.Round(value, target.Scale, MidpointRounding.AwayFromZero);
        var integerDigits = IntegerDigits(rounded);
        if (integerDigits > target.Precision - target.Scale) return Error(IssueKinds.DecimalForaDaPrecisao);
        return rounded == value ? new Converted(rounded) : Warning(rounded, IssueKinds.DecimalArredondado);
    }

    private static int IntegerDigits(decimal value)
    {
        var integer = decimal.Truncate(Math.Abs(value));
        return integer == 0 ? 0 : integer.ToString(CultureInfo.InvariantCulture).Length;
    }

    private static Converted ToDate(object raw, ColumnSchema target, bool dateOnly)
    {
        DateTime value;
        switch (raw)
        {
            case DateTime dt: value = dt; break;
            case DateOnly d: value = d.ToDateTime(TimeOnly.MinValue); break;
            case DateTimeOffset dto: value = dto.DateTime; break;
            case MySqlDateTime my:
                if (!my.IsValidDateTime) return InvalidDate(target);
                try
                {
                    value = my.GetDateTime();
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidCastException or MySqlConversionException)
                {
                    return InvalidDate(target);
                }
                break;
            case string s when s.StartsWith("0000-00-00", StringComparison.Ordinal):
                return InvalidDate(target);
            default:
                return Error(IssueKinds.TipoNaoConvertivel);
        }
        value = DateTime.SpecifyKind(value, DateTimeKind.Unspecified);
        if (dateOnly)
            return value.TimeOfDay == TimeSpan.Zero ? new Converted(value) : Warning(value.Date, IssueKinds.HoraDescartada);
        var rounded = RoundToPrecision(value, target.DateTimePrecision);
        return rounded == value ? new Converted(value) : Warning(rounded, IssueKinds.FracaoDeSegundo);
    }

    /// <summary>Arredonda como o <c>datetime2(n)</c> (meio para cima).</summary>
    public static DateTime RoundToPrecision(DateTime value, int precision)
    {
        if (precision >= 7) return value;
        var unit = (long)Math.Pow(10, 7 - precision);
        var remainder = value.Ticks % unit;
        if (remainder == 0) return value;
        var floor = value.Ticks - remainder;
        return new DateTime(remainder * 2 >= unit ? floor + unit : floor, value.Kind);
    }

    private static Converted InvalidDate(ColumnSchema target) =>
        target.IsNullable ? Warning(null, IssueKinds.DataInvalidaGravadaNula) : Error(IssueKinds.DataInvalidaObrigatoria);

    private static Converted ToText(object raw, ColumnSchema target, ColumnRules rules)
    {
        string text;
        switch (raw)
        {
            case string s: text = s; break;
            case char[] chars: text = new string(chars); break;
            case byte[]: return Error(IssueKinds.TipoNaoConvertivel);
            case bool b: text = b ? "1" : "0"; break;
            case IFormattable formattable: text = formattable.ToString(null, CultureInfo.InvariantCulture); break;
            default: text = raw.ToString() ?? string.Empty; break;
        }
        if (target.MaxLength is { } max and > 0 && text.Length > max) return Error(IssueKinds.TextoMaiorQueColuna);
        if (rules.AllowedValues is { } allowed && !allowed.Any(a => CollationKey.Equal(a, text))) return Error(IssueKinds.ValorForaDaLista);
        if (rules.MustBeJson && !IsValidJson(text)) return Error(IssueKinds.JsonInvalido);
        return new Converted(text);
    }

    /// <summary>JSON válido (o <c>ISJSON</c> do SQL Server: objeto ou lista; o MySQL também guarda escalares, que o ISJSON recusa).</summary>
    public static bool IsValidJson(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.ValueKind is JsonValueKind.Object or JsonValueKind.Array;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

/// <summary>
/// Aproximação da comparação da collation <c>Latin1_General_100_CI_AI</c> (sem caixa, sem acento, espaços à direita ignorados — o SQL Server completa
/// com espaços) para os avisos de duplicidade nos índices únicos e para os CHECKs. É uma aproximação: o resultado real só o SQL Server dá.
/// </summary>
public static class CollationKey
{
    public static string For(string value)
    {
        var trimmed = value.TrimEnd(' ');
        var decomposed = trimmed.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            switch (c)
            {
                case 'ß' or 'ẞ': sb.Append("SS"); break;
                case 'æ' or 'Æ': sb.Append("AE"); break;
                case 'œ' or 'Œ': sb.Append("OE"); break;
                default: sb.Append(char.ToUpperInvariant(c)); break;
            }
        }
        return sb.ToString();
    }

    public static bool Equal(string a, string b) => string.Equals(For(a), For(b), StringComparison.Ordinal);
}
