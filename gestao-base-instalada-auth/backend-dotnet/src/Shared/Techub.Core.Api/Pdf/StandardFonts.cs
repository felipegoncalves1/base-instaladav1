namespace Techub.Core.Api.Pdf;

/// <summary>Fontes padrão do PDF (as "Base 14", sem embutir arquivo de fonte) usadas pelo <see cref="PdfPage"/>.</summary>
public enum PdfFont
{
    Helvetica,
    HelveticaBold,
}

/// <summary>
/// Métricas das fontes padrão Helvetica e Helvetica-Bold na codificação WinAnsi (larguras em milésimos do corpo, ascendente e
/// altura de linha), tiradas dos AFM da Adobe — os mesmos que o pdfkit do Node usa (<c>pdfkit/js/data/*.afm</c>).
/// Os AFM: "Copyright (c) 1985, 1987, 1989, 1990, 1997 Adobe Systems Incorporated. All Rights Reserved. Helvetica is a trademark
/// of Linotype-Hell AG and/or its subsidiaries." — podem ser usados, copiados e distribuídos para qualquer fim, sem custo, desde que
/// mantido este aviso.
/// </summary>
public static class StandardFonts
{
    /// <summary>Larguras dos códigos WinAnsi 32 a 255 (0 = sem glifo).</summary>
    private static readonly short[] HelveticaWidths =
    [
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278, 556, 556, 556, 556, 556, 556, 556, 556, 556, 556,
        278, 278, 584, 584, 584, 556, 1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778, 667, 778, 722, 667,
        611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556, 333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833,
        556, 556, 556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584, 0, 556, 0, 222, 556, 333, 1000, 556, 556, 333,
        1000, 667, 333, 1000, 0, 611, 0, 0, 222, 222, 333, 333, 350, 556, 1000, 333, 1000, 500, 333, 944, 0, 500, 500, 278, 333, 556, 556,
        556, 556, 260, 556, 333, 737, 370, 556, 584, 333, 737, 333, 400, 584, 333, 333, 333, 556, 537, 278, 333, 333, 365, 556, 834, 834,
        834, 611, 667, 667, 667, 667, 667, 667, 1000, 722, 667, 667, 667, 667, 278, 278, 278, 278, 722, 722, 778, 778, 778, 778, 778, 584,
        778, 722, 722, 722, 722, 667, 667, 611, 556, 556, 556, 556, 556, 556, 889, 500, 556, 556, 556, 556, 278, 278, 278, 278, 556, 556,
        556, 556, 556, 556, 556, 584, 611, 556, 556, 556, 556, 500, 556, 500,
    ];

    private static readonly short[] HelveticaBoldWidths =
    [
        278, 333, 474, 556, 556, 889, 722, 238, 333, 333, 389, 584, 278, 333, 278, 278, 556, 556, 556, 556, 556, 556, 556, 556, 556, 556,
        333, 333, 584, 584, 584, 611, 975, 722, 722, 722, 722, 667, 611, 778, 722, 278, 556, 722, 611, 833, 722, 778, 667, 778, 722, 667,
        611, 722, 667, 944, 667, 667, 611, 333, 278, 333, 584, 556, 333, 556, 611, 556, 611, 556, 333, 611, 611, 278, 278, 556, 278, 889,
        611, 611, 611, 611, 389, 556, 333, 611, 556, 778, 556, 556, 500, 389, 280, 389, 584, 0, 556, 0, 278, 556, 500, 1000, 556, 556, 333,
        1000, 667, 333, 1000, 0, 611, 0, 0, 278, 278, 500, 500, 350, 556, 1000, 333, 1000, 556, 333, 944, 0, 500, 556, 278, 333, 556, 556,
        556, 556, 280, 556, 333, 737, 370, 556, 584, 333, 737, 333, 400, 584, 333, 333, 333, 611, 556, 278, 333, 333, 365, 556, 834, 834,
        834, 611, 722, 722, 722, 722, 722, 722, 1000, 722, 667, 667, 667, 667, 278, 278, 278, 278, 722, 722, 778, 778, 778, 778, 778, 584,
        778, 722, 722, 722, 722, 667, 667, 611, 556, 556, 556, 556, 556, 556, 889, 556, 556, 556, 556, 556, 278, 278, 278, 278, 611, 611,
        611, 611, 611, 611, 611, 584, 611, 611, 611, 611, 611, 556, 611, 556,
    ];

