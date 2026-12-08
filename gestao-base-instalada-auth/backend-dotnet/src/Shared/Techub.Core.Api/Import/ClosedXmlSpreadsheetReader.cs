using System.Globalization;
using ClosedXML.Excel;
using Techub.Core.Application.Import;
using Techub.Core.Application.Json;

namespace Techub.Core.Api.Import;

/// <summary>
/// Leitura de .xlsx com ClosedXML (no lugar do <c>wb.xlsx.load</c> do exceljs): 1ª aba, linhas com conteúdo, texto de cada
/// célula como o <c>cellText</c> do Node. Fórmulas pelo resultado gravado no arquivo (sem recalcular, como o exceljs).
/// </summary>
public sealed class ClosedXmlSpreadsheetReader : ISpreadsheetReader
{
    public SpreadsheetTable? ReadFirstSheet(byte[] content)
    {
        try
        {
            using var workbook = new XLWorkbook(new MemoryStream(content, writable: false));
            var sheet = workbook.Worksheets.FirstOrDefault();
            if (sheet is null) return null;

            var rows = new List<SpreadsheetRow>();
            foreach (var row in sheet.RowsUsed(XLCellsUsedOptions.Contents))
            {
                var used = row.CellsUsed(XLCellsUsedOptions.Contents).ToList();
                if (used.Count == 0) continue;
                var cells = new string[used.Max(c => c.Address.ColumnNumber)];
                Array.Fill(cells, string.Empty);
                foreach (var cell in used) cells[cell.Address.ColumnNumber - 1] = CellText(cell.HasFormula ? cell.CachedValue : cell.Value);
                rows.Add(new SpreadsheetRow(row.RowNumber(), cells));
            }
            return new SpreadsheetTable(rows);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new SpreadsheetReadException("Arquivo .xlsx ilegível.", ex);
        }
    }

    /// <summary>
    /// <c>cellText</c> do Node sobre o valor do exceljs: vazio = ""; texto aparado; número como o <c>String(n)</c> do
    /// JavaScript; data/hora = "AAAA-MM-DD" (o <c>toISOString().slice(0, 10)</c>); booleano "true"/"false"; erro (#N/A…) =
    /// "[object Object]" (o <c>String({ error })</c> do Node).
    /// </summary>
    public static string CellText(XLCellValue value) => value.Type switch
    {
        XLDataType.Blank => string.Empty,
        XLDataType.Boolean => value.GetBoolean() ? "true" : "false",
        XLDataType.Number => NodeCompat.NumberToString(value.GetNumber()),
        XLDataType.Text => value.GetText().Trim(),
        XLDataType.DateTime => value.GetDateTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        XLDataType.TimeSpan => DateTime.FromOADate(value.GetTimeSpan().TotalDays).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        XLDataType.Error => "[object Object]",
        _ => value.ToString().Trim(),
    };
}
