using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.Core.Application.Export;

/// <summary>Formato da célula exportada (o <c>kind</c> do ExportService do Node).</summary>
public enum ExportCellKind
{
    Text,
    Date,
    DateTime,
    Money,
    Integer,
}

/// <summary>
/// Coluna de uma exportação: título, valor de cada linha, formato e largura. Sem largura: entre 12 e 48 caracteres, pelo
/// tamanho do título + 4 (regra do Node).
/// </summary>
public sealed record ExportColumn<T>(string Header, Func<T, object?> Value, ExportCellKind Kind = ExportCellKind.Text, double? Width = null)
{
    public double ResolvedWidth => Width ?? Math.Max(12, Math.Min(48, Header.Length + 4));
}

/// <summary>Arquivo gerado (nome, tipo e conteúdo), devolvido pela Api como download.</summary>
public sealed record ExportFile(string FileName, string ContentType, byte[] Content);

/// <summary>
/// Escrita da planilha (porta; a implementação com ClosedXML fica no Techub.Core.Api): cabeçalho na linha 1 em negrito com
/// fundo cinza-claro e congelado, filtro automático, larguras e formatos pt-BR por coluna (<see cref="ExportCells"/>).
/// </summary>
public interface ISpreadsheetWriter
{
    byte[] Write<T>(string sheetName, IReadOnlyList<ExportColumn<T>> columns, IEnumerable<T> rows);
}

/// <summary>Criador gravado nas propriedades da planilha (ex.: o nome da aplicação).</summary>
public sealed class SpreadsheetWriterOptions
{
    public string Creator { get; set; } = "Techub";
}

/// <summary>
/// Exportação de listagens para .xlsx com os MESMOS filtros da tela (ExportService/ExportController do Node): lê a
/// listagem paginada do próprio caso de uso, página a página (mesmos filtros, escopo de BU e permissões), até
/// <see cref="MaxRows"/> linhas. Acima do limite recusa (400 <c>EXPORT_TOO_LARGE</c>) para a pessoa refinar os filtros,
/// sem arquivo parcial. Nome do arquivo: <c>&lt;base&gt;-AAAA-MM-DD.xlsx</c> (data local).
/// </summary>
public sealed class SpreadsheetExporter(ISpreadsheetWriter writer, IClock clock)
{
    public const int MaxRows = 10_000;
    public const int PageSize = 100;
    public const string TooLargeCode = "EXPORT_TOO_LARGE";
    public const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static readonly NumberFormatInfo PtBrNumbers = new() { NumberGroupSeparator = ".", NumberGroupSizes = [3], NumberDecimalSeparator = "," };

    /// <summary>Coleta todas as páginas, monta a planilha e devolve o arquivo (ou o erro do limite).</summary>
    public async Task<Result<ExportFile>> ExportAsync<T>(string fileBaseName, string sheetName, IReadOnlyList<ExportColumn<T>> columns,
        Func<int, int, CancellationToken, Task<PagedResult<T>>> fetchPage, CancellationToken cancellationToken = default)
    {
        var rows = await CollectAllAsync(fetchPage, MaxRows, cancellationToken);
        if (rows.IsFailure) return rows.Error;
        return new ExportFile(FileName(fileBaseName, clock.Now), XlsxContentType, writer.Write(sheetName, columns, rows.Value));
    }

    /// <summary>
    /// Lê todas as páginas de uma listagem (<c>collectAll</c> do Node): a primeira dá o total; acima de
    /// <paramref name="max"/>, erro; depois segue até juntar o total ou vir uma página vazia.
    /// </summary>
    public static async Task<Result<IReadOnlyList<T>>> CollectAllAsync<T>(Func<int, int, CancellationToken, Task<PagedResult<T>>> fetchPage,
        int max = MaxRows, CancellationToken cancellationToken = default)
    {
        var first = await fetchPage(1, PageSize, cancellationToken);
        var total = first.Total;
        if (total > max) return TooLarge(total, max);

        var rows = new List<T>(first.Data);
        for (var page = 2; rows.Count < total; page++)
        {
            var next = await fetchPage(page, PageSize, cancellationToken);
            if (next.Data.Count == 0) break;
            rows.AddRange(next.Data);
        }
        return rows;
    }