    /// <summary>Unicode → WinAnsi nos códigos 0x80–0x9F (o <c>WIN_ANSI_MAP</c> do pdfkit); de 0xA0 a 0xFF o código é o mesmo.</summary>
    private static readonly Dictionary<char, byte> WinAnsiExtras = new()
    {
        ['€'] = 0x80, ['‚'] = 0x82, ['ƒ'] = 0x83, ['„'] = 0x84, ['…'] = 0x85, ['†'] = 0x86, ['‡'] = 0x87,
        ['ˆ'] = 0x88, ['‰'] = 0x89, ['Š'] = 0x8a, ['‹'] = 0x8b, ['Œ'] = 0x8c, ['Ž'] = 0x8e, ['‘'] = 0x91,
        ['’'] = 0x92, ['“'] = 0x93, ['”'] = 0x94, ['•'] = 0x95, ['–'] = 0x96, ['—'] = 0x97, ['˜'] = 0x98,
        ['™'] = 0x99, ['š'] = 0x9a, ['›'] = 0x9b, ['œ'] = 0x9c, ['ž'] = 0x9e, ['Ÿ'] = 0x9f,
    };

    /// <summary>Nome PostScript da fonte (<c>/BaseFont</c>).</summary>
    public static string BaseFont(PdfFont font) => font == PdfFont.HelveticaBold ? "Helvetica-Bold" : "Helvetica";

    /// <summary>Ascendente (718 nas duas), em milésimos do corpo: a linha de base fica abaixo do topo do texto por esta medida.</summary>
    public static double Ascender(PdfFont font) => 718;

    /// <summary>
    /// Altura de linha com o espaçamento da fonte, em milésimos do corpo (o <c>currentLineHeight(true)</c> do pdfkit: ascendente −
    /// descendente + lineGap do AFM): 1156 na Helvetica, 1190 na Helvetica-Bold.
    /// </summary>
    public static double LineHeight(PdfFont font) => font == PdfFont.HelveticaBold ? 1190 : 1156;

    /// <summary>Código WinAnsi do caractere; nulo se a codificação não tem o caractere (o PDF mostra "?").</summary>
    public static byte? WinAnsi(char c) => c switch
    {
        >= ' ' and <= '~' => (byte)c,
        >= ' ' and <= 'ÿ' => (byte)c,
        _ => WinAnsiExtras.TryGetValue(c, out var code) ? code : null,
    };

    /// <summary>Largura do código WinAnsi, em milésimos do corpo.</summary>
    public static int Width(PdfFont font, byte code) =>
        code < 32 ? 0 : (font == PdfFont.HelveticaBold ? HelveticaBoldWidths : HelveticaWidths)[code - 32];

    /// <summary>Largura do texto em pontos, no corpo <paramref name="size"/> (sem kerning).</summary>
    public static double Measure(string text, PdfFont font, double size)
    {
        var total = 0;
        foreach (var c in text)
            if (Encode(c) is { } code) total += Width(font, code);
        return total * size / 1000;
    }

    /// <summary>Largura de um caractere em pontos, no corpo <paramref name="size"/>.</summary>
    public static double Measure(char c, PdfFont font, double size) => Encode(c) is { } code ? Width(font, code) * size / 1000 : 0;

    /// <summary>Código gravado para o caractere: o WinAnsi, "?" fora da codificação; caracteres de controle são descartados.</summary>
    internal static byte? Encode(char c) => c < ' ' ? null : WinAnsi(c) ?? (byte)'?';
}
