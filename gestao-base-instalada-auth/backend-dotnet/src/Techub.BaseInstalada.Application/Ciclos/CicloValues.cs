using System.Globalization;
using System.Text.Json;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Ciclos;

/// <summary>Id vindo do corpo (JSON) ou do ciclo: a verdade do JavaScript (<c>if (x)</c>) e o número (<c>where id = x</c>).</summary>
public readonly record struct IdArg(bool Truthy, int? Id)
{
    public static IdArg None => default;

    public static IdArg From(JsonElement? value) => new(NodeCompat.IsTruthy(value), NodeCompat.ToNumber(value));

    public static IdArg From(int? value) => new(value is not null and not 0, value);
}

/// <summary>Conversões dos valores do corpo com a semântica do Node/MySQL.</summary>
public static class CicloValues
{
    /// <summary><c>toBool</c> do Node: "SIM"/true/1 = verdadeiro; "NAO"/false/0 = falso; o resto, <c>Boolean(valor)</c>.</summary>
    public static bool ToBool(JsonElement? value) =>
        value is not { ValueKind: JsonValueKind.String } s || s.GetString() != "NAO" ? NodeCompat.IsTruthy(value) : false;

    /// <summary>
    /// O valor JSON como o objeto que o Node grava na trilha e no evento (número, texto, booleano ou null), para as chaves e
    /// os valores saírem como o <c>JSON.stringify</c> do Node.
    /// </summary>
    public static object? Raw(JsonElement? value) => value switch
    {
        null => null,
        { ValueKind: JsonValueKind.Number } n when n.TryGetInt32(out var i) => i,
        { ValueKind: JsonValueKind.Number } n when n.TryGetInt64(out var l) => l,
        { ValueKind: JsonValueKind.Number } n => n.GetDouble(),
        { ValueKind: JsonValueKind.String } s => s.GetString(),
        { ValueKind: JsonValueKind.True } => true,
        { ValueKind: JsonValueKind.False } => false,
        { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => null,
        { } other => other.Clone(),
    };

    /// <summary>Id para a coluna INT (nulo/0 = nulo; texto numérico como o MySQL converte; outro valor = erro de banco).</summary>
    public static int? ToIntColumn(object? raw) => raw switch
    {
        null => null,
        int i => i is 0 ? null : i,
        long or double => Convert.ToInt32(Math.Round(Convert.ToDouble(raw, CultureInfo.InvariantCulture), MidpointRounding.AwayFromZero)),
        string s when string.IsNullOrWhiteSpace(s) => throw new FormatException("Valor vazio para coluna INT."),
        string s when double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) =>
            Convert.ToInt32(Math.Round(d, MidpointRounding.AwayFromZero)),
        bool b => b ? 1 : 0,
        _ => throw new FormatException($"Valor inválido para coluna INT: {raw}."),
    };

    /// <summary>Valor para a coluna DECIMAL(14,2) (nulo = nulo; texto numérico como o MySQL converte; outro valor = erro de banco).</summary>
    public static decimal? ToDecimalColumn(object? raw) => raw switch
    {
        null => null,
        int i => i,
        long l => l,
        double d => Math.Round((decimal)d, 2, MidpointRounding.AwayFromZero),
        string s when decimal.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var m) => Math.Round(m, 2, MidpointRounding.AwayFromZero),
        bool b => b ? 1 : 0,
        _ => throw new FormatException($"Valor inválido para coluna DECIMAL: {raw}."),
    };

    /// <summary>Texto da data (coluna DATE) como o Node manda ao banco (<c>NodeDates.ParseForStorage</c>).</summary>
    public static DateTime? ToDateColumn(object? raw) => raw switch
    {
        null => null,
        string s => Comum.NodeDates.ParseForStorage(s),
        _ => throw new FormatException($"Valor inválido para coluna DATE: {raw}."),
    };

    /// <summary>Quantidade de dígitos (o <c>replace(/\D/g, '')</c> da chave de acesso).</summary>
    public static int Digits(string value) => value.Count(char.IsAsciiDigit);
}
