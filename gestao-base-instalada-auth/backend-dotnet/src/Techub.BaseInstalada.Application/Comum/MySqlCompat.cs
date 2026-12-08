using System.Globalization;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Comum;

/// <summary>
/// Conversões que o MySQL do Node faz sozinho e que o .NET precisa reproduzir para responder igual (colunas ENUM com collation
/// <c>utf8mb4_0900_ai_ci</c> e texto comparado com coluna numérica).
/// </summary>
public static class MySqlCompat
{
    /// <summary>
    /// Valor gravado numa coluna ENUM com collation <c>_ai_ci</c> (sem caixa nem acento, NO PAD): o membro da lista igual ao texto
    /// ("ativo" → "ATIVO"); nenhum = o erro do banco (modo estrito), aqui nulo. O SQL Server guardaria o texto como veio — o
    /// <c>CHECK ... IN</c> também ignora a caixa —, então o service grava sempre o membro.
    /// </summary>
    public static string? EnumMember(string value, IReadOnlyList<string> members) =>
        members.FirstOrDefault(m => string.Compare(m, value, CultureInfo.InvariantCulture,
            CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0);

    /// <summary>
    /// Texto comparado com uma coluna numérica (<c>WHERE coluna = 'texto'</c>): o MySQL converte o texto em número pelo prefixo
    /// numérico ("5abc" → 5, " 7" → 7, "1e1" → 10, "abc" → 0).
    /// </summary>
    public static double ToNumber(string value)
    {
        var number = NodeCompat.ParseFloat(value);
        return double.IsNaN(number) || double.IsInfinity(number) ? 0 : number;
    }

    /// <summary>A coluna inteira casa com o texto comparado (<see cref="ToNumber"/>)? Devolve o inteiro, ou nulo (nunca casa).</summary>
    public static long? ToIntegerKey(string value)
    {
        var number = ToNumber(value);
        return Math.Floor(number) == number && number is >= long.MinValue and <= long.MaxValue ? (long)number : null;
    }
}
