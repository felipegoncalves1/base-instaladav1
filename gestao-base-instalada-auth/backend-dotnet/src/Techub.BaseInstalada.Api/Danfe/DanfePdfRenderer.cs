using System.Text.RegularExpressions;
using Techub.BaseInstalada.Application.Danfe;
using Techub.Core.Api.Pdf;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Api.Danfe;

/// <summary>
/// DANFE em uma página A4, desenho a desenho como o <c>generateDanfePdf</c> do Node (pdfkit, margem 0): cabeçalho do emitente e
/// identificação da NF, chave de acesso em grupos de 4, natureza/emissão/CNPJ, destinatário, até 20 itens (com o aviso "... e mais N
/// itens"), cálculo do imposto, protocolo de autorização e rodapé — mesmas posições, larguras, fontes, corpos e cores. Gerado pelo
/// <see cref="PdfPage"/> (sem biblioteca externa, ADR-021).
/// </summary>
public sealed partial class DanfePdfRenderer : IDanfePdfRenderer
{
    private const double W = PdfPage.A4Width;
    private const double Ml = 20;
    private const double Mr = 20;
    private const double Cw = W - Ml - Mr;
    private const double Section = 18;

    private sealed record Col(string Label, double Width);

    private static readonly Col[] Cols =
    [
        new("Nº", 20), new("CÓDIGO", 50), new("DESCRIÇÃO", 160), new("NCM", 45), new("CFOP", 30), new("UN", 25), new("QTD", 45),
        new("VL. UNIT.", 55), new("VL. TOTAL", 55),
    ];

    private static readonly PdfTextAlign[] ItemAligns =
    [
        PdfTextAlign.Center, PdfTextAlign.Left, PdfTextAlign.Left, PdfTextAlign.Center, PdfTextAlign.Center, PdfTextAlign.Center,
        PdfTextAlign.Right, PdfTextAlign.Right, PdfTextAlign.Right,
    ];

