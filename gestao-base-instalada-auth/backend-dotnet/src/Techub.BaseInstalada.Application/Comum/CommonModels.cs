using System.Globalization;

namespace Techub.BaseInstalada.Application.Comum;

/// <summary>Resposta das inclusões: <c>{ id }</c>.</summary>
public sealed record CreatedDto(int Id);

/// <summary>
/// Datas das colunas DATE como os services do Node as tratam: o texto da tela vai direto para o banco
/// (<c>data_inicio: payload.data_inicio || null</c>) e a regra "fim ≥ início" compara os TEXTOS (<c>dataFim &lt; dataInicio</c>,
/// ordem de código do JavaScript); o valor do banco vira "AAAA-MM-DD" (<c>toDateStr</c>).
/// </summary>
public static class NodeDates
{
    /// <summary>Mensagem da regra de período (Projetos e Contratos), no campo <c>data_fim</c>.</summary>
    public const string FimAntesDoInicioMessage = "Data de fim deve ser maior ou igual à data de início.";

    /// <summary>validateDatas do Node: as duas preenchidas e <c>fim &lt; início</c> (comparação ordinal dos textos).</summary>
    public static bool FimAntesDoInicio(string? inicio, string? fim) =>
        !string.IsNullOrEmpty(inicio) && !string.IsNullOrEmpty(fim) && string.CompareOrdinal(fim, inicio) < 0;

    /// <summary>toDateStr do Node para o valor gravado: "AAAA-MM-DD" (data local, a mesma do <c>toISOString</c> da meia-noite −03:00).</summary>
    public static string? ToDateStr(DateTime? value) => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// Texto da tela → data gravada na coluna DATE (vazio = nula). Aceita "AAAA-MM-DD" (também "AAAA-M-D") com ou sem hora
    /// depois (a hora é descartada, como o MySQL faz ao gravar texto com hora numa coluna DATE). Texto que não é data é o erro
    /// de banco do Node (MySQL estrito): lança <see cref="FormatException"/>, que a Api responde com o 500 de fallback da rota.
    /// </summary>
    public static DateTime? ParseForStorage(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        var datePart = value.Trim();
        var cut = datePart.IndexOfAny(['T', 't', ' ']);
        if (cut > 0) datePart = datePart[..cut];
        if (DateTime.TryParseExact(datePart, ["yyyy-MM-dd", "yyyy-M-d"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return date;
        throw new FormatException($"Data inválida para coluna DATE: '{value}'.");
    }

    /// <summary>Texto de filtro "AAAA-MM-DD…" → data; inválido = nulo (filtro ignorado).</summary>
    public static DateTime? ParseFilter(string? value)
    {
        try
        {
            return ParseForStorage(value);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
