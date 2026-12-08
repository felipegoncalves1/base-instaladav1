using System.Text;
using ClosedXML.Excel;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Export;

namespace Techub.Core.Api.Export;

/// <summary>
/// Planilha .xlsx com ClosedXML (MIT, mesma versão do techub-oe), no mesmo leiaute do <c>buildWorkbook</c> (exceljs) do
/// Node: uma aba (nome com até 31 caracteres), cabeçalho na linha 1 em negrito com fundo <c>#E2E8F0</c> e congelado,
/// larguras por coluna, formatos pt-BR (data, data e hora, R$, inteiro) e filtro automático. Datas vão no horário local
/// da aplicação (o exceljs gravava o instante em UTC: as horas saíam 3 h adiantadas).
/// </summary>
public sealed class ClosedXmlSpreadsheetWriter(SpreadsheetWriterOptions options, IClock clock) : ISpreadsheetWriter
{
    /// <summary>Limite de caracteres de uma célula do Excel.</summary>
    public const int MaxCellText = 32_767;

    public static readonly XLColor HeaderFill = XLColor.FromArgb(0xE2, 0xE8, 0xF0);

    public byte[] Write<T>(string sheetName, IReadOnlyList<ExportColumn<T>> columns, IEnumerable<T> rows)
    {
        using var workbook = new XLWorkbook();
        workbook.Properties.Author = options.Creator;
        workbook.Properties.Created = clock.Now;
        var sheet = workbook.Worksheets.Add(sheetName.Length > 31 ? sheetName[..31] : sheetName);

        for (var c = 0; c < columns.Count; c++)
        {
            sheet.Cell(1, c + 1).Value = columns[c].Header;
            sheet.Column(c + 1).Width = columns[c].ResolvedWidth;
        }

        var row = 1;
        foreach (var item in rows)
        {
            row++;
            for (var c = 0; c < columns.Count; c++)
            {
                var value = ExportCells.Normalize(columns[c].Value(item), columns[c].Kind, clock.UtcOffset);
                if (value is not null) sheet.Cell(row, c + 1).Value = ToCellValue(value);
            }
        }

        for (var c = 0; c < columns.Count; c++)
            if (ExportCells.NumberFormat(columns[c].Kind) is { } format)
                sheet.Column(c + 1).Style.NumberFormat.Format = format;

        var header = sheet.Row(1).Style;
        header.Font.Bold = true;
        header.Fill.BackgroundColor = HeaderFill;
        if (columns.Count > 0) sheet.Range(1, 1, row, columns.Count).SetAutoFilter();
        sheet.SheetView.FreezeRows(1);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static XLCellValue ToCellValue(object value) => value switch
    {
        double number => number,
        DateTime date => date,
        string text => text.Length > MaxCellText ? text[..MaxCellText] : text,
        _ => value.ToString() ?? string.Empty,
    };
}

/// <summary>
/// Cabeçalho <c>Content-Disposition</c> de download no formato do Node:
/// <c>attachment; filename="nome"; filename*=UTF-8''nome-codificado</c> (<c>encodeURIComponent</c>).
/// </summary>
public static class ContentDispositionHeader
{
    public static string Attachment(string fileName) =>
        $"attachment; filename=\"{AsciiFileName(fileName)}\"; filename*=UTF-8''{EncodeUriComponent(fileName)}";

    /// <summary><c>encodeURIComponent</c> do JavaScript: mantém A-Z a-z 0-9 - _ . ! ~ * ' ( ) e codifica o resto em UTF-8.</summary>
    public static string EncodeUriComponent(string value) => Techub.Core.Application.Json.NodeCompat.EncodeUriComponent(value);

    /// <summary>Nome simples só com ASCII imprimível e sem aspas (cabeçalhos HTTP não aceitam outros caracteres).</summary>
    private static string AsciiFileName(string fileName) =>
        new(fileName.Select(c => c is >= ' ' and <= '~' and not '"' and not '\\' ? c : '_').ToArray());
}