    public byte[] Render(NfeParsedData d)
    {
        var doc = new PdfPage();
        double y = 20;

        void Hline(double yy) => doc.Line(Ml, yy, W - Mr, yy, "#cccccc", 0.5);
        void Vline(double x, double y1, double y2) => doc.Line(x, y1, x, y2, "#cccccc", 0.5);
        void Box(double x, double yy, double w, double h, string? fill = null)
        {
            if (fill is not null) doc.FillRect(x, yy, w, h, fill);
            doc.StrokeRect(x, yy, w, h, "#aaaaaa", 0.5);
        }
        void Label(string text, double x, double yy, double w) =>
            doc.Text(text, x + 2, yy + 2, PdfFont.Helvetica, 6, "#777777", w - 4);
        void Value(string text, double x, double yy, double w, bool bold = false, double size = 8, string color = "#111111",
            PdfTextAlign align = PdfTextAlign.Left) =>
            doc.Text(text, x + 2, yy + 10, bold ? PdfFont.HelveticaBold : PdfFont.Helvetica, size, color, w - 4, align);
        void Field(string lbl, string? val, double x, double yy, double w, bool bold = false, PdfTextAlign align = PdfTextAlign.Left)
        {
            Box(x, yy, w, Section);
            Label(lbl, x, yy, w);
            Value(val ?? "—", x, yy, w, bold, align: align);
        }

        // ── Cabeçalho: emitente (esquerda) e identificação do DANFE (direita)
        var emitW = Math.Floor(Cw * 0.62);
        var idW = Cw - emitW;
        Box(Ml, y, emitW, 60);
        doc.Text(d.Emitente.Nome ?? "EMITENTE", Ml + 4, y + 6, PdfFont.HelveticaBold, 10, "#111111", emitW - 8);
        if (!string.IsNullOrEmpty(d.Emitente.Fantasia))
            doc.Text(d.Emitente.Fantasia, Ml + 4, y + 20, PdfFont.Helvetica, 7.5, "#555555", emitW - 8);
        var enderEmit = Join(", ", d.Emitente.Logradouro, string.IsNullOrEmpty(d.Emitente.Numero) ? null : $"nº {d.Emitente.Numero}",
            d.Emitente.Bairro, d.Emitente.Municipio, d.Emitente.Uf, d.Emitente.Cep);
        doc.Text(enderEmit, Ml + 4, y + 31, PdfFont.Helvetica, 7, "#333333", emitW - 8);
        if (!string.IsNullOrEmpty(d.Emitente.Fone))
            doc.Text($"Fone: {d.Emitente.Fone}", Ml + 4, y + 42, PdfFont.Helvetica, 7, "#555555", emitW - 8);

        Box(Ml + emitW, y, idW, 60, "#f5f5f5");
        doc.Text("DANFE", Ml + emitW + 2, y + 5, PdfFont.HelveticaBold, 9, "#333333", idW - 4, PdfTextAlign.Center);
        doc.Text("Documento Auxiliar da", Ml + emitW + 2, y + 16, PdfFont.Helvetica, 6.5, "#555555", idW - 4, PdfTextAlign.Center);
        doc.Text("Nota Fiscal Eletrônica", Ml + emitW + 2, y + 23, PdfFont.Helvetica, 6.5, "#555555", idW - 4, PdfTextAlign.Center);
        doc.Text($"Nº {d.Numero ?? "—"}", Ml + emitW + 2, y + 35, PdfFont.HelveticaBold, 10, "#111111", idW - 4, PdfTextAlign.Center);
        doc.Text($"Série: {d.Serie ?? "—"}", Ml + emitW + 2, y + 48, PdfFont.Helvetica, 8, "#333333", idW - 4, PdfTextAlign.Center);
        y += 62;

        // ── Chave de acesso
        const double chaveH = 22;
        Box(Ml, y, Cw, chaveH, "#f9f9f9");
        Label("CHAVE DE ACESSO", Ml, y, Cw);
        if (!string.IsNullOrEmpty(d.ChaveAcesso))
        {
            var formatted = NodeCompat.JsTrim(GruposDe4().Replace(d.ChaveAcesso, "$1 "));
            doc.Text(formatted, Ml + 4, y + 10, PdfFont.Helvetica, 7.5, "#111111", Cw - 8, PdfTextAlign.Center);
        }
        else
        {
            Value("Chave de acesso não disponível", Ml, y, Cw, color: "#999");
        }
        y += chaveH + 2;

        // ── Natureza, emissão e CNPJ do emitente
        var nfW1 = Math.Floor(Cw * 0.3);
        var nfW2 = Math.Floor(Cw * 0.25);
        var nfW3 = Cw - nfW1 - nfW2;
        Field("NATUREZA DA OPERAÇÃO", d.NaturezaOperacao, Ml, y, nfW1);
        Field("DATA DE EMISSÃO", d.DataEmissaoFormatted, Ml + nfW1, y, nfW2);
        Field("CNPJ EMITENTE", d.Emitente.Cnpj, Ml + nfW1 + nfW2, y, nfW3);
        y += Section + 2;

        // ── Destinatário
        doc.Text("DESTINATÁRIO / REMETENTE", Ml + 2, y + 1, PdfFont.HelveticaBold, 6.5, "#555555");
        y += 10;
        var dstW1 = Math.Floor(Cw * 0.55);
        var dstW2 = Math.Floor(Cw * 0.25);
        var dstW3 = Cw - dstW1 - dstW2;
        Field("NOME / RAZÃO SOCIAL", d.Destinatario.Nome, Ml, y, dstW1);
        Field("CNPJ / CPF", d.Destinatario.CnpjCpf, Ml + dstW1, y, dstW2);
        Field("IE", d.Destinatario.Ie, Ml + dstW1 + dstW2, y, dstW3);
        y += Section;
        var endDst = Join(", ", d.Destinatario.Logradouro, string.IsNullOrEmpty(d.Destinatario.Numero) ? null : $"nº {d.Destinatario.Numero}",
            d.Destinatario.Bairro);
        Field("ENDEREÇO", NullIfEmpty(endDst), Ml, y, dstW1);
        Field("MUNICÍPIO", d.Destinatario.Municipio, Ml + dstW1, y, dstW2);
        Field("UF / CEP", NullIfEmpty(Join(" — ", d.Destinatario.Uf, d.Destinatario.Cep)), Ml + dstW1 + dstW2, y, dstW3);
        y += Section + 4;

        // ── Produtos
        doc.Text("DADOS DOS PRODUTOS / SERVIÇOS", Ml + 2, y + 1, PdfFont.HelveticaBold, 6.5, "#555555");
        y += 10;
        const double rowH = 16;
        var cx = Ml;
        doc.FillRect(Ml, y, Cw, rowH, "#e8e8e8");
        doc.StrokeRect(Ml, y, Cw, rowH, "#aaaaaa", 0.5);
        foreach (var col in Cols)
        {
            if (cx > Ml) Vline(cx, y, y + rowH);
            doc.Text(col.Label, cx + 2, y + 5, PdfFont.HelveticaBold, 6.5, "#333333", col.Width - 4, PdfTextAlign.Center);
            cx += col.Width;
        }
        y += rowH;

        var maxItems = Math.Min(d.Itens.Count, 20);
        for (var i = 0; i < maxItems; i++)
        {
            var item = d.Itens[i];
            doc.FillRect(Ml, y, Cw, rowH, i % 2 == 0 ? "#ffffff" : "#fafafa");
            doc.StrokeRect(Ml, y, Cw, rowH, "#dddddd", 0.3);
            cx = Ml;
            string[] vals = [item.Numero, item.Codigo, item.Descricao, item.Ncm, item.Cfop, item.Unidade, item.Quantidade, item.ValorUnitario, item.ValorTotal];
            for (var j = 0; j < Cols.Length; j++)
            {
                if (cx > Ml) Vline(cx, y, y + rowH);
                doc.Text(vals[j], cx + 2, y + 5, PdfFont.Helvetica, 7, "#111111", Cols[j].Width - 4, ItemAligns[j]);
                cx += Cols[j].Width;
            }
            y += rowH;
        }
        if (d.Itens.Count > 20)
        {
            doc.Text($"... e mais {d.Itens.Count - 20} itens (ver XML completo)", Ml + 4, y + 4, PdfFont.Helvetica, 6.5, "#888888");
            y += 14;
        }
        y += 4;

        // ── Cálculo do imposto
        doc.Text("CÁLCULO DO IMPOSTO", Ml + 2, y + 1, PdfFont.HelveticaBold, 6.5, "#555555");
        y += 10;
        var totW = Math.Floor(Cw / 6);
        var totRem = Cw - totW * 5;
        (string Label, string Val)[] tCols =
        [
            ("BC ICMS", d.Totais.BaseCalculoIcms), ("VL. ICMS", d.Totais.ValorIcms), ("VL. IPI", d.Totais.ValorIpi),
            ("VL. PIS", d.Totais.ValorPis), ("VL. COFINS", d.Totais.ValorCofins), ("VL. TOTAL NF", d.Totais.ValorTotalNf),
        ];
        cx = Ml;
        for (var i = 0; i < tCols.Length; i++)
        {
            // Último quadro com o resto da linha (totRem), como o Node desde 30/11 (antes totRem + totW, que saía da folha).
            var tw = i == tCols.Length - 1 ? totRem : totW;
            Field(tCols[i].Label, tCols[i].Val, cx, y, tw, bold: i == tCols.Length - 1, align: PdfTextAlign.Right);
            cx += tw;
        }
        y += Section + 2;

        (string Label, string Val)[] t2Cols =
        [
            ("VL. PRODUTOS", d.Totais.ValorProdutos), ("VL. FRETE", d.Totais.ValorFrete), ("VL. SEGURO", d.Totais.ValorSeguro),
            ("DESCONTO", d.Totais.Desconto), ("OUTRAS DESP.", d.Totais.OutrasDespesas),
        ];
        cx = Ml;
        var tW2 = Math.Floor(Cw / 5);
        for (var i = 0; i < t2Cols.Length; i++)
        {
            var tw = i == t2Cols.Length - 1 ? Cw - tW2 * 4 : tW2;
            Field(t2Cols[i].Label, t2Cols[i].Val, cx, y, tw, align: PdfTextAlign.Right);
            cx += tw;
        }
        y += Section + 4;

        // ── Protocolo de autorização
        if (!string.IsNullOrEmpty(d.Protocolo))
        {
            const double protH = 26;
            Box(Ml, y, Cw, protH, "#f0f4f0");
            Label("PROTOCOLO DE AUTORIZAÇÃO DE USO", Ml, y, Cw);
            var protText = Join("   |   ", $"Protocolo: {d.Protocolo}",
                string.IsNullOrEmpty(d.DataAutorizacaoFormatted) ? null : $"Autorizado em: {d.DataAutorizacaoFormatted}", d.XMotivo);
            doc.Text(protText, Ml + 4, y + 11, PdfFont.HelveticaBold, 8, "#2d6a2d", Cw - 8);
            y += protH + 2;
        }

        // ── Rodapé
        y += 6;
        Hline(y);
        y += 4;
        doc.Text("Documento gerado pelo sistema de Gestão de Base Instalada — TecHub. Validade sujeita à autorização da SEFAZ.", Ml, y,
            PdfFont.Helvetica, 6, "#aaaaaa", Cw, PdfTextAlign.Center);

        return doc.ToPdf();
    }

    /// <summary><c>[...].filter(Boolean).join(sep)</c>.</summary>
    private static string Join(string separator, params string?[] parts) =>
        string.Join(separator, parts.Where(p => !string.IsNullOrEmpty(p)));

    private static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;

    /// <summary><c>/(\d{4})/g</c> (dígitos ASCII, como o <c>\d</c> do JavaScript).</summary>
    [GeneratedRegex("([0-9]{4})")]
    private static partial Regex GruposDe4();
}
