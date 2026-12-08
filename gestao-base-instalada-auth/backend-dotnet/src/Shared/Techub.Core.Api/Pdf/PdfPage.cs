using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Techub.Core.Api.Pdf;

/// <summary>Alinhamento do texto dentro da largura informada.</summary>
public enum PdfTextAlign
{
    Left,
    Center,
    Right,
}

/// <summary>
/// Gerador mínimo de PDF de UMA página, sem dependência externa (ADR-021): retângulos preenchidos e contornados, linhas e texto nas
/// fontes padrão Helvetica/Helvetica-Bold (WinAnsi, sem embutir fonte), com quebra de linha por palavras e alinhamento. As
/// coordenadas são as do pdfkit do Node: origem no canto superior esquerdo, em pontos (A4 = 595,28 × 841,89), e o <c>y</c> do texto
/// é o topo da linha (a linha de base fica uma ascendente abaixo). Conteúdo comprimido (FlateDecode), como o pdfkit.
/// </summary>
public sealed class PdfPage(double width = PdfPage.A4Width, double height = PdfPage.A4Height)
{
    public const double A4Width = 595.28;
    public const double A4Height = 841.89;

    private readonly StringBuilder _content = new();
    private readonly HashSet<PdfFont> _fonts = [];

    public double Width { get; } = width;

    public double Height { get; } = height;

    /// <summary>Retângulo preenchido (<c>rect().fillColor().fill()</c>).</summary>
    public void FillRect(double x, double y, double w, double h, string color) =>
        Op($"{Rgb(color)} rg {N(x)} {N(Height - y - h)} {N(w)} {N(h)} re f");

    /// <summary>Contorno do retângulo (<c>rect().strokeColor().lineWidth().stroke()</c>).</summary>
    public void StrokeRect(double x, double y, double w, double h, string color, double lineWidth) =>
        Op($"{Rgb(color)} RG {N(lineWidth)} w {N(x)} {N(Height - y - h)} {N(w)} {N(h)} re S");

    /// <summary>Linha (<c>moveTo().lineTo().strokeColor().lineWidth().stroke()</c>).</summary>
    public void Line(double x1, double y1, double x2, double y2, string color, double lineWidth) =>
        Op($"{Rgb(color)} RG {N(lineWidth)} w {N(x1)} {N(Height - y1)} m {N(x2)} {N(Height - y2)} l S");

    /// <summary>
    /// Texto a partir de (<paramref name="x"/>, <paramref name="y"/> = topo da primeira linha), quebrado por palavras na largura
    /// <paramref name="width"/> (nula = até a borda direita da página, como o pdfkit sem margem) e alinhado nela. Palavra maior que a
    /// linha é quebrada por caractere; "\n" força a quebra. Cada linha desce a altura de linha da fonte.
    /// </summary>
    public void Text(string? text, double x, double y, PdfFont font, double size, string color, double? width = null,
        PdfTextAlign align = PdfTextAlign.Left)
    {
        if (string.IsNullOrEmpty(text)) return;
        var lineWidth = Math.Max(width ?? Width - x, 0);
        var lineHeight = StandardFonts.LineHeight(font) * size / 1000;
        var top = y;
        foreach (var (line, textWidth) in Wrap(text, font, size, lineWidth))
        {
            var lineX = align switch
            {
                PdfTextAlign.Center => x + lineWidth / 2 - textWidth / 2,
                PdfTextAlign.Right => x + lineWidth - StandardFonts.Measure(line.TrimEnd(), font, size),
                _ => x,
            };
            if (top > Height) break; // abaixo da página: não aparece (página única)
            DrawLine(line, lineX, top, font, size, color);
            top += lineHeight;
        }
    }

    /// <summary>Linhas do texto (com a largura de cada uma, espaços finais incluídos — a medida que o pdfkit usa para centralizar).</summary>
    public static IReadOnlyList<(string Line, double Width)> Wrap(string text, PdfFont font, double size, double lineWidth)
    {
        var lines = new List<(string, double)>();
        foreach (var paragraph in text.Replace("\r\n", "\n").Split('\n'))
        {
            var buffer = new StringBuilder();
            double used = 0;
            void Emit()
            {
                if (buffer.Length > 0) lines.Add((buffer.ToString(), used));
                buffer.Clear();
                used = 0;
            }
            foreach (var token in Tokens(paragraph))
            {
                var word = token;
                var w = StandardFonts.Measure(word, font, size);
                if (w > lineWidth)
                {
                    // Palavra maior que a linha: o que couber vai nesta linha; o resto segue nas próximas.
                    var index = 0;
                    while (index < word.Length)
                    {
                        var length = 0;
                        double chunk = 0;
                        while (index + length < word.Length)
                        {
                            var charWidth = StandardFonts.Measure(word[index + length], font, size);
                            if (used + chunk + charWidth > lineWidth) break;
                            chunk += charWidth;
                            length++;
                        }
                        if (length == 0 && used == 0)
                        {
                            length = 1;
                            chunk = StandardFonts.Measure(word[index], font, size);
                        }
                        if (length == 0)
                        {
                            Emit();
                            continue;
                        }
                        buffer.Append(word, index, length);
                        used += chunk;
                        index += length;
                        if (index < word.Length) Emit();
                    }
                    continue;
                }
                if (used + w > lineWidth) Emit();
                buffer.Append(word);
                used += w;
            }
            Emit();
        }
        return lines;
    }

