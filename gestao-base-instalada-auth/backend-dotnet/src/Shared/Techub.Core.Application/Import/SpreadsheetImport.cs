using System.Text;

namespace Techub.Core.Application.Import;

/// <summary>Uma linha lida da planilha: número da linha (1 = cabeçalho) e o texto aparado de cada célula (índice 0 = coluna 1).</summary>
public sealed record SpreadsheetRow(int Number, IReadOnlyList<string> Cells)
{
    /// <summary>Texto da coluna (1-based); coluna além da última preenchida = "".</summary>
    public string Cell(int column) => column >= 1 && column <= Cells.Count ? Cells[column - 1] : string.Empty;
}

/// <summary>Conteúdo da 1ª aba (ou do CSV): as linhas na ordem, com o número de cada uma.</summary>
public sealed record SpreadsheetTable(IReadOnlyList<SpreadsheetRow> Rows);

/// <summary>Arquivo que não é uma planilha legível (o <c>catch</c> do <c>readSheet</c> do Node).</summary>
public sealed class SpreadsheetReadException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>
/// Leitura de .xlsx (porta; a implementação com ClosedXML fica no Techub.Core.Api). Lê a 1ª aba; cada célula vira o texto
/// que o exceljs entregava ao <c>cellText</c> do Node: texto aparado; número no formato do JavaScript (<c>String(n)</c>);
/// data como "AAAA-MM-DD"; booleano "true"/"false"; fórmula pelo resultado gravado.
/// </summary>
public interface ISpreadsheetReader
{
    /// <summary>A 1ª aba, ou nulo se a pasta não tiver nenhuma. Arquivo ilegível: <see cref="SpreadsheetReadException"/>.</summary>
    SpreadsheetTable? ReadFirstSheet(byte[] content);
}

/// <summary>
/// CSV como o Node lê (exceljs + fast-csv): UTF-8 sem o BOM; separador ";" se a 1ª linha tiver mais ";" do que ",", senão
/// ","; aspas duplas com <c>""</c> de escape; quebras <c>\r\n</c>, <c>\n</c> ou <c>\r</c>; linha vazia conta no número das
/// linhas; aspas sem fechamento, ou texto depois da aspa de fechamento, = arquivo ilegível. Diferença intencional: o exceljs
/// convertia texto com cara de número ou data (zeros à esquerda se perdiam: "000123" → "123"; espaços → "0"); aqui a célula
/// fica com o texto digitado (ADR-012).
/// </summary>
public static class CsvSheetReader
{
    public static SpreadsheetTable Read(byte[] content)
    {
        var text = Encoding.UTF8.GetString(content);
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];
        var delimiter = DetectDelimiter(text);
        var rows = Parse(text, delimiter);
        return new SpreadsheetTable(rows.Select((cells, index) => new SpreadsheetRow(index + 1, cells.Select(c => c.Trim()).ToList())).ToList());
    }

    /// <summary>Contagem de ";" × "," na 1ª linha (<c>text.split(/\r?\n/)[0]</c>).</summary>
    public static char DetectDelimiter(string text)
    {
        var end = text.IndexOf('\n');
        var firstLine = end < 0 ? text : text[..end];
        if (firstLine.EndsWith('\r')) firstLine = firstLine[..^1];
        return firstLine.Count(c => c == ';') > firstLine.Count(c => c == ',') ? ';' : ',';
    }

    private static List<List<string>> Parse(string text, char delimiter)
    {
        var rows = new List<List<string>>();
        var i = 0;
        while (i < text.Length)
        {
            var row = new List<string>();
            if (IsRowEnd(text, i))
            {
                i = SkipRowEnd(text, i); // linha vazia: uma linha sem células
                rows.Add(row);
                continue;
            }
            while (true)
            {
                var (value, next) = ReadField(text, i, delimiter);
                row.Add(value);
                i = next;
                if (i < text.Length && text[i] == delimiter)
                {
                    i++;
                    if (i >= text.Length) { row.Add(string.Empty); break; }
                    continue;
                }
                if (i < text.Length) i = SkipRowEnd(text, i);
                break;
            }
            rows.Add(row);
        }
        return rows;
    }

    private static (string Value, int Next) ReadField(string text, int start, char delimiter)
    {
        // Espaços antes de uma aspa são ignorados e o campo é tratado como entre aspas (fast-csv).
        var look = start;
        while (look < text.Length && text[look] is ' ' or '\t') look++;
        if (look < text.Length && text[look] == '"')
        {
            var builder = new StringBuilder();
            var i = look + 1;
            while (true)
            {
                if (i >= text.Length) throw new SpreadsheetReadException("CSV: aspas sem fechamento.");
                if (text[i] == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        builder.Append('"');
                        i += 2;
                        continue;
                    }
                    i++;
                    break;
                }
                builder.Append(text[i++]);
            }
            while (i < text.Length && text[i] is ' ' or '\t') i++;
            if (i < text.Length && text[i] != delimiter && !IsRowEnd(text, i))
                throw new SpreadsheetReadException("CSV: texto depois da aspa de fechamento.");
            return (builder.ToString(), i);
        }

        var end = start;
        while (end < text.Length && text[end] != delimiter && !IsRowEnd(text, end)) end++;
        return (text[start..end], end);
    }

    private static bool IsRowEnd(string text, int i) => text[i] is '\r' or '\n';

    private static int SkipRowEnd(string text, int i) => text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? i + 2 : i + 1;
}