    /// <summary>400 EXPORT_TOO_LARGE com os números no formato pt-BR (<c>toLocaleString('pt-BR')</c>: 12.345).</summary>
    public static Error TooLarge(int total, int max) => new(ErrorType.Validation,
        $"A exportação tem {total.ToString("#,0", PtBrNumbers)} linhas; o limite é {max.ToString("#,0", PtBrNumbers)}. Refine os filtros e exporte de novo.",
        TooLargeCode);

    /// <summary>"clientes-2026-11-26.xlsx" (exportFileName do Node, com a data local da aplicação).</summary>
    public static string FileName(string baseName, DateTime localNow) =>
        $"{baseName}-{localNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.xlsx";
}

/// <summary>
/// Valor de cada célula pelo formato da coluna (<c>toCell</c> do ExportService do Node) e os formatos de número pt-BR.
/// O resultado é sempre nulo (célula vazia), <see cref="string"/>, <see cref="double"/> ou <see cref="System.DateTime"/>.
/// </summary>
public static partial class ExportCells
{
    /// <summary>Formato de número da coluna (<c>NUM_FMT</c> do Node); texto não tem.</summary>
    public static string? NumberFormat(ExportCellKind kind) => kind switch
    {
        ExportCellKind.Date => "dd/mm/yyyy",
        ExportCellKind.DateTime => "dd/mm/yyyy hh:mm",
        ExportCellKind.Money => "\"R$\" #,##0.00",
        ExportCellKind.Integer => "0",
        _ => null,
    };

    private static readonly JsonSerializerOptions JsonOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// Nulo ou "" → vazia. Datas: <see cref="System.DateTime"/> no horário local da aplicação (como gravado no banco); texto
    /// "AAAA-MM-DD..." numa coluna de data vira a data; texto com fuso é convertido para o horário local
    /// (<paramref name="utcOffset"/>); texto inválido fica como texto. Números: o valor numérico, ou o texto se não for
    /// número. Texto: como veio (booleanos "true"/"false", números no formato invariável, objetos em JSON).
    /// </summary>
    public static object? Normalize(object? value, ExportCellKind kind, TimeSpan utcOffset)
    {
        if (value is null || value is string { Length: 0 }) return null;
        switch (kind)
        {
            case ExportCellKind.Date or ExportCellKind.DateTime:
                return ToDate(value, kind, utcOffset);
            case ExportCellKind.Money or ExportCellKind.Integer:
                return ToNumber(value) is { } number ? number : Text(value);
            default:
                return Text(value);
        }
    }

    private static object ToDate(object value, ExportCellKind kind, TimeSpan utcOffset)
    {
        switch (value)
        {
            case DateTime dateTime:
                return kind == ExportCellKind.Date ? dateTime.Date : dateTime;
            case DateOnly date:
                return date.ToDateTime(TimeOnly.MinValue);
            case DateTimeOffset offset:
                var local = DateTime.SpecifyKind(offset.UtcDateTime + utcOffset, DateTimeKind.Unspecified);
                return kind == ExportCellKind.Date ? local.Date : local;
        }

        var text = Text(value);
        var match = DatePrefix().Match(text);
        if (kind == ExportCellKind.Date && match.Success
            && DateTime.TryParseExact(match.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            return day;
        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) && HasOffset(text))
            return DateTime.SpecifyKind(parsed.UtcDateTime + utcOffset, DateTimeKind.Unspecified);
        if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var plain))
            return DateTime.SpecifyKind(plain, DateTimeKind.Unspecified);
        return text;
    }

    private static double? ToNumber(object value) => value switch
    {
        double d => double.IsFinite(d) ? d : null,
        float f => float.IsFinite(f) ? f : null,
        decimal m => (double)m,
        int or long or short or byte or uint or ulong or ushort or sbyte => Convert.ToDouble(value, CultureInfo.InvariantCulture),
        bool b => b ? 1 : 0,
        string s when double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) && double.IsFinite(parsed) => parsed,
        _ => null,
    };

    private static string Text(object value) => value switch
    {
        string s => s,
        bool b => b ? "true" : "false",
        DateTime d => d.ToString("yyyy-MM-dd'T'HH:mm:ss.fff", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => JsonSerializer.Serialize(value, value.GetType(), JsonOptions),
    };

    private static bool HasOffset(string text)
    {
        var t = text.IndexOf('T');
        if (t < 0) t = text.IndexOf(' ');
        if (t < 0) return false;
        var time = text[(t + 1)..];
        return time.EndsWith('Z') || time.EndsWith('z') || time.Contains('+') || time.Contains('-');
    }

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}")]
    private static partial Regex DatePrefix();
}