    /// <summary>Palavras com os espaços que as seguem ("Nota " "Fiscal").</summary>
    private static IEnumerable<string> Tokens(string text)
    {
        var start = 0;
        var i = 0;
        while (i < text.Length)
        {
            while (i < text.Length && text[i] != ' ') i++;
            while (i < text.Length && text[i] == ' ') i++;
            yield return text[start..i];
            start = i;
        }
    }

    private void DrawLine(string line, double x, double top, PdfFont font, double size, string color)
    {
        var bytes = new StringBuilder(line.Length * 2);
        foreach (var c in line)
            if (StandardFonts.Encode(c) is { } code) bytes.Append(code.ToString("X2", CultureInfo.InvariantCulture));
        if (bytes.Length == 0) return;
        _fonts.Add(font);
        var baseline = Height - top - StandardFonts.Ascender(font) * size / 1000;
        Op($"{Rgb(color)} rg BT /{FontName(font)} {N(size)} Tf 1 0 0 1 {N(x)} {N(baseline)} Tm <{bytes}> Tj ET");
    }

    /// <summary>Documento PDF 1.3 com esta página.</summary>
    public byte[] ToPdf()
    {
        using var output = new MemoryStream();
        var offsets = new List<long>();
        void Write(string text) => output.Write(Encoding.ASCII.GetBytes(text));
        void BeginObject(int number)
        {
            offsets.Add(output.Position);
            Write($"{number} 0 obj\n");
        }

        Write("%PDF-1.3\n");
        output.Write([(byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n']); // marca de arquivo binário

        var fonts = new[] { PdfFont.Helvetica, PdfFont.HelveticaBold };
        var fontResources = string.Join(" ", fonts.Select((f, i) => $"/{FontName(f)} {5 + i} 0 R"));

        BeginObject(1);
        Write("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        BeginObject(2);
        Write("<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");
        BeginObject(3);
        Write($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {N(Width)} {N(Height)}] /Contents 4 0 R " +
              $"/Resources << /ProcSet [/PDF /Text] /Font << {fontResources} >> >> >>\nendobj\n");

        var compressed = Compress(Encoding.ASCII.GetBytes(_content.ToString()));
        BeginObject(4);
        Write($"<< /Length {compressed.Length} /Filter /FlateDecode >>\nstream\n");
        output.Write(compressed);
        Write("\nendstream\nendobj\n");

        for (var i = 0; i < fonts.Length; i++)
        {
            BeginObject(5 + i);
            Write($"<< /Type /Font /Subtype /Type1 /BaseFont /{StandardFonts.BaseFont(fonts[i])} /Encoding /WinAnsiEncoding >>\nendobj\n");
        }
        BeginObject(7);
        Write("<< /Producer (Techub) /Creator (Techub) >>\nendobj\n");

        var xref = output.Position;
        Write($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) Write($"{offset.ToString("D10", CultureInfo.InvariantCulture)} 00000 n \n");
        Write($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R /Info 7 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return output.ToArray();
    }

    /// <summary>Operadores de conteúdo da página (texto do fluxo, antes da compressão).</summary>
    public string ContentStream => _content.ToString();

    private void Op(string operators) => _content.Append(operators).Append('\n');

    private static string FontName(PdfFont font) => font == PdfFont.HelveticaBold ? "F2" : "F1";

    private static byte[] Compress(byte[] data)
    {
        using var buffer = new MemoryStream();
        using (var zlib = new ZLibStream(buffer, CompressionLevel.Optimal, leaveOpen: true)) zlib.Write(data);
        return buffer.ToArray();
    }

    /// <summary>Número com até 4 casas, ponto decimal.</summary>
    private static string N(double value) => Math.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>"#rgb" ou "#rrggbb" → "r g b" de 0 a 1 (o <c>fillColor('#cccccc')</c> do pdfkit).</summary>
    private static string Rgb(string color)
    {
        var hex = color.TrimStart('#');
        if (hex.Length == 3) hex = string.Concat(hex.Select(c => $"{c}{c}"));
        if (hex.Length != 6 || !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
            throw new ArgumentException($"Cor inválida: {color}", nameof(color));
        return $"{N(((rgb >> 16) & 0xFF) / 255.0)} {N(((rgb >> 8) & 0xFF) / 255.0)} {N((rgb & 0xFF) / 255.0)}";
    }
}
