using System.Globalization;

namespace Techub.BaseInstalada.DataLoad.Planning;

/// <summary>
/// Próximo número da SEQUENCE <c>dbo.seq_base_instalada_ciclo_codigo</c> depois da carga — a lógica de <c>docs/carga-ciclo-codigo.sql</c> (ADR-019):
/// maior sufixo (o número depois do último "-", com o <c>TRY_CAST(... AS bigint)</c> do SQL Server) entre os códigos <c>LIKE N'BI-%-%'</c> (sem caixa,
/// como a collation <c>_CI_AI</c>; os temporários <c>INT-TMP-&lt;uuid&gt;</c> ficam de fora) + 1; sem nenhum, 1. <see cref="NextValue"/> calcula sobre os
/// códigos lidos da origem; <see cref="AdjustSql"/> faz o mesmo no destino e reinicia a SEQUENCE — os dois são conferidos no relatório.
/// </summary>
public static class CicloCodigoSequencePlan
{
    public const string SequenceName = "[dbo].[seq_base_instalada_ciclo_codigo]";
    public const string CicloTable = "base_instalada_ciclos";
    public const string CodigoColumn = "ciclo_codigo";

    /// <summary>
    /// O mesmo cálculo do <c>docs/carga-ciclo-codigo.sql</c> (passo 4), seguido do <c>ALTER SEQUENCE ... RESTART WITH</c> e da conferência
    /// (<c>current_value</c> fica no número reiniciado até o primeiro <c>NEXT VALUE FOR</c>). Devolve <c>proximo</c> e <c>current_value</c>.
    /// </summary>
    public const string AdjustSql = """
        SET NOCOUNT ON;
        IF OBJECT_ID(N'[dbo].[seq_base_instalada_ciclo_codigo]', N'SO') IS NULL
            THROW 50002, N'SEQUENCE dbo.seq_base_instalada_ciclo_codigo ausente: aplique a migration AddCicloCodigoSequence.', 1;
        DECLARE @proximo bigint = (
            SELECT ISNULL(MAX(TRY_CAST(CASE WHEN CHARINDEX(N'-', [ciclo_codigo]) > 0
                                            THEN RIGHT([ciclo_codigo], CHARINDEX(N'-', REVERSE([ciclo_codigo])) - 1) END AS bigint)), 0) + 1
            FROM [dbo].[base_instalada_ciclos]
            WHERE [ciclo_codigo] LIKE N'BI-%-%');
        DECLARE @sql nvarchar(200) = N'ALTER SEQUENCE [dbo].[seq_base_instalada_ciclo_codigo] RESTART WITH ' + CAST(@proximo AS nvarchar(20)) + N';';
        EXEC sp_executesql @sql;
        SELECT @proximo AS proximo, CAST(current_value AS bigint) AS current_value
        FROM sys.sequences
        WHERE object_id = OBJECT_ID(N'[dbo].[seq_base_instalada_ciclo_codigo]');
        """;

    public static long NextValue(IEnumerable<string?> codes)
    {
        long? max = null;
        foreach (var code in codes)
        {
            if (code is null || !IsBiCode(code)) continue;
            var suffix = code[(code.LastIndexOf('-') + 1)..];
            if (TryCastBigint(suffix) is { } number) max = max is null ? number : Math.Max(max.Value, number);
        }
        return (max ?? 0) + 1;
    }

    /// <summary><c>LIKE N'BI-%-%'</c> sem caixa: começa com "BI-" e tem outro "-" depois.</summary>
    public static bool IsBiCode(string code) =>
        code.StartsWith("BI-", StringComparison.OrdinalIgnoreCase) && code.IndexOf('-', 3) >= 0;

    /// <summary>
    /// <c>TRY_CAST(texto AS bigint)</c>: espaços nas pontas ignorados; vazio = 0; sinal opcional; só dígitos ASCII; fora da faixa ou outro caractere = nulo.
    /// </summary>
    public static long? TryCastBigint(string text)
    {
        var trimmed = text.Trim(' ');
        if (trimmed.Length == 0) return 0;
        var digits = trimmed[0] is '+' or '-' ? trimmed[1..] : trimmed;
        if (digits.Length == 0 || !digits.All(char.IsAsciiDigit)) return null;
        return long.TryParse(trimmed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ? value : null;
    }
}
